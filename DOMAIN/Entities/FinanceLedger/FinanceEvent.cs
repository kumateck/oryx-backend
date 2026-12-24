using System.ComponentModel.DataAnnotations;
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
}

/// <summary>What can happen. The amounts each one carries are listed in FinanceEventTypes.</summary>
public enum FinanceEventType
{
    MoneyIntroduced, GoodsReceived, SupplierInvoiced, QualityDecided, PurchaseCostAdded, LabourCostIncurred, OverheadCostIncurred,
    BatchCharged, BatchCompleted, FinishedGoodsRejected, GoodsDelivered, OverheadNotShared, LateCostAdded, SupplierPaid,
    SupplierCredited, CreditorPaid, CustomerPaid,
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
