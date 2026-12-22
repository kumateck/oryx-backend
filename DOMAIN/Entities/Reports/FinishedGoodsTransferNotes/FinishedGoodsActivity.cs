using System.ComponentModel.DataAnnotations;

namespace DOMAIN.Entities.Reports.FinishedGoodsTransferNotes;

public class FinishedGoodsTransfersByDepartmentFilter
{
    [Required, Range(2000, 2200)] public int? Year { get; set; }
    [Required, Range(1, 12)] public int? Month { get; set; }
    /// <summary>Production users are limited to their own department, as on the other report pages.</summary>
    public Guid? DepartmentId { get; set; }
}

/// <summary>
/// The finished goods department's monthly report, one part per production department: what the store received in the month,
/// which customer it was loaded for, what was still in the store at the month's end, and earlier stock loaded in the month.
/// All quantities are packs.
/// </summary>
public class FinishedGoodsTransfersByDepartmentReportDto
{
    public int Year { get; set; }
    public int Month { get; set; }
    public Guid? DepartmentId { get; set; }
    public string DepartmentName { get; set; }
    public DateTime GeneratedAt { get; set; }
    /// <summary>Transfers left out because their packing style does not say how many units fill a pack.</summary>
    public int UnconvertedTransfers { get; set; }
    /// <summary>Every customer loaded in the twelve months up to the report's month, so the columns stay the same between departments.</summary>
    public List<FinishedGoodsReportCustomerDto> Customers { get; set; } = [];
    public List<FinishedGoodsDepartmentMonthDto> Departments { get; set; } = [];
}

public class FinishedGoodsReportCustomerDto
{
    public Guid Id { get; set; }
    public string Name { get; set; }
}

public class FinishedGoodsDepartmentMonthDto
{
    public Guid? DepartmentId { get; set; }
    public string DepartmentName { get; set; }
    public DateTime? FirstReceivedAt { get; set; }
    public DateTime? LastReceivedAt { get; set; }
    /// <summary>First and last loading in the month, for each customer.</summary>
    public List<FinishedGoodsCustomerLoadingDto> Loadings { get; set; } = [];
    public List<FinishedGoodsMonthRowDto> Rows { get; set; } = [];
}

public class FinishedGoodsCustomerLoadingDto
{
    public Guid CustomerId { get; set; }
    public DateTime FirstLoadedAt { get; set; }
    public DateTime LastLoadedAt { get; set; }
}

public enum FinishedGoodsMonthSection
{
    /// <summary>Received from production in the month.</summary>
    Received = 0,
    /// <summary>Repackaged shippers received again in the month.</summary>
    Reworked = 1,
    /// <summary>Received before the month, and still in the store when it started. Packs is what the store held then.</summary>
    EarlierStock = 2,
}

/// <summary>Packs + OtherChanges = every customer's packs + Warehouse.</summary>
public class FinishedGoodsMonthRowDto
{
    public FinishedGoodsMonthSection Section { get; set; }
    public Guid ProductId { get; set; }
    public string ProductCode { get; set; }
    public string ProductName { get; set; }
    public Guid? ProductPackingId { get; set; }
    public string PackingStyle { get; set; }
    public decimal? PacksPerShipper { get; set; }
    public int Batches { get; set; }
    public decimal Packs { get; set; }
    public List<FinishedGoodsCustomerPacksDto> Loaded { get; set; } = [];
    /// <summary>Stock adjustments, loading damage and other corrections in the month; negative when packs left the stock.</summary>
    public decimal OtherChanges { get; set; }
    /// <summary>Finished goods stock at the end of the month: not loaded for a customer.</summary>
    public decimal Warehouse { get; set; }
}

public class FinishedGoodsCustomerPacksDto
{
    public Guid CustomerId { get; set; }
    public decimal Packs { get; set; }
}

/// <summary>
/// What one department sent to the store, for the dashboard, by product and packing style in packs.
/// Transferred = Received + SentBack + NotReceived + AwaitingReceipt. Transfers returned unreceived are left out, and so are
/// resends of repackaged shippers, whose packs were counted on the transfer they came back from; they are in Resent.
/// </summary>
public class FinishedGoodsDepartmentTransferDto
{
    public Guid? DepartmentId { get; set; }
    public string DepartmentName { get; set; }
    public Guid ProductId { get; set; }
    public string ProductCode { get; set; }
    public string ProductName { get; set; }
    public Guid? ProductPackingId { get; set; }
    public string PackingStyle { get; set; }
    public decimal? PacksPerShipper { get; set; }
    public int Batches { get; set; }
    public int Transfers { get; set; }
    public decimal Transferred { get; set; }
    /// <summary>Accepted into stock at receipt.</summary>
    public decimal Received { get; set; }
    /// <summary>Damaged or without a label at receipt, and returned to the department.</summary>
    public decimal SentBack { get; set; }
    /// <summary>Counted short, or quarantined or rejected at receipt.</summary>
    public decimal NotReceived { get; set; }
    public decimal AwaitingReceipt { get; set; }
    /// <summary>Repackaged shippers sent to the store again in the month.</summary>
    public decimal Resent { get; set; }
}

public class FinishedGoodsDashboardFilter
{
    /// <summary>First and last day of the period. Without them, every date. The queues and the stock are always as of now.</summary>
    public DateTime? StartDate { get; set; }
    public DateTime? EndDate { get; set; }
}

/// <summary>Finished goods from transfer to delivery. Queues and stock are as of now; Transfers and DispatchedPacks cover the period.</summary>
public class FinishedGoodsDashboardDto
{
    public DateTime GeneratedAt { get; set; }
    public int TransfersAwaitingReceipt { get; set; }
    public decimal PacksAwaitingReceipt { get; set; }
    public int OldestAwaitingReceiptDays { get; set; }
    public int RepackagingOpen { get; set; }
    public decimal PacksToRepackage { get; set; }
    public int PackingListsToCost { get; set; }
    /// <summary>Costed, with the PFI or invoice still to make.</summary>
    public int OrdersToDocument { get; set; }
    /// <summary>A packing list changed, or the documents were rejected.</summary>
    public int OrdersToCostAgain { get; set; }
    public int OrdersAwaitingApproval { get; set; }
    public int OrdersToSend { get; set; }
    public int OrdersAwaitingCustomerPo { get; set; }
    /// <summary>Approved orders with packs still to load.</summary>
    public int OrdersReadyToLoad { get; set; }
    public int WaybillsToDispatch { get; set; }
    public int WaybillsInTransit { get; set; }
    public decimal DispatchedPacks { get; set; }
    public int UnconvertedTransfers { get; set; }
    public List<FinishedGoodsDepartmentTransferDto> Transfers { get; set; } = [];
    public List<FinishedGoodsDepartmentStockDto> Stock { get; set; } = [];
}

/// <summary>A department's finished goods on site, in packs, and as full shippers and loose packs batch by batch.</summary>
public class FinishedGoodsDepartmentStockDto
{
    public Guid? DepartmentId { get; set; }
    public string DepartmentName { get; set; }
    public int Products { get; set; }
    public int Batches { get; set; }
    public decimal OnHand { get; set; }
    /// <summary>On packing lists, not yet dispatched.</summary>
    public decimal Reserved { get; set; }
    public decimal Available { get; set; }
    public decimal Shippers { get; set; }
    public decimal Loose { get; set; }
}
