using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.ProductionOrders;
using DOMAIN.Entities.Products.Production;
using DOMAIN.Entities.Shipping;

namespace DOMAIN.Entities.FinishedGoods;

/// <summary>
/// CustomerReturn holds a customer's packs, which go straight back to that customer once finished. Warehouse holds the store's own
/// packs set aside through an exception, which come back to stock on a transfer note like Receipt and Loading.
/// </summary>
public enum FinishedGoodsRepackagingSource { Receipt = 0, Loading = 1, CustomerReturn = 2, Warehouse = 3 }

/// <summary>
/// Shippers the finished goods store sent back to the department that made them (RPK-yyMMdd-nnn): damaged or without a label
/// when a transfer was received, or damaged while loading. The packs are not stock. The department repackages them and sends
/// them again on a new transfer note linked to this record; it is finished once every pack has been sent again.
/// Quantities are yield (base units).
/// </summary>
public class FinishedGoodsRepackaging : BaseEntity
{
    [StringLength(50)] public string Code { get; set; }
    public FinishedGoodsRepackagingSource Source { get; set; }
    /// <summary>The transfer the packs arrived on.</summary>
    public Guid FinishedGoodsTransferNoteId { get; set; }
    public FinishedGoodsTransferNote FinishedGoodsTransferNote { get; set; }
    public Guid BatchManufacturingRecordId { get; set; }
    public BatchManufacturingRecord BatchManufacturingRecord { get; set; }
    /// <summary>The department that sent the goods, which repackages them.</summary>
    public Guid? DepartmentId { get; set; }
    public Department Department { get; set; }
    public decimal DamagedQuantity { get; set; }
    public decimal NoLabelQuantity { get; set; }
    /// <summary>Base units in one pack when the packs were sent back.</summary>
    public decimal UnitsPerPack { get; set; }
    [StringLength(500)] public string Notes { get; set; }
    /// <summary>Loading only: the loading record, and the packing list the packs were taken off.</summary>
    public Guid? LoadingRecordId { get; set; }
    public LoadingRecord LoadingRecord { get; set; }
    public Guid? AllocateProductionOrderId { get; set; }
    public AllocateProductionOrder AllocateProductionOrder { get; set; }
    /// <summary>Loading only: how many of the packs the customer has since been given from stock. The rest is still owed to the packing list.</summary>
    public decimal ReplacedPacks { get; set; }
    /// <summary>The exception the packs came from: a customer's return, or stock set aside.</summary>
    public Guid? FinishedGoodsExceptionId { get; set; }
    public FinishedGoodsException FinishedGoodsException { get; set; }
    /// <summary>The product itself is reworked, not only its packaging.</summary>
    public bool Rework { get; set; }
    /// <summary>Customer returns only: what the department finished, and when. These are not sent on a transfer note.</summary>
    public decimal RepackedQuantity { get; set; }
    public DateTime? CompletedAt { get; set; }
    public Guid? CompletedById { get; set; }
    [StringLength(500)] public string CompletionNotes { get; set; }
    /// <summary>The transfers that sent the repackaged packs back to the store.</summary>
    public List<FinishedGoodsTransferNote> ResentNotes { get; set; } = [];
    public decimal Quantity => DamagedQuantity + NoLabelQuantity;
}

public class FinishedGoodsRepackagingDto
{
    public Guid Id { get; set; }
    public string Code { get; set; }
    public FinishedGoodsRepackagingSource Source { get; set; }
    public Guid FinishedGoodsTransferNoteId { get; set; }
    public string TransferNoteNumber { get; set; }
    public string LoadingRecordCode { get; set; }
    public string ExceptionCode { get; set; }
    /// <summary>The customer the packs go straight back to. Empty when they return to stock.</summary>
    public string CustomerName { get; set; }
    public bool Rework { get; set; }
    public decimal RepackedQuantity { get; set; }
    public DateTime? CompletedAt { get; set; }
    public string CompletionNotes { get; set; }
    public string PackingListCode { get; set; }
    public Guid BatchManufacturingRecordId { get; set; }
    /// <summary>The production batch, to request extra material against.</summary>
    public Guid ProductionScheduleProductId { get; set; }
    /// <summary>The batch's production run, whose extra material page takes the request. Empty when production never started here.</summary>
    public Guid? ProductionActivityId { get; set; }
    /// <summary>The step that sent the goods the first time. A resend is signed against it.</summary>
    public Guid? ProductionActivityStepId { get; set; }
    public string BatchNumber { get; set; }
    public Guid ProductId { get; set; }
    public string ProductName { get; set; }
    public string ProductCode { get; set; }
    public Guid? DepartmentId { get; set; }
    public string DepartmentName { get; set; }
    public Guid? ProductPackingId { get; set; }
    public Guid? UoMId { get; set; }
    public string PackingStyle { get; set; }
    public decimal UnitsPerPack { get; set; }
    public decimal? PacksPerShipper { get; set; }
    public decimal DamagedQuantity { get; set; }
    public decimal NoLabelQuantity { get; set; }
    public decimal ResentQuantity { get; set; }
    /// <summary>What still has to be repackaged and sent again.</summary>
    public decimal RemainingQuantity { get; set; }
    public string Notes { get; set; }
    public DateTime CreatedAt { get; set; }
    public string CreatedByName { get; set; }
    public List<FinishedGoodsRepackagingNoteDto> ResentNotes { get; set; } = [];
    public List<FinishedGoodsRepackagingMaterialDto> ExtraMaterials { get; set; } = [];
}

public class FinishedGoodsRepackagingNoteDto
{
    public Guid Id { get; set; }
    public string TransferNoteNumber { get; set; }
    public decimal Quantity { get; set; }
    public DateTime CreatedAt { get; set; }
    public bool Received { get; set; }
    public bool Returned { get; set; }
}

/// <summary>Extra material the department asked for to repackage these shippers.</summary>
public class FinishedGoodsRepackagingMaterialDto
{
    public Guid Id { get; set; }
    public string MaterialName { get; set; }
    public decimal Quantity { get; set; }
    public string Unit { get; set; }
    /// <summary>Awaiting approval, Awaiting issue, Issued or Rejected.</summary>
    public string Status { get; set; }
}

/// <summary>Returning a whole transfer that was sent by mistake, before it is received.</summary>
public class ReturnTransferNoteRequest
{
    public string Reason { get; set; }
}
