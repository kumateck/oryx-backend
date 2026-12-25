using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Users;

namespace DOMAIN.Entities.FinanceLedger;

/// <summary>How the books value goods that leave stock. The actual cost of each batch is kept beside it either way.</summary>
public enum FinanceStockCostMethod
{
    /// <summary>All stock of one item has one average cost.</summary>
    WeightedAverage,
    /// <summary>Each batch keeps its own cost.</summary>
    ByBatch,
}

/// <summary>A batch finance has met: received material, goods bought for resale, or a production batch.</summary>
public class FinanceLot
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    /// <summary>Names the batch in daily work, such as "batch:{id}", so the same one is found again.</summary>
    [Required, StringLength(200)] public string Key { get; set; }
    /// <summary>The batch number people know.</summary>
    [Required, StringLength(100)] public string Number { get; set; }
    /// <summary>Names the material or product. Batches with the same key share one average cost.</summary>
    [Required, StringLength(200)] public string ItemKey { get; set; }
    [Required, StringLength(200)] public string ItemName { get; set; }
    /// <summary>The unit its quantities are in. All batches of one item use the same one.</summary>
    [Required, StringLength(30)] public string Unit { get; set; }
    public DateTime CreatedAt { get; set; }
}

/// <summary>What made a batch cost more or less. A move without a part only takes cost from one place to another.</summary>
public enum FinanceCostPart { Goods, PurchaseCost, Material, Labour, Overhead, LateCost, SupplierRebate = 130 }

/// <summary>
/// What one posted entry did to one batch in one place. For each stock account the moves of an entry add up to its lines, so
/// stock value and ledger are the same figures on any day. A move never changes; a reversal adds the opposite.
/// </summary>
public class FinanceStockMove
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public Guid EntryId { get; set; }
    public FinanceEntry Entry { get; set; }
    public int Order { get; set; }
    public Guid LotId { get; set; }
    public FinanceLot Lot { get; set; }
    /// <summary>Where the goods are, named by the account use: quarantine, materials, in progress, finished, sold, lost or claimed.</summary>
    public FinanceAccountRole Place { get; set; }
    /// <summary>Above zero comes in, below zero goes out. A production batch in progress has cost but no quantity yet.</summary>
    public decimal Quantity { get; set; }
    /// <summary>In the books, by the cost method of the company.</summary>
    public decimal Value { get; set; }
    /// <summary>What this very batch really cost.</summary>
    public decimal ActualCost { get; set; }
    public FinanceCostPart? Part { get; set; }
    /// <summary>The material that brought the cost into a production batch, and how much of it was used.</summary>
    public Guid? FromLotId { get; set; }
    public FinanceLot FromLot { get; set; }
    public decimal FromQuantity { get; set; }
    /// <summary>The last output of a production batch. Nothing more can be charged to it.</summary>
    public bool FinishesBatch { get; set; }
}

/// <summary>What an hour of a work centre costs a batch: its cost for a month, shared over its normal hours.</summary>
public class FinanceProductionRate
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public FinanceCompany Company { get; set; }
    public FinanceProductionCost Kind { get; set; }
    [Required, StringLength(100)] public string WorkCentre { get; set; }
    /// <summary>In the ledger currency.</summary>
    public decimal MonthlyCost { get; set; }
    /// <summary>The hours of a normal month, not of a busy or a quiet one.</summary>
    public decimal NormalHours { get; set; }
    public DateOnly FromDate { get; set; }
    /// <summary>An invented rate that came with the sample story of a practice company. It has no approver.</summary>
    public bool IsSample { get; set; }
    public FinanceDecision Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid CreatedById { get; set; }
    public User CreatedBy { get; set; }
    public DateTime? DecidedAt { get; set; }
    public Guid? DecidedById { get; set; }
    public User DecidedBy { get; set; }
    [StringLength(500)] public string DecisionReason { get; set; }
}

public enum FinanceProductionCost { Labour, Overhead }

/// <summary>What a fact says about goods. ORYX works out their cost when it posts the fact.</summary>
public class FinanceEventStock
{
    /// <summary>The production batch that is charged, gets material back or is completed.</summary>
    public FinanceEventLot Batch { get; set; }
    /// <summary>The goods received, checked, used, returned, delivered or lost, or that a cost or a supplier's bill is for.</summary>
    public List<FinanceEventLot> Lots { get; set; } = [];
    public List<FinanceEventHours> Hours { get; set; } = [];
    /// <summary>More output of the batch will follow. Its value is then an estimate until the last output.</summary>
    public bool MoreToCome { get; set; }
    /// <summary>The output expected from the whole batch, needed while more is to come.</summary>
    public decimal? ExpectedQuantity { get; set; }
}

public class FinanceEventLot
{
    public string Key { get; set; }
    /// <summary>Needed the first time finance hears of the batch.</summary>
    public string Number { get; set; }
    public string ItemKey { get; set; }
    public string ItemName { get; set; }
    public string Unit { get; set; }
    public decimal Quantity { get; set; }
    /// <summary>Its part of the amount of the fact, in the same currency. Needed when a receipt has several batches; a sale or a bill of several batches is shared by ORYX without it.</summary>
    public decimal? Amount { get; set; }
    /// <summary>Quality control refused this quantity.</summary>
    public bool Rejected { get; set; }
    /// <summary>Where lost goods were, when the batch is in more than one place.</summary>
    public FinanceAccountRole? Place { get; set; }
}

public class FinanceEventHours
{
    public FinanceProductionCost Kind { get; set; }
    public string WorkCentre { get; set; }
    public decimal Hours { get; set; }
}
