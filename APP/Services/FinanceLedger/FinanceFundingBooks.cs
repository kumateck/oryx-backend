using System.Text.Json;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;
using static APP.Services.FinanceLedger.FinanceFundingRules;

namespace APP.Services.FinanceLedger;

/// <summary>
/// Posts what happens to loans, letters of credit, collections and guarantees, each step with its entry in one transaction.
/// Money that comes in, interest and accepted papers are posted at once. Money the bank took waits for a second person.
/// What is owed keeps the ledger amount it was recorded at; a difference on settling goes to exchange gains and losses.
/// Month close values it at the closing rate, so this class never revalues.
/// </summary>
public sealed class FinanceFundingBooks(ApplicationDbContext db, FinanceLedgerService ledger, FinanceEvents events, FinanceFacilities facilities)
{
    /// <summary>One form while it is worked on. Its request number makes every fact it leads to unique.</summary>
    private sealed class Work
    {
        public FinanceCompany Company { get; init; }
        public Guid RequestId { get; init; }
        public Guid Actor { get; init; }
        public string Reference { get; init; }
        public string Note { get; init; }
        public int Facts { get; set; }
    }

    private async Task<Work> Begin(Guid companyId, Guid requestId, Guid actor, string reference = null, string note = null) => new()
    {
        Company = await db.FinanceCompanies.AsNoTracking().SingleAsync(item => item.Id == companyId), RequestId = requestId, Actor = actor, Reference = Text(reference), Note = Text(note),
    };

    private Task<bool> Sent(Guid companyId, Guid requestId) => db.FinanceFundingSteps.AnyAsync(item => item.CompanyId == companyId && item.RequestId == requestId);

    // ---- What is posted at once.

    /// <summary>Money drawn from a loan: to the bank account, or straight to a supplier.</summary>
    public Task<Result<Guid>> Draw(Guid companyId, Guid id, DrawFinanceLoanRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanRecordFinanceLoanDrawing, actor, companyId, async () =>
        {
            if (request.RequestId == Guid.Empty) return NoRequest;
            if (await Sent(companyId, request.RequestId)) return id;
            if (await Load(db, companyId, id, FinanceFundingGroup.Loans) is not { } loan) return NotFound(FinanceFundingGroup.Loans);
            if (loan.PaysId is not null) return Error.Conflict("FinanceLedger.LoanPays", "This loan pays a letter of credit or collection. It is drawn when its papers are paid.");
            if (await Advice(companyId, request, FinanceFundingStepKind.Drawn, id, null) is { } wrong) return wrong;
            if (!Money(request.Amount) || !Money(request.FeeKept, orZero: true) || request.FeeKept >= request.Amount) return Error.Validation("FinanceLedger.FundingAmount", "Enter what was drawn, above zero, and a fee of the bank below it. Use at most 2 decimals.");
            if (Drawable(loan, request.Date, request.Amount) is { } more) return more;
            if (loan.FacilityId is { } facility && await facilities.Refused(companyId, facility, request.Date, 0, loan.CurrencyId) is { } full) return full;
            FinanceParty supplier = null;
            if (request.SupplierId is { } paid && (supplier = await db.FinanceParties.AsNoTracking().FirstOrDefaultAsync(item => item.Id == paid && item.CompanyId == companyId)) is null)
                return Error.Validation("FinanceLedger.Beneficiary", "Choose the supplier from the names of this company.");

            var work = await Begin(companyId, request.RequestId, actor, request.Reference, request.Note);
            if (await Interest(work, loan, request.Date.AddDays(-1)) is { } failed) return failed;
            var net = request.Amount - request.FeeKept;
            var amounts = new List<FinanceEventAmount> { Plain(loan.Kind == FinanceFundingKind.Loan ? "loan" : "importFinance", request.Amount, loan.CurrencyId) };
            if (supplier is not null) amounts.Add(Plain("supplier", net, loan.CurrencyId));
            else
            {
                var received = await AtBank(work.Company, "received", request, net, loan.CurrencyId);
                if (received.IsFailure) return received.Error;
                amounts.Add(received.Value);
            }
            amounts.Add(Plain(request.SpreadFee ? "feeToSpread" : "fee", request.FeeKept, loan.CurrencyId));
            var step = Step(loan, FinanceFundingStepKind.Drawn, request.Date, request.Amount);
            return await Record(work, FinanceEventType.LoanDrawn, request.Date, loan.Number, $"Drawn from {loan.Number}: {loan.Purpose}", amounts, supplier, [loan], [step]) is { } refused ? refused : id;
        });

    /// <summary>Puts the interest of a loan in the books through a day, spreads its fees, and splits what is owed by due date.</summary>
    public Task<Result<Guid>> Accrue(Guid companyId, Guid id, AccrueFinanceInterestRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanPostFinanceLoanInterest, actor, companyId, async () =>
        {
            if (await Load(db, companyId, id, FinanceFundingGroup.Loans) is not { } loan) return NotFound(FinanceFundingGroup.Loans);
            if (loan.Status != FinanceFundingStatus.Approved) return FinanceFundings.NotRunning;
            if (!Day(request.Through) || Passed(loan, request.Through) is not null) return Error.Validation("FinanceLedger.FundingDates", "Choose a day that is not before the last thing that happened to this loan.");
            var work = await Begin(companyId, Guid.NewGuid(), actor);
            if (await Interest(work, loan, request.Through) is { } failed) return failed;
            return await Split(work, loan, request.Through) is { } refused ? refused : id;
        });

    /// <summary>The same for every running loan of the company through the last day of a month. Done twice, it posts only what is missing.</summary>
    public Task<Result<FinanceMonthEndDto>> MonthEnd(Guid companyId, AccrueFinanceInterestRequest request, Guid actor) =>
        FinanceLedgerWork.Write<FinanceMonthEndDto>(db, PermissionKeys.CanPostFinanceLoanInterest, actor, companyId, async () =>
        {
            if (!Day(request.Through)) return Error.Validation("FinanceLedger.FundingDates", "Choose the day.");
            var made = new FinanceMonthEndDto();
            foreach (var id in await RunningLoans(db, companyId, request.Through))
            {
                var loan = await Load(db, companyId, id, FinanceFundingGroup.Loans);
                // Something later is already recorded, so the days before it were settled then.
                if (Passed(loan, request.Through) is not null) continue;
                var before = (Interest: loan.Steps.Count(item => item.Kind == FinanceFundingStepKind.InterestAccrued), Split: loan.Steps.Count(item => item.Kind == FinanceFundingStepKind.SplitByDueDate));
                var work = await Begin(companyId, Guid.NewGuid(), actor);
                if (await Interest(work, loan, request.Through) is { } failed) return Named(loan, failed);
                if (await Split(work, loan, request.Through) is { } refused) return Named(loan, refused);
                made.Interest += loan.Steps.Count(item => item.Kind == FinanceFundingStepKind.InterestAccrued) - before.Interest;
                made.Split += loan.Steps.Count(item => item.Kind == FinanceFundingStepKind.SplitByDueDate) - before.Split;
            }
            return made;
        });

    /// <summary>A deposit the bank gave back.</summary>
    public Task<Result<Guid>> ReturnMargin(Guid companyId, Guid id, FinanceMarginRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanRecordFinanceMarginReturn, actor, companyId, async () =>
        {
            if (request.RequestId == Guid.Empty) return NoRequest;
            if (await Sent(companyId, request.RequestId)) return id;
            if (await Load(db, companyId, id) is not { } funding || FinanceFundingLedger.IsLoan(funding.Kind)) return NotFound(FinanceFundingGroup.Credits);
            if (await Advice(companyId, request, FinanceFundingStepKind.MarginReturned, id, null) is { } wrong) return wrong;
            if (!FinanceFundings.Running(funding)) return FinanceFundings.NotRunning;
            if (Late(funding, request.Date) is { } late) return late;
            var held = await Held(funding);
            if (!Money(request.Amount) || request.Amount > held.Of(FinanceAccountRole.MarginDeposits)) return Error.Validation("FinanceLedger.Margin", $"The bank holds {held.Of(FinanceAccountRole.MarginDeposits):#,##0.00}. It cannot give back more.");
            var work = await Begin(companyId, request.RequestId, actor, request.Reference, request.Note);
            var received = await AtBank(work.Company, "received", request, request.Amount, funding.CurrencyId);
            if (received.IsFailure) return received.Error;
            return await Record(work, FinanceEventType.MarginMoved, request.Date, funding.Number, $"Deposit for {funding.Number} given back", [held.Take("marginReturned", FinanceAccountRole.MarginDeposits, request.Amount), received.Value], null,
                [funding], [Step(funding, FinanceFundingStepKind.MarginReturned, request.Date, request.Amount)]) is { } refused ? refused : id;
        });

    /// <summary>
    /// Accepts papers. For payment later, the debt moves from the supplier to the accepted bill; at sight nothing is posted until the bank
    /// pays. Papers that differ from the credit need their own key, because accepting them gives up a protection. It says nothing about quality.
    /// </summary>
    public Task<Result<Guid>> AcceptDocuments(Guid companyId, Guid id, Guid documentsId, AnswerFinanceDocumentsRequest request, bool withDifferences, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, withDifferences ? PermissionKeys.CanAcceptFinanceTradeDocumentDifferences : PermissionKeys.CanAcceptFinanceTradeDocuments, actor, companyId, async () =>
        {
            var reason = Text(request.Reason);
            if (await Load(db, companyId, id, FinanceFundingGroup.Credits) is not { } credit || credit.Documents.FirstOrDefault(item => item.Id == documentsId) is not { } papers) return NotFound(FinanceFundingGroup.Credits);
            if (papers.Status != FinanceDocumentsStatus.Waiting) return Decided;
            if (papers.Differences.Count > 0 && !withDifferences) return Error.Conflict("FinanceLedger.Differences", "These papers differ from the credit. A person who may accept differences must accept them.");
            if (FinanceLedgerService.ReasonRefused(withDifferences, reason) is { } silent) return silent;
            if (await Another(db, companyId, "trade-documents", papers.CreatedById, actor, papers.CreatedAt) is { } own) return own;
            if (!FinanceFundings.Running(credit)) return FinanceFundings.NotRunning;
            if (!Day(request.Date) || request.Date < papers.ReceivedOn) return Error.Validation("FinanceLedger.FundingDates", "The answer cannot come before the papers.");
            if (request.DueOn is not { } due || !Day(due) || due < request.Date) return Error.Validation("FinanceLedger.FundingDates", "Give the day the bank must be paid, not before the answer.");
            (papers.Status, papers.AnsweredOn, papers.AnsweredAt, papers.AnsweredById, papers.AnswerReason, papers.DueOn) = (FinanceDocumentsStatus.Accepted, request.Date, DateTime.UtcNow, actor, reason, due);
            await db.SaveChangesAsync();
            if (credit.DeferredDays == 0) return papers.Id;
            if (Late(credit, request.Date) is { } late) return late;
            if (credit.Kind == FinanceFundingKind.ImportCollection && credit.FacilityId is { } facility && await facilities.Refused(companyId, facility, request.Date, papers.Amount, credit.CurrencyId) is { } full) return full;
            var work = await Begin(companyId, papers.RequestId, actor, papers.Reference, reason);
            var step = Step(credit, FinanceFundingStepKind.Accepted, request.Date, papers.Amount);
            step.DocumentsId = papers.Id;
            return await Record(work, FinanceEventType.ImportBillAccepted, request.Date, papers.Reference, $"Papers {papers.Reference} of {credit.Number} accepted, to pay on {due:d MMMM yyyy}", [Plain("value", papers.Amount, credit.CurrencyId)],
                await Party(credit.BeneficiaryId), [credit], [step]) is { } refused ? refused : papers.Id;
        });

    // ---- Money the bank took: one person enters it, another approves, and only then it is posted.

    public Task<Result<Guid>> AskRepayment(Guid companyId, Guid id, RepayFinanceLoanRequest request, Guid actor) => Ask(companyId, FinanceFundingPaymentKind.Repayment, id, null, request, actor);
    public Task<Result<Guid>> AskFee(Guid companyId, Guid? fundingId, Guid? facilityId, FinanceBankFeeRequest request, Guid actor) => Ask(companyId, FinanceFundingPaymentKind.Fee, fundingId ?? facilityId ?? Guid.Empty, null, request, actor, facilityId is not null);
    public Task<Result<Guid>> AskMargin(Guid companyId, Guid id, FinanceMarginRequest request, Guid actor) => Ask(companyId, FinanceFundingPaymentKind.Margin, id, null, request, actor);
    public Task<Result<Guid>> AskPapers(Guid companyId, Guid id, Guid documentsId, PayFinanceDocumentsRequest request, Guid actor) => Ask(companyId, FinanceFundingPaymentKind.Papers, id, documentsId, request, actor);
    public Task<Result<Guid>> AskGuaranteeCall(Guid companyId, Guid id, FinanceGuaranteeCallRequest request, Guid actor) => Ask(companyId, FinanceFundingPaymentKind.GuaranteeCall, id, null, request, actor);

    private static string Key(FinanceFundingPaymentKind kind) => kind switch
    {
        FinanceFundingPaymentKind.Repayment => PermissionKeys.CanCreateFinanceLoanRepayment, FinanceFundingPaymentKind.Fee => PermissionKeys.CanCreateFinanceBankFee, FinanceFundingPaymentKind.Margin => PermissionKeys.CanCreateFinanceMarginPayment,
        FinanceFundingPaymentKind.Papers => PermissionKeys.CanCreateFinanceTradeDocumentPayment, _ => PermissionKeys.CanCreateFinanceGuaranteeCall,
    };

    private Task<Result<Guid>> Ask(Guid companyId, FinanceFundingPaymentKind kind, Guid id, Guid? documentsId, FinanceBankStepRequest request, Guid actor, bool facility = false) =>
        FinanceLedgerWork.Write<Guid>(db, Key(kind), actor, companyId, async () =>
        {
            if (request.RequestId == Guid.Empty) return NoRequest;
            if (await db.FinanceFundingPayments.Where(item => item.CompanyId == companyId && item.RequestId == request.RequestId).Select(item => (Guid?)item.Id).FirstOrDefaultAsync() is { } sent) return sent;
            var payment = new FinanceFundingPayment
            {
                Id = Guid.NewGuid(), CompanyId = companyId, RequestId = request.RequestId, Kind = kind, FundingId = facility ? null : id, FacilityId = facility ? id : null, DocumentsId = documentsId, Date = request.Date,
                Reference = Text(request.Reference), Form = JsonSerializer.Serialize<object>(request, JsonSerializerOptions.Web), CreatedAt = DateTime.UtcNow, CreatedById = actor,
            };
            var plan = await Plan(payment, request);
            if (plan.IsFailure) return plan.Error;
            payment.Amount = plan.Value;
            if (await db.FinanceFundingPayments.AnyAsync(item => item.CompanyId == companyId && item.Status == FinanceDecision.AwaitingApproval && item.Kind == kind && item.FundingId == payment.FundingId && item.FacilityId == payment.FacilityId
                    && (item.Reference.ToLower() == payment.Reference.ToLower() || documentsId != null && item.DocumentsId == documentsId)))
                return Error.Conflict("FinanceLedger.PaymentWaiting", "The same payment already waits for approval.");
            db.FinanceFundingPayments.Add(payment);
            await db.SaveChangesAsync();
            return payment.Id;
        });

    public static FinanceBankStepRequest Form(FinanceFundingPayment payment) => (FinanceBankStepRequest)JsonSerializer.Deserialize(payment.Form, payment.Kind switch
    {
        FinanceFundingPaymentKind.Repayment => typeof(RepayFinanceLoanRequest), FinanceFundingPaymentKind.Fee => typeof(FinanceBankFeeRequest), FinanceFundingPaymentKind.Margin => typeof(FinanceMarginRequest),
        FinanceFundingPaymentKind.Papers => typeof(PayFinanceDocumentsRequest), _ => typeof(FinanceGuaranteeCallRequest),
    }, JsonSerializerOptions.Web);

    /// <summary>Another person approves, and it is posted by the approved rule, or rejects it with a reason. Everything is checked again.</summary>
    public Task<Result<Guid>> Decide(Guid companyId, Guid paymentId, FinanceDecision decision, FinanceDecisionRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, decision == FinanceDecision.Approved ? PermissionKeys.CanApproveFinanceFundingPayment : PermissionKeys.CanRejectFinanceFundingPayment, actor, companyId, async () =>
        {
            var reason = Text(request?.Reason);
            if (FinanceLedgerService.ReasonRefused(decision == FinanceDecision.Rejected, reason) is { } silent) return silent;
            var payment = await db.FinanceFundingPayments.FirstOrDefaultAsync(item => item.Id == paymentId && item.CompanyId == companyId);
            if (payment is null) return Error.NotFound("FinanceLedger.FundingPayment", "The payment was not found.");
            if (payment.Status != FinanceDecision.AwaitingApproval) return Decided;
            if (decision == FinanceDecision.Approved)
            {
                // A bank payment always needs two people. No company setting can change that.
                if (payment.CreatedById == actor) return OwnWork;
                var form = Form(payment);
                var plan = await Plan(payment, form);
                if (plan.IsFailure) return plan.Error;
                if (await Pay(payment, form) is { } refused) return refused;
            }
            (payment.Status, payment.DecidedAt, payment.DecidedById, payment.DecisionReason) = (decision, DateTime.UtcNow, actor, reason);
            await db.SaveChangesAsync();
            return payment.Id;
        });

    /// <summary>Checks a payment as things stand now and says how much leaves the bank.</summary>
    private async Task<Result<decimal>> Plan(FinanceFundingPayment payment, FinanceBankStepRequest request)
    {
        var funding = payment.FundingId is { } id ? await Load(db, payment.CompanyId, id) : null;
        if (payment.FacilityId is { } wanted)
        {
            var facility = await db.FinanceFacilities.AsNoTracking().FirstOrDefaultAsync(item => item.Id == wanted && item.CompanyId == payment.CompanyId);
            if (facility is null) return FinanceFacilities.NoFacility;
            if (facility.ClosedOn is not null) return Error.Conflict("FinanceLedger.FacilityClosed", "This facility is closed.");
        }
        else if (funding is null || !Fits(payment.Kind, funding.Kind)) return NotFound(Group(payment.Kind));
        if (await Advice(payment.CompanyId, request, StepKind(payment.Kind), payment.FundingId, payment.FacilityId) is { } wrong) return wrong;
        if (funding is not null && !FinanceFundings.Running(funding)) return FinanceFundings.NotRunning;
        // A fee that is a cost now leaves no balance, so its day does not matter to the loan.
        if (funding is not null && request is not FinanceBankFeeRequest { Use: not FinanceFeeUse.SpreadOverLoan } && Late(funding, request.Date) is { } late) return late;
        var held = funding is null ? null : await Held(funding);
        var amount = request switch
        {
            RepayFinanceLoanRequest repay => await PlanRepayment(payment.CompanyId, funding, held, repay),
            FinanceBankFeeRequest fee => PlanFee(funding, fee),
            FinanceMarginRequest margin => PlanMargin(funding, held, margin),
            PayFinanceDocumentsRequest papers => await PlanPapers(payment, funding, held, papers),
            FinanceGuaranteeCallRequest call => PlanCall(funding, held, call),
            _ => throw new InvalidOperationException(),
        };
        if (amount.IsFailure) return amount.Error;
        if (amount.Value > 0)
        {
            var company = await db.FinanceCompanies.AsNoTracking().SingleAsync(item => item.Id == payment.CompanyId);
            var currency = funding?.CurrencyId ?? await db.FinanceFacilities.Where(item => item.Id == payment.FacilityId).Select(item => item.CurrencyId).SingleAsync();
            var paid = await AtBank(company, "paid", request, amount.Value, currency);
            if (paid.IsFailure) return paid.Error;
        }
        return amount;
    }

    private static bool Fits(FinanceFundingPaymentKind payment, FinanceFundingKind kind) => payment switch
    {
        FinanceFundingPaymentKind.Repayment => FinanceFundingLedger.IsLoan(kind), FinanceFundingPaymentKind.Margin => !FinanceFundingLedger.IsLoan(kind),
        FinanceFundingPaymentKind.Papers => kind is FinanceFundingKind.LetterOfCredit or FinanceFundingKind.ImportCollection, FinanceFundingPaymentKind.GuaranteeCall => kind == FinanceFundingKind.Guarantee, _ => true,
    };

    private static FinanceFundingGroup Group(FinanceFundingPaymentKind kind) => kind switch
    {
        FinanceFundingPaymentKind.Repayment => FinanceFundingGroup.Loans, FinanceFundingPaymentKind.GuaranteeCall => FinanceFundingGroup.Guarantees, _ => FinanceFundingGroup.Credits,
    };

    private static FinanceFundingStepKind StepKind(FinanceFundingPaymentKind kind) => kind switch
    {
        FinanceFundingPaymentKind.Repayment => FinanceFundingStepKind.Repaid, FinanceFundingPaymentKind.Fee => FinanceFundingStepKind.FeeCharged, FinanceFundingPaymentKind.Margin => FinanceFundingStepKind.MarginPaid,
        FinanceFundingPaymentKind.Papers => FinanceFundingStepKind.Paid, _ => FinanceFundingStepKind.Called,
    };

    private async Task<Result<decimal>> PlanRepayment(Guid companyId, FinanceFunding loan, FundingHeld held, RepayFinanceLoanRequest request)
    {
        if (!Money(request.Principal, true) || !Money(request.Interest, true) || !Money(request.Charge, true)) return Error.Validation("FinanceLedger.FundingAmount", "Enter amounts from zero, with at most 2 decimals.");
        var total = request.Principal + request.Interest + request.Charge;
        if (total <= 0) return Error.Validation("FinanceLedger.FundingAmount", "Enter what the bank took.");
        var owed = held.Owed;
        if (request.Principal > owed) return Error.Validation("FinanceLedger.FundingAmount", $"{owed:#,##0.00} is owed. The repayment cannot be more.");
        if (request.Closes && request.Principal != owed) return Error.Validation("FinanceLedger.FundingAmount", $"The last repayment is {owed:#,##0.00}, all that is still owed.");
        var worked = -held.Of(FinanceAccountRole.InterestPayable) + Due(loan, held, request.Date.AddDays(-1)).Interest;
        var allowed = (await FinanceFundingSettingsService.Current(db, companyId)).InterestCheckPercent;
        if (!request.ConfirmInterest && (request.Interest > 0 || request.Closes) && Math.Abs(request.Interest - worked) > Math.Max(0.01m, worked * allowed / 100m))
            return Error.Conflict("FinanceLedger.InterestDiffers", $"ORYX worked out interest of {worked:#,##0.00}, and the bank took {request.Interest:#,##0.00}. Check the bank's advice, then confirm the difference.");
        return total;
    }

    private static Result<decimal> PlanFee(FinanceFunding funding, FinanceBankFeeRequest request)
    {
        if (!Money(request.Amount)) return Error.Validation("FinanceLedger.FundingAmount", "Enter an amount above zero with at most 2 decimals.");
        if (request.Use == FinanceFeeUse.SpreadOverLoan && (funding is null || !FinanceFundingLedger.IsLoan(funding.Kind)) || request.Use == FinanceFeeUse.ImportCost && (funding is null || funding.Kind is FinanceFundingKind.Loan or FinanceFundingKind.Guarantee) || !Enum.IsDefined(request.Use))
            return Error.Validation("FinanceLedger.FeeUse", "Only the fee of a loan is spread, and only the fee of an import is part of its cost.");
        if (request.Use == FinanceFeeUse.SpreadOverLoan && request.Date >= funding.Latest().EndDate) return Error.Validation("FinanceLedger.FeeUse", "The loan has ended, so there is nothing to spread the fee over.");
        return request.Amount;
    }

    private static Result<decimal> PlanMargin(FinanceFunding funding, FundingHeld held, FinanceMarginRequest request)
    {
        if (!Money(request.Amount)) return Error.Validation("FinanceLedger.FundingAmount", "Enter an amount above zero with at most 2 decimals.");
        var most = funding.Latest().Ceiling() - held.Of(FinanceAccountRole.MarginDeposits);
        return request.Amount > most ? Error.Validation("FinanceLedger.Margin", $"The deposit would be more than what it secures. At most {Math.Max(0, most):#,##0.00} can be added.") : request.Amount;
    }

    private async Task<Result<decimal>> PlanPapers(FinanceFundingPayment payment, FinanceFunding credit, FundingHeld held, PayFinanceDocumentsRequest request)
    {
        if (credit.Documents.FirstOrDefault(item => item.Id == payment.DocumentsId) is not { } papers) return NotFound(FinanceFundingGroup.Credits);
        if (papers.Status != FinanceDocumentsStatus.Accepted) return Error.Conflict("FinanceLedger.DocumentsStatus", papers.Status == FinanceDocumentsStatus.Paid ? "These papers are already paid." : "Papers are paid once they are accepted.");
        if (request.Date < papers.AnsweredOn) return Error.Validation("FinanceLedger.FundingDates", "The payment cannot come before the papers were accepted.");
        if (!Money(request.FromMargin, true) || !Money(request.FromLoan, true) || request.LoanId is null != (request.FromLoan == 0)) return Error.Validation("FinanceLedger.FundingAmount", "Enter amounts from zero with at most 2 decimals, and choose the loan when one pays a part.");
        if (request.FromMargin > held.Of(FinanceAccountRole.MarginDeposits)) return Error.Validation("FinanceLedger.Margin", $"The bank holds a deposit of {held.Of(FinanceAccountRole.MarginDeposits):#,##0.00}. It cannot pay more.");
        if (request.FromMargin + request.FromLoan > papers.Amount) return Error.Validation("FinanceLedger.FundingAmount", $"The papers are for {papers.Amount:#,##0.00}. The deposit and the loan cannot pay more.");
        if (request.LoanId is { } id)
        {
            if (await Load(db, payment.CompanyId, id, FinanceFundingGroup.Loans) is not { } loan || loan.PaysId != credit.Id) return Error.Validation("FinanceLedger.LoanPays", "Choose a trade loan that was agreed for this credit.");
            if (Drawable(loan, request.Date, request.FromLoan) is { } more) return more;
            // What the credit takes of the same facility is given back by this payment.
            var same = loan.FacilityId == credit.FacilityId && (credit.Kind == FinanceFundingKind.LetterOfCredit || Billed(credit, papers.Id));
            if (loan.FacilityId is { } facility && await facilities.Refused(payment.CompanyId, facility, request.Date, same ? 0 : request.FromLoan, loan.CurrencyId) is { } full) return full;
        }
        return papers.Amount - request.FromMargin - request.FromLoan;
    }

    private static Result<decimal> PlanCall(FinanceFunding guarantee, FundingHeld held, FinanceGuaranteeCallRequest request)
    {
        if (guarantee.Status != FinanceFundingStatus.Issued || request.Date < guarantee.IssuedOn) return Error.Conflict("FinanceLedger.FundingStatus", "Only a guarantee the bank issued can be called.");
        if (!Money(request.Amount) || !Money(request.FromMargin, true) || request.FromMargin > request.Amount) return Error.Validation("FinanceLedger.FundingAmount", "Enter what was called, above zero, and the part the deposit paid. Use at most 2 decimals.");
        if (request.FromMargin > held.Of(FinanceAccountRole.MarginDeposits)) return Error.Validation("FinanceLedger.Margin", $"The bank holds a deposit of {held.Of(FinanceAccountRole.MarginDeposits):#,##0.00}. It cannot pay more.");
        var left = guarantee.On(request.Date).Ceiling() - guarantee.Steps.Live().Sum(FinanceFundingStepKind.Called);
        return request.Amount > left ? Error.Conflict("FinanceLedger.Drawing", $"{left:#,##0.00} of the guarantee is left. More cannot be called.") : request.Amount - request.FromMargin;
    }

    private static bool Billed(FinanceFunding credit, Guid papers) => credit.Steps.Live().Any(item => item.Kind == FinanceFundingStepKind.Accepted && item.DocumentsId == papers);

    /// <summary>Posts an approved payment that <see cref="Plan"/> accepted.</summary>
    private async Task<Error> Pay(FinanceFundingPayment payment, FinanceBankStepRequest request)
    {
        var work = await Begin(payment.CompanyId, payment.RequestId, payment.CreatedById, request.Reference, request.Note);
        var funding = payment.FundingId is { } id ? await Load(db, payment.CompanyId, id) : null;
        var currency = funding?.CurrencyId ?? await db.FinanceFacilities.Where(item => item.Id == payment.FacilityId).Select(item => item.CurrencyId).SingleAsync();
        FinanceEventAmount paid = null;
        if (payment.Amount > 0)
        {
            var left = await AtBank(work.Company, "paid", request, payment.Amount, currency);
            if (left.IsFailure) return left.Error;
            paid = left.Value;
        }
        return request switch
        {
            RepayFinanceLoanRequest repay => await Repay(work, funding, repay, paid),
            FinanceBankFeeRequest fee => await Charge(work, funding, payment.FacilityId, fee, currency, paid),
            FinanceMarginRequest margin => await Record(work, FinanceEventType.MarginMoved, margin.Date, funding.Number, $"Deposit for {funding.Number}", [Plain("margin", margin.Amount, currency), paid], null, [funding],
                [Step(funding, FinanceFundingStepKind.MarginPaid, margin.Date, margin.Amount)]),
            PayFinanceDocumentsRequest papers => await PayPapers(work, funding, payment.DocumentsId!.Value, papers, paid),
            FinanceGuaranteeCallRequest call => await Record(work, FinanceEventType.GuaranteeCalled, call.Date, funding.Number, $"Guarantee {funding.Number} called", [Plain("called", call.Amount, currency),
                (await Held(funding)).Take("margin", FinanceAccountRole.MarginDeposits, call.FromMargin), paid], await Party(funding.BeneficiaryId), [funding], [Step(funding, FinanceFundingStepKind.Called, call.Date, call.Amount)]),
            _ => throw new InvalidOperationException(),
        };
    }

    private async Task<Error> Repay(Work work, FinanceFunding loan, RepayFinanceLoanRequest request, FinanceEventAmount paid)
    {
        if (await Interest(work, loan, request.Date.AddDays(-1)) is { } failed) return failed;
        var held = await Held(loan);
        var amounts = new List<FinanceEventAmount>();
        // On time takes what is due first; early takes the end of the loan away.
        var left = request.Principal;
        (string Name, FinanceAccountRole Role)[] order = [("withinYear", FinanceAccountRole.LoansWithinYear), ("afterYear", FinanceAccountRole.LoansAfterYear), ("importFinance", FinanceAccountRole.ImportFinance)];
        foreach (var (name, role) in request.Early ? [order[1], order[0], order[2]] : order)
        {
            var part = Math.Min(left, -held.Of(role));
            if (part > 0) { amounts.Add(held.Take(name, role, part)); left -= part; }
        }
        var worked = -held.Of(FinanceAccountRole.InterestPayable);
        var settled = request.Closes ? worked : Math.Min(worked, request.Interest);
        amounts.Add(held.Take("interest", FinanceAccountRole.InterestPayable, settled));
        if (request.Interest != settled)
        {
            var difference = await AtRate(work.Company, "interestDifference", request.Interest - settled, loan.CurrencyId, request.Date);
            if (difference.IsFailure) return difference.Error;
            if (difference.Value.Ledger != 0) amounts.Add(difference.Value);
        }
        amounts.Add(Plain("charge", request.Charge, loan.CurrencyId));
        if (request.Closes) amounts.Add(held.Take("feeShare", FinanceAccountRole.LoanFeesToSpread, held.Of(FinanceAccountRole.LoanFeesToSpread)));
        amounts.Add(paid);
        var step = Step(loan, FinanceFundingStepKind.Repaid, request.Date, request.Principal + request.Interest + request.Charge);
        (step.Principal, step.Early) = (request.Principal, request.Early);
        if (await Record(work, FinanceEventType.LoanRepaid, request.Date, loan.Number, $"Repayment of {loan.Number}", amounts, null, [loan], [step]) is { } refused) return refused;
        if (!request.Closes) return null;
        (loan.Status, loan.ClosedOn, loan.ClosingEvidence) = (FinanceFundingStatus.Closed, request.Date, work.Reference);
        await db.SaveChangesAsync();
        return null;
    }

    private async Task<Error> Charge(Work work, FinanceFunding funding, Guid? facilityId, FinanceBankFeeRequest request, Guid currency, FinanceEventAmount paid)
    {
        var spread = request.Use == FinanceFeeUse.SpreadOverLoan;
        // The days before the fee carry none of it.
        if (spread && await Interest(work, funding, request.Date.AddDays(-1)) is { } failed) return failed;
        var facility = facilityId is { } id ? await db.FinanceFacilities.AsNoTracking().SingleAsync(item => item.Id == id) : null;
        var name = funding?.Number ?? facility!.Name;
        var step = Step(funding, FinanceFundingStepKind.FeeCharged, request.Date, request.Amount);
        (step.FacilityId, step.Principal) = (facilityId, spread ? request.Amount : 0);
        // The cost of an import is owed to the bank once it is entered on the import, so paying it here settles that.
        return await Record(work, FinanceEventType.BankFeeCharged, request.Date, name.Length > 100 ? name[..100] : name, $"Bank fee for {name}", [Plain(spread ? "feeToSpread" : request.Use == FinanceFeeUse.ImportCost ? "importCost" : "fee", request.Amount, currency), paid],
            await Party(funding?.BankId ?? facility?.BankId), funding is null ? [] : [funding], [step]);
    }

    private async Task<Error> PayPapers(Work work, FinanceFunding credit, Guid documentsId, PayFinanceDocumentsRequest request, FinanceEventAmount paid)
    {
        var papers = credit.Documents.Single(item => item.Id == documentsId);
        var held = await Held(credit);
        List<FinanceFunding> touched = [credit]; var step = Step(credit, FinanceFundingStepKind.Paid, request.Date, papers.Amount); step.DocumentsId = documentsId;
        List<FinanceFundingStep> steps = [step];
        List<FinanceEventAmount> amounts = [Billed(credit, documentsId) ? held.Take("accepted", FinanceAccountRole.AcceptedBills, papers.Amount) : Plain("supplier", papers.Amount, credit.CurrencyId), held.Take("margin", FinanceAccountRole.MarginDeposits, request.FromMargin)];
        if (request.LoanId is { } id)
        {
            var loan = await Load(db, credit.CompanyId, id, FinanceFundingGroup.Loans);
            if (await Interest(work, loan, request.Date.AddDays(-1)) is { } failed) return failed;
            amounts.Add(Plain("importFinance", request.FromLoan, loan.CurrencyId));
            touched.Add(loan); steps.Add(Step(loan, FinanceFundingStepKind.Drawn, request.Date, request.FromLoan));
        }
        if (paid is not null) amounts.Add(paid);
        papers.Status = FinanceDocumentsStatus.Paid;
        return await Record(work, FinanceEventType.ImportBillPaid, request.Date, papers.Reference, $"Papers {papers.Reference} of {credit.Number} paid", amounts, await Party(credit.BeneficiaryId), touched, steps);
    }

    // ---- What every step shares.

    /// <summary>What a loan or credit holds in the books, and how parts of it are taken out at the amount they were recorded at.</summary>
    internal sealed class FundingHeld(Dictionary<FinanceAccountRole, FinanceFundingBalance> balances, Guid currency, int decimals)
    {
        /// <summary>Debits above zero, credits below.</summary>
        public decimal Of(FinanceAccountRole role) => balances.GetValueOrDefault(role).Amount;
        public decimal Owed => -Principal.Sum(Of);

        public FinanceEventAmount Take(string name, FinanceAccountRole role, decimal amount)
        {
            var balance = balances.GetValueOrDefault(role);
            if (amount == 0 || balance.Amount == 0) return Plain(name, 0, currency);
            var whole = amount == Math.Abs(balance.Amount);
            return new FinanceCostedAmount { Name = name, CurrencyId = currency, Amount = amount, Ledger = whole ? Math.Abs(balance.Ledger) : Math.Round(Math.Abs(balance.Ledger) * amount / Math.Abs(balance.Amount), decimals, MidpointRounding.AwayFromZero) };
        }
    }

    private async Task<FundingHeld> Held(FinanceFunding funding) => new(await FinanceFundingLedger.Balances(db, funding.Id), funding.CurrencyId,
        await db.FinanceCompanies.Where(item => item.Id == funding.CompanyId).Select(item => item.LedgerDecimals).SingleAsync());

    /// <summary>Interest and the share of fees that belong to the days not in the books yet.</summary>
    internal static (decimal Interest, decimal FeeShare, DateOnly? From) Due(FinanceFunding loan, FundingHeld held, DateOnly through)
    {
        var live = loan.Steps.Live();
        if (NextInterestDay(live) is not { } from || through < from) return (0, 0, null);
        // All interest from the first day less what is in the books, so what was too small or rounded away comes back later.
        var interest = FinanceLoanMath.Cents(FinanceLoanMath.Interest(Changes(live), Rates(loan), loan.DayBasis, through)) - live.Sum(FinanceFundingStepKind.InterestAccrued);
        return (Math.Max(0, interest), FinanceLoanMath.FeeShare(held.Of(FinanceAccountRole.LoanFeesToSpread), from.AddDays(-1), through, loan.Latest().EndDate), from);
    }

    /// <summary>
    /// Posts interest through a day, one entry for each month that is still open, and splits what is owed at each month end on the way.
    /// No day is ever posted twice.
    /// </summary>
    private async Task<Error> Interest(Work work, FinanceFunding loan, DateOnly through)
    {
        if (NextInterestDay(loan.Steps.Live()) is not { } first || through < first) return null;
        var ends = await db.FinancePeriods.AsNoTracking().Where(item => item.CompanyId == loan.CompanyId && item.Status == FinancePeriodStatus.Open && item.EndDate >= first && item.EndDate < through).OrderBy(item => item.EndDate).Select(item => item.EndDate).ToListAsync();
        foreach (var day in ends)
        {
            if (Passed(loan, day) is not null) continue;
            if (await InterestOf(work, loan, day) is { } failed) return failed;
            if (await Split(work, loan, day) is { } refused) return refused;
        }
        return await InterestOf(work, loan, through);
    }

    private async Task<Error> InterestOf(Work work, FinanceFunding loan, DateOnly day)
    {
        var held = await Held(loan);
        var (interest, share, from) = Due(loan, held, day);
        if (from is null || interest == 0 && share == 0) return null;
        var accrued = await AtRate(work.Company, "interest", interest, loan.CurrencyId, day);
        if (accrued.IsFailure) return accrued.Error;
        var fee = held.Take("feeShare", FinanceAccountRole.LoanFeesToSpread, share);
        // Worth nothing in the ledger currency: it waits for the next run.
        if (accrued.Value.Ledger == 0) interest = 0;
        if (fee is FinanceCostedAmount { Ledger: 0 }) fee = Plain("feeShare", 0, loan.CurrencyId);
        if (interest == 0 && fee.Amount == 0) return null;
        var step = Step(loan, FinanceFundingStepKind.InterestAccrued, day, interest);
        (step.InterestFrom, step.InterestTo) = (from, day);
        return await Record(work, FinanceEventType.LoanInterestAccrued, day, loan.Number, $"Interest on {loan.Number} from {from:d MMMM yyyy} to {day:d MMMM yyyy}", [Plain("interest", interest, loan.CurrencyId), fee], null, [loan], [step]);
    }

    /// <summary>Moves what is owed between "within a year" and "after a year", at the amounts it is recorded at.</summary>
    private async Task<Error> Split(Work work, FinanceFunding loan, DateOnly asOf)
    {
        var move = ToMove(loan, await Held(loan), asOf);
        if (move == 0) return null;
        var held = await Held(loan);
        var amount = move > 0 ? held.Take("toWithinYear", FinanceAccountRole.LoansAfterYear, move) : held.Take("toAfterYear", FinanceAccountRole.LoansWithinYear, -move);
        if (amount is not FinanceCostedAmount { Ledger: > 0 }) return null;
        return await Record(work, FinanceEventType.LoanSplitByDueDate, asOf, loan.Number, $"{loan.Number} by due date on {asOf:d MMMM yyyy}", [amount], null, [loan], [Step(loan, FinanceFundingStepKind.SplitByDueDate, asOf, move)]);
    }

    /// <summary>Above zero must move to "within a year", below zero back.</summary>
    internal static decimal ToMove(FinanceFunding loan, FundingHeld held, DateOnly asOf)
    {
        if (loan.Kind != FinanceFundingKind.Loan) return 0;
        var owed = -held.Of(FinanceAccountRole.LoansAfterYear) - held.Of(FinanceAccountRole.LoansWithinYear);
        var within = loan.On(asOf).OnDemand ? owed : Math.Min(owed, Open(loan, loan.Steps.Live()).Where(item => item.DueOn <= asOf.AddYears(1)).Sum(item => item.Principal));
        return within + held.Of(FinanceAccountRole.LoansWithinYear);
    }

    internal static Task<List<Guid>> RunningLoans(ApplicationDbContext db, Guid companyId, DateOnly asOf) => db.FinanceFundings.Where(item => item.CompanyId == companyId && item.Status == FinanceFundingStatus.Approved
        && (item.Kind == FinanceFundingKind.Loan || item.Kind == FinanceFundingKind.TradeLoan) && item.StartDate <= asOf).OrderBy(item => item.Number).Select(item => item.Id).ToListAsync();

    /// <summary>Loans whose interest or split is not in the books through a day, for the close of a month.</summary>
    internal static async Task<List<string>> Behind(ApplicationDbContext db, FinanceCompany company, DateOnly day)
    {
        var behind = new List<string>();
        foreach (var id in await RunningLoans(db, company.Id, day))
        {
            var loan = await Load(db, company.Id, id);
            if (Passed(loan, day) is not null) continue;
            var held = new FundingHeld(await FinanceFundingLedger.Balances(db, id), loan.CurrencyId, company.LedgerDecimals);
            var (interest, share, _) = Due(loan, held, day);
            if (interest != 0 || share != 0 || ToMove(loan, held, day) != 0) behind.Add(loan.Number);
        }
        return behind;
    }

    private static Error Drawable(FinanceFunding loan, DateOnly date, decimal amount)
    {
        if (loan.Status != FinanceFundingStatus.Approved) return FinanceFundings.NotRunning;
        if (Late(loan, date) is { } late) return late;
        var terms = loan.On(date);
        if (date < loan.StartDate || date >= terms.EndDate) return Error.Validation("FinanceLedger.FundingDates", $"Money can be drawn from {loan.StartDate:d MMMM yyyy} until before {terms.EndDate:d MMMM yyyy}.");
        var left = Available(loan, date);
        return amount > left ? Error.Conflict("FinanceLedger.Drawing", $"{Math.Max(0, left):#,##0.00} of {loan.Number} can still be drawn.") : null;
    }

    internal static decimal Available(FinanceFunding loan, DateOnly date)
    {
        var live = loan.Steps.Live();
        return loan.On(date).Amount - (loan.Revolving ? Changes(live).Sum(item => item.Amount) : live.Sum(FinanceFundingStepKind.Drawn));
    }

    /// <summary>Steps follow each other by date, so what is owed is right on every day. Interest already in the books is never worked out again.</summary>
    private static Error Late(FinanceFunding funding, DateOnly date) =>
        funding.Steps.Live().Max(item => item.InterestTo) is { } last && date <= last
            ? Error.Conflict("FinanceLedger.InterestDays", $"Interest is in the books through {last:d MMMM yyyy}. Reverse that entry first, or use a later day.")
            : Passed(funding, date) is { } newest ? Error.Validation("FinanceLedger.FundingDates", $"Something already happened to {funding.Number} on {newest:d MMMM yyyy}. Use that day or a later one.") : null;

    /// <summary>The last day something happened, when that is after the day given. A step that was undone counts too: its opposite has a day of its own.</summary>
    private static DateOnly? Passed(FinanceFunding funding, DateOnly date) =>
        funding.Steps.Where(item => item.Kind != FinanceFundingStepKind.FeeCharged || item.Principal != 0).Max(item => (DateOnly?)item.Date) is { } newest && date < newest ? newest : null;

    /// <summary>The day and the number of the bank's advice. One advice is entered once for each kind of step.</summary>
    private async Task<Error> Advice(Guid companyId, FinanceBankStepRequest request, FinanceFundingStepKind kind, Guid? fundingId, Guid? facilityId)
    {
        if (!Day(request.Date)) return Error.Validation("FinanceLedger.FundingDates", "Choose the day on the bank's advice.");
        if (Text(request.Reference) is not { Length: <= 100 } reference) return Error.Validation("FinanceLedger.BankReference", "Give the number of the bank's advice, within 100 characters.");
        if (Text(request.Note)?.Length > 500) return Error.Validation("FinanceLedger.Note", "Keep the note within 500 characters.");
        var word = reference.ToLower();
        var same = await db.FinanceFundingSteps.AsNoTracking().AnyAsync(item => item.CompanyId == companyId && item.Kind == kind && item.FundingId == fundingId && item.FacilityId == facilityId && item.UndoesStepId == null
            && item.Reference != null && item.Reference.ToLower() == word && !db.FinanceFundingSteps.Any(undo => undo.UndoesStepId == item.Id));
        return same ? Error.Conflict("FinanceLedger.BankReference", $"The bank's advice {reference} is already entered.") : null;
    }

    private static FinanceEventAmount Plain(string name, decimal amount, Guid currency) => new() { Name = name, Amount = amount, CurrencyId = currency };

    /// <summary>An amount with its worth at the approved rate of the day. It may be below zero.</summary>
    private async Task<Result<FinanceCostedAmount>> AtRate(FinanceCompany company, string name, decimal amount, Guid currency, DateOnly date)
    {
        var rate = await ledger.RateOn(company, currency, date);
        if (rate.IsFailure) return rate.Error;
        return new FinanceCostedAmount { Name = name, CurrencyId = currency, Amount = amount, RateId = rate.Value.Rate?.Id, Ledger = FinanceLedgerService.InLedger(amount, currency, rate.Value.Rate, company.LedgerDecimals) };
    }

    /// <summary>What moved on the bank account. In another currency it must be near the approved rate, unless the person confirmed it.</summary>
    private async Task<Result<FinanceEventAmount>> AtBank(FinanceCompany company, string name, FinanceBankStepRequest request, decimal amount, Guid currency)
    {
        if (request.BankCurrencyId is not { } other || other == currency) return request.BankAmount is { } given && given != amount ? Error.Validation("FinanceLedger.BankAmount", "Choose the currency of the bank account when it is another one.") : Plain(name, amount, currency);
        if (request.BankAmount is not { } moved || !Money(moved)) return Error.Validation("FinanceLedger.BankAmount", "Enter what moved on the bank account, above zero with at most 2 decimals.");
        var expected = await AtRate(company, name, amount, currency, request.Date); if (expected.IsFailure) return expected.Error;
        var real = await AtRate(company, name, moved, other, request.Date); if (real.IsFailure) return real.Error;
        var allowed = (await FinanceFundingSettingsService.Current(db, company.Id)).RateCheckPercent;
        return !request.ConfirmRate && Math.Abs(real.Value.Ledger - expected.Value.Ledger) > expected.Value.Ledger * allowed / 100m
            ? Error.Conflict("FinanceLedger.RateDiffers", $"The amount on the bank account differs by more than {allowed:0.##}% from the approved rate. Check it, then confirm the difference.") : Plain(name, moved, other);
    }

    private async Task<FinanceParty> Party(Guid? id) => id is { } known ? await db.FinanceParties.AsNoTracking().SingleAsync(item => item.Id == known) : null;

    private static Error Named(FinanceFunding loan, Error error) => error with { Description = $"{loan.Number}: {error.Description}" };

    private static FinanceFundingStep Step(FinanceFunding funding, FinanceFundingStepKind kind, DateOnly date, decimal amount) => new() { Id = Guid.NewGuid(), FundingId = funding?.Id, Kind = kind, Date = date, Amount = amount };

    /// <summary>Saves the fact, posts it by the approved rule, and gives every loan or credit it touched its step and its part of the entry.</summary>
    private async Task<Error> Record(Work work, FinanceEventType type, DateOnly date, string reference, string description, List<FinanceEventAmount> amounts, FinanceParty party, List<FinanceFunding> touched, List<FinanceFundingStep> steps)
    {
        amounts = amounts.Where(item => item is not null && item.Amount != 0).ToList();
        var key = $"funding:{work.RequestId}:{++work.Facts}";
        // Accepting papers again after a reversal comes from the same papers.
        for (var turn = 2; await db.FinanceEvents.AnyAsync(item => item.CompanyId == work.Company.Id && item.SourceKey == key); turn++) key = $"funding:{work.RequestId}:{work.Facts}:{turn}";
        var fact = new FinanceEvent
        {
            Id = Guid.NewGuid(), CompanyId = work.Company.Id, Type = type, SourceKey = key, EffectKey = key, Date = date, Reference = reference, Description = description.Length > 500 ? description[..500] : description, CreatedById = work.Actor,
            PartyKey = party?.Key, PartyName = party?.Name, Amounts = amounts.Select(item => Plain(item.Name, item.Amount, item.CurrencyId)).ToList(),
        };
        if (!await events.Record(fact)) return Error.Conflict("FinanceLedger.Changed", "This was already posted. Refresh and try again.");
        var posted = await events.Post(work.Company.Id, fact.Id, valued: amounts);
        if (posted.IsFailure) return posted.Error;
        var entry = await db.FinanceEntries.AsNoTracking().SingleAsync(item => item.EventId == fact.Id);
        foreach (var step in steps)
        {
            (step.CompanyId, step.RequestId, step.EntryId, step.CreatedAt, step.CreatedById) = (work.Company.Id, work.RequestId, entry.Id, DateTime.UtcNow, work.Actor);
            step.Order = await FinanceFundingLedger.NextOrder(db, step.FundingId);
            if (step.InterestTo is null) (step.Reference, step.Note) = (work.Reference, work.Note);
            db.FinanceFundingSteps.Add(step);
        }
        await db.SaveChangesAsync();
        return await FinanceFundingLedger.Save(db, entry, touched);
    }
}
