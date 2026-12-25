using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using DOMAIN.Entities.Users;

namespace DOMAIN.Entities.FinanceLedger;

/// <summary>
/// A fact from daily work, saved for finance and posted later. It is one row, so saving it with the work it describes is
/// cheap, and a finance setup problem never stops that work. The fact never changes; only its posting state does.
/// </summary>
public class FinanceEvent
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    public FinanceEventType Type { get; set; }
    /// <summary>Names the source action, such as "grn:{id}:received". The same action never makes two facts.</summary>
    [Required, StringLength(200)] public string SourceKey { get; set; }
    /// <summary>Names the business effect. Two screens may describe the same effect; only one of them is posted.</summary>
    [Required, StringLength(200)] public string EffectKey { get; set; }
    public DateOnly Date { get; set; }
    /// <summary>The number of the source document, as people know it.</summary>
    [StringLength(100)] public string Reference { get; set; }
    [Required, StringLength(500)] public string Description { get; set; }
    public List<FinanceEventAmount> Amounts { get; set; } = [];
    /// <summary>The customer or supplier: the key that finds it again, and the name used when finance first hears of it.</summary>
    [StringLength(200)] public string PartyKey { get; set; }
    [StringLength(200)] public string PartyName { get; set; }
    /// <summary>When the document must be paid. Empty takes the payment days of the customer or supplier.</summary>
    public DateOnly? DueDate { get; set; }
    /// <summary>The documents a payment or a credit is for. What they do not take stays open on the account.</summary>
    public List<FinanceEventSettles> Settles { get; set; } = [];
    /// <summary>The goods it is about. Empty when it is not about goods, or when it gives the amounts itself.</summary>
    public FinanceEventStock Stock { get; set; }
    /// <summary>The taxes on the document. ORYX works them out at posting, by the codes approved for the day.</summary>
    public List<FinanceEventTax> Taxes { get; set; } = [];
    /// <summary>The bank account the money moved on. Empty uses the account that has the use "bank".</summary>
    public Guid? BankAccountId { get; set; }
    public FinanceEventStatus Status { get; set; }
    public int Attempts { get; set; }
    public DateTime NextAttemptAt { get; set; }
    /// <summary>Why it is not posted yet, in words the user can act on.</summary>
    [StringLength(1000)] public string WaitReason { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
    public DateTime? DismissedAt { get; set; }
    public Guid? DismissedById { get; set; }
    public User DismissedBy { get; set; }
    [StringLength(500)] public string DismissReason { get; set; }
}

public enum FinanceEventStatus { Waiting, Posted, Dismissed }

public class FinanceEventAmount
{
    public string Name { get; set; }
    public Guid CurrencyId { get; set; }
    public decimal Amount { get; set; }
    /// <summary>The account the source chose for this amount. A rule line with the use <see cref="FinanceAccountRole.NamedAccount"/> takes it; without such a line it stands in for the account that has the use in the rule.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Guid? AccountId { get; set; }
    /// <summary>Who this amount is owed to, when one fact makes debts to several.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string PartyKey { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string PartyName { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public DateOnly? DueDate { get; set; }
    /// <summary>Written on the entry line, such as the department.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string Note { get; set; }
    /// <summary>The part of the company the amount belongs to. It goes on every line made from this amount, except on accounts of customers and suppliers.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Guid? CostCentreId { get; set; }
    /// <summary>The ledger amount and the rate it was first recorded at, when the fact takes back a balance between group companies.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public decimal? Recorded { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Guid? RecordedRateId { get; set; }
}

public class FinanceEventSettles
{
    /// <summary>The <see cref="FinanceEvent.SourceKey"/> of the fact that brought the document in.</summary>
    public string SourceKey { get; set; }
    /// <summary>The open item itself, for a document that no fact brought in. It is used instead of the source key.</summary>
    public Guid? EntryLineId { get; set; }
    /// <summary>How much of it, in the currency of the document. Empty takes as much as is open and paid.</summary>
    public decimal? Amount { get; set; }
}

/// <summary>What can happen. The amounts each one carries are listed in FinanceEventTypes.</summary>
public enum FinanceEventType
{
    MoneyIntroduced, GoodsReceived, SupplierInvoiced, QualityDecided, PurchaseCostAdded, LabourCostIncurred, OverheadCostIncurred,
    BatchCharged, BatchCompleted, FinishedGoodsRejected, GoodsDelivered, OverheadNotShared, LateCostAdded, SupplierPaid,
    SupplierCredited, CreditorPaid, CustomerPaid, SettlementDifference, MaterialReturned, StockWrittenOff,
    // From daily work.
    StockFound = 20, CustomerCredited = 21, CustomerCreditCancelled = 22, PurchaseCostWithdrawn = 23,
    BalancesRevalued = 30,
    TaxCharged = 50,
    // Payments and bank.
    SupplierPaymentReturned = 60, CreditorPaymentReturned = 61, CustomerPaymentReturned = 62, BankTransferSent = 63, BankTransferReceived = 64,
    BankCharged = 65, BankInterestReceived = 66, BankInterestPaid = 67,
    StaffClaimApproved = 100, StaffAdvancePaid = 101, StaffAdvanceReturned = 102, StaffClaimPaid = 103, PettyCashSpent = 104, PettyCashMoved = 105,
    PettyCashCounted = 106, ServiceBilled = 107, PrepaidCostUsed = 108, ProjectFinished = 109,
    AssetAcquired = 80, AssetTakenOn, AssetDepreciated, AssetRevalued, AssetDisposed, LeaseStarted, LeaseInterestCharged, LeasePaid, LeaseChanged,
    PayrollApproved = 110, PayrollDebtPaid = 111, PayrollDebtDifference = 112, StaffProvisionSet = 113,
    // Between companies of a group.
    GroupGoodsSold = 120, GroupGoodsBought = 121, GroupClaimMade = 122, GroupDebtTaken = 123, GroupMoneyReceived = 124, GroupMoneyPaid = 125, GroupSetOff = 126,
    GroupCompanyBought = 127, GroupCompanySold = 128,
    // Loans and trade finance.
    LoanDrawn = 90, LoanInterestAccrued = 91, LoanRepaid = 92, BankFeeCharged = 93, MarginMoved = 94, ImportBillPaid = 95, ImportBillAccepted = 96,
    LoanSplitByDueDate = 98, GuaranteeCalled = 99,
    SupplierRebateRecorded = 130, SupplierRebateClaimed = 131, SupplierRebateCredited = 132, SupplierRebateReduced = 133,
    // Credit and collections.
    ExpectedLossSet = 140, CustomerWrittenOff = 141, WriteOffRecovered = 142,
}

/// <summary>How one kind of fact becomes an entry, from a date. A decided version never changes; a correction is the next version.</summary>
public class FinancePostingRule
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    public FinanceEventType Type { get; set; }
    public int Version { get; set; }
    public DateOnly FromDate { get; set; }
    public List<FinancePostingRuleLine> Lines { get; set; } = [];
    /// <summary>Takes what is left between the two sides, such as an exchange difference. Empty means the sides must agree.</summary>
    public FinanceAccountRole? DifferenceRole { get; set; }
    /// <summary>The setup pack the rule came from, such as "pharmaceutical-v2". Such a rule has no approver.</summary>
    [StringLength(60)] public string Pack { get; set; }
    public FinanceDecision Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public Guid? DecidedById { get; set; }
    public User DecidedBy { get; set; }
    [StringLength(500)] public string DecisionReason { get; set; }
}

public class FinancePostingRuleLine
{
    public FinanceSide Side { get; set; }
    public FinanceAccountRole Role { get; set; }
    public string Amount { get; set; }
}
