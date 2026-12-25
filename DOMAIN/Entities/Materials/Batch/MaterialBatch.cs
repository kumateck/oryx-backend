using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Checklists;
using DOMAIN.Entities.Customers;
using DOMAIN.Entities.Forms;
using DOMAIN.Entities.Grns;
using DOMAIN.Entities.ProductionSchedules;
using DOMAIN.Entities.ProductionSchedules.StockTransfers;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.Products.Production;
using DOMAIN.Entities.Users;
using DOMAIN.Entities.Warehouses;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace DOMAIN.Entities.Materials.Batch;

public class MaterialBatch : BaseEntity
{
    public Guid MaterialId { get; set; }
    public Material Material { get; set; }
    public Guid? ChecklistId { get; set; }
    public Checklist Checklist { get; set; }

    [StringLength(10000)]
    public string BatchNumber { get; set; }
    [StringLength(500)] public string MigrationGrnNumber { get; set; }
    public Guid? GrnId { get; set; }
    public Grn Grn { get; set; }
    public Guid? StockTransferId { get; set; }
    public StockTransfer StockTransfer { get; set; }
    public int NumberOfContainers { get; set; }
    public Guid? ContainerPackageStyleId { get; set; }
    public PackageStyle ContainerPackageStyle { get; set; }
    public decimal QuantityPerContainer { get; set; }
    public decimal QuantityAssigned { get; set; }
    public decimal TotalQuantity { get; set; }
    public decimal ConsumedQuantity { get; set; }
    public decimal RemainingQuantity => TotalQuantity - ConsumedQuantity - ReservedQuantity;
    public decimal QuantityUnassigned => RemainingQuantity - QuantityAssigned;
    public decimal SampledQuantity { get; set; }
    public decimal QuantityDistributed { get; set; }
    public Guid UoMId { get; set; }
    public UnitOfMeasure UoM { get; set; }
    public BatchStatus Status { get; set; }
    public DateTime DateReceived { get; set; }
    public DateTime? DateApproved { get; set; }
    public DateTime? DateRejected { get; set; }
    public DateTime? ExpiryDate { get; set; }
    public DateTime? ManufacturingDate { get; set; }
    public DateTime? RetestDate { get; set; }
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public DateTime? EffectiveExpiryDate => MaterialValidity.EffectiveDate(this);
    [StringLength(2000)]
    public string RetestReason { get; set; }
    [StringLength(2000)]
    public string RetestNotes { get; set; }
    public List<Sr> SampleWeights { get; set; } = [];
    public List<MaterialBatchEvent> Events { get; set; } = [];
    public List<MassMaterialBatchMovement> MassMovements { get; set; } = [];
    public List<MaterialBatchReservedQuantity> ReservedQuantities { get; set; } = [];
    public decimal ReservedQuantity => ReservedQuantities.Where(r => r.DeletedAt == null && r.ReleasedAt == null).Sum(r => r.Quantity);
    public List<ShelfMaterialBatch> ShelfMaterialBatches { get; set; } = [];
    public DateTime? ReturnDate { get; set; }

    [StringLength(100)]
    public string IssueNumber { get; set; }
    public Guid? IssuedById { get; set; }
    public User IssuedBy { get; set; }
    public DateTime? IssuedAt { get; set; }
}

public class Sr : BaseEntity
{
    public Guid MaterialBatchId { get; set; }
    public MaterialBatch MaterialBatch { get; set; }

    [StringLength(10000)]
    public string SrNumber { get; set; }
    public decimal GrossWeight { get; set; }
    public Guid? UoMId { get; set; }
    public UnitOfMeasure UoM { get; set; }
}

public class SrDto
{
    public string SrNumber { get; set; }
    public decimal GrossWeight { get; set; }
    public UnitOfMeasureDto UoM { get; set; }
}

public enum BatchStatus
{
    Received = 0,
    Quarantine = 1,
    Testing = 2,
    Available = 3,
    Rejected = 4,
    Retest = 5,
    Frozen = 6,
    Consumed = 7,
    Approved = 8,
    TestTaken = 9,
    Checked = 10,
    Sampled = 11,
    TestAssigned = 12,
}

public class MaterialBatchEvent : BaseEntity
{
    /// <summary>The issued allocation consumed by this event; null on legacy events that did not record it.</summary>
    public Guid? MaterialBatchReservedQuantityId { get; set; }
    public MaterialBatchReservedQuantity MaterialBatchReservedQuantity { get; set; }
    public Guid? ProductionScheduleProductId { get; set; }
    public ProductionScheduleProduct ProductionScheduleProduct { get; set; }
    public Guid BatchId { get; set; }
    public MaterialBatch Batch { get; set; }
    public decimal Quantity { get; set; }
    public Guid UserId { get; set; }
    public User User { get; set; }
    public EventType Type { get; set; }
    public Guid? ConsumptionWarehouseId { get; set; }
    public Warehouse ConsumptionWarehouse { get; set; }
    public DateTime? ConsumedAt { get; set; }
}

public class FinishedProductBatchEvent : BaseEntity
{
    public Guid ProductId { get; set; }
    public Product Product { get; set; }
    public decimal Quantity { get; set; }
    public Guid UserId { get; set; }
    public User User { get; set; }
    public EventType Type { get; set; }
    public Guid? ConsumptionWarehouseId { get; set; }
    public Warehouse ConsumptionWarehouse { get; set; }
    public DateTime? ConsumedAt { get; set; }
}

public enum EventType
{
    Supplied,
    Added,
    Moved,
    Consumed,
}

public class MassMaterialBatchMovement : BaseEntity
{
    public Guid BatchId { get; set; }
    public MaterialBatch Batch { get; set; }
    public Warehouse FromWarehouse { get; set; }
    public Guid? FromWarehouseId { get; set; }
    public Warehouse ToWarehouse { get; set; }
    public Guid? ToWarehouseId { get; set; }
    public decimal Quantity { get; set; }
    public DateTime MovedAt { get; set; }
    public Guid MovedById { get; set; }
    public User MovedBy { get; set; }
    public MovementType MovementType { get; set; }
}

public class FinishedProductBatchMovement : BaseEntity
{
    public Guid ProductId { get; set; }
    public Product Product { get; set; }
    public Warehouse FromWarehouse { get; set; }
    public Guid? FromWarehouseId { get; set; }
    public Warehouse ToWarehouse { get; set; }
    public Guid? ToWarehouseId { get; set; }
    public decimal Quantity { get; set; }
    public DateTime MovedAt { get; set; }
    public Guid MovedById { get; set; }
    public User MovedBy { get; set; }
    public MovementType MovementType { get; set; }
}

public class FinishedGoodsTransferNote : BaseEntity, IRequireApproval, IRejectable
{
    /// <summary>When its approval was rejected. Empty again once it is sent for approval.</summary>
    public DateTime? ApprovalRejectedAt { get; set; }
    public string TransferNoteNumber { get; set; }
    public Guid? FromWarehouseId { get; set; }
    public Warehouse FromWarehouse { get; set; }
    public Guid? ToWarehouseId { get; set; }
    public Warehouse ToWarehouse { get; set; }
    public decimal QuantityPerPack { get; set; }
    public Guid? ProductPackingId { get; set; }
    public ProductPacking ProductPacking { get; set; }
    public Guid? UoMId { get; set; }
    public UnitOfMeasure UoM { get; set; }
    public bool IsApproved { get; set; }
    public decimal TotalQuantity { get; set; }
    public decimal QuantityReceived { get; set; } = 0;
    public string Notes { get; set; }

    [StringLength(1000)]
    public string QarNumber { get; set; }
    public Guid BatchManufacturingRecordId { get; set; }
    public BatchManufacturingRecord BatchManufacturingRecord { get; set; }
    public Guid? ProductionActivityStepId { get; set; }
    public ProductionActivityStep ProductionActivityStep { get; set; }

    /// <summary>
    /// The customer these goods were made for. Production names it when it transfers the goods, starting from the
    /// market chosen for the batch on the schedule. Goods for a customer go only to that customer's orders;
    /// goods with no customer are general stock.
    /// </summary>
    public Guid? CustomerId { get; set; }
    public Customer Customer { get; set; }

    /// <summary>
    /// When what was left of a customer's goods, after their orders were filled, became general stock. The customer
    /// stays on record; only the hold ends.
    /// </summary>
    public DateTime? CustomerHoldReleasedAt { get; set; }

    /// <summary>The customer whose orders alone may use these goods, or none for general stock.</summary>
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public Guid? HeldForCustomerId => CustomerHoldReleasedAt is null ? CustomerId : null;
    public decimal Loose { get; set; }
    public decimal AllocatedQuantity { get; set; }
    /// <summary>Approved adjustments to received yield; never changes the sent count.</summary>
    public decimal AdjustmentQuantity { get; set; }
    public decimal DispatchedQuantity { get; set; }
    public decimal ReleasedReturnQuantity { get; set; }
    public decimal QuarantinedReturnQuantity { get; set; }
    public Guid? AcceptedById { get; set; }
    public decimal? PacksPerShipperSnapshot { get; set; }
    public string PackingStyleSnapshot { get; set; }
    public bool RequiresStockReconciliation { get; set; }
    public bool IsOnHold { get; set; }
    public string HoldReason { get; set; }
    /// <summary>What the store counted on receipt. QuantityReceived is the saleable part: the count less what was set aside.</summary>
    public decimal? PhysicalCount { get; set; }
    /// <summary>Held on site at receipt and not available for packing lists.</summary>
    public decimal QuarantinedAtReceipt { get; set; }
    /// <summary>Damaged at receipt and sent back to the department for repackaging: recorded, not stock.</summary>
    public decimal DamagedAtReceipt { get; set; }
    /// <summary>Without a label at receipt and sent back to the department for repackaging: recorded, not stock.</summary>
    public decimal NoLabelAtReceipt { get; set; }
    /// <summary>Rejected at receipt on earlier transfers: recorded, not stock. New receipts no longer reject packs.</summary>
    public decimal RejectedAtReceipt { get; set; }
    /// <summary>The returned shippers this transfer sends again. Its packs were already counted on the transfer they came back from.</summary>
    public Guid? RepackagingId { get; set; }
    public DOMAIN.Entities.FinishedGoods.FinishedGoodsRepackaging Repackaging { get; set; }
    /// <summary>When the store sent the whole transfer back unreceived, because it was sent by mistake. It never becomes stock.</summary>
    public DateTime? ReturnedAt { get; set; }
    public Guid? ReturnedById { get; set; }
    [StringLength(500)] public string ReturnReason { get; set; }
    public List<DOMAIN.Entities.FinishedGoods.FinishedGoodsReceiptAdjustment> ReceiptAdjustments { get; set; } = [];
    public decimal AvailableQuantity => !RequiresStockReconciliation && !IsOnHold && Approved && IsApproved
        && BatchManufacturingRecord?.Status is (DOMAIN.Entities.Products.Production.BatchManufacturingStatus.Approved or DOMAIN.Entities.Products.Production.BatchManufacturingStatus.Available)
        && BatchManufacturingRecord.ExpiryDate?.Date > DateTime.UtcNow.Date ? RemainingQuantity : 0;
    public decimal RemainingQuantity => Math.Max(0, StockQuantity - AllocatedQuantity);
    public decimal StockQuantity => IsApproved ? QuantityReceived + AdjustmentQuantity + ReleasedReturnQuantity : 0;
    public decimal PhysicalQuantity => StockQuantity - DispatchedQuantity + QuarantinedReturnQuantity + (IsApproved ? QuarantinedAtReceipt : 0);
    public decimal ReservedQuantity => Math.Max(0, AllocatedQuantity - DispatchedQuantity);
    public List<FinishedGoodsTransferNoteQuantity> Quantities { get; set; } = [];
    public bool Approved { get; set; }
    public List<FinishedGoodsTransferNoteApproval> Approvals { get; set; } = [];
    public bool IsPartial { get; set; }
    public bool IsFulfilled { get; set; }
    public DateTime? AcceptedAt { get; set; }
}

public class FinishedGoodsTransferNoteApproval : ResponsibleApprovalStage
{
    public Guid Id { get; set; }
    public Guid FinishedGoodsTransferNoteId { get; set; }
    public FinishedGoodsTransferNote FinishedGoodsTransferNote { get; set; }
    public Guid ApprovalId { get; set; }
    public Approval Approval { get; set; }
}

[Owned]
public class FinishedGoodsTransferNoteQuantity
{
    public decimal Quantity { get; set; }
    public DateTime MovedAt { get; set; }
    public Guid MovedById { get; set; }
}

public class FinishedGoodsTransferNoteDto : BaseDto
{
    /// <summary>Who signed the printed document so far; filled on the detail only.</summary>
    public List<DOMAIN.Entities.Reviews.DocumentSignerDto> Signers { get; set; } = [];
    public DateTime? ApprovalRejectedAt { get; set; }
    public string TransferNoteNumber { get; set; }
    public WarehouseDto FromWarehouse { get; set; }
    public WarehouseDto ToWarehouse { get; set; }
    public decimal QuantityPerPack { get; set; }
    public ProductPackingDto ProductPacking { get; set; }
    public UnitOfMeasureDto UoM { get; set; }
    public decimal TotalQuantity { get; set; }
    public decimal QuantityReceived { get; set; }
    public string Notes { get; set; }
    public string QarNumber { get; set; }
    public BatchManufacturingRecordDto BatchManufacturingRecord { get; set; }
    public ProductionActivityStepDto ProductionActivityStep { get; set; }
    /// <summary>The customer these goods were made for; empty for general stock.</summary>
    public Guid? CustomerId { get; set; }
    public string CustomerName { get; set; }
    /// <summary>When the customer's leftover became general stock; empty while still held for them.</summary>
    public DateTime? CustomerHoldReleasedAt { get; set; }
    public bool IsApproved { get; set; }
    public decimal Loose { get; set; }
    public decimal AllocatedQuantity { get; set; }
    public decimal RemainingQuantity { get; set; }
    public decimal AvailableQuantity { get; set; }
    public decimal AdjustmentQuantity { get; set; }
    public decimal DispatchedQuantity { get; set; }
    public decimal PhysicalQuantity { get; set; }
    public decimal ReservedQuantity { get; set; }
    public decimal? PacksPerShipperSnapshot { get; set; }
    public string PackingStyleSnapshot { get; set; }
    public bool RequiresStockReconciliation { get; set; }
    public bool IsOnHold { get; set; }
    public string HoldReason { get; set; }
    public bool QualityReleased { get; set; }
    public decimal PendingAllocatedQuantity { get; set; }
    public decimal? PhysicalCount { get; set; }
    public decimal QuarantinedAtReceipt { get; set; }
    public decimal DamagedAtReceipt { get; set; }
    public decimal NoLabelAtReceipt { get; set; }
    public decimal RejectedAtReceipt { get; set; }
    public Guid? RepackagingId { get; set; }
    /// <summary>The repackaging record whose shippers this transfer sends again.</summary>
    public string RepackagingCode { get; set; }
    public DateTime? ReturnedAt { get; set; }
    public string ReturnedByName { get; set; }
    public string ReturnReason { get; set; }
    public DateTime? AcceptedAt { get; set; }
    /// <summary>The receiving supervisor.</summary>
    public string ReceivedByName { get; set; }
    public string DepartmentName { get; set; }
    /// <summary>Corrections of the receipt, newest first; filled on the detail only.</summary>
    public List<DOMAIN.Entities.FinishedGoods.FinishedGoodsReceiptAdjustmentDto> ReceiptAdjustments { get; set; } = [];
    public bool Approved { get; set; }
    public bool IsPartial { get; set; }
    public bool IsFulfilled { get; set; }
}

public class FinishedGoodsListTransferNoteDto
{
    public Guid Id { get; set; }
    public string TransferNoteNumber { get; set; }
    public Guid? CustomerId { get; set; }
    public string CustomerName { get; set; }
    public DateTime? CustomerHoldReleasedAt { get; set; }
    public CollectionItemDto FromWarehouse { get; set; }
    public CollectionItemDto ToWarehouse { get; set; }
    public decimal QuantityPerPack { get; set; }
    public CollectionItemDto PackageStyle { get; set; }
    public UnitOfMeasureDto UoM { get; set; }
    public decimal TotalQuantity { get; set; }
    public decimal QuantityReceived { get; set; }
    public string Notes { get; set; }
    public string QarNumber { get; set; }
    public bool IsApproved { get; set; }
    public decimal Loose { get; set; }
    public decimal AllocatedQuantity { get; set; }
    public decimal RemainingQuantity { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class MaterialBatchReservedQuantity : BaseEntity
{
    /// <summary>Density adopted when a physical stock hold was allocated across mass/volume units.</summary>
    public decimal? DensityGramsPerMilliliter { get; set; }
    /// <summary>Released without issue/consumption by an immutable production unstart repair.</summary>
    public Guid? ProductionUnstartRepairId { get; set; }
    /// <summary>Unissued allocation released by repair; never counts as consumption.</summary>
    public DateTime? ReleasedAt { get; set; }
    public Guid MaterialBatchId { get; set; }
    public MaterialBatch MaterialBatch { get; set; }
    public Guid WarehouseId { get; set; }
    public Warehouse Warehouse { get; set; }
    public Guid? WarehouseLocationShelfId { get; set; }
    public WarehouseLocationShelf WarehouseLocationShelf { get; set; }
    /// <summary>The production batch the stock is held for. Empty when it is held for an R&amp;D trial.</summary>
    public Guid? ProductionScheduleProductId { get; set; }
    public ProductionScheduleProduct ProductionScheduleProduct { get; set; }
    /// <summary>The R&amp;D trial lot the stock is held for. Released when the store issues it, or when the request is refused.</summary>
    public Guid? RndMaterialLotId { get; set; }
    public DOMAIN.Entities.RndMaterials.RndMaterialLot RndMaterialLot { get; set; }
    public Guid UoMId { get; set; }
    public UnitOfMeasure UoM { get; set; }
    public decimal Quantity { get; set; }
}

public class MaterialReservedQuantity
{
    public WarehouseWithoutLocationDto Warehouse { get; set; }
    public decimal Quantity { get; set; }
    public UnitOfMeasureDto UoM { get; set; }
}

public class ApprovedProductDto
{
    public List<ApprovedProductStockDto> Stocks { get; set; } = [];
    public ProductListDto Product { get; set; }
    public decimal TotalQuantity { get; set; }
    public decimal TotalRemainingQuantity { get; set; }
    public decimal QuantityPerPack { get; set; }
    public decimal TotalLoose { get; set; }
}

public class ApprovedProductDetailDto
{
    public ProductListDto Product { get; set; }
    public decimal TotalQuantity { get; set; }
    public decimal TotalRemainingQuantity { get; set; }
    public decimal QuantityPerPack { get; set; }
    public decimal TotalLoose { get; set; }
    public List<FinishedGoodsTransferNoteDto> FinishedGoodsTransferNotes { get; set; } = [];
}

public enum MovementType
{
    ToWarehouse,
    ToProduction,
    BetweenLocations,
}

public class MaterialReject : BaseEntity
{
    public Guid MaterialBatchId { get; set; }
    public MaterialBatch MaterialBatch { get; set; }
    public Guid ResponseId { get; set; }
    public Response Response { get; set; }

    [StringLength(1000000)]
    public string Reason { get; set; }
}

public class MaterialRejectDto : BaseDto
{
    public MaterialBatchListDto MaterialBatch { get; set; }
    public ResponseDto Response { get; set; }
    public string Reason { get; set; }
}

public class ApprovedProductStockDto
{
    public Guid TransferNoteId { get; set; }
    public Guid? ProductPackingId { get; set; }
    public string PackingStyle { get; set; }
    public string BaseUnit { get; set; }
    public decimal QuantityPerPack { get; set; }
    public decimal? PacksPerShipper { get; set; }
    public decimal Sent { get; set; }
    public decimal Received { get; set; }
    public decimal Physical { get; set; }
    public decimal Reserved { get; set; }
    public decimal Available { get; set; }
    public decimal Dispatched { get; set; }
    public decimal QuarantinedReturns { get; set; }
    /// <summary>Held at receipt: on site, not available.</summary>
    public decimal QuarantinedAtReceipt { get; set; }
}
