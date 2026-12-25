namespace DOMAIN.Entities.FinanceLedger;

/// <summary>Who asked for something, and who decided it.</summary>
public abstract class FinanceCreditRequestDto
{
    public Guid Id { get; set; }
    public FinanceDecision Status { get; set; }
    public Guid CreatedById { get; set; }
    public string CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
    public string DecidedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string DecisionReason { get; set; }
}

public class FinanceCreditRuleDto : FinanceCreditRequestDto
{
    public DateOnly FromDate { get; set; }
    public FinanceDeliveryAction Action { get; set; }
    public int LateDays { get; set; }
    public bool CountDelivered { get; set; }
    public bool CountOrders { get; set; }
    public bool NeedsLimit { get; set; }
    public bool DisputedOutOfHolds { get; set; }
    public bool DisputedOutOfReminders { get; set; }
    public string Reason { get; set; }
}

public class FinanceCreditRulesDto
{
    /// <summary>What counts today, or the defaults.</summary>
    public FinanceCreditRuleDto Now { get; set; }
    public List<FinanceCreditRuleDto> History { get; set; } = [];
}

public class AskFinanceCreditRuleRequest
{
    public DateOnly FromDate { get; set; }
    public FinanceDeliveryAction Action { get; set; }
    public int LateDays { get; set; }
    public bool CountDelivered { get; set; }
    public bool CountOrders { get; set; }
    public bool NeedsLimit { get; set; }
    public bool DisputedOutOfHolds { get; set; }
    public bool DisputedOutOfReminders { get; set; }
    public string Reason { get; set; }
}

public class FinanceCreditLimitDto : FinanceCreditRequestDto
{
    public Guid PartyId { get; set; }
    public string Customer { get; set; }
    public DateOnly FromDate { get; set; }
    public decimal? Amount { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public string Reason { get; set; }
    /// <summary>The limit that counts today.</summary>
    public bool InUse { get; set; }
}

/// <summary>Names a customer of the books, or one of daily work that finance has not met yet.</summary>
public class AskFinanceCreditLimitRequest
{
    public Guid RequestId { get; set; }
    public Guid? PartyId { get; set; }
    public Guid? CustomerId { get; set; }
    public DateOnly FromDate { get; set; }
    public decimal? Amount { get; set; }
    public Guid CurrencyId { get; set; }
    public string Reason { get; set; }
}

public class FinanceCreditReleaseDto : FinanceCreditRequestDto
{
    public Guid PartyId { get; set; }
    public string Customer { get; set; }
    public DateOnly UntilDate { get; set; }
    public decimal? UpTo { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public string Reason { get; set; }
    public DateTime? EndedAt { get; set; }
    public string EndedBy { get; set; }
    public string EndReason { get; set; }
    public bool InUse { get; set; }
    /// <summary>The company lets the person who asked approve it too.</summary>
    public bool OwnMayApprove { get; set; }
}

public class AskFinanceCreditReleaseRequest
{
    public Guid RequestId { get; set; }
    public Guid PartyId { get; set; }
    public DateOnly UntilDate { get; set; }
    public decimal? UpTo { get; set; }
    public Guid? CurrencyId { get; set; }
    public string Reason { get; set; }
}

/// <summary>What a customer owes in total against the limit, in the currency of the limit, or of the ledger without one.</summary>
public class FinanceExposureDto
{
    public FinanceOptionDto Currency { get; set; }
    public decimal OpenItems { get; set; }
    public decimal Delivered { get; set; }
    public decimal Orders { get; set; }
    public decimal Total { get; set; }
    public decimal? Limit { get; set; }
    public int DaysLate { get; set; }
    public bool OnHold { get; set; }
    /// <summary>Why the customer is on hold, or what could not be worked out.</summary>
    public List<string> Reasons { get; set; } = [];
    public DateOnly? ReleasedUntil { get; set; }
}

public class FinanceCreditCustomerDto
{
    /// <summary>Empty for a customer of daily work that finance has not met yet.</summary>
    public Guid? PartyId { get; set; }
    /// <summary>The customer in daily work. Empty for a name that a person added in finance.</summary>
    public Guid? CustomerId { get; set; }
    public string Name { get; set; }
    public FinanceExposureDto Exposure { get; set; }
    public bool LimitWaits { get; set; }
}

public class FinanceCreditCheckDto
{
    public Guid Id { get; set; }
    public Guid? PartyId { get; set; }
    public string Customer { get; set; }
    public string Document { get; set; }
    public DateTime CheckedAt { get; set; }
    public FinanceCreditOutcome Outcome { get; set; }
    public string Detail { get; set; }
}

public enum FinanceDeliveryKind { Waybill, PackingList }

/// <summary>What will happen when these goods leave. Empty text means nothing stands in the way.</summary>
public class FinanceDeliveryCreditDto
{
    public FinanceDeliveryAction Action { get; set; }
    public string Detail { get; set; }
}

public class FinanceReminderLevelDto
{
    public Guid Id { get; set; }
    public int Level { get; set; }
    public string Name { get; set; }
    public int DaysLate { get; set; }
    public string Subject { get; set; }
    public string Body { get; set; }
    public bool InUse { get; set; }
    public int Version { get; set; }
    public string UpdatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public class SaveFinanceReminderLevelRequest
{
    public Guid? Id { get; set; }
    public int Level { get; set; }
    public string Name { get; set; }
    public int DaysLate { get; set; }
    public string Subject { get; set; }
    public string Body { get; set; }
    public bool InUse { get; set; } = true;
    public int Version { get; set; }
}

public enum FinancePromiseState { Open, Kept, PartKept, Broken, Cancelled }

public class FinanceCollectionRowDto : FinanceAgeingAmountsDto
{
    public Guid PartyId { get; set; }
    public string Name { get; set; }
    public decimal Late { get; set; }
    public decimal Disputed { get; set; }
    public int DaysLate { get; set; }
    public DateOnly? LastReminderOn { get; set; }
    public int? LastReminderLevel { get; set; }
    /// <summary>The reminder that is due by the levels of the company, or empty.</summary>
    public int? NextLevel { get; set; }
    /// <summary>A prepared reminder that nobody sent yet.</summary>
    public bool ReminderWaits { get; set; }
    public FinancePromiseState? Promise { get; set; }
    public DateOnly? PromisedOn { get; set; }
    public DateOnly? NextOn { get; set; }
}

public class FinanceCollectionsDto
{
    public DateOnly AsOf { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public List<FinanceCollectionRowDto> Rows { get; set; } = [];
    public FinanceAgeingAmountsDto Total { get; set; }
}

public class FinanceCollectionNoteDto
{
    public Guid Id { get; set; }
    public DateOnly Date { get; set; }
    public string Contact { get; set; }
    public string Text { get; set; }
    public DateOnly? NextOn { get; set; }
    public decimal? PromisedAmount { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public DateOnly? PromisedOn { get; set; }
    /// <summary>What came in for the promise.</summary>
    public decimal Received { get; set; }
    public FinancePromiseState? State { get; set; }
    public string CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
    public string CancelReason { get; set; }
}

public class CreateFinanceCollectionNoteRequest
{
    public Guid RequestId { get; set; }
    public Guid PartyId { get; set; }
    public DateOnly Date { get; set; }
    public string Contact { get; set; }
    public string Text { get; set; }
    public DateOnly? NextOn { get; set; }
}

public class CreateFinancePromiseRequest : CreateFinanceCollectionNoteRequest
{
    public decimal Amount { get; set; }
    public Guid CurrencyId { get; set; }
    public DateOnly PromisedOn { get; set; }
}

public class FinanceReminderDto
{
    public Guid Id { get; set; }
    public Guid PartyId { get; set; }
    public string Customer { get; set; }
    public int Level { get; set; }
    public string LevelName { get; set; }
    public DateOnly Date { get; set; }
    public string Subject { get; set; }
    public string Body { get; set; }
    public List<FinanceReminderItem> Items { get; set; } = [];
    public FinanceReminderStatus Status { get; set; }
    public string CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateOnly? SentOn { get; set; }
    public string SentHow { get; set; }
    public string ClosedBy { get; set; }
    public string CancelReason { get; set; }
}

/// <summary>A reminder as it would be, for a person to read and change before it is prepared.</summary>
public class FinanceReminderDraftDto
{
    public int Level { get; set; }
    public string LevelName { get; set; }
    public string Subject { get; set; }
    public string Body { get; set; }
    public List<FinanceReminderItem> Items { get; set; } = [];
}

public class PrepareFinanceReminderRequest
{
    public Guid RequestId { get; set; }
    public Guid PartyId { get; set; }
    public int Level { get; set; }
    public string Subject { get; set; }
    public string Body { get; set; }
}

public class ConfirmFinanceReminderRequest { public DateOnly SentOn { get; set; } public string SentHow { get; set; } }

public class FinanceCustomerStatementDto
{
    public string Company { get; set; }
    public string Customer { get; set; }
    public DateOnly From { get; set; }
    public DateOnly To { get; set; }
    public List<FinanceCustomerStatementPartDto> Parts { get; set; } = [];
}

/// <summary>One currency: opening + charged - paid = closing.</summary>
public class FinanceCustomerStatementPartDto : FinanceAgeingAmountsDto
{
    public FinanceOptionDto Currency { get; set; }
    public decimal Opening { get; set; }
    public decimal Charged { get; set; }
    public decimal Paid { get; set; }
    public decimal Closing { get; set; }
    public List<FinanceCustomerStatementLineDto> Lines { get; set; } = [];
}

public class FinanceCustomerStatementLineDto
{
    public DateOnly Date { get; set; }
    public string Document { get; set; }
    public string Description { get; set; }
    public DateOnly? DueDate { get; set; }
    public decimal Charged { get; set; }
    public decimal Paid { get; set; }
    public decimal Balance { get; set; }
}

public class FinanceDisputeDto
{
    public Guid Id { get; set; }
    public Guid PartyId { get; set; }
    public string Customer { get; set; }
    public Guid EntryLineId { get; set; }
    public string Document { get; set; }
    public decimal Amount { get; set; }
    /// <summary>What is still open on the invoice.</summary>
    public decimal Open { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public DateOnly OpenedOn { get; set; }
    public string Reason { get; set; }
    public Guid OwnerId { get; set; }
    public string Owner { get; set; }
    public FinanceDisputeStatus Status { get; set; }
    public int Version { get; set; }
    public string CreatedBy { get; set; }
    public FinanceDisputeOutcome? Outcome { get; set; }
    public string OutcomeText { get; set; }
    public DateOnly? SettledOn { get; set; }
    public string SettledBy { get; set; }
}

public class FinanceDisputesDto
{
    /// <summary>Open ones first, then the newest, at most 500.</summary>
    public List<FinanceDisputeDto> Rows { get; set; } = [];
    /// <summary>People of the company, who can own a dispute.</summary>
    public List<FinanceSettingPersonDto> People { get; set; } = [];
}

public class OpenFinanceDisputeRequest
{
    public Guid RequestId { get; set; }
    public Guid EntryLineId { get; set; }
    public decimal Amount { get; set; }
    public DateOnly OpenedOn { get; set; }
    public string Reason { get; set; }
    public Guid OwnerId { get; set; }
}

public class AssignFinanceDisputeRequest { public Guid OwnerId { get; set; } public int Version { get; set; } }

public class SettleFinanceDisputeRequest
{
    public FinanceDisputeOutcome Outcome { get; set; }
    public string OutcomeText { get; set; }
    public DateOnly SettledOn { get; set; }
    public int Version { get; set; }
}

public class FinanceLossRatesDto : FinanceCreditRequestDto
{
    public DateOnly FromDate { get; set; }
    public decimal NotDue { get; set; }
    public decimal Days1To30 { get; set; }
    public decimal Days31To60 { get; set; }
    public decimal Days61To90 { get; set; }
    public decimal Over90 { get; set; }
    public string Basis { get; set; }
    public bool InUse { get; set; }
}

public class AskFinanceLossRatesRequest
{
    public DateOnly FromDate { get; set; }
    public decimal NotDue { get; set; }
    public decimal Days1To30 { get; set; }
    public decimal Days31To60 { get; set; }
    public decimal Days61To90 { get; set; }
    public decimal Over90 { get; set; }
    public string Basis { get; set; }
}

public class FinanceLossAssessmentRequest { public Guid PartyId { get; set; } public decimal Amount { get; set; } public string Reason { get; set; } }

public class PrepareFinanceLossRequest
{
    public Guid RequestId { get; set; }
    public DateOnly Date { get; set; }
    public List<FinanceLossAssessmentRequest> Assessed { get; set; } = [];
}

/// <summary>What the allowance should be on a day, and what it holds.</summary>
public class FinanceLossDraftDto
{
    public DateOnly Date { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public FinanceLossRatesDto Rates { get; set; }
    public List<FinanceLossRow> Rows { get; set; } = [];
    public decimal Needed { get; set; }
    public decimal Held { get; set; }
}

public class FinanceLossRunDto : FinanceCreditRequestDto
{
    public DateOnly Date { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public decimal Needed { get; set; }
    public decimal Held { get; set; }
    public List<FinanceLossRow> Rows { get; set; } = [];
    public FinanceEntryLinkDto Entry { get; set; }
    public string WaitReason { get; set; }
}

public class FinanceWriteOffDto : FinanceCreditRequestDto
{
    public Guid PartyId { get; set; }
    public string Customer { get; set; }
    public string Document { get; set; }
    public decimal Amount { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public DateOnly Date { get; set; }
    public string Reason { get; set; }
    /// <summary>What came back since, by approved recoveries.</summary>
    public decimal Recovered { get; set; }
    public FinanceEntryLinkDto Entry { get; set; }
    public string WaitReason { get; set; }
}

public class AskFinanceWriteOffRequest
{
    public Guid RequestId { get; set; }
    public Guid EntryLineId { get; set; }
    public decimal Amount { get; set; }
    public DateOnly Date { get; set; }
    public string Reason { get; set; }
}

public class FinanceWriteOffRecoveryDto : FinanceCreditRequestDto
{
    public Guid WriteOffId { get; set; }
    public string Customer { get; set; }
    public string Document { get; set; }
    public decimal Amount { get; set; }
    public FinanceOptionDto Currency { get; set; }
    public DateOnly Date { get; set; }
    public string Reason { get; set; }
    public FinanceEntryLinkDto Entry { get; set; }
    public string WaitReason { get; set; }
}

public class AskFinanceWriteOffRecoveryRequest
{
    public Guid RequestId { get; set; }
    public Guid WriteOffId { get; set; }
    public decimal Amount { get; set; }
    public DateOnly Date { get; set; }
    public string Reason { get; set; }
}
