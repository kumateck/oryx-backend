using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>
/// The labour and work centre hours of a production batch. Production records what it made and used, but no hours, so one
/// person in finance enters them and another approves. Approved hours are charged to the batch at the approved rates.
/// </summary>
public sealed class FinanceBatchHoursService(ApplicationDbContext db, FinanceEvents events)
{
    public async Task<Result<Paginateable<List<FinanceBatchHoursDto>>>> List(Guid companyId, FinanceDecision? status, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        return await FinanceLedgerPages.Of(db.FinanceBatchHours.AsNoTracking().Where(item => item.CompanyId == companyId && (status == null || item.Status == status))
            .OrderByDescending(item => item.Date).ThenByDescending(item => item.CreatedAt).ThenBy(item => item.Id).Select(item => new FinanceBatchHoursDto
            {
                Id = item.Id, ProductionId = item.ProductionId, BatchNumber = item.BatchNumber, Kind = item.Kind, WorkCentre = item.WorkCentre, Hours = item.Hours, Date = item.Date, Status = item.Status,
                OwnMayApprove = db.FinanceSettingChanges.Where(change => change.CompanyId == companyId && change.Key == FinanceSecondPerson.BatchHours && change.Status == FinanceDecision.Approved && change.DecidedAt <= item.CreatedAt)
                    .OrderByDescending(change => change.DecidedAt).Select(change => change.Value).FirstOrDefault() == FinanceSetting.Off,
                Product = db.ProductionScheduleProducts.IgnoreQueryFilters().Where(run => run.Id == item.ProductionId).Select(run => run.Product.Name).FirstOrDefault(),
                CreatedById = item.CreatedById, CreatedBy = item.CreatedBy.FirstName + " " + item.CreatedBy.LastName,
                DecidedBy = item.DecidedBy == null ? null : item.DecidedBy.FirstName + " " + item.DecidedBy.LastName, DecisionReason = item.DecisionReason,
            }), page, pageSize);
    }

    /// <summary>Production batches the books have met, newest first.</summary>
    public async Task<Result<List<FinanceProductionBatchDto>>> Batches(Guid companyId, string search, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var term = search?.Trim().ToLower();
        var start = FinanceDailyKeys.ProductionBatch(Guid.Empty).Split(':')[0] + ":";
        var lots = await db.FinanceLots.AsNoTracking().Where(item => item.CompanyId == companyId && item.Key.StartsWith(start) && (string.IsNullOrEmpty(term) || item.Number.ToLower().Contains(term) || item.ItemName.ToLower().Contains(term)))
            .OrderByDescending(item => item.CreatedAt).Take(50).Select(item => new { item.Key, item.Number, item.ItemName }).ToListAsync();
        return lots.Select(item => new FinanceProductionBatchDto { ProductionId = Guid.Parse(item.Key[start.Length..]), BatchNumber = item.Number, Product = item.ItemName }).ToList();
    }

    /// <summary>The work centres hours can be entered for.</summary>
    public async Task<Result<List<FinanceWorkCentreDto>>> WorkCentres(Guid companyId, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        return await db.FinanceProductionRates.AsNoTracking().Where(item => item.CompanyId == companyId && item.Status == FinanceDecision.Approved).GroupBy(item => new { item.Kind, item.WorkCentre })
            .OrderBy(group => group.Key.Kind).ThenBy(group => group.Key.WorkCentre).Select(group => new FinanceWorkCentreDto { Kind = group.Key.Kind, WorkCentre = group.Key.WorkCentre, FromDate = group.Min(item => item.FromDate) }).ToListAsync();
    }

    public Task<Result<Guid>> Create(Guid companyId, CreateFinanceBatchHoursRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanCreateFinanceBatchHours, actor, companyId, async () =>
        {
            var centre = request.WorkCentre?.Trim();
            if (string.IsNullOrEmpty(centre) || centre.Length > 100) return Error.Validation("FinanceLedger.WorkCentre", "Name the work centre, within 100 characters.");
            if (!Enum.IsDefined(request.Kind)) return Error.Validation("FinanceLedger.ProductionCost", "Choose labour or overhead.");
            if (request.Hours is <= 0 or > 100_000 || decimal.Round(request.Hours, 2) != request.Hours) return Error.Validation("FinanceLedger.Hours", "Enter the hours, above zero with at most 2 decimals.");
            if (!await db.FinancePeriods.AnyAsync(item => item.CompanyId == companyId && item.StartDate <= request.Date && item.EndDate >= request.Date)) return Error.Validation("FinanceLedger.HoursDate", "Choose a day within the accounting months of the company.");
            var key = FinanceDailyKeys.ProductionBatch(request.ProductionId);
            var number = await db.FinanceLots.Where(item => item.CompanyId == companyId && item.Key == key).Select(item => item.Number).FirstOrDefaultAsync();
            if (number is null) return Error.NotFound("FinanceLedger.ProductionBatch", "The books do not know this production batch yet. Its materials come first.");
            var rate = await db.FinanceProductionRates.Where(item => item.CompanyId == companyId && item.Kind == request.Kind && item.WorkCentre.ToLower() == centre.ToLower() && item.Status == FinanceDecision.Approved && item.FromDate <= request.Date)
                .Select(item => item.WorkCentre).FirstOrDefaultAsync();
            if (rate is null) return Error.Validation("FinanceLedger.WorkCentre", $"There is no approved {request.Kind.ToString().ToLower()} rate for {centre} on that day.");
            var hours = new FinanceBatchHours { Id = Guid.NewGuid(), CompanyId = companyId, ProductionId = request.ProductionId, BatchNumber = number, Kind = request.Kind, WorkCentre = rate, Hours = request.Hours, Date = request.Date, CreatedAt = DateTime.UtcNow, CreatedById = actor };
            db.FinanceBatchHours.Add(hours);
            await db.SaveChangesAsync();
            return hours.Id;
        });

    public Task<Result<Guid>> Decide(Guid companyId, Guid id, FinanceDecision decision, FinanceDecisionRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, decision == FinanceDecision.Approved ? PermissionKeys.CanApproveFinanceBatchHours : PermissionKeys.CanRejectFinanceBatchHours, actor, companyId, async () =>
        {
            var reason = request?.Reason?.Trim();
            if (FinanceLedgerService.ReasonRefused(decision == FinanceDecision.Rejected, reason) is { } refused) return refused;
            var hours = await db.FinanceBatchHours.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (hours is null) return Error.NotFound("FinanceLedger.BatchHours", "The hours were not found.");
            if (hours.Status != FinanceDecision.AwaitingApproval) return Error.Conflict("FinanceLedger.Decided", "These hours are already decided.");
            if (decision == FinanceDecision.Approved && await FinanceSecondPerson.Refused(db, companyId, FinanceSecondPerson.BatchHours, hours.CreatedById, actor, hours.CreatedAt, "Another person must approve hours you entered.") is { } own) return own;
            (hours.Status, hours.DecidedAt, hours.DecidedById, hours.DecisionReason) = (decision, DateTime.UtcNow, actor, reason);
            if (decision == FinanceDecision.Approved)
                await events.Record(new FinanceEvent
                {
                    CompanyId = companyId, Type = FinanceEventType.BatchCharged, SourceKey = $"batch-hours:{id}", EffectKey = $"batch-hours:{id}", Date = hours.Date, Reference = hours.BatchNumber, CreatedById = hours.CreatedById,
                    Description = $"{hours.Hours:0.##} {hours.Kind.ToString().ToLower()} hours of {hours.WorkCentre} for {hours.BatchNumber}",
                    Stock = new() { Batch = new() { Key = FinanceDailyKeys.ProductionBatch(hours.ProductionId) }, Hours = [new() { Kind = hours.Kind, WorkCentre = hours.WorkCentre, Hours = hours.Hours }] },
                });
            await db.SaveChangesAsync();
            return id;
        });
}
