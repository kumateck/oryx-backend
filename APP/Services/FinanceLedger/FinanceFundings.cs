using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;
using static APP.Services.FinanceLedger.FinanceFundingRules;

namespace APP.Services.FinanceLedger;

/// <summary>
/// Loans, letters of credit, import collections and guarantees: preparing, deciding, changing terms, what the bank did, papers and closing.
/// It writes no ledger entry; FinanceFundingBooks does. ORYX only records: it never contacts a bank or moves money.
/// </summary>
public sealed class FinanceFundings(ApplicationDbContext db, FinanceFacilities facilities)
{
    public Task<Result<Guid>> Create(Guid companyId, FinanceFundingGroup group, CreateFinanceFundingRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, FinanceFundingKeys.Of(group).Create, actor, companyId, async () =>
        {
            if (request.RequestId == Guid.Empty) return NoRequest;
            if (await db.FinanceFundings.Where(item => item.CompanyId == companyId && item.RequestId == request.RequestId).Select(item => (Guid?)item.Id).FirstOrDefaultAsync() is { } sent) return sent;
            if (!Kinds(group).Contains(request.Kind) || request.Terms is null) return Error.Validation("FinanceLedger.FundingKind", "Choose what to add.");
            var loan = FinanceFundingLedger.IsLoan(request.Kind); var credit = group == FinanceFundingGroup.Credits;
            string number = Text(request.Number), purpose = Text(request.Purpose);
            if (number is null || number.Length > 100) return Error.Validation("FinanceLedger.FundingNumber", "Give it a number, within 100 characters.");
            if (purpose is null || purpose.Length > 300) return Error.Validation("FinanceLedger.FundingPurpose", "Say what it is for, within 300 characters.");
            if (Text(request.BankReference)?.Length > 100 || Text(request.Security)?.Length > 1000) return Error.Validation("FinanceLedger.FundingText", "Keep the bank's number within 100 characters and the security within 1,000.");
            var papers = Lines(request.Papers); if (papers is null) return Error.Validation("FinanceLedger.FundingPapers", "List at most 30 papers, each within 200 characters.");
            if (await db.FinanceFundings.AnyAsync(item => item.CompanyId == companyId && item.Number == number && item.Status != FinanceFundingStatus.Rejected)) return Error.Conflict("FinanceLedger.FundingNumber", $"{number} already exists.");
            if (!await db.Currencies.AnyAsync(item => item.Id == request.CurrencyId)) return Error.Validation("FinanceLedger.Currency", "Choose the currency from the list.");
            var bank = request.BankId;
            if (request.FacilityId is { } facility)
            {
                bank = await db.FinanceFacilities.Where(item => item.Id == facility && item.CompanyId == companyId && item.ClosedOn == null).Select(item => (Guid?)item.BankId).FirstOrDefaultAsync();
                if (bank is null) return Error.Validation("FinanceLedger.Facility", "Choose an open facility of this company.");
            }
            if (bank is null || !await db.FinanceParties.AnyAsync(item => item.Id == bank && item.CompanyId == companyId)) return Error.Validation("FinanceLedger.Bank", "Choose the bank or lender from the names of this company.");
            if (loan && (!Enum.IsDefined(request.DayBasis) || !Enum.IsDefined(request.Plan) || request.RepayEveryMonths is < 0 or > 60 || request.InterestEveryMonths is < 0 or > 60
                    || request.Plan is FinanceRepaymentPlan.EqualPrincipal or FinanceRepaymentPlan.EqualPayments && request.RepayEveryMonths == 0 || request.Revolving && request.Plan != FinanceRepaymentPlan.AtEnd))
                return Error.Validation("FinanceLedger.LoanPlan", request.Revolving ? "A loan that can be drawn again is repaid at its end." : "Choose the repayment plan and how many months lie between payments, up to 60.");
            if (request.Terms.EndDate <= request.StartDate) return Error.Validation("FinanceLedger.FundingDates", "It must end after it starts.");
            if (loan && request.FirstRepaymentOn is { } first && (first <= request.StartDate || first > request.Terms.EndDate)) return Error.Validation("FinanceLedger.FundingDates", "The first repayment lies after the start and not after the end.");
            if (credit && (request.DeferredDays is < 0 or > 720 || request.ReplyDays is < 1 or > 60)) return Error.Validation("FinanceLedger.CreditDays", "Enter 0 to 720 days until payment and 1 to 60 days to answer the papers.");
            if (request.MarginPercent is < 0 or > 100) return Error.Validation("FinanceLedger.Margin", "The margin is from 0 to 100 percent.");
            if (group == FinanceFundingGroup.Guarantees && (request.Guarantee is not { } type || !Enum.IsDefined(type))) return Error.Validation("FinanceLedger.GuaranteeType", "Choose the kind of guarantee.");
            if (request.PaysId is { } pays && (request.Kind != FinanceFundingKind.TradeLoan || !await db.FinanceFundings.AnyAsync(item => item.Id == pays && item.CompanyId == companyId && item.CurrencyId == request.CurrencyId
                    && (item.Kind == FinanceFundingKind.LetterOfCredit || item.Kind == FinanceFundingKind.ImportCollection))))
                return Error.Validation("FinanceLedger.LoanPays", "A trade loan can pay a letter of credit or collection of this company in the same currency.");

            var id = Guid.NewGuid();
            var ordered = await FinanceFundingOrders.Read(db, group == FinanceFundingGroup.Guarantees || request.Kind == FinanceFundingKind.Loan ? [] : (request.PurchaseOrderIds ?? []).Distinct().ToList());
            if (request.PurchaseOrderIds?.Distinct().Count() > 0 && ordered.Count != request.PurchaseOrderIds.Distinct().Count()) return Error.Validation("FinanceLedger.FundingOrders", "Choose the purchase orders from the list.");
            if (ordered.Select(item => item.SupplierId).Distinct().Count() > 1) return Error.Validation("FinanceLedger.FundingOrders", "The purchase orders are for different suppliers. Each supplier needs its own credit.");
            if (ordered.Any(item => item.CurrencyId is { } currency && currency != request.CurrencyId)) return Error.Validation("FinanceLedger.FundingOrders", "A purchase order is in another currency.");
            var beneficiary = request.BeneficiaryId;
            if (beneficiary is null && ordered.Count > 0) beneficiary = await Supplier(companyId, ordered[0], actor);
            if (beneficiary is { } name && !await db.FinanceParties.AnyAsync(item => item.Id == name && item.CompanyId == companyId)) return Error.Validation("FinanceLedger.Beneficiary", "Choose the supplier or beneficiary from the names of this company.");
            if (!loan && beneficiary is null) return Error.Validation("FinanceLedger.Beneficiary", "Choose who it is in favour of.");

            var funding = new FinanceFunding
            {
                Id = id, CompanyId = companyId, RequestId = request.RequestId, Kind = request.Kind, Number = number, BankReference = Text(request.BankReference), Purpose = purpose, FacilityId = request.FacilityId, BankId = bank.Value,
                BeneficiaryId = beneficiary, CurrencyId = request.CurrencyId, StartDate = request.StartDate, Security = Text(request.Security), RelatedParty = loan && request.RelatedParty, Variable = loan && request.Variable,
                Revolving = loan && request.Revolving, DayBasis = request.DayBasis, Plan = request.Plan, RepayEveryMonths = loan ? request.RepayEveryMonths : 0, InterestEveryMonths = loan ? request.InterestEveryMonths : 0,
                FirstRepaymentOn = loan ? request.FirstRepaymentOn : null, PaysId = request.PaysId, DeferredDays = credit ? request.DeferredDays : 0, MarginPercent = loan ? 0 : request.MarginPercent, ReplyDays = credit ? request.ReplyDays : 0,
                Papers = credit ? papers : [], Guarantee = group == FinanceFundingGroup.Guarantees ? request.Guarantee : null, CreatedAt = DateTime.UtcNow, CreatedById = actor,
            };
            var terms = Compose(funding, 1, request.StartDate, request.Terms, null, actor);
            if (terms.IsFailure) return terms.Error;
            db.FinanceFundings.Add(funding); db.FinanceFundingTerms.Add(terms.Value);
            db.FinanceFundingOrders.AddRange(ordered.Select(item => FinanceFundingOrders.Snapshot(id, item)));
            await db.SaveChangesAsync();
            return id;
        });

    private static List<string> Lines(List<string> texts)
    {
        var lines = (texts ?? []).Select(Text).OfType<string>().ToList();
        return lines.Count > 30 || lines.Any(item => item.Length > 200) ? null : lines;
    }

    /// <summary>The supplier of an order by the same key daily facts use, so both find one name.</summary>
    private async Task<Guid> Supplier(Guid companyId, FinanceFundingOrders.Order order, Guid actor)
    {
        var key = $"supplier:{order.SupplierId}";
        var known = await db.FinanceParties.Where(item => item.CompanyId == companyId && item.Key == key).Select(item => (Guid?)item.Id).FirstOrDefaultAsync();
        if (known is { } id) return id;
        var party = new FinanceParty { Id = Guid.NewGuid(), CompanyId = companyId, Key = key, Name = order.Supplier, CreatedAt = DateTime.UtcNow, CreatedById = actor };
        db.FinanceParties.Add(party);
        await db.SaveChangesAsync();
        return party.Id;
    }

    /// <summary>Checks terms and works out the repayment plan. A change keeps the instalments before its first day.</summary>
    private static Result<FinanceFundingTerms> Compose(FinanceFunding funding, int version, DateOnly from, FinanceFundingTermsRequest request, FinanceFundingTerms before, Guid actor)
    {
        var loan = FinanceFundingLedger.IsLoan(funding.Kind);
        if (!Money(request.Amount)) return Error.Validation("FinanceLedger.FundingAmount", "Enter an amount above zero with at most 2 decimals.");
        if (!Day(from) || !Day(request.EndDate) || request.EndDate <= from) return Error.Validation("FinanceLedger.FundingDates", "The end must lie after the first day of the terms.");
        if (loan && (request.Rate is < 0 or > 200 || decimal.Round(request.Rate, 6) != request.Rate)) return Error.Validation("FinanceLedger.LoanRate", "Enter the interest from 0 to 200 percent a year, with at most 6 decimals.");
        var reference = Text(request.ReferenceRate);
        if (loan && funding.Variable && (reference is null || reference.Length > 100)) return Error.Validation("FinanceLedger.LoanRate", "Name the reference rate and the margin of the bank, within 100 characters.");
        if (request.TolerancePercent is < 0 or > 50) return Error.Validation("FinanceLedger.CreditTolerance", "The tolerance is from 0 to 50 percent.");
        if (request.LatestShipmentOn > request.EndDate) return Error.Validation("FinanceLedger.FundingDates", "The latest shipment cannot lie after the credit expires.");
        List<FinanceInstalment> plan = [];
        if (loan && !funding.Revolving)
        {
            if (funding.Plan == FinanceRepaymentPlan.ByHand)
            {
                plan = (request.Instalments ?? []).OrderBy(item => item.DueOn).ToList();
                if (plan.Count is 0 or > 600 || plan.Any(item => !Money(item.Principal) || item.DueOn <= funding.StartDate || item.DueOn > request.EndDate) || plan.DistinctBy(item => item.DueOn).Count() != plan.Count)
                    return Error.Validation("FinanceLedger.LoanPlan", "Enter up to 600 repayments, each on its own day after the start and not after the end.");
                if (plan.Sum(item => item.Principal) != request.Amount) return Error.Validation("FinanceLedger.LoanPlan", $"The repayments add up to {plan.Sum(item => item.Principal):#,##0.00}. They must be {request.Amount:#,##0.00}.");
            }
            else
            {
                plan = before?.Instalments.Where(item => item.DueOn < from).ToList() ?? [];
                var left = request.Amount - plan.Sum(item => item.Principal);
                if (left <= 0) return Error.Validation("FinanceLedger.FundingAmount", "The amount is less than the repayments that were already due.");
                var days = FinanceLoanMath.DueDays(funding.StartDate, funding.FirstRepaymentOn, funding.RepayEveryMonths, request.EndDate).Where(day => day >= from).ToList();
                if (plan.Count + days.Count > 600) return Error.Validation("FinanceLedger.LoanPlan", "The plan has more than 600 repayments.");
                plan.AddRange(FinanceLoanMath.Instalments(funding.Plan, left, days, request.Rate, funding.RepayEveryMonths));
            }
        }
        return new FinanceFundingTerms
        {
            Id = Guid.NewGuid(), FundingId = funding.Id, Version = version, FromDate = from, Amount = request.Amount, EndDate = request.EndDate, Rate = loan ? request.Rate : 0, ReferenceRate = loan && funding.Variable ? reference : null, Instalments = plan,
            OnDemand = loan && request.OnDemand, TolerancePercent = loan ? 0 : request.TolerancePercent, LatestShipmentOn = loan ? null : request.LatestShipmentOn, Reason = Text(request.Reason), CreatedAt = DateTime.UtcNow, CreatedById = actor,
        };
    }

    public Task<Result<Guid>> Decide(Guid companyId, FinanceFundingGroup group, Guid id, FinanceDecision decision, FinanceDecisionRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, decision == FinanceDecision.Approved ? FinanceFundingKeys.Of(group).Approve : FinanceFundingKeys.Of(group).Reject, actor, companyId, async () =>
        {
            var reason = Text(request?.Reason);
            if (FinanceLedgerService.ReasonRefused(decision == FinanceDecision.Rejected, reason) is { } refused) return refused;
            if (await Load(db, companyId, id, group) is not { } funding) return NotFound(group);
            if (funding.Status != FinanceFundingStatus.AwaitingApproval) return Decided;
            if (decision == FinanceDecision.Approved && await Another(db, companyId, Document(group), funding.CreatedById, actor, funding.CreatedAt) is { } own) return own;
            var terms = funding.Terms.Single();
            if (decision == FinanceDecision.Approved && funding.FacilityId is { } facility
                && await facilities.Refused(companyId, facility, funding.StartDate, funding.PaysId is not null || funding.Kind == FinanceFundingKind.ImportCollection ? 0 : terms.Ceiling(), funding.CurrencyId) is { } full) return full;
            (terms.Status, terms.DecidedAt, terms.DecidedById, terms.DecisionReason) = (decision, DateTime.UtcNow, actor, reason);
            (funding.Status, funding.DecidedAt, funding.DecidedById, funding.DecisionReason) = (decision == FinanceDecision.Approved ? FinanceFundingStatus.Approved : FinanceFundingStatus.Rejected, terms.DecidedAt, actor, reason);
            await db.SaveChangesAsync();
            return id;
        });

    internal static bool Running(FinanceFunding funding) => funding.Status is FinanceFundingStatus.Approved or FinanceFundingStatus.Applied or FinanceFundingStatus.Issued;
    internal static readonly Error NotRunning = Error.Conflict("FinanceLedger.FundingStatus", "This is not approved yet, or it has ended.");

    /// <summary>Prepares a rate change or an amendment. The old terms count until it is approved and, for a credit or guarantee, confirmed by the bank.</summary>
    public Task<Result<Guid>> ChangeTerms(Guid companyId, FinanceFundingGroup group, Guid id, FinanceFundingTermsRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, FinanceFundingKeys.Of(group).EditTerms, actor, companyId, async () =>
        {
            if (FinanceLedgerService.ReasonRefused(true, Text(request.Reason)) is { } refused) return refused;
            if (await Load(db, companyId, id, group) is not { } funding) return NotFound(group);
            if (!Running(funding)) return NotRunning;
            if (funding.Terms.Any(item => item.Status == FinanceDecision.AwaitingApproval || item.Status == FinanceDecision.Approved && !Counts(funding.Kind, item))) return Error.Conflict("FinanceLedger.TermsWaiting", "Other new terms still wait for a decision or for the bank. Finish them first.");
            if (request.FromDate is not { } from || from < funding.Latest().FromDate) return Error.Validation("FinanceLedger.FundingDates", "Choose the first day of the new terms, not before the present ones.");
            if (TermsRefused(funding, from, request.Amount) is { } wrong) return wrong;
            var made = Compose(funding, funding.Terms.Max(item => item.Version) + 1, from, request, funding.Latest(), actor);
            if (made.IsFailure) return made.Error;
            db.FinanceFundingTerms.Add(made.Value);
            await db.SaveChangesAsync();
            return made.Value.Id;
        });

    /// <summary>New terms never change interest that is already in the books, and cannot be less than what was used.</summary>
    private static Error TermsRefused(FinanceFunding funding, DateOnly from, decimal amount)
    {
        var live = funding.Steps.Live();
        if (live.Max(item => item.InterestTo) is { } last && from <= last) return Error.Conflict("FinanceLedger.InterestDays", $"Interest is in the books through {last:d MMMM yyyy}. The new terms can start on the next day.");
        var used = funding.Revolving ? Changes(live).Sum(item => item.Amount) : FinanceFundingLedger.IsLoan(funding.Kind) ? live.Sum(FinanceFundingStepKind.Drawn)
            : funding.Documents.Where(item => item.Status != FinanceDocumentsStatus.Refused).Sum(item => item.Amount) + live.Sum(FinanceFundingStepKind.Called);
        return amount < used && FinanceFundingLedger.IsLoan(funding.Kind) ? Error.Validation("FinanceLedger.FundingAmount", $"{used:#,##0.00} was already used.") : null;
    }

    public Task<Result<Guid>> DecideTerms(Guid companyId, FinanceFundingGroup group, Guid id, Guid termsId, FinanceDecision decision, FinanceDecisionRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, decision == FinanceDecision.Approved ? FinanceFundingKeys.Of(group).ApproveTerms : FinanceFundingKeys.Of(group).RejectTerms, actor, companyId, async () =>
        {
            var reason = Text(request?.Reason);
            if (FinanceLedgerService.ReasonRefused(decision == FinanceDecision.Rejected, reason) is { } refused) return refused;
            if (await Load(db, companyId, id, group) is not { } funding || funding.Terms.FirstOrDefault(item => item.Id == termsId && item.Version > 1) is not { } terms) return NotFound(group);
            if (terms.Status != FinanceDecision.AwaitingApproval) return Decided;
            if (decision == FinanceDecision.Approved)
            {
                if (await Another(db, companyId, Document(group, terms: true), terms.CreatedById, actor, terms.CreatedAt) is { } own) return own;
                if (!Running(funding)) return NotRunning;
                if (TermsRefused(funding, terms.FromDate, terms.Amount) is { } wrong) return wrong;
                var more = terms.Ceiling() - funding.Latest().Ceiling();
                if (more > 0 && funding.FacilityId is { } facility && funding.PaysId is null && funding.Kind != FinanceFundingKind.ImportCollection && await facilities.Refused(companyId, facility, terms.FromDate, more, funding.CurrencyId) is { } full) return full;
            }
            (terms.Status, terms.DecidedAt, terms.DecidedById, terms.DecisionReason) = (decision, DateTime.UtcNow, actor, reason);
            await db.SaveChangesAsync();
            return terms.Id;
        });

    /// <summary>The bank confirmed an amendment, so its terms count from that day and the orders are taken as they are now.</summary>
    public Task<Result<Guid>> ConfirmTerms(Guid companyId, FinanceFundingGroup group, Guid id, Guid termsId, FinanceFundingProgressRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, FinanceFundingKeys.Of(group).BankStep ?? "", actor, companyId, async () =>
        {
            if (Text(request.Reference) is not { Length: <= 100 } reference) return Error.Validation("FinanceLedger.BankReference", "Give the number of the bank's advice, within 100 characters.");
            if (await Load(db, companyId, id, group) is not { } funding || funding.Terms.FirstOrDefault(item => item.Id == termsId) is not { } terms) return NotFound(group);
            if (terms.Status != FinanceDecision.Approved || Counts(funding.Kind, terms)) return Error.Conflict("FinanceLedger.TermsConfirmed", "These terms do not wait for the bank.");
            if (!Running(funding)) return NotRunning;
            if (!Day(request.Date) || request.Date < terms.FromDate || request.Date > terms.EndDate) return Error.Validation("FinanceLedger.FundingDates", "Choose a day from the first day of the new terms to their end.");
            var used = funding.Documents.Where(item => item.Status != FinanceDocumentsStatus.Refused).Sum(item => item.Amount) + funding.Steps.Live().Sum(FinanceFundingStepKind.Called);
            if (used > terms.Ceiling()) return Error.Conflict("FinanceLedger.FundingAmount", $"Papers for {used:#,##0.00} were already presented, more than the new terms allow.");
            (terms.ConfirmedOn, terms.ConfirmationReference) = (request.Date, reference);
            var saved = await db.FinanceFundingOrders.Where(item => item.FundingId == id).ToListAsync();
            var now = (await FinanceFundingOrders.Read(db, saved.Select(item => item.PurchaseOrderId).ToList())).ToDictionary(item => item.Id);
            foreach (var order in saved.Where(item => now.ContainsKey(item.PurchaseOrderId))) FinanceFundingOrders.Take(order, now[order.PurchaseOrderId]);
            await db.SaveChangesAsync();
            return terms.Id;
        });

    /// <summary>Records that the bank received the application, or that it issued the credit or guarantee.</summary>
    public Task<Result<Guid>> Advance(Guid companyId, FinanceFundingGroup group, Guid id, FinanceFundingStatus to, FinanceFundingProgressRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, FinanceFundingKeys.Of(group).BankStep ?? "", actor, companyId, async () =>
        {
            if (await Load(db, companyId, id, group) is not { } funding) return NotFound(group);
            if (funding.Kind == FinanceFundingKind.ImportCollection) return Error.Conflict("FinanceLedger.FundingStatus", "The bank does not issue an import collection. Record its papers when they arrive.");
            var applying = to == FinanceFundingStatus.Applied;
            if (funding.Status != (applying ? FinanceFundingStatus.Approved : FinanceFundingStatus.Applied))
                return Error.Conflict("FinanceLedger.FundingStatus", applying ? "Only an approved one can be sent to the bank." : "Record the application to the bank first.");
            if (!Day(request.Date) || request.Date < (applying ? DateOnly.MinValue : funding.AppliedOn) || request.Date > funding.Latest().EndDate) return Error.Validation("FinanceLedger.FundingDates", "Choose the day, in the order things happened and before it expires.");
            var reference = Text(request.Reference);
            if (reference?.Length > 100 || !applying && reference is null) return Error.Validation("FinanceLedger.BankReference", "Give the number the bank gave it, within 100 characters.");
            if (applying) (funding.Status, funding.AppliedOn, funding.BankReference) = (to, request.Date, reference ?? funding.BankReference);
            else (funding.Status, funding.IssuedOn, funding.BankReference) = (to, request.Date, reference);
            await db.SaveChangesAsync();
            return id;
        });

    /// <summary>Ends it. Nothing may be owed and no deposit may be left at the bank. The room in the facility comes back only with the bank's letter.</summary>
    public Task<Result<Guid>> Close(Guid companyId, FinanceFundingGroup group, Guid id, CloseFinanceFundingRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, FinanceFundingKeys.Of(group).Close, actor, companyId, async () =>
        {
            if (Text(request.Evidence) is not { Length: <= 200 } evidence) return Error.Validation("FinanceLedger.FundingEvidence", "Name the bank's letter or give the reason, within 200 characters.");
            if (await Load(db, companyId, id, group) is not { } funding) return NotFound(group);
            if (!Running(funding)) return NotRunning;
            if (!Day(request.Date) || funding.Steps.Max(item => (DateOnly?)item.Date) > request.Date || request.Date < (funding.IssuedOn ?? funding.AppliedOn ?? DateOnly.MinValue)) return Error.Validation("FinanceLedger.FundingDates", "Choose the day it ended, not before the last thing that happened.");
            if (await db.FinanceFundingPayments.AnyAsync(item => item.FundingId == id && item.Status == FinanceDecision.AwaitingApproval)) return Error.Conflict("FinanceLedger.PaymentWaiting", "A payment still waits for approval. Decide it first.");
            if (funding.Documents.Any(item => item.Status is FinanceDocumentsStatus.Waiting or FinanceDocumentsStatus.Accepted)) return Error.Conflict("FinanceLedger.FundingOpen", "Papers still wait for an answer or a payment.");
            if ((await FinanceFundingLedger.Balances(db, id)).FirstOrDefault(item => item.Value.Amount != 0 || item.Value.Ledger != 0) is { Value: var left, Key: var use } && (left.Amount != 0 || left.Ledger != 0))
                return Error.Conflict("FinanceLedger.FundingOpen", $"There is still {Math.Abs(left.Amount):#,##0.00} of {FinanceEventTypes.Words(use)}. Settle it first.");
            // One that never started leaves nothing behind.
            funding.Status = funding.IssuedOn is null && funding.Steps.Live().Count == 0 && funding.Documents.Count == 0 ? FinanceFundingStatus.Cancelled : FinanceFundingStatus.Closed;
            (funding.ClosedOn, funding.ClosingEvidence) = (request.Date, evidence);
            await db.SaveChangesAsync();
            return id;
        });

    /// <summary>Papers arrived at the bank. Everything presented together cannot be more than the credit and its tolerance.</summary>
    public Task<Result<Guid>> ReceiveDocuments(Guid companyId, Guid id, ReceiveFinanceDocumentsRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanReceiveFinanceTradeDocuments, actor, companyId, async () =>
        {
            if (request.RequestId == Guid.Empty) return NoRequest;
            if (await Load(db, companyId, id, FinanceFundingGroup.Credits) is not { } funding) return NotFound(FinanceFundingGroup.Credits);
            if (funding.Documents.FirstOrDefault(item => item.RequestId == request.RequestId) is { } sent) return sent.Id;
            if (funding.Status != (funding.Kind == FinanceFundingKind.LetterOfCredit ? FinanceFundingStatus.Issued : FinanceFundingStatus.Approved)) return Error.Conflict("FinanceLedger.FundingStatus", "Papers can arrive only for a credit the bank issued, or an approved collection.");
            if (Text(request.Reference) is not { Length: <= 100 } reference) return Error.Validation("FinanceLedger.BankReference", "Give the number of the bank's advice, within 100 characters.");
            if (funding.Documents.Any(item => item.Reference.Equals(reference, StringComparison.OrdinalIgnoreCase))) return Error.Conflict("FinanceLedger.BankReference", $"The papers {reference} are already entered.");
            if (!Money(request.Amount)) return Error.Validation("FinanceLedger.FundingAmount", "Enter an amount above zero with at most 2 decimals.");
            if (!Day(request.ReceivedOn) || request.ReceivedOn < (funding.IssuedOn ?? funding.StartDate)) return Error.Validation("FinanceLedger.FundingDates", "Papers cannot arrive before the credit started.");
            if (Lines(request.Differences) is not { } differences) return Error.Validation("FinanceLedger.Differences", "List at most 30 differences, each within 200 characters.");
            var terms = funding.On(request.ReceivedOn);
            var presented = funding.Documents.Where(item => item.Status != FinanceDocumentsStatus.Refused).Sum(item => item.Amount) + request.Amount;
            if (presented > terms.Ceiling()) return Error.Conflict("FinanceLedger.Drawing", $"The papers would come to {presented:#,##0.00}. The credit allows {terms.Ceiling():#,##0.00} with its tolerance.");
            if (request.ReceivedOn > terms.EndDate) differences.Insert(0, $"The papers came after the credit expired on {terms.EndDate:d MMMM yyyy}.");
            if (request.ShipmentId is { } shipment && !await db.ShipmentDocuments.AnyAsync(item => item.Id == shipment)) return Error.Validation("FinanceLedger.Shipment", "Choose the shipment from the list.");
            var papers = new FinanceFundingDocuments
            {
                Id = Guid.NewGuid(), FundingId = id, RequestId = request.RequestId, Reference = reference, ReceivedOn = request.ReceivedOn, ReplyBy = request.ReceivedOn.AddDays(funding.ReplyDays), Amount = request.Amount, Differences = differences,
                ShipmentId = request.ShipmentId, CreatedAt = DateTime.UtcNow, CreatedById = actor,
            };
            db.FinanceFundingDocuments.Add(papers);
            await db.SaveChangesAsync();
            return papers.Id;
        });

    public Task<Result<Guid>> RefuseDocuments(Guid companyId, Guid id, Guid documentsId, AnswerFinanceDocumentsRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanRefuseFinanceTradeDocuments, actor, companyId, async () =>
        {
            var reason = Text(request.Reason);
            if (FinanceLedgerService.ReasonRefused(true, reason) is { } refused) return refused;
            if (await Load(db, companyId, id, FinanceFundingGroup.Credits) is not { } funding || funding.Documents.FirstOrDefault(item => item.Id == documentsId) is not { } papers) return NotFound(FinanceFundingGroup.Credits);
            // Accepted at sight posts nothing, so it can be taken back until the bank paid.
            if (papers.Status != FinanceDocumentsStatus.Waiting && !(papers.Status == FinanceDocumentsStatus.Accepted && funding.DeferredDays == 0)) return Decided;
            if (await db.FinanceFundingPayments.AnyAsync(item => item.DocumentsId == documentsId && item.Status == FinanceDecision.AwaitingApproval)) return Error.Conflict("FinanceLedger.PaymentWaiting", "The payment of these papers waits for approval. Reject it first.");
            if (await Another(db, companyId, "trade-documents", papers.CreatedById, actor, papers.CreatedAt) is { } own) return own;
            if (request.Date < papers.ReceivedOn || !Day(request.Date)) return Error.Validation("FinanceLedger.FundingDates", "The answer cannot come before the papers.");
            (papers.Status, papers.AnsweredOn, papers.AnsweredAt, papers.AnsweredById, papers.AnswerReason, papers.DueOn) = (FinanceDocumentsStatus.Refused, request.Date, DateTime.UtcNow, actor, reason, null);
            await db.SaveChangesAsync();
            return papers.Id;
        });
}
