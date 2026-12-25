using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Currencies;
using DOMAIN.Entities.Users;

namespace DOMAIN.Entities.FinanceLedger;

/// <summary>What a record of this area carries when another person decides it. What it says never changes; a correction is a new record.</summary>
public abstract class FinanceCreditRequest
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    public FinanceDecision Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public Guid? DecidedById { get; set; }
    public User DecidedBy { get; set; }
    [StringLength(500)] public string DecisionReason { get; set; }
}

/// <summary>What happens when goods leave for a customer who is on hold.</summary>
public enum FinanceDeliveryAction { Off, Warn, Stop }

/// <summary>When a customer is on hold and what that does, from a day. A company without one checks no delivery.</summary>
public class FinanceCreditRule : FinanceCreditRequest
{
    public DateOnly FromDate { get; set; }
    public FinanceDeliveryAction Action { get; set; }
    /// <summary>An invoice may be this many days late before the customer is on hold.</summary>
    public int LateDays { get; set; } = 30;
    /// <summary>Goods that left and are not in the books yet count towards the limit.</summary>
    public bool CountDelivered { get; set; } = true;
    /// <summary>Approved orders that did not leave yet count towards the limit.</summary>
    public bool CountOrders { get; set; } = true;
    /// <summary>A customer without a limit is on hold. Otherwise only late invoices count for that customer.</summary>
    public bool NeedsLimit { get; set; }
    public bool DisputedOutOfHolds { get; set; }
    public bool DisputedOutOfReminders { get; set; } = true;
    [Required, StringLength(500)] public string Reason { get; set; }
}

/// <summary>The part of what customers owe that is expected to be lost, in percent for each age, from a day.</summary>
public class FinanceLossRates : FinanceCreditRequest
{
    public DateOnly FromDate { get; set; }
    public decimal NotDue { get; set; }
    public decimal Days1To30 { get; set; }
    public decimal Days31To60 { get; set; }
    public decimal Days61To90 { get; set; }
    public decimal Over90 { get; set; }
    /// <summary>What the rates are based on: past losses, and what is expected ahead.</summary>
    [Required, StringLength(1000)] public string Basis { get; set; }
}

/// <summary>The most a customer may owe, from a day.</summary>
public class FinanceCreditLimit : FinanceCreditRequest
{
    public Guid RequestId { get; set; }
    public Guid PartyId { get; set; }
    public FinanceParty Party { get; set; }
    public DateOnly FromDate { get; set; }
    /// <summary>Empty takes the limit away.</summary>
    public decimal? Amount { get; set; }
    public Guid CurrencyId { get; set; }
    public Currency Currency { get; set; }
    [Required, StringLength(500)] public string Reason { get; set; }
}

/// <summary>Lets goods leave for a customer on hold, until a day.</summary>
public class FinanceCreditRelease : FinanceCreditRequest
{
    public Guid RequestId { get; set; }
    public Guid PartyId { get; set; }
    public FinanceParty Party { get; set; }
    public DateOnly UntilDate { get; set; }
    /// <summary>The most the customer may owe while it lasts. Empty sets none.</summary>
    public decimal? UpTo { get; set; }
    public Guid? CurrencyId { get; set; }
    public Currency Currency { get; set; }
    [Required, StringLength(500)] public string Reason { get; set; }
    public DateTime? EndedAt { get; set; }
    public Guid? EndedById { get; set; }
    public User EndedBy { get; set; }
    [StringLength(500)] public string EndReason { get; set; }
}

public enum FinanceCreditOutcome { Warned, Stopped, Released, NotWorkedOut }

/// <summary>A delivery that met a hold, and what ORYX did. It never changes.</summary>
public class FinanceCreditCheck
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    public Guid? PartyId { get; set; }
    public FinanceParty Party { get; set; }
    [Required, StringLength(200)] public string Customer { get; set; }
    [Required, StringLength(100)] public string Document { get; set; }
    public Guid DocumentId { get; set; }
    public DateTime CheckedAt { get; set; }
    public FinanceCreditOutcome Outcome { get; set; }
    public Guid? ReleaseId { get; set; }
    public FinanceCreditRelease Release { get; set; }
    [Required, StringLength(1000)] public string Detail { get; set; }
}

/// <summary>One step of reminding, with its text. A reminder keeps the text it was made with, so an edit changes no earlier one.</summary>
public class FinanceReminderLevel
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    public int Level { get; set; }
    [Required, StringLength(100)] public string Name { get; set; }
    /// <summary>The oldest invoice must be at least this many days late.</summary>
    public int DaysLate { get; set; }
    [Required, StringLength(200)] public string Subject { get; set; }
    [Required, StringLength(4000)] public string Body { get; set; }
    public bool InUse { get; set; } = true;
    public int Version { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid UpdatedById { get; set; }
    public User UpdatedBy { get; set; }
}

public enum FinanceReminderStatus { Prepared, Sent, Cancelled }

/// <summary>A reminder a person prepared. ORYX never sends it: a person does, and then says so here.</summary>
public class FinanceReminder
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    public Guid RequestId { get; set; }
    public Guid PartyId { get; set; }
    public FinanceParty Party { get; set; }
    public int Level { get; set; }
    [Required, StringLength(100)] public string LevelName { get; set; }
    public DateOnly Date { get; set; }
    [Required, StringLength(200)] public string Subject { get; set; }
    [Required, StringLength(8000)] public string Body { get; set; }
    public List<FinanceReminderItem> Items { get; set; } = [];
    public FinanceReminderStatus Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
    public DateOnly? SentOn { get; set; }
    /// <summary>How and to whom, such as "Email to the accounts office".</summary>
    [StringLength(200)] public string SentHow { get; set; }
    public DateTime? ClosedAt { get; set; }
    public Guid? ClosedById { get; set; }
    public User ClosedBy { get; set; }
    [StringLength(500)] public string CancelReason { get; set; }
}

/// <summary>An invoice as the reminder showed it.</summary>
public class FinanceReminderItem
{
    public Guid EntryLineId { get; set; }
    public string Document { get; set; }
    public DateOnly Date { get; set; }
    public DateOnly DueDate { get; set; }
    public int DaysLate { get; set; }
    public Guid CurrencyId { get; set; }
    public string Currency { get; set; }
    public decimal Open { get; set; }
    /// <summary>What is in dispute and left out of <see cref="Open"/>.</summary>
    public decimal Disputed { get; set; }
}

/// <summary>What was said with a customer. With an amount and a day it is a promise to pay, checked against receipts.</summary>
public class FinanceCollectionNote
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    public Guid RequestId { get; set; }
    public Guid PartyId { get; set; }
    public FinanceParty Party { get; set; }
    public DateOnly Date { get; set; }
    [StringLength(200)] public string Contact { get; set; }
    [Required, StringLength(2000)] public string Text { get; set; }
    /// <summary>When someone should look at this customer again.</summary>
    public DateOnly? NextOn { get; set; }
    public decimal? PromisedAmount { get; set; }
    public Guid? CurrencyId { get; set; }
    public Currency Currency { get; set; }
    public DateOnly? PromisedOn { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
    public DateTime? CancelledAt { get; set; }
    public Guid? CancelledById { get; set; }
    public User CancelledBy { get; set; }
    [StringLength(500)] public string CancelReason { get; set; }
}

public enum FinanceDisputeStatus { Open, Settled }

/// <summary>How a dispute ended. The money follows by its own document, such as a credit note or a receipt.</summary>
public enum FinanceDisputeOutcome { CustomerPays, CreditGiven, Shared, Withdrawn }

/// <summary>A customer does not agree with an invoice, or a part of it. It does not change what the customer owes in the books.</summary>
public class FinanceDispute
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    public Guid RequestId { get; set; }
    public Guid PartyId { get; set; }
    public FinanceParty Party { get; set; }
    public Guid EntryLineId { get; set; }
    public FinanceEntryLine EntryLine { get; set; }
    public decimal Amount { get; set; }
    public Guid CurrencyId { get; set; }
    public Currency Currency { get; set; }
    public DateOnly OpenedOn { get; set; }
    [Required, StringLength(1000)] public string Reason { get; set; }
    public Guid OwnerId { get; set; }
    public User Owner { get; set; }
    public FinanceDisputeStatus Status { get; set; }
    public int Version { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
    public FinanceDisputeOutcome? Outcome { get; set; }
    [StringLength(1000)] public string OutcomeText { get; set; }
    public DateOnly? SettledOn { get; set; }
    public DateTime? SettledAt { get; set; }
    public Guid? SettledById { get; set; }
    public User SettledBy { get; set; }
}

/// <summary>What is expected to be lost on customers at the end of a month. Approving it posts the change of the allowance.</summary>
public class FinanceLossRun : FinanceCreditRequest
{
    public Guid RequestId { get; set; }
    public DateOnly Date { get; set; }
    public Guid RatesId { get; set; }
    public FinanceLossRates Rates { get; set; }
    public List<FinanceLossRow> Rows { get; set; } = [];
    /// <summary>The whole allowance needed on the day, in the ledger currency.</summary>
    public decimal Needed { get; set; }
    /// <summary>What the allowance held when this was prepared.</summary>
    public decimal Held { get; set; }
    public Guid? EventId { get; set; }
    public FinanceEvent Event { get; set; }
}

/// <summary>One customer in the ledger currency. Money not matched yet is taken from the oldest amounts first.</summary>
public class FinanceLossRow
{
    public Guid? PartyId { get; set; }
    public string Name { get; set; }
    public decimal NotDue { get; set; }
    public decimal Days1To30 { get; set; }
    public decimal Days31To60 { get; set; }
    public decimal Days61To90 { get; set; }
    public decimal Over90 { get; set; }
    public decimal ByRates { get; set; }
    /// <summary>What a person expects to lose on this customer instead, with the reason.</summary>
    public decimal? Assessed { get; set; }
    public string Reason { get; set; }
}

/// <summary>An invoice, or a part of it, that will not be paid. Approving it takes it off the customer and out of the allowance.</summary>
public class FinanceWriteOff : FinanceCreditRequest
{
    public Guid RequestId { get; set; }
    public Guid PartyId { get; set; }
    public FinanceParty Party { get; set; }
    public Guid EntryLineId { get; set; }
    public FinanceEntryLine EntryLine { get; set; }
    [Required, StringLength(100)] public string Document { get; set; }
    public decimal Amount { get; set; }
    public Guid CurrencyId { get; set; }
    public Currency Currency { get; set; }
    public DateOnly Date { get; set; }
    [Required, StringLength(500)] public string Reason { get; set; }
    public Guid? EventId { get; set; }
    public FinanceEvent Event { get; set; }
}

/// <summary>A customer pays after the write-off. It puts the debt back, so the receipt is recorded and matched like any other.</summary>
public class FinanceWriteOffRecovery : FinanceCreditRequest
{
    public Guid RequestId { get; set; }
    public Guid WriteOffId { get; set; }
    public FinanceWriteOff WriteOff { get; set; }
    public decimal Amount { get; set; }
    public DateOnly Date { get; set; }
    [Required, StringLength(500)] public string Reason { get; set; }
    public Guid? EventId { get; set; }
    public FinanceEvent Event { get; set; }
}
