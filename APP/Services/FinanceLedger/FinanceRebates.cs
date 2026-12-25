using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>
/// Supplier rebates: the agreement, the rebate recorded for goods bought, the claim, the credit and the difference. Purchases come from
/// posted receipts and quality decisions, never from orders. Each step posts a fact at once, or says why it cannot. See docs/finance-ledger.md.
/// </summary>
public sealed partial class FinanceRebates(ApplicationDbContext db, FinanceEvents events, FinanceLedgerService ledger)
{
    private static readonly Error NoAgreement = Error.NotFound("FinanceLedger.Rebate", "The rebate agreement was not found.");
    private static readonly Error NoClaim = Error.NotFound("FinanceLedger.RebateClaim", "The rebate claim was not found.");
    private static readonly Error NoChange = Error.NotFound("FinanceLedger.RebateChange", "The change of the rebate was not found.");
    private static readonly Error NoRequest = Error.Validation("FinanceLedger.Request", "The form is missing its request number. Open it again.");
    private static readonly Error NotApproved = Error.Conflict("FinanceLedger.RebateStatus", "The agreement is not approved.");
    private static readonly Error Decided = Error.Conflict("FinanceLedger.Decided", "This is already decided.");

    // ---- Agreements ----

    public Task<Result<Guid>> Create(Guid companyId, CreateFinanceRebateAgreementRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanCreateFinanceRebateAgreement, actor, companyId, async () =>
        {
            if (request.RequestId == Guid.Empty) return NoRequest;
            if (await db.FinanceRebateAgreements.Where(item => item.CompanyId == companyId && item.RequestId == request.RequestId).Select(item => (Guid?)item.Id).FirstOrDefaultAsync() is { } sent) return sent;
            string name = Text(request.Name), reference = Text(request.Reference), notes = Text(request.Notes);
            if (name is null || name.Length > 200) return Error.Validation("FinanceLedger.RebateName", "Name the agreement, within 200 characters.");
            if (reference is null || reference.Length > 100) return Error.Validation("FinanceLedger.RebateReference", "Enter the number of the signed agreement or letter, within 100 characters.");
            if (notes?.Length > 1000) return Error.Validation("FinanceLedger.RebateNotes", "Keep the notes within 1,000 characters.");
            if (!Enum.IsDefined(request.Measure) || !Enum.IsDefined(request.Reward) || !Enum.IsDefined(request.Scope)) return Error.Validation("FinanceLedger.RebateSteps", "Choose how the rebate is worked out.");
            if (request.StartDate.Year is < 2000 or > 2100 || request.EndDate < request.StartDate || request.EndDate > request.StartDate.AddYears(5))
                return Error.Validation("FinanceLedger.RebatePeriod", "Choose the first and the last day, at most five years apart.");
            if (request.ClaimDays is < 0 or > 365 || request.CreditDays is < 0 or > 365) return Error.Validation("FinanceLedger.RebateDays", "Enter days from 0 to 365.");
            if (!await db.FinanceParties.AnyAsync(item => item.Id == request.PartyId && item.CompanyId == companyId)) return Error.Validation("FinanceLedger.Party", "Choose a supplier of this company.");
            if (!await db.Currencies.AnyAsync(item => item.Id == request.CurrencyId)) return Error.Validation("FinanceLedger.Currency", "Choose the currency of the agreement.");
            var keys = (request.ItemKeys ?? []).Distinct().ToList();
            if (keys.Count > 200) return Error.Validation("FinanceLedger.RebateItems", "Choose at most 200 items.");
            var known = await db.FinanceLots.Where(item => item.CompanyId == companyId && keys.Contains(item.ItemKey)).Select(item => new { item.ItemKey, item.ItemName, item.Unit }).Distinct().ToListAsync();
            if (known.DistinctBy(item => item.ItemKey).Count() != keys.Count) return Error.Validation("FinanceLedger.RebateItems", "Choose items this company has received before.");
            var byQuantity = request.Measure == FinanceRebateMeasure.Quantity || request.Reward == FinanceRebateReward.AmountPerUnit;
            var units = known.Select(item => item.Unit).Distinct().ToList();
            if (byQuantity && units.Count != 1)
                return Error.Validation("FinanceLedger.RebateItems", keys.Count == 0 ? "Choose the items, because a quantity needs one unit." : "These items have different units, so their quantities cannot be added. Make an agreement for each unit, or count by value.");
            var agreement = new FinanceRebateAgreement
            {
                Id = Guid.NewGuid(), CompanyId = companyId, RequestId = request.RequestId, PartyId = request.PartyId, Name = name, Reference = reference, Notes = notes,
                StartDate = request.StartDate, EndDate = request.EndDate, CurrencyId = request.CurrencyId, Unit = byQuantity ? units[0] : null,
                Items = known.DistinctBy(item => item.ItemKey).OrderBy(item => item.ItemName, StringComparer.Ordinal).ThenBy(item => item.ItemKey, StringComparer.Ordinal).Select(item => new FinanceRebateItem { Key = item.ItemKey, Name = item.ItemName }).ToList(),
                Measure = request.Measure, Reward = request.Reward, Scope = request.Scope, GrowthBase = request.GrowthBase, Steps = request.Steps ?? [],
                ClaimDays = request.ClaimDays, CreditDays = request.CreditDays, CreatedAt = DateTime.UtcNow, CreatedById = actor,
            };
            if (FinanceRebateTerms.Wrong(agreement) is { } wrong) return Error.Validation("FinanceLedger.RebateSteps", wrong);
            if (await Overlapping(agreement) is { } other) return other;
            db.FinanceRebateAgreements.Add(agreement);
            await db.SaveChangesAsync();
            return agreement.Id;
        });

    public Task<Result<Guid>> Decide(Guid companyId, Guid id, FinanceDecision decision, FinanceDecisionRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, decision == FinanceDecision.Approved ? PermissionKeys.CanApproveFinanceRebateAgreement : PermissionKeys.CanRejectFinanceRebateAgreement, actor, companyId, async () =>
        {
            var reason = Text(request?.Reason);
            if (FinanceLedgerService.ReasonRefused(decision == FinanceDecision.Rejected, reason) is { } refused) return refused;
            var agreement = await db.FinanceRebateAgreements.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (agreement is null) return NoAgreement;
            if (agreement.Status != FinanceDecision.AwaitingApproval) return Decided;
            if (decision == FinanceDecision.Approved)
            {
                if (await OwnWork(companyId, FinanceRebateSettings.Agreement, agreement.CreatedById, actor, agreement.CreatedAt) is { } own) return own;
                if (await Overlapping(agreement) is { } other) return other;
            }
            (agreement.Status, agreement.DecidedAt, agreement.DecidedById, agreement.DecisionReason) = (decision, DateTime.UtcNow, actor, reason);
            await db.SaveChangesAsync();
            return id;
        });

    /// <summary>Stops an agreement early. What was recorded or claimed stays; the next change brings the recorded rebate to what is still earned.</summary>
    public Task<Result<Guid>> End(Guid companyId, Guid id, EndFinanceRebateAgreementRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanEndFinanceRebateAgreement, actor, companyId, async () =>
        {
            var reason = Text(request.Reason);
            if (FinanceLedgerService.ReasonRefused(true, reason) is { } refused) return refused;
            var agreement = await db.FinanceRebateAgreements.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (agreement is null) return NoAgreement;
            if (agreement.Status != FinanceDecision.Approved) return NotApproved;
            if (agreement.EndedOn is not null) return Error.Conflict("FinanceLedger.RebateEnded", "This agreement is already ended.");
            if (request.LastDay < agreement.StartDate.AddDays(-1) || request.LastDay >= agreement.EndDate)
                return Error.Validation("FinanceLedger.RebatePeriod", "Choose a last day before the agreed one. The day before the first day means that nothing counts.");
            if (await db.FinanceRebateChanges.AnyAsync(item => item.AgreementId == id && item.Status == FinanceDecision.AwaitingApproval))
                return Error.Conflict("FinanceLedger.RebateWaiting", "A change of this rebate waits for approval. Decide it first.");
            (agreement.EndedOn, agreement.EndReason, agreement.EndedAt, agreement.EndedById) = (request.LastDay, reason, DateTime.UtcNow, actor);
            var state = await State(agreement);
            if (state.ClaimedTotal > 0)
            {
                var earned = Work(agreement, await Purchases(agreement, DateOnly.MaxValue), null, await Decimals(companyId));
                if (earned.IsFailure) return earned.Error;
                if (earned.Value.Total < state.ClaimedTotal) return Error.Conflict("FinanceLedger.RebateClaimed", "More was claimed than the purchases up to that day earn. Choose a later day.");
            }
            await db.SaveChangesAsync();
            return id;
        });

    private async Task<Error> Overlapping(FinanceRebateAgreement agreement)
    {
        var others = await db.FinanceRebateAgreements.AsNoTracking().Where(item => item.CompanyId == agreement.CompanyId && item.PartyId == agreement.PartyId && item.Id != agreement.Id && item.Status == FinanceDecision.Approved).ToListAsync();
        return others.FirstOrDefault(other => FinanceRebateTerms.Overlap(agreement, other)) is { } same
            ? Error.Conflict("FinanceLedger.RebateOverlap", $"{same.Name} ({same.Reference}) already covers some of these items on some of these days. The same purchase cannot bring two rebates.") : null;
    }

    // ---- Recording what the purchases earn ----

    /// <summary>Prepares the change that brings the recorded rebate to what the purchases up to a day earn, batch by batch.</summary>
    public Task<Result<Guid>> Record(Guid companyId, Guid id, CreateFinanceRebateAccrualRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanCreateFinanceRebateAccrual, actor, companyId, async () =>
        {
            if (request.RequestId == Guid.Empty) return NoRequest;
            if (await SentChange(companyId, request.RequestId) is { } sent) return sent;
            var reason = Text(request.Reason);
            if (FinanceLedgerService.ReasonRefused(request.ExpectedTotal is not null, reason) is { } refused) return refused;
            var agreement = await db.FinanceRebateAgreements.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (agreement is null) return NoAgreement;
            if (await Waiting(id) is { } waiting) return waiting;
            var plan = await Plan(agreement, request.Date, request.ExpectedTotal);
            if (plan.IsFailure) return plan.Error;
            var change = plan.Value;
            if (change.Shares.All(share => share.Amount == 0)) return Error.Conflict("FinanceLedger.RebateSame", "The recorded rebate already fits these purchases, so there is nothing to change.");
            (change.RequestId, change.Reason, change.CreatedAt, change.CreatedById) = (request.RequestId, reason, DateTime.UtcNow, actor);
            db.FinanceRebateChanges.Add(change);
            await db.SaveChangesAsync();
            return change.Id;
        });

    public async Task<Result<FinanceRebateAccrualPreviewDto>> Preview(Guid companyId, Guid id, DateOnly date, decimal? expectedTotal, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var agreement = await db.FinanceRebateAgreements.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
        if (agreement is null) return NoAgreement;
        var plan = await Plan(agreement, date, expectedTotal);
        if (plan.IsFailure) return plan.Error;
        var change = plan.Value;
        return new FinanceRebateAccrualPreviewDto { Counted = change.Counted, Total = change.Total, Amount = change.Amount, RecordedBefore = change.Total - change.Amount, Batches = change.Shares.Count(share => share.Amount != 0) };
    }

    private async Task<Result<FinanceRebateChange>> Plan(FinanceRebateAgreement agreement, DateOnly date, decimal? expectedTotal)
    {
        if (agreement.Status != FinanceDecision.Approved) return NotApproved;
        if (date < agreement.StartDate || date.Year > 2100) return Error.Validation("FinanceLedger.RebateDate", $"Choose {agreement.StartDate:d MMMM yyyy} or later, when the agreement starts.");
        if (expectedTotal is <= 0 or > 1_000_000_000_000m || expectedTotal is { } figure && decimal.Round(figure, 4) != figure) return Error.Validation("FinanceLedger.RebateExpected", "Enter what the whole period will reach, above zero with at most 4 decimals.");
        if (expectedTotal is not null && date >= agreement.LastDay) return Error.Validation("FinanceLedger.RebateExpected", "The period is over, so only what was bought counts.");
        var state = await State(agreement);
        if (state.LastRecorded > date) return Error.Validation("FinanceLedger.RebateDate", $"Choose {state.LastRecorded:d MMMM yyyy} or later. The rebate was last recorded then.");
        var decimals = await Decimals(agreement.CompanyId);
        var purchases = await Purchases(agreement, date);
        var worked = Work(agreement, purchases, expectedTotal, decimals);
        if (worked.IsFailure) return worked.Error;
        var (counted, total, parts) = worked.Value;
        if (total < state.ClaimedTotal) return Error.Conflict("FinanceLedger.RebateClaimed", "More than this was already claimed. Settle the difference on the claim instead.");
        var before = state.Recorded.ToDictionary(item => item.Key, item => item.Value);
        var shares = parts.Select(part => new FinanceRebateShare
        {
            LotId = part.Purchase.LotId, Key = part.Purchase.Key, Number = part.Purchase.Number, Quantity = part.Purchase.Counted, Value = part.Purchase.Value, Amount = part.Rebate - before.GetValueOrDefault(part.Purchase.LotId).Amount,
        }).ToList();
        // A batch that counted before and does not any more gives its part back.
        shares.AddRange(before.Where(item => item.Value.Amount != 0 && shares.All(share => share.LotId != item.Key))
            .Select(item => new FinanceRebateShare { LotId = item.Key, Key = item.Value.Key, Number = item.Value.Number, Amount = -item.Value.Amount }));
        return new FinanceRebateChange
        {
            Id = Guid.NewGuid(), CompanyId = agreement.CompanyId, AgreementId = agreement.Id, Kind = FinanceRebateChangeKind.Expected, Date = date,
            Counted = counted, ExpectedTotal = expectedTotal, Total = total, Amount = shares.Sum(share => share.Amount), Shares = shares,
        };
    }

    // ---- Claim, credit and difference ----

    /// <summary>Claims what is earned and recorded. The amount moves from recorded rebates to claims, open until the supplier credits it.</summary>
    public Task<Result<Guid>> Claim(Guid companyId, Guid id, CreateFinanceRebateClaimRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanCreateFinanceRebateClaim, actor, companyId, async () =>
        {
            if (request.RequestId == Guid.Empty) return NoRequest;
            if (await db.FinanceRebateClaims.Where(item => item.CompanyId == companyId && item.RequestId == request.RequestId).Select(item => (Guid?)item.Id).FirstOrDefaultAsync() is { } sent) return sent;
            var note = Text(request.Note);
            if (note?.Length > 500) return Error.Validation("FinanceLedger.RebateNotes", "Keep the note within 500 characters.");
            var agreement = await db.FinanceRebateAgreements.AsNoTracking().Include(item => item.Party).FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (agreement is null) return NoAgreement;
            if (agreement.Status != FinanceDecision.Approved) return NotApproved;
            if (await Waiting(id) is { } waiting) return waiting;
            var decimals = await Decimals(companyId);
            if (AmountWrong(request.Amount, decimals) is { } wrong) return wrong;
            var state = await State(agreement);
            if (request.Date.Year > 2100 || request.Date < agreement.StartDate || state.LastRecorded > request.Date)
                return Error.Validation("FinanceLedger.RebateDate", $"Choose {(state.LastRecorded ?? agreement.StartDate):d MMMM yyyy} or later.");
            var worked = Work(agreement, await Purchases(agreement, request.Date), null, decimals);
            if (worked.IsFailure) return worked.Error;
            if (request.Amount > worked.Value.Total - state.ClaimedTotal)
                return Error.Conflict("FinanceLedger.RebateEarned", $"The purchases have earned {worked.Value.Total:#,##0.00########}, of which {state.ClaimedTotal:#,##0.00########} is claimed. Only the rest can be claimed.");
            var free = Math.Min(state.RecordedTotal - state.ClaimedTotal, state.Open);
            if (request.Amount > free) return Error.Conflict("FinanceLedger.RebateRecorded", $"Only {Math.Max(0, free):#,##0.00########} is recorded and not claimed yet. Record the rebate first and have it approved.");
            var claim = new FinanceRebateClaim
            {
                Id = Guid.NewGuid(), CompanyId = companyId, RequestId = request.RequestId, AgreementId = id, Date = request.Date, DueDate = request.Date.AddDays(agreement.CreditDays), Amount = request.Amount, Note = note,
                Number = (await db.FinanceRebateClaims.Where(item => item.CompanyId == companyId).MaxAsync(item => (int?)item.Number) ?? 0) + 1, CreatedAt = DateTime.UtcNow, CreatedById = actor,
            };
            db.FinanceRebateClaims.Add(claim);
            await db.SaveChangesAsync();
            return await PostClaim(agreement, claim, ClaimKey(claim), request.Amount, request.Date, actor) is { } refused ? refused : claim.Id;
        });

    /// <summary>Records the supplier's credit note against a claim. It lowers what is owed to the supplier, ready to be matched with bills.</summary>
    public Task<Result<Guid>> Credit(Guid companyId, Guid claimId, RecordFinanceRebateCreditRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanCreateFinanceRebateCredit, actor, companyId, async () =>
        {
            if (request.RequestId == Guid.Empty) return NoRequest;
            if (await db.FinanceRebateCredits.Where(item => item.CompanyId == companyId && item.RequestId == request.RequestId).Select(item => (Guid?)item.Id).FirstOrDefaultAsync() is { } sent) return sent;
            var document = Text(request.Document);
            if (document is null || document.Length > 100) return Error.Validation("FinanceLedger.Document", "Enter the number on the supplier's credit note, within 100 characters.");
            if (AmountWrong(request.Amount, await Decimals(companyId)) is { } wrong) return wrong;
            var claim = await db.FinanceRebateClaims.AsNoTracking().Include(item => item.Agreement).ThenInclude(item => item.Party).FirstOrDefaultAsync(item => item.Id == claimId && item.CompanyId == companyId);
            if (claim is null) return NoClaim;
            if (request.Date < claim.Date || request.Date.Year > 2100) return Error.Validation("FinanceLedger.RebateDate", $"Choose {claim.Date:d MMMM yyyy} or later, when it was claimed.");
            var agreement = claim.Agreement;
            var facts = await Facts(companyId, agreement.Id);
            var used = await db.FinanceRebateCredits.AsNoTracking().Where(item => item.CompanyId == companyId && item.Claim.Agreement.PartyId == agreement.PartyId && item.Document.ToLower() == document.ToLower())
                .Select(item => new { item.Id, item.Claim.AgreementId }).ToListAsync();
            foreach (var other in used)
                if ((await Facts(companyId, other.AgreementId)).Any(fact => fact.Key == CreditKey(other.AgreementId, other.Id) && fact.Live))
                    return Error.Conflict("FinanceLedger.RebateDocument", $"Credit note {document} of this supplier is already recorded.");
            var open = await ClaimOpen(companyId, claim, facts);
            if (request.Amount > open)
                return Error.Conflict("FinanceLedger.RebateCredit", $"Only {open:#,##0.00########} of this claim is open. When the supplier gives more, record the difference first and have it approved.");
            var credit = new FinanceRebateCredit { Id = Guid.NewGuid(), CompanyId = companyId, RequestId = request.RequestId, ClaimId = claimId, Date = request.Date, Document = document, Amount = request.Amount, CreatedAt = DateTime.UtcNow, CreatedById = actor };
            db.FinanceRebateCredits.Add(credit);
            await db.SaveChangesAsync();
            var posted = await Post(agreement, FinanceEventType.SupplierRebateCredited, CreditKey(agreement.Id, credit.Id), request.Date, document, $"Rebate credited for {claim.Document}: {agreement.Name}",
                [new() { Name = "value", Amount = request.Amount, CurrencyId = agreement.CurrencyId }], actor, settles: ClaimKeys(claim, facts));
            return posted ?? (Result<Guid>)credit.Id;
        });

    /// <summary>Prepares what the supplier gives less, or more, than was claimed. The reason is kept with it.</summary>
    public Task<Result<Guid>> Differ(Guid companyId, Guid claimId, CreateFinanceRebateDifferenceRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanCreateFinanceRebateDifference, actor, companyId, async () =>
        {
            if (request.RequestId == Guid.Empty) return NoRequest;
            if (await SentChange(companyId, request.RequestId) is { } sent) return sent;
            var reason = Text(request.Reason);
            if (FinanceLedgerService.ReasonRefused(true, reason) is { } refused) return refused;
            if (AmountWrong(Math.Abs(request.Amount), await Decimals(companyId)) is { } wrong) return wrong;
            var claim = await db.FinanceRebateClaims.AsNoTracking().Include(item => item.Agreement).FirstOrDefaultAsync(item => item.Id == claimId && item.CompanyId == companyId);
            if (claim is null) return NoClaim;
            if (request.Date.Year > 2100) return Error.Validation("FinanceLedger.RebateDate", "Choose the day of the difference.");
            if (await Waiting(claim.AgreementId) is { } waiting) return waiting;
            var planned = await PlanDifference(claim, request.Date, request.Amount);
            if (planned.IsFailure) return planned.Error;
            var change = planned.Value;
            (change.RequestId, change.Reason, change.CreatedAt, change.CreatedById) = (request.RequestId, reason, DateTime.UtcNow, actor);
            db.FinanceRebateChanges.Add(change);
            await db.SaveChangesAsync();
            return change.Id;
        });

    private async Task<Result<FinanceRebateChange>> PlanDifference(FinanceRebateClaim claim, DateOnly date, decimal amount)
    {
        var state = await State(claim.Agreement);
        var earliest = state.LastRecorded > claim.Date ? state.LastRecorded.Value : claim.Date;
        if (date < earliest) return Error.Validation("FinanceLedger.RebateDate", $"Choose {earliest:d MMMM yyyy} or later.");
        var facts = await Facts(claim.CompanyId, claim.AgreementId);
        if (facts.All(fact => fact.Key != ClaimKey(claim) || !fact.Live)) return Error.Conflict("FinanceLedger.RebateReversed", "This claim was reversed in the ledger.");
        var open = await ClaimOpen(claim.CompanyId, claim, facts);
        if (-amount > open) return Error.Conflict("FinanceLedger.RebateCredit", $"Only {open:#,##0.00########} of this claim is open.");
        // The goods that brought the rebate take the difference, each by the part it brought.
        var goods = state.Recorded.Where(item => item.Value.Amount > 0).OrderBy(item => item.Value.Number, StringComparer.Ordinal).ThenBy(item => item.Key).ToList();
        if (goods.Count == 0) return Error.Conflict("FinanceLedger.RebateRecorded", "No rebate is recorded on any batch, so the difference has no goods to go to.");
        var parts = FinanceStockCosting.Split(amount, goods.Select(item => item.Value.Amount).ToList(), await Decimals(claim.CompanyId));
        return new FinanceRebateChange
        {
            Id = Guid.NewGuid(), CompanyId = claim.CompanyId, AgreementId = claim.AgreementId, ClaimId = claim.Id, Kind = FinanceRebateChangeKind.Difference, Date = date, Total = amount, Amount = amount,
            Shares = goods.Select((item, index) => new FinanceRebateShare { LotId = item.Key, Key = item.Value.Key, Number = item.Value.Number, Amount = parts[index] }).ToList(),
        };
    }

    /// <summary>Decides a change. An approved one is posted at once: to the goods it is for, and for a difference also to its claim.</summary>
    public Task<Result<Guid>> DecideChange(Guid companyId, Guid id, FinanceRebateChangeKind kind, FinanceDecision decision, FinanceDecisionRequest request, Guid actor)
    {
        var approve = decision == FinanceDecision.Approved;
        var key = kind == FinanceRebateChangeKind.Expected
            ? approve ? PermissionKeys.CanApproveFinanceRebateAccrual : PermissionKeys.CanRejectFinanceRebateAccrual
            : approve ? PermissionKeys.CanApproveFinanceRebateDifference : PermissionKeys.CanRejectFinanceRebateDifference;
        return FinanceLedgerWork.Write<Guid>(db, key, actor, companyId, async () =>
        {
            var reason = Text(request?.Reason);
            if (FinanceLedgerService.ReasonRefused(!approve, reason) is { } refused) return refused;
            var change = await db.FinanceRebateChanges.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId && item.Kind == kind);
            if (change is null) return NoChange;
            if (change.Status != FinanceDecision.AwaitingApproval) return Decided;
            if (approve && await OwnWork(companyId, FinanceRebateSettings.Of(kind), change.CreatedById, actor, change.CreatedAt) is { } own) return own;
            var agreement = await db.FinanceRebateAgreements.AsNoTracking().Include(item => item.Party).SingleAsync(item => item.Id == change.AgreementId);
            var claim = change.ClaimId is null ? null : await db.FinanceRebateClaims.AsNoTracking().Include(item => item.Agreement).SingleAsync(item => item.Id == change.ClaimId);
            if (approve)
            {
                // What was prepared must still be true: a later receipt, quality decision or reversal may have changed it.
                var again = claim is null ? await Plan(agreement, change.Date, change.ExpectedTotal) : await PlanDifference(claim, change.Date, change.Amount);
                if (again.IsFailure) return again.Error;
                if (!again.Value.Shares.Select(share => (share.LotId, share.Amount)).ToHashSet().SetEquals(change.Shares.Select(share => (share.LotId, share.Amount))))
                    return Error.Conflict("FinanceLedger.RebateChanged", "The purchases or the recorded rebate changed since this was prepared. Reject it and prepare it again.");
            }
            (change.Status, change.DecidedAt, change.DecidedById, change.DecisionReason) = (decision, DateTime.UtcNow, actor, reason);
            await db.SaveChangesAsync();
            if (!approve) return id;
            return await PostChange(agreement, claim, change, actor) is { } failed ? failed : id;
        });
    }

    private async Task<Error> PostChange(FinanceRebateAgreement agreement, FinanceRebateClaim claim, FinanceRebateChange change, Guid actor)
    {
        // A write-off first takes the amount back from the claim, then from the goods.
        if (claim is not null && change.Amount < 0)
        {
            var facts = await Facts(agreement.CompanyId, agreement.Id);
            if (await Post(agreement, FinanceEventType.SupplierRebateReduced, ReducedKey(change), change.Date, claim.Document, $"{claim.Document} written off in part: {change.Reason}",
                    [new() { Name = "value", Amount = -change.Amount, CurrencyId = agreement.CurrencyId }], actor, settles: ClaimKeys(claim, facts)) is { } refused) return refused;
        }
        var words = change.Kind == FinanceRebateChangeKind.Difference ? $"Difference on {claim!.Document}" : "Rebate recorded";
        foreach (var more in new[] { false, true })
        {
            var shares = change.Shares.Where(share => more ? share.Amount > 0 : share.Amount < 0).ToList();
            if (shares.Count == 0) continue;
            var stock = new FinanceEventStock { Lots = shares.Select(share => new FinanceEventLot { Key = share.Key, Number = share.Number, Amount = Math.Abs(share.Amount) }).ToList() };
            if (await Post(agreement, FinanceEventType.SupplierRebateRecorded, ChangeKey(change, more), change.Date, claim?.Document ?? agreement.Reference, $"{words}: {agreement.Name}",
                    [new() { Name = "value", Amount = shares.Sum(share => share.Amount), CurrencyId = agreement.CurrencyId }], actor, stock) is { } refused) return refused;
        }
        return claim is not null && change.Amount > 0 ? await PostClaim(agreement, claim, ExtraKey(change), change.Amount, change.Date, actor) : null;
    }

    /// <summary>Moves a recorded rebate to a claim. The recorded side leaves at what it was recorded at, and a change of rate is an exchange difference.</summary>
    private async Task<Error> PostClaim(FinanceRebateAgreement agreement, FinanceRebateClaim claim, string key, decimal amount, DateOnly date, Guid actor)
    {
        var company = await db.FinanceCompanies.AsNoTracking().SingleAsync(item => item.Id == agreement.CompanyId);
        var state = await State(agreement);
        // The claim itself has no entry yet, so the state still shows what is recorded before it.
        var held = await LedgerBalance(agreement, FinanceAccountRole.SupplierRebates);
        var part = amount >= state.Open ? held : Math.Round(FinanceStockCosting.Share(held, amount, state.Open), company.LedgerDecimals, MidpointRounding.AwayFromZero);
        return await Post(agreement, FinanceEventType.SupplierRebateClaimed, key, date, claim.Document, $"Rebate claimed: {agreement.Name}",
            [new() { Name = "claimed", Amount = amount, CurrencyId = agreement.CurrencyId }, new() { Name = "recorded", Amount = part, CurrencyId = company.LedgerCurrencyId }], actor, dueDate: claim.DueDate);
    }

    /// <summary>Posts a fact now, inside the change it belongs to, so both are kept or both are refused.</summary>
    private async Task<Error> Post(FinanceRebateAgreement agreement, FinanceEventType type, string key, DateOnly date, string reference, string description, List<FinanceEventAmount> amounts, Guid actor,
        FinanceEventStock stock = null, List<string> settles = null, DateOnly? dueDate = null)
    {
        var fact = new FinanceEvent
        {
            Id = Guid.NewGuid(), CompanyId = agreement.CompanyId, Type = type, SourceKey = key, EffectKey = key, Date = date, Reference = reference, Description = description.Length > 500 ? description[..500] : description,
            PartyKey = agreement.Party.Key, PartyName = agreement.Party.Name, Amounts = amounts, Stock = stock, DueDate = dueDate, CreatedById = actor,
            Settles = (settles ?? []).Select(source => new FinanceEventSettles { SourceKey = source }).ToList(),
        };
        if (!await events.Record(fact)) return Error.Conflict("FinanceLedger.Changed", "This was already posted. Refresh and try again.");
        var posted = await events.Post(agreement.CompanyId, fact.Id);
        return posted.IsFailure ? posted.Error : null;
    }

    private async Task<Guid?> SentChange(Guid companyId, Guid requestId) =>
        await db.FinanceRebateChanges.Where(item => item.CompanyId == companyId && item.RequestId == requestId).Select(item => (Guid?)item.Id).FirstOrDefaultAsync();

    private async Task<Error> Waiting(Guid agreementId) => await db.FinanceRebateChanges.AnyAsync(item => item.AgreementId == agreementId && item.Status == FinanceDecision.AwaitingApproval)
        ? Error.Conflict("FinanceLedger.RebateWaiting", "A change of this rebate waits for approval. Decide it first.") : null;

    private Task<int> Decimals(Guid companyId) => db.FinanceCompanies.Where(item => item.Id == companyId).Select(item => item.LedgerDecimals).SingleAsync();

    /// <summary>The one place that asks for a second person. The database asks the same.</summary>
    private Task<Error> OwnWork(Guid companyId, string document, Guid preparedBy, Guid actor, DateTime preparedAt) =>
        FinanceSecondPerson.Refused(db, companyId, document, preparedBy, actor, preparedAt, "Another person must approve what you prepared.");

    private static Error AmountWrong(decimal amount, int decimals) => amount <= 0 || amount > 1_000_000_000_000m || decimal.Round(amount, decimals) != amount
        ? Error.Validation("FinanceLedger.Amount", $"Enter an amount above zero, with at most {decimals} decimals.") : null;

    private static string Text(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

/// <summary>Which steps of supplier rebates need a second person.</summary>
public sealed class FinanceRebateSettings : IFinanceSettingSource
{
    public const string Agreement = "approval.rebate-agreement", Accrual = "approval.rebate-accrual", Difference = "approval.rebate-difference";

    public static string Of(FinanceRebateChangeKind kind) => kind == FinanceRebateChangeKind.Expected ? Accrual : Difference;

    public IEnumerable<FinanceSetting> All()
    {
        yield return FinanceSecondPersonSettings.Of(Agreement, "Rebate agreements");
        yield return FinanceSecondPersonSettings.Of(Accrual, "Expected rebates");
        yield return FinanceSecondPersonSettings.Of(Difference, "Differences of rebate claims");
    }
}
