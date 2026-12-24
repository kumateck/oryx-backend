using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>What the company owes staff for leave and for the end of their service, as one total for a day. ORYX posts the change.</summary>
public sealed class FinanceStaffProvisions(ApplicationDbContext db, FinanceEvents events)
{
    public async Task<Result<Paginateable<List<FinanceStaffProvisionDto>>>> List(Guid companyId, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        return await FinanceLedgerPages.Of(db.FinanceStaffProvisions.AsNoTracking().Where(item => item.CompanyId == companyId).OrderByDescending(item => item.Date).ThenBy(item => item.Kind).ThenByDescending(item => item.CreatedAt).ThenBy(item => item.Id)
            .Select(item => new FinanceStaffProvisionDto
            {
                Id = item.Id, Kind = item.Kind, Date = item.Date, Amount = item.Amount, People = item.People, Basis = item.Basis, Status = item.Status, CreatedById = item.CreatedById, CreatedBy = item.CreatedBy.FirstName + " " + item.CreatedBy.LastName,
                Currency = new FinanceOptionDto { Id = item.Currency.Id, Name = item.Currency.Name, Symbol = item.Currency.Symbol },
                DecidedBy = item.DecidedBy == null ? null : item.DecidedBy.FirstName + " " + item.DecidedBy.LastName, DecisionReason = item.DecisionReason,
                Entry = db.FinanceEntries.Where(entry => entry.EventId == item.EventId && item.EventId != null).Select(entry => new FinanceEntryLinkDto { Id = entry.Id, Number = entry.Number, Status = entry.Status }).FirstOrDefault(),
                WaitReason = item.Event == null || item.Event.Status == FinanceEventStatus.Posted ? null : item.Event.Status == FinanceEventStatus.Dismissed ? "Set aside: " + item.Event.DismissReason : item.Event.WaitReason,
            }), page, pageSize);
    }

    public Task<Result<Guid>> Create(Guid companyId, CreateFinanceStaffProvisionRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanCreateFinanceStaffProvision, actor, companyId, async () =>
        {
            if (request.RequestId == Guid.Empty) return Error.Validation("FinanceLedger.Request", "The form is missing its request number. Open it again.");
            if (await db.FinanceStaffProvisions.Where(item => item.CompanyId == companyId && item.RequestId == request.RequestId).Select(item => (Guid?)item.Id).FirstOrDefaultAsync() is { } sent) return sent;
            if (!Enum.IsDefined(request.Kind)) return Error.Validation("FinanceLedger.Provision", "Choose leave or end of service.");
            if (request.Amount < 0 || request.Amount > 1_000_000_000_000m || decimal.Round(request.Amount, 2) != request.Amount) return Error.Validation("FinanceLedger.Amount", "Enter the whole amount owed, zero or more, with at most 2 decimals.");
            if (request.Date.Year is < 2000 or > 2100) return Error.Validation("FinanceLedger.ProvisionDate", "Choose the day this is owed on.");
            var basis = request.Basis?.Trim();
            if (string.IsNullOrEmpty(basis) || basis.Length > 300) return Error.Validation("FinanceLedger.ProvisionBasis", "Say how the amount was worked out, within 300 characters.");
            if (!await db.Currencies.AnyAsync(item => item.Id == request.CurrencyId)) return Error.Validation("FinanceLedger.Currency", "Choose the currency of the amount.");
            var smallest = await FinancePayrollSetup.SmallestGroup(db, companyId);
            if (request.People < smallest) return Error.Validation("FinanceLedger.PayrollPeople", $"An amount for fewer than {smallest} people could show what one person is owed. Wait until it covers more people.");
            var others = db.FinanceStaffProvisions.Where(item => item.CompanyId == companyId && item.Kind == request.Kind);
            if (await others.AnyAsync(item => item.Status == FinanceDecision.AwaitingApproval)) return Error.Conflict("FinanceLedger.ProvisionWaiting", "Another amount of this kind is waiting for approval. Decide it first.");
            // An earlier day would change what the later amount was worked out from. The same day again corrects it: only the change is posted.
            if (await others.Where(item => item.Status == FinanceDecision.Approved).MaxAsync(item => (DateOnly?)item.Date) is { } last && request.Date < last)
                return Error.Conflict("FinanceLedger.ProvisionDate", $"There is already an approved amount for {last:d MMMM yyyy}. Choose that day or a later one.");
            var made = new FinanceStaffProvision
            {
                Id = Guid.NewGuid(), CompanyId = companyId, RequestId = request.RequestId, Kind = request.Kind, Date = request.Date, CurrencyId = request.CurrencyId, Amount = request.Amount, People = request.People, Basis = basis,
                CreatedAt = DateTime.UtcNow, CreatedById = actor,
            };
            db.FinanceStaffProvisions.Add(made);
            await db.SaveChangesAsync();
            return made.Id;
        });

    public Task<Result<Guid>> Decide(Guid companyId, Guid id, FinanceDecision decision, FinanceDecisionRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, decision == FinanceDecision.Approved ? PermissionKeys.CanApproveFinanceStaffProvision : PermissionKeys.CanRejectFinanceStaffProvision, actor, companyId, async () =>
        {
            var reason = request?.Reason?.Trim();
            if (FinanceLedgerService.ReasonRefused(decision == FinanceDecision.Rejected, reason) is { } refused) return refused;
            var item = await db.FinanceStaffProvisions.FirstOrDefaultAsync(other => other.Id == id && other.CompanyId == companyId);
            if (item is null) return Error.NotFound("FinanceLedger.Provision", "The amount was not found.");
            if (item.Status != FinanceDecision.AwaitingApproval) return Error.Conflict("FinanceLedger.Decided", "This amount is already decided.");
            if (decision == FinanceDecision.Approved)
            {
                if (item.CreatedById == actor) return Error.Forbidden("FinanceLedger.OwnWork", "Another person must approve an amount you entered.");
                var (key, words) = ($"staff-provision:{item.Id}", item.Kind == FinanceStaffProvisionKind.Leave ? "Leave owed to staff" : "End of service owed to staff");
                var fact = new FinanceEvent
                {
                    Id = Guid.NewGuid(), CompanyId = companyId, Type = FinanceEventType.StaffProvisionSet, SourceKey = key, EffectKey = key, Date = item.Date, CreatedById = actor, Description = $"{words} on {item.Date:d MMMM yyyy}",
                    Amounts = [new() { Name = FinancePayrollPosting.Name(item.Kind), CurrencyId = item.CurrencyId, Amount = item.Amount }],
                };
                if (!await events.Record(fact)) throw new InvalidOperationException("The fact of this amount was not saved.");
                item.EventId = fact.Id;
            }
            (item.Status, item.DecidedAt, item.DecidedById, item.DecisionReason) = (decision, DateTime.UtcNow, actor, reason);
            await db.SaveChangesAsync();
            return item.Id;
        });
}
