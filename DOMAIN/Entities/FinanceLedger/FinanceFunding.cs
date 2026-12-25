using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Currencies;
using DOMAIN.Entities.Users;

namespace DOMAIN.Entities.FinanceLedger;

/// <summary>What a bank agreed to lend or stand for, up to a limit. The limit changes by dated versions.</summary>
public class FinanceFacility
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    public Guid RequestId { get; set; }
    [Required, StringLength(200)] public string Name { get; set; }
    /// <summary>The number of the facility letter.</summary>
    [StringLength(100)] public string Reference { get; set; }
    public Guid BankId { get; set; }
    public FinanceParty Bank { get; set; }
    public Guid CurrencyId { get; set; }
    public Currency Currency { get; set; }
    /// <summary>What was given to the bank as security, in words.</summary>
    [StringLength(1000)] public string Security { get; set; }
    /// <summary>The page warns from this share of the limit.</summary>
    public int WarnAtPercent { get; set; } = 80;
    public DateOnly? ClosedOn { get; set; }
    public Guid? ClosedById { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
    public List<FinanceFacilityLimit> Limits { get; set; } = [];
}

/// <summary>The limit from a day. The first one is decided with the facility; a decided one never changes.</summary>
public class FinanceFacilityLimit
{
    public Guid Id { get; set; }
    public Guid FacilityId { get; set; }
    public FinanceFacility Facility { get; set; }
    public int Version { get; set; }
    public DateOnly FromDate { get; set; }
    public decimal Limit { get; set; }
    public DateOnly ExpiresOn { get; set; }
    [StringLength(500)] public string Reason { get; set; }
    public FinanceDecision Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public Guid? DecidedById { get; set; }
    public User DecidedBy { get; set; }
    [StringLength(500)] public string DecisionReason { get; set; }
}

public enum FinanceFundingKind { Loan, TradeLoan, LetterOfCredit, ImportCollection, Guarantee }

/// <summary>Where one stands. What happened to its documents is on the documents.</summary>
public enum FinanceFundingStatus { AwaitingApproval, Approved, Applied, Issued, Closed, Rejected, Cancelled }

public enum FinanceDayBasis { Days360, Days365, ActualYear }

public enum FinanceRepaymentPlan { AtEnd, EqualPrincipal, EqualPayments, ByHand }

public enum FinanceGuaranteeType { Bid, Performance, AdvancePayment, Payment, Customs, Retention, Other }

/// <summary>A loan, a trade loan, a letter of credit, an import collection or a guarantee. What can change is on its terms.</summary>
public class FinanceFunding
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    public Guid RequestId { get; set; }
    public FinanceFundingKind Kind { get; set; }
    /// <summary>The company's own number for it.</summary>
    [Required, StringLength(100)] public string Number { get; set; }
    /// <summary>The number the bank gave it.</summary>
    [StringLength(100)] public string BankReference { get; set; }
    [Required, StringLength(300)] public string Purpose { get; set; }
    public Guid? FacilityId { get; set; }
    public FinanceFacility Facility { get; set; }
    public Guid BankId { get; set; }
    public FinanceParty Bank { get; set; }
    /// <summary>The supplier a credit pays, or the one a guarantee protects.</summary>
    public Guid? BeneficiaryId { get; set; }
    public FinanceParty Beneficiary { get; set; }
    public Guid CurrencyId { get; set; }
    public Currency Currency { get; set; }
    public DateOnly StartDate { get; set; }
    [StringLength(1000)] public string Security { get; set; }
    /// <summary>The lender belongs to the same group or owners.</summary>
    public bool RelatedParty { get; set; }

    // Loans.
    public bool Variable { get; set; }
    /// <summary>What was repaid can be drawn again.</summary>
    public bool Revolving { get; set; }
    public FinanceDayBasis DayBasis { get; set; }
    public FinanceRepaymentPlan Plan { get; set; }
    /// <summary>Months between two repayments, and between two interest payments.</summary>
    public int RepayEveryMonths { get; set; }
    public int InterestEveryMonths { get; set; }
    public DateOnly? FirstRepaymentOn { get; set; }
    /// <summary>The credit or collection this trade loan pays.</summary>
    public Guid? PaysId { get; set; }
    public FinanceFunding Pays { get; set; }

    // Letters of credit and collections.
    /// <summary>Days between acceptance and payment. Zero pays at sight.</summary>
    public int DeferredDays { get; set; }
    public decimal MarginPercent { get; set; }
    /// <summary>Days the bank gives to answer documents. To confirm with the bank.</summary>
    public int ReplyDays { get; set; }
    /// <summary>The papers the credit asks for.</summary>
    public List<string> Papers { get; set; } = [];
    public FinanceGuaranteeType? Guarantee { get; set; }

    public FinanceFundingStatus Status { get; set; }
    public DateOnly? AppliedOn { get; set; }
    public DateOnly? IssuedOn { get; set; }
    public DateOnly? ClosedOn { get; set; }
    /// <summary>The bank's letter or advice that proves the end.</summary>
    [StringLength(200)] public string ClosingEvidence { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public Guid? DecidedById { get; set; }
    public User DecidedBy { get; set; }
    [StringLength(500)] public string DecisionReason { get; set; }
    public List<FinanceFundingTerms> Terms { get; set; } = [];
    public List<FinanceFundingStep> Steps { get; set; } = [];
    public List<FinanceFundingMove> Moves { get; set; } = [];
    public List<FinanceFundingDocuments> Documents { get; set; } = [];
    public List<FinanceFundingOrder> Orders { get; set; } = [];
}

/// <summary>
/// The terms from a day: a rate change of a loan or an amendment of a credit. One person prepares them and another approves.
/// The changed terms of a credit or guarantee count only once the bank confirmed them. A decided version never changes.
/// </summary>
public class FinanceFundingTerms
{
    public Guid Id { get; set; }
    public Guid FundingId { get; set; }
    public FinanceFunding Funding { get; set; }
    public int Version { get; set; }
    public DateOnly FromDate { get; set; }
    public decimal Amount { get; set; }
    /// <summary>When a loan must be repaid, or a credit or guarantee expires.</summary>
    public DateOnly EndDate { get; set; }
    /// <summary>Interest in percent a year. For a variable rate it is the reference rate and the margin of the bank together.</summary>
    public decimal Rate { get; set; }
    [StringLength(100)] public string ReferenceRate { get; set; }
    /// <summary>When repayments of a loan are due. Together they are the amount.</summary>
    public List<FinanceInstalment> Instalments { get; set; } = [];
    /// <summary>The bank may ask for the whole loan now, so all of it is shown as due within a year.</summary>
    public bool OnDemand { get; set; }
    public decimal TolerancePercent { get; set; }
    public DateOnly? LatestShipmentOn { get; set; }
    [StringLength(500)] public string Reason { get; set; }
    public FinanceDecision Status { get; set; }
    public DateOnly? ConfirmedOn { get; set; }
    [StringLength(100)] public string ConfirmationReference { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public Guid? DecidedById { get; set; }
    public User DecidedBy { get; set; }
    [StringLength(500)] public string DecisionReason { get; set; }
}

public class FinanceInstalment
{
    public DateOnly DueOn { get; set; }
    public decimal Principal { get; set; }
}

public enum FinanceFundingStepKind
{
    Drawn, InterestAccrued, Repaid, FeeCharged, MarginPaid, MarginReturned, Accepted, Paid, SplitByDueDate, Called,
}

/// <summary>
/// Something that happened and was posted. It never changes. When its entry is reversed, an opposite step stands beside it.
/// </summary>
public class FinanceFundingStep
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    /// <summary>The form that made it. One form can make several steps, such as interest up to the day and then a repayment.</summary>
    public Guid RequestId { get; set; }
    public int Order { get; set; }
    /// <summary>Empty when a fee is for the whole facility.</summary>
    public Guid? FundingId { get; set; }
    public FinanceFunding Funding { get; set; }
    public Guid? FacilityId { get; set; }
    public FinanceFacility Facility { get; set; }
    public FinanceFundingStepKind Kind { get; set; }
    public DateOnly Date { get; set; }
    /// <summary>The main amount in the currency of the loan or credit.</summary>
    public decimal Amount { get; set; }
    /// <summary>The first and last day whose interest it holds.</summary>
    public DateOnly? InterestFrom { get; set; }
    public DateOnly? InterestTo { get; set; }
    /// <summary>The part of a repayment that is principal, or of a fee that is spread over the loan.</summary>
    public decimal Principal { get; set; }
    /// <summary>A repayment that came before it was due.</summary>
    public bool Early { get; set; }
    /// <summary>The number of the bank's advice, so the same advice is not entered twice.</summary>
    [StringLength(100)] public string Reference { get; set; }
    [StringLength(500)] public string Note { get; set; }
    public Guid? DocumentsId { get; set; }
    public FinanceFundingDocuments Documents { get; set; }
    public Guid EntryId { get; set; }
    public FinanceEntry Entry { get; set; }
    public Guid? UndoesStepId { get; set; }
    public FinanceFundingStep UndoesStep { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
}

/// <summary>
/// What one entry changed on one loan or credit, by the use of the account. Debits are above zero, credits below. The moves of
/// an entry add up to its lines, so the register and the ledger agree on every day.
/// </summary>
public class FinanceFundingMove
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid EntryId { get; set; }
    public FinanceEntry Entry { get; set; }
    public Guid FundingId { get; set; }
    public FinanceFunding Funding { get; set; }
    public FinanceAccountRole Role { get; set; }
    /// <summary>In the currency of the loan or credit. Zero when only the exchange rate changed.</summary>
    public decimal Amount { get; set; }
    /// <summary>In the ledger currency.</summary>
    public decimal Ledger { get; set; }
}

public enum FinanceDocumentsStatus { Waiting, Accepted, Refused, Paid }

/// <summary>One set of papers a supplier presented through the banks, for one drawing.</summary>
public class FinanceFundingDocuments
{
    public Guid Id { get; set; }
    public Guid FundingId { get; set; }
    public FinanceFunding Funding { get; set; }
    public Guid RequestId { get; set; }
    [Required, StringLength(100)] public string Reference { get; set; }
    public DateOnly ReceivedOn { get; set; }
    public DateOnly ReplyBy { get; set; }
    public decimal Amount { get; set; }
    /// <summary>How the papers differ from the credit, each in words. Accepting them gives up a protection.</summary>
    public List<string> Differences { get; set; } = [];
    /// <summary>The ORYX shipment the papers are for. ORYX only reads it.</summary>
    public Guid? ShipmentId { get; set; }
    public FinanceDocumentsStatus Status { get; set; }
    public DateOnly? AnsweredOn { get; set; }
    /// <summary>When the bank must be paid.</summary>
    public DateOnly? DueOn { get; set; }
    [StringLength(500)] public string AnswerReason { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
    public DateTime? AnsweredAt { get; set; }
    public Guid? AnsweredById { get; set; }
    public User AnsweredBy { get; set; }
}

/// <summary>A purchase order a credit pays, as it was when the credit was prepared or last amended. ORYX only reads the order.</summary>
public class FinanceFundingOrder
{
    public Guid Id { get; set; }
    public Guid FundingId { get; set; }
    public FinanceFunding Funding { get; set; }
    public Guid PurchaseOrderId { get; set; }
    [StringLength(100)] public string Code { get; set; }
    public decimal Total { get; set; }
    public Guid? CurrencyId { get; set; }
    /// <summary>The quantities ordered, so a change shows even when the total stays.</summary>
    public decimal Quantity { get; set; }
    public DateOnly? DeliverBy { get; set; }
    public DateTime TakenAt { get; set; }
}

public enum FinanceCovenantMeasure { CurrentRatio, DebtToEquity, InterestCover, Equity, BankDebt }

/// <summary>A promise to a bank about the figures of the company, with the days it is tested on.</summary>
public class FinanceCovenant
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    public Guid RequestId { get; set; }
    public Guid? FacilityId { get; set; }
    public FinanceFacility Facility { get; set; }
    public Guid? FundingId { get; set; }
    public FinanceFunding Funding { get; set; }
    [Required, StringLength(200)] public string Name { get; set; }
    public FinanceCovenantMeasure Measure { get; set; }
    /// <summary>True when the figure must be at least the limit, false when at most.</summary>
    public bool AtLeast { get; set; }
    public decimal Limit { get; set; }
    /// <summary>Warn when the figure is this close to the limit, in percent of it.</summary>
    public int WarnWithinPercent { get; set; }
    public DateOnly FirstTestOn { get; set; }
    public int EveryMonths { get; set; }
    public Guid OwnerId { get; set; }
    public User Owner { get; set; }
    public DateOnly? EndedOn { get; set; }
    public Guid? EndedById { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
    public List<FinanceCovenantTest> Tests { get; set; } = [];
}

/// <summary>What the figure was on a test day, as a person confirmed it. It never changes.</summary>
public class FinanceCovenantTest
{
    public Guid Id { get; set; }
    public Guid CovenantId { get; set; }
    public FinanceCovenant Covenant { get; set; }
    public DateOnly TestedOn { get; set; }
    /// <summary>Empty when the figure could not be worked out, such as a ratio to nothing.</summary>
    public decimal? Value { get; set; }
    public decimal Limit { get; set; }
    public bool Met { get; set; }
    /// <summary>What was agreed with the bank when it was not met.</summary>
    [StringLength(500)] public string Note { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
}

/// <summary>Money the bank took. ORYX does not send it: it records it, and a second person always approves before it is posted.</summary>
public enum FinanceFundingPaymentKind { Repayment, Fee, Margin, Papers, GuaranteeCall }

/// <summary>What one person entered and another must approve. Approving posts it; nobody can switch the second person off.</summary>
public class FinanceFundingPayment
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    public Guid RequestId { get; set; }
    public FinanceFundingPaymentKind Kind { get; set; }
    public Guid? FundingId { get; set; }
    public FinanceFunding Funding { get; set; }
    public Guid? FacilityId { get; set; }
    public FinanceFacility Facility { get; set; }
    public Guid? DocumentsId { get; set; }
    public FinanceFundingDocuments Documents { get; set; }
    public DateOnly Date { get; set; }
    /// <summary>What left the bank, in the currency of the loan, credit or facility.</summary>
    public decimal Amount { get; set; }
    [Required, StringLength(100)] public string Reference { get; set; }
    /// <summary>The form as it was sent, so approving posts exactly what was entered.</summary>
    [Required] public string Form { get; set; }
    public FinanceDecision Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public Guid? DecidedById { get; set; }
    public User DecidedBy { get; set; }
    [StringLength(500)] public string DecisionReason { get; set; }
}

/// <summary>What a company sets for itself about loans and trade credit. The newest approved version counts; a decided one never changes.</summary>
public class FinanceFundingSetting
{
    /// <summary>What counts until a company approves its own.</summary>
    public static readonly FinanceFundingSetting Default = new() { DueSoonDays = 30, InterestCheckPercent = 10, RateCheckPercent = 20 };

    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    public int Version { get; set; }
    /// <summary>Dates this many days ahead are shown as due soon.</summary>
    public int DueSoonDays { get; set; }
    /// <summary>Interest of the bank that differs by more than this from what ORYX worked out must be confirmed.</summary>
    public decimal InterestCheckPercent { get; set; }
    /// <summary>A payment in another currency that differs by more than this from the approved rate must be confirmed.</summary>
    public decimal RateCheckPercent { get; set; }
    [Required, StringLength(500)] public string Reason { get; set; }
    public FinanceDecision Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public Guid? DecidedById { get; set; }
    public User DecidedBy { get; set; }
    [StringLength(500)] public string DecisionReason { get; set; }
}
