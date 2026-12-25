namespace DOMAIN.Entities.FinanceLedger;

/// <summary>The three registers. Each has its own permission keys.</summary>
public enum FinanceFundingGroup { Loans, Credits, Guarantees }

public class CreateFinanceFacilityRequest
{
    public Guid RequestId { get; set; }
    public string Name { get; set; }
    public string Reference { get; set; }
    public Guid BankId { get; set; }
    public Guid CurrencyId { get; set; }
    public decimal Limit { get; set; }
    public DateOnly FromDate { get; set; }
    public DateOnly ExpiresOn { get; set; }
    public int WarnAtPercent { get; set; } = 80;
    public string Security { get; set; }
}

public class ChangeFinanceFacilityLimitRequest
{
    public DateOnly FromDate { get; set; }
    public decimal Limit { get; set; }
    public DateOnly ExpiresOn { get; set; }
    public string Reason { get; set; }
}

public class CloseFinanceFacilityRequest { public DateOnly Date { get; set; } }

public class FinanceFacilityDto
{
    public Guid Id { get; set; }
    public string Name { get; set; }
    public string Reference { get; set; }
    public string Bank { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public string Security { get; set; }
    public int WarnAtPercent { get; set; }
    public DateOnly? ClosedOn { get; set; }
    /// <summary>The approved limit on the day. Empty when none is approved yet.</summary>
    public decimal? Limit { get; set; }
    public DateOnly? ExpiresOn { get; set; }
    /// <summary>What is owed or stood for on the day, and what is approved but not used yet. Empty when an exchange rate is missing.</summary>
    public decimal? Used { get; set; }
    public decimal? Reserved { get; set; }
    public decimal? Available { get; set; }
    /// <summary>Which currency has no usable rate on the day.</summary>
    public string RateMissing { get; set; }
    public bool Warn { get; set; }
    public List<FinanceFacilityLimitDto> Limits { get; set; } = [];
    public List<FinanceFacilityUseDto> Uses { get; set; } = [];
}

public class FinanceFacilityLimitDto
{
    public Guid Id { get; set; }
    public int Version { get; set; }
    public DateOnly FromDate { get; set; }
    public decimal Limit { get; set; }
    public DateOnly ExpiresOn { get; set; }
    public string Reason { get; set; }
    public FinanceDecision Status { get; set; }
    public Guid CreatedById { get; set; }
    /// <summary>The company switched the second person off for this before it was prepared.</summary>
    public bool OwnMayApprove { get; set; }
    public string CreatedBy { get; set; }
    public string DecidedBy { get; set; }
    public string DecisionReason { get; set; }
}

/// <summary>What one loan, credit or guarantee takes of a facility, in its own currency.</summary>
public class FinanceFacilityUseDto
{
    public Guid FundingId { get; set; }
    public FinanceFundingKind Kind { get; set; }
    public string Number { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public decimal Used { get; set; }
    public decimal Reserved { get; set; }
}

public class CreateFinanceFundingRequest
{
    public Guid RequestId { get; set; }
    public FinanceFundingKind Kind { get; set; }
    public string Number { get; set; }
    public string BankReference { get; set; }
    public string Purpose { get; set; }
    public Guid? FacilityId { get; set; }
    /// <summary>Taken from the facility when there is one.</summary>
    public Guid? BankId { get; set; }
    /// <summary>Taken from the first purchase order when it is empty.</summary>
    public Guid? BeneficiaryId { get; set; }
    public Guid CurrencyId { get; set; }
    public DateOnly StartDate { get; set; }
    public string Security { get; set; }
    public bool RelatedParty { get; set; }
    public bool Variable { get; set; }
    public bool Revolving { get; set; }
    public FinanceDayBasis DayBasis { get; set; }
    public FinanceRepaymentPlan Plan { get; set; }
    public int RepayEveryMonths { get; set; }
    public int InterestEveryMonths { get; set; }
    public DateOnly? FirstRepaymentOn { get; set; }
    public Guid? PaysId { get; set; }
    public int DeferredDays { get; set; }
    public decimal MarginPercent { get; set; }
    public int ReplyDays { get; set; } = 5;
    public List<string> Papers { get; set; } = [];
    public FinanceGuaranteeType? Guarantee { get; set; }
    public List<Guid> PurchaseOrderIds { get; set; } = [];
    public FinanceFundingTermsRequest Terms { get; set; }
}

public class FinanceFundingTermsRequest
{
    /// <summary>Only for a change: the first day of the new terms.</summary>
    public DateOnly? FromDate { get; set; }
    public decimal Amount { get; set; }
    public DateOnly EndDate { get; set; }
    public decimal Rate { get; set; }
    public string ReferenceRate { get; set; }
    /// <summary>Only for a plan by hand: the whole plan, also what is already past.</summary>
    public List<FinanceInstalment> Instalments { get; set; } = [];
    public bool OnDemand { get; set; }
    public decimal TolerancePercent { get; set; }
    public DateOnly? LatestShipmentOn { get; set; }
    public string Reason { get; set; }
}

public class FinanceFundingProgressRequest { public DateOnly Date { get; set; } public string Reference { get; set; } }

public class CloseFinanceFundingRequest { public DateOnly Date { get; set; } public string Evidence { get; set; } }

/// <summary>What every form about money at the bank carries.</summary>
public abstract class FinanceBankStepRequest
{
    public Guid RequestId { get; set; }
    public DateOnly Date { get; set; }
    /// <summary>The number of the bank's advice.</summary>
    public string Reference { get; set; }
    public string Note { get; set; }
    /// <summary>What moved on the bank account, when that was in another currency.</summary>
    public Guid? BankCurrencyId { get; set; }
    public decimal? BankAmount { get; set; }
    /// <summary>The person saw that the bank's rate differs a lot from the approved one.</summary>
    public bool ConfirmRate { get; set; }
}

public class DrawFinanceLoanRequest : FinanceBankStepRequest
{
    public decimal Amount { get; set; }
    /// <summary>What the bank kept for itself, and whether it is spread over the loan or is a cost now.</summary>
    public decimal FeeKept { get; set; }
    public bool SpreadFee { get; set; }
    /// <summary>The bank paid this supplier instead of the company.</summary>
    public Guid? SupplierId { get; set; }
}

public class RepayFinanceLoanRequest : FinanceBankStepRequest
{
    public decimal Principal { get; set; }
    public decimal Interest { get; set; }
    /// <summary>What the bank takes for repaying early or late.</summary>
    public decimal Charge { get; set; }
    /// <summary>Before it was due: it takes the last instalments away.</summary>
    public bool Early { get; set; }
    /// <summary>The last repayment. Interest and fees that are left are settled and the loan closes.</summary>
    public bool Closes { get; set; }
    /// <summary>The person saw that the bank's interest differs a lot from what ORYX worked out.</summary>
    public bool ConfirmInterest { get; set; }
}

public class AccrueFinanceInterestRequest { public DateOnly Through { get; set; } }

public enum FinanceFeeUse { Expense, SpreadOverLoan, ImportCost }

public class FinanceBankFeeRequest : FinanceBankStepRequest { public decimal Amount { get; set; } public FinanceFeeUse Use { get; set; } }

public class FinanceMarginRequest : FinanceBankStepRequest { public decimal Amount { get; set; } }

public class FinanceGuaranteeCallRequest : FinanceBankStepRequest { public decimal Amount { get; set; } public decimal FromMargin { get; set; } }

public class PayFinanceDocumentsRequest : FinanceBankStepRequest
{
    public decimal FromMargin { get; set; }
    /// <summary>The trade loan that pays a part of it, and how much.</summary>
    public Guid? LoanId { get; set; }
    public decimal FromLoan { get; set; }
}

public class ReceiveFinanceDocumentsRequest
{
    public Guid RequestId { get; set; }
    public string Reference { get; set; }
    public DateOnly ReceivedOn { get; set; }
    public decimal Amount { get; set; }
    public List<string> Differences { get; set; } = [];
    public Guid? ShipmentId { get; set; }
}

public class AnswerFinanceDocumentsRequest { public DateOnly Date { get; set; } public DateOnly? DueOn { get; set; } public string Reason { get; set; } }

public class FinanceFundingRowDto
{
    public Guid Id { get; set; }
    public FinanceFundingKind Kind { get; set; }
    public string Number { get; set; }
    public string Purpose { get; set; }
    public string Bank { get; set; }
    public string Beneficiary { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public decimal Amount { get; set; }
    /// <summary>Owed on a loan, or not paid yet on a credit or guarantee.</summary>
    public decimal Open { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public FinanceFundingStatus Status { get; set; }
}

public class FinanceFundingDto : FinanceFundingRowDto
{
    public string BankReference { get; set; }
    public Guid? FacilityId { get; set; }
    public string Facility { get; set; }
    public string Security { get; set; }
    public bool RelatedParty { get; set; }
    public bool Variable { get; set; }
    public bool Revolving { get; set; }
    public FinanceDayBasis DayBasis { get; set; }
    public FinanceRepaymentPlan Plan { get; set; }
    public int RepayEveryMonths { get; set; }
    public int InterestEveryMonths { get; set; }
    public FinanceFundingLinkDto Pays { get; set; }
    /// <summary>Trade loans that pay this credit.</summary>
    public List<FinanceFundingLinkDto> PaidBy { get; set; } = [];
    public int DeferredDays { get; set; }
    public decimal MarginPercent { get; set; }
    public List<string> Papers { get; set; } = [];
    public FinanceGuaranteeType? Guarantee { get; set; }
    public DateOnly? AppliedOn { get; set; }
    public DateOnly? IssuedOn { get; set; }
    public DateOnly? ClosedOn { get; set; }
    public string ClosingEvidence { get; set; }
    public Guid CreatedById { get; set; }
    /// <summary>The company switched the second person off for this before it was prepared.</summary>
    public bool OwnMayApprove { get; set; }
    public string CreatedBy { get; set; }
    public string DecidedBy { get; set; }
    public string DecisionReason { get; set; }
    /// <summary>The terms that count now.</summary>
    public FinanceFundingTermsDto Current { get; set; }
    public List<FinanceFundingTermsDto> Terms { get; set; } = [];
    public FinanceOptionDto LedgerCurrency { get; set; }
    public List<FinanceFundingBalanceDto> Balances { get; set; } = [];
    /// <summary>The last day whose interest is in the books.</summary>
    public DateOnly? InterestThrough { get; set; }
    public List<FinanceLoanScheduleRowDto> Schedule { get; set; } = [];
    public List<FinanceFundingStepDto> Steps { get; set; } = [];
    /// <summary>What the bank took and still waits for approval, and what was decided.</summary>
    public List<FinanceFundingPaymentDto> Payments { get; set; } = [];
    /// <summary>To choose from when the bank account is in another currency.</summary>
    public List<FinanceOptionDto> Currencies { get; set; } = [];
    public List<FinanceFundingDocumentsDto> Documents { get; set; } = [];
    public List<FinanceFundingOrderDto> Orders { get; set; } = [];
}

public class FinanceFundingLinkDto
{
    public Guid Id { get; set; }
    public string Number { get; set; }
    public FinanceFundingKind Kind { get; set; }
    public FinanceFundingStatus Status { get; set; }
    /// <summary>What a loan can still pay.</summary>
    public decimal Available { get; set; }
}

public class FinanceFundingTermsDto
{
    public Guid Id { get; set; }
    public int Version { get; set; }
    public DateOnly FromDate { get; set; }
    public decimal Amount { get; set; }
    public DateOnly EndDate { get; set; }
    public decimal Rate { get; set; }
    public string ReferenceRate { get; set; }
    public List<FinanceInstalment> Instalments { get; set; } = [];
    public bool OnDemand { get; set; }
    public decimal TolerancePercent { get; set; }
    public DateOnly? LatestShipmentOn { get; set; }
    public string Reason { get; set; }
    public FinanceDecision Status { get; set; }
    /// <summary>Approved, but the bank has not confirmed it, so the old terms still count.</summary>
    public bool WaitsForBank { get; set; }
    public DateOnly? ConfirmedOn { get; set; }
    public string ConfirmationReference { get; set; }
    public Guid CreatedById { get; set; }
    /// <summary>The company switched the second person off for this before it was prepared.</summary>
    public bool OwnMayApprove { get; set; }
    public string CreatedBy { get; set; }
    public string DecidedBy { get; set; }
    public string DecisionReason { get; set; }
}

/// <summary>What is owed, or paid to the bank as a deposit, above zero.</summary>
public class FinanceFundingBalanceDto { public FinanceAccountRole Role { get; set; } public decimal Amount { get; set; } public decimal Ledger { get; set; } }

public class FinanceLoanScheduleRowDto
{
    public DateOnly DueOn { get; set; }
    public decimal Principal { get; set; }
    /// <summary>Worked out at today's rate. The bank's statement decides what is paid.</summary>
    public decimal Interest { get; set; }
    public decimal Left { get; set; }
}

public class FinanceFundingStepDto
{
    public Guid Id { get; set; }
    public FinanceFundingStepKind Kind { get; set; }
    public DateOnly Date { get; set; }
    public decimal Amount { get; set; }
    public DateOnly? InterestFrom { get; set; }
    public DateOnly? InterestTo { get; set; }
    public string Reference { get; set; }
    public string Note { get; set; }
    public bool Undone { get; set; }
    public bool Undoes { get; set; }
    public string CreatedBy { get; set; }
    public Guid EntryId { get; set; }
    public int? EntryNumber { get; set; }
}

public class FinanceFundingDocumentsDto
{
    public Guid Id { get; set; }
    public string Reference { get; set; }
    public DateOnly ReceivedOn { get; set; }
    public DateOnly ReplyBy { get; set; }
    public decimal Amount { get; set; }
    public List<string> Differences { get; set; } = [];
    public FinanceShipmentLinkDto Shipment { get; set; }
    public FinanceDocumentsStatus Status { get; set; }
    public DateOnly? AnsweredOn { get; set; }
    public DateOnly? DueOn { get; set; }
    public string AnswerReason { get; set; }
    public Guid CreatedById { get; set; }
    /// <summary>The company switched the second person off for this before it was prepared.</summary>
    public bool OwnMayApprove { get; set; }
    public string CreatedBy { get; set; }
    public string AnsweredBy { get; set; }
}

/// <summary>What ORYX knows about the shipment behind a set of papers.</summary>
public class FinanceShipmentLinkDto
{
    public Guid Id { get; set; }
    public string Code { get; set; }
    public string Invoice { get; set; }
    public DateOnly? AtPortOn { get; set; }
    public DateOnly? ClearedOn { get; set; }
    public DateOnly? ArrivedOn { get; set; }
}

public class FinanceFundingOrderDto
{
    public Guid PurchaseOrderId { get; set; }
    public string Code { get; set; }
    public string Supplier { get; set; }
    public decimal Total { get; set; }
    public string Currency { get; set; }
    /// <summary>What changed on the order since the terms were agreed. Any of these needs an amendment; the old terms count until the bank confirms.</summary>
    public List<string> Changes { get; set; } = [];
}

public class FinanceFundingSourceDto { public Guid Id { get; set; } public string Code { get; set; } public string Supplier { get; set; } public decimal? Total { get; set; } public Guid? CurrencyId { get; set; } public string Currency { get; set; } }

/// <summary>What a loan owes on a day, so the person can compare it with the bank's advice before repaying.</summary>
public class FinanceLoanPositionDto
{
    public decimal Principal { get; set; }
    public decimal Due { get; set; }
    public decimal Interest { get; set; }
    public decimal FeesLeft { get; set; }
}

public class FinanceFundingProofDto
{
    public DateOnly AsOf { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public bool Agrees { get; set; }
    public List<FinanceFundingProofRowDto> Rows { get; set; } = [];
}

public class FinanceFundingProofRowDto
{
    public FinanceAccountRole Role { get; set; }
    public string Account { get; set; }
    /// <summary>What the loans and credits add up to, what was entered by hand, and the balance of the account. Debits are above zero.</summary>
    public decimal Register { get; set; }
    public decimal ByHand { get; set; }
    public decimal Ledger { get; set; }
}

public enum FinanceDueKind { Repayment, LoanInterest, FacilityExpires, LatestShipment, CreditExpires, AnswerDocuments, PayDocuments, GuaranteeExpires, CovenantTest }

public class FinanceDueDto
{
    public FinanceDueKind Kind { get; set; }
    public DateOnly DueOn { get; set; }
    public bool Late { get; set; }
    public string Name { get; set; }
    public string With { get; set; }
    public decimal? Amount { get; set; }
    public string Currency { get; set; }
    /// <summary>The record it is about: a facility, a loan or credit, or a covenant.</summary>
    public Guid RecordId { get; set; }
    public FinanceFundingKind? RecordKind { get; set; }
}

public class CreateFinanceCovenantRequest
{
    public Guid RequestId { get; set; }
    public string Name { get; set; }
    public Guid? FacilityId { get; set; }
    public Guid? FundingId { get; set; }
    public FinanceCovenantMeasure Measure { get; set; }
    public bool AtLeast { get; set; }
    public decimal Limit { get; set; }
    public int WarnWithinPercent { get; set; } = 10;
    public DateOnly FirstTestOn { get; set; }
    public int EveryMonths { get; set; }
    public Guid OwnerId { get; set; }
}

public class ConfirmFinanceCovenantRequest { public DateOnly TestedOn { get; set; } public string Note { get; set; } }

public enum FinanceCovenantState { Met, Close, NotMet, Unknown }

public class FinanceCovenantDto
{
    public Guid Id { get; set; }
    public string Name { get; set; }
    public string For { get; set; }
    public FinanceCovenantMeasure Measure { get; set; }
    public bool AtLeast { get; set; }
    public decimal Limit { get; set; }
    public int WarnWithinPercent { get; set; }
    /// <summary>The figure on the day asked for.</summary>
    public decimal? Value { get; set; }
    public FinanceCovenantState State { get; set; }
    /// <summary>The next day a test must be confirmed for. Empty when it ended.</summary>
    public DateOnly? NextTestOn { get; set; }
    public string Owner { get; set; }
    public DateOnly? EndedOn { get; set; }
    public List<FinanceCovenantTestDto> Tests { get; set; } = [];
}

public class FinanceCovenantTestDto { public DateOnly TestedOn { get; set; } public decimal? Value { get; set; } public decimal Limit { get; set; } public bool Met { get; set; } public string Note { get; set; } public string ConfirmedBy { get; set; } }

/// <summary>What bringing the loans up to a day changed.</summary>
public class FinanceMonthEndDto { public int Interest { get; set; } public int Split { get; set; } }

public class FinanceFundingPaymentDto
{
    public Guid Id { get; set; }
    public FinanceFundingPaymentKind Kind { get; set; }
    public Guid? FundingId { get; set; }
    public FinanceFundingKind? FundingKind { get; set; }
    public Guid? FacilityId { get; set; }
    public Guid? DocumentsId { get; set; }
    /// <summary>The number of the loan or credit, or the name of the facility.</summary>
    public string For { get; set; }
    public string Bank { get; set; }
    public DateOnly Date { get; set; }
    public decimal Amount { get; set; }
    public string Currency { get; set; }
    public decimal? BankAmount { get; set; }
    public string BankCurrency { get; set; }
    public string Reference { get; set; }
    public string Note { get; set; }
    /// <summary>What the amount is made of, by the name of each amount.</summary>
    public List<FinanceFundingPartDto> Parts { get; set; } = [];
    public FinanceDecision Status { get; set; }
    public Guid CreatedById { get; set; }
    public string CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
    public string DecidedBy { get; set; }
    public string DecisionReason { get; set; }
}

public class FinanceFundingPartDto { public string Name { get; set; } public decimal Amount { get; set; } }

public class FinanceFundingSettingRequest
{
    public int DueSoonDays { get; set; }
    public decimal InterestCheckPercent { get; set; }
    public decimal RateCheckPercent { get; set; }
    public string Reason { get; set; }
}

public class FinanceFundingSettingsDto
{
    public int DueSoonDays { get; set; }
    public decimal InterestCheckPercent { get; set; }
    public decimal RateCheckPercent { get; set; }
    public List<FinanceFundingSettingDto> Versions { get; set; } = [];
}

public class FinanceFundingSettingDto : FinanceFundingSettingRequest
{
    public Guid Id { get; set; }
    public int Version { get; set; }
    public FinanceDecision Status { get; set; }
    public Guid CreatedById { get; set; }
    public string CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
    public string DecidedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string DecisionReason { get; set; }
}

/// <summary>What a form for a facility, loan, credit or guarantee can choose from.</summary>
public class FinanceFundingOptionsDto
{
    public List<FinanceNameDto> Names { get; set; } = [];
    public List<FinanceOptionDto> Currencies { get; set; } = [];
    public List<FinanceFundingFacilityOptionDto> Facilities { get; set; } = [];
    /// <summary>Letters of credit and collections a trade loan can pay.</summary>
    public List<FinanceFundingCreditOptionDto> Credits { get; set; } = [];
}

public class FinanceNameDto { public Guid Id { get; set; } public string Name { get; set; } }
public class FinanceFundingFacilityOptionDto { public Guid Id { get; set; } public string Name { get; set; } public Guid BankId { get; set; } public Guid CurrencyId { get; set; } }
public class FinanceFundingCreditOptionDto { public Guid Id { get; set; } public string Number { get; set; } public Guid CurrencyId { get; set; } }

/// <summary>What a promise to a bank can be about, and who can look after it.</summary>
public class FinanceCovenantOptionsDto
{
    public List<FinanceNameDto> People { get; set; } = [];
    public List<FinanceNameDto> Facilities { get; set; } = [];
    public List<FinanceNameDto> Loans { get; set; } = [];
}
