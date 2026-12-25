using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Users;

namespace DOMAIN.Entities.FinanceLedger;

/// <summary>A part of daily work that can be connected to a company's books on its own.</summary>
public enum FinanceDailyArea { Materials, SupplierInvoices, LandedCosts, Production, FinishedGoods, Sales, Payments }

/// <summary>What happened in daily work. The reader turns each into the facts finance posts.</summary>
public enum FinanceDailyKind
{
    MaterialReceived, MaterialDecided, MaterialCounted, SupplierInvoiced, SupplierInvoiceChanged, LandedCostPosted, LandedCostToppedUp, LandedCostCancelled,
    MaterialUsed, GoodsMoved, GoodsDestroyed, Delivered, WaybillDelivered, DeliveryShort, InvoiceIssued, InvoiceVoided, CreditNoteApproved, CreditNoteCancelled, PaymentApproved,
}

public enum FinanceDailyStatus
{
    /// <summary>Not read yet, or something it needs is still missing.</summary>
    Waiting,
    /// <summary>Handed to the ledger as one or more facts.</summary>
    Sent,
    /// <summary>Nothing to post, with the reason.</summary>
    NoEntry,
    /// <summary>ORYX cannot decide this by itself.</summary>
    NeedsPerson,
    /// <summary>An approved payment that finance has not yet confirmed as paid.</summary>
    AwaitingPayment,
    /// <summary>A person closed it with a reason.</summary>
    Settled,
}

/// <summary>Connects one area of daily work to one company, from a date. Without a link nothing is kept.</summary>
public class FinanceDailyLink
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    public FinanceDailyArea Area { get; set; }
    public DateOnly FromDate { get; set; }
    public DateTime SwitchedOnAt { get; set; }
    public Guid SwitchedOnById { get; set; }
    public User SwitchedOnBy { get; set; }
    public DateTime? SwitchedOffAt { get; set; }
    public Guid? SwitchedOffById { get; set; }
    public User SwitchedOffBy { get; set; }
    [StringLength(500)] public string SwitchOffReason { get; set; }
}

/// <summary>
/// One thing that happened in daily work, saved together with that work. It holds what the record said at that moment and
/// nothing finance has to look up, so saving it is cheap and cannot fail for a finance reason.
/// </summary>
public class FinanceDailyFact
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    public FinanceDailyArea Area { get; set; }
    public FinanceDailyKind Kind { get; set; }
    /// <summary>The daily record it is about.</summary>
    public Guid SourceId { get; set; }
    /// <summary>What that record belongs to, such as the material batch or the production batch.</summary>
    public Guid? SubjectId { get; set; }
    public DateOnly Date { get; set; }
    [StringLength(100)] public string Reference { get; set; }
    public FinanceDailyDetails Says { get; set; } = new();
    /// <summary>Brought in later by the check, because it was missing.</summary>
    public bool AddedLate { get; set; }
    public DateTime CreatedAt { get; set; }
    /// <summary>Who did the work. Not checked by the database.</summary>
    public Guid? CreatedById { get; set; }
    public FinanceDailyStatus Status { get; set; }
    [StringLength(1000)] public string Reason { get; set; }
    public int Attempts { get; set; }
    public DateTime NextAttemptAt { get; set; }
    /// <summary>The source keys of the ledger facts it became.</summary>
    public List<string> Facts { get; set; } = [];
    public DateTime? SettledAt { get; set; }
    public Guid? SettledById { get; set; }
    public User SettledBy { get; set; }
}

/// <summary>What the record said when it was saved.</summary>
public class FinanceDailyDetails
{
    public decimal? Quantity { get; set; }
    public string Status { get; set; }
    public Guid? OtherId { get; set; }
    public List<FinanceDailyLine> Lines { get; set; }
}

public class FinanceDailyLine
{
    public Guid Id { get; set; }
    public decimal Quantity { get; set; }
}

/// <summary>Labour or work centre hours a production batch took. Daily work does not record them, so finance does.</summary>
public class FinanceBatchHours
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    /// <summary>The production run (ProductionScheduleProduct).</summary>
    public Guid ProductionId { get; set; }
    [Required, StringLength(100)] public string BatchNumber { get; set; }
    public FinanceProductionCost Kind { get; set; }
    [Required, StringLength(100)] public string WorkCentre { get; set; }
    public decimal Hours { get; set; }
    public DateOnly Date { get; set; }
    public FinanceDecision Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public Guid? DecidedById { get; set; }
    public User DecidedBy { get; set; }
    [StringLength(500)] public string DecisionReason { get; set; }
}

/// <summary>One comparison of daily records with the facts kept for them.</summary>
public class FinanceDailyCheck
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    public DateOnly Day { get; set; }
    public DateTime RanAt { get; set; }
    /// <summary>Empty when ORYX ran it at night.</summary>
    public Guid? RanById { get; set; }
    public User RanBy { get; set; }
    public int Compared { get; set; }
    /// <summary>More was found than is listed.</summary>
    public bool More { get; set; }
    public List<FinanceDailyFinding> Findings { get; set; } = [];
}

public enum FinanceDailyProblem { Missing, NotRead, NotPosted, NeedsPerson, QuantityDiffers, BatchLeftOpen }

public class FinanceDailyFinding
{
    public FinanceDailyProblem Problem { get; set; }
    public FinanceDailyArea Area { get; set; }
    public FinanceDailyKind? Kind { get; set; }
    public Guid SourceId { get; set; }
    public string Reference { get; set; }
    public DateOnly Date { get; set; }
    public string Explanation { get; set; }
}
