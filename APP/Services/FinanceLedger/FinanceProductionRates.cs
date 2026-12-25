using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>What an hour of labour or of a work centre costs a batch. One person prepares a rate and another approves it.</summary>
public sealed class FinanceProductionRates(ApplicationDbContext db)
{
    public async Task<Result<Paginateable<List<FinanceProductionRateDto>>>> List(Guid companyId, FinanceDecision? status, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        return await FinanceLedgerPages.Of(db.FinanceProductionRates.AsNoTracking().Where(item => item.CompanyId == companyId && (status == null || item.Status == status))
            .OrderByDescending(item => item.FromDate).ThenBy(item => item.WorkCentre).ThenBy(item => item.Kind).ThenByDescending(item => item.CreatedAt).ThenBy(item => item.Id).Select(item => new FinanceProductionRateDto
            {
                Id = item.Id, Kind = item.Kind, WorkCentre = item.WorkCentre, MonthlyCost = item.MonthlyCost, NormalHours = item.NormalHours, HourlyRate = Math.Round(item.MonthlyCost / item.NormalHours, 4),
                FromDate = item.FromDate, Status = item.Status, CreatedById = item.CreatedById, CreatedBy = item.CreatedBy.FirstName + " " + item.CreatedBy.LastName,
                OwnMayApprove = db.FinanceSettingChanges.Where(change => change.CompanyId == companyId && change.Key == FinanceSecondPerson.ProductionRate && change.Status == FinanceDecision.Approved && change.DecidedAt <= item.CreatedAt)
                    .OrderByDescending(change => change.DecidedAt).Select(change => change.Value).FirstOrDefault() == FinanceSetting.Off,
                DecidedBy = item.DecidedBy == null ? null : item.DecidedBy.FirstName + " " + item.DecidedBy.LastName, DecisionReason = item.DecisionReason,
            }), page, pageSize);
    }

    public Task<Result<Guid>> Create(Guid companyId, CreateFinanceProductionRateRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanCreateFinanceProductionRate, actor, companyId, async () =>
        {
            var centre = request.WorkCentre?.Trim();
            if (string.IsNullOrEmpty(centre) || centre.Length > 100) return Error.Validation("FinanceLedger.WorkCentre", "Name the work centre, within 100 characters.");
            if (!Enum.IsDefined(request.Kind)) return Error.Validation("FinanceLedger.ProductionCost", "Choose labour or overhead.");
            var decimals = await db.FinanceCompanies.Where(item => item.Id == companyId).Select(item => item.LedgerDecimals).SingleAsync();
            if (request.MonthlyCost <= 0 || request.MonthlyCost > 1_000_000_000_000m || decimal.Round(request.MonthlyCost, decimals) != request.MonthlyCost)
                return Error.Validation("FinanceLedger.MonthlyCost", $"Enter the cost of a month, above zero with at most {decimals} decimals.");
            if (request.NormalHours <= 0 || request.NormalHours > 1_000_000 || decimal.Round(request.NormalHours, 2) != request.NormalHours)
                return Error.Validation("FinanceLedger.NormalHours", "Enter the hours of a normal month, above zero with at most 2 decimals.");
            if (request.FromDate.Year is < 2000 or > 2100) return Error.Validation("FinanceLedger.RateDate", "Choose the day the rate starts.");
            // One spelling for each work centre, so its hours always find the newest rate.
            var known = await db.FinanceProductionRates.Where(item => item.CompanyId == companyId && item.WorkCentre.ToLower() == centre.ToLower()).Select(item => item.WorkCentre).FirstOrDefaultAsync() ?? centre;
            if (await db.FinanceProductionRates.AnyAsync(item => item.CompanyId == companyId && item.Kind == request.Kind && item.WorkCentre == known && item.FromDate == request.FromDate && item.Status != FinanceDecision.Rejected))
                return Error.Conflict("FinanceLedger.RateDay", "This work centre already has a rate from that day.");
            var rate = new FinanceProductionRate
            {
                Id = Guid.NewGuid(), CompanyId = companyId, Kind = request.Kind, WorkCentre = known, MonthlyCost = request.MonthlyCost, NormalHours = request.NormalHours,
                FromDate = request.FromDate, CreatedAt = DateTime.UtcNow, CreatedById = actor,
            };
            db.FinanceProductionRates.Add(rate);
            await db.SaveChangesAsync();
            return rate.Id;
        });

    public Task<Result<Guid>> Decide(Guid companyId, Guid id, FinanceDecision decision, FinanceDecisionRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, decision == FinanceDecision.Approved ? PermissionKeys.CanApproveFinanceProductionRate : PermissionKeys.CanRejectFinanceProductionRate, actor, companyId, async () =>
        {
            var reason = request?.Reason?.Trim();
            if (FinanceLedgerService.ReasonRefused(decision == FinanceDecision.Rejected, reason) is { } refused) return refused;
            var rate = await db.FinanceProductionRates.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (rate is null) return Error.NotFound("FinanceLedger.ProductionRate", "The production rate was not found.");
            if (rate.Status != FinanceDecision.AwaitingApproval) return Error.Conflict("FinanceLedger.Decided", "This rate is already decided.");
            if (decision == FinanceDecision.Approved && await FinanceSecondPerson.Refused(db, companyId, FinanceSecondPerson.ProductionRate, rate.CreatedById, actor, rate.CreatedAt, "Another person must approve a rate you entered.") is { } own) return own;
            (rate.Status, rate.DecidedAt, rate.DecidedById, rate.DecisionReason) = (decision, DateTime.UtcNow, actor, reason);
            await db.SaveChangesAsync();
            if (decision == FinanceDecision.Approved) await FinanceEvents.TryWaitingNow(db, companyId);
            return rate.Id;
        });
}
