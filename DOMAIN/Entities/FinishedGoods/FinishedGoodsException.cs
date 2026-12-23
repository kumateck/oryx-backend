using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Customers;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.ProductionOrders;
using DOMAIN.Entities.Products.Production;
using DOMAIN.Entities.Users;

namespace DOMAIN.Entities.FinishedGoods;

public enum FinishedGoodsExceptionType
{
    CustomerReturn = 0, TransportDamage = 1, ProductRejection = 2, BatchRecall = 3, Repackaging = 4, AuthorizedRework = 5, Destruction = 6,
}

/// <summary>Where the packs of an exception are: the first of these that still has packs.</summary>
public enum FinishedGoodsExceptionStatus { Restricted = 0, WithDepartment = 1, ReadyToSendBack = 2, Loaded = 3, Closed = 4, Cancelled = 5 }

/// <summary>
/// Packs of one batch taken out of normal trade (EX-yyMMdd-nnn): returned by a customer, or set aside from the store's own stock.
/// They are held in restricted stock, never saleable, until they are repackaged, reworked or destroyed. Packs of a customer go
/// straight back to that customer once repackaged, without a new charge. See docs/returns-and-customer-transfers.md.
/// </summary>
public class FinishedGoodsException : BaseEntity
{
    [StringLength(50)] public string Code { get; set; }
    public FinishedGoodsExceptionType Type { get; set; }
    public Guid BatchManufacturingRecordId { get; set; }
    public BatchManufacturingRecord BatchManufacturingRecord { get; set; }
    /// <summary>The transfer the packs were first received on, which fixes their batch and packing style.</summary>
    public Guid FinishedGoodsTransferNoteId { get; set; }
    public FinishedGoodsTransferNote FinishedGoodsTransferNote { get; set; }
    /// <summary>Who returned the packs. Empty when they were taken from the store's own stock.</summary>
    public Guid? CustomerId { get; set; }
    public Customer Customer { get; set; }
    /// <summary>The packing list and waybill the packs first left on, when known.</summary>
    public Guid? AllocateProductionOrderId { get; set; }
    public AllocateProductionOrder AllocateProductionOrder { get; set; }
    [StringLength(100)] public string OriginalWaybill { get; set; }
    public decimal Packs { get; set; }
    /// <summary>Base units in one pack when the exception was recorded.</summary>
    public decimal UnitsPerPack { get; set; }
    [StringLength(500)] public string Reason { get; set; }
    [StringLength(2000)] public string Notes { get; set; }
    /// <summary>With the department that made them, for repackaging or rework.</summary>
    public decimal WithDepartmentPacks { get; set; }
    /// <summary>Repackaged or reworked, waiting to be loaded for the customer.</summary>
    public decimal ReadyPacks { get; set; }
    public decimal LoadedPacks { get; set; }
    public decimal SentBackPacks { get; set; }
    public decimal DestroyedPacks { get; set; }
    /// <summary>The store's own packs given to the department. They come back to stock on a new transfer note.</summary>
    public decimal ReturnedToDepartmentPacks { get; set; }
    /// <summary>Batch recall only: the recovery this recorded on the recall.</summary>
    public Guid? RecallRecoveryId { get; set; }
    public FinishedGoodsRecallRecovery RecallRecovery { get; set; }
    [StringLength(700)] public string DestructionEvidence { get; set; }
    public DateTime? DestroyedAt { get; set; }
    public Guid? DestroyedById { get; set; }
    public DateTime? CancelledAt { get; set; }
    public Guid? CancelledById { get; set; }
    [StringLength(500)] public string CancellationReason { get; set; }
    public List<FinishedGoodsRepackaging> Repackagings { get; set; } = [];
    /// <summary>Packs in restricted stock with nothing decided yet.</summary>
    public decimal RestrictedPacks => CancelledAt.HasValue ? 0 : Packs - WithDepartmentPacks - ReadyPacks - LoadedPacks - SentBackPacks - DestroyedPacks - ReturnedToDepartmentPacks;
}

public enum ReturnedGoodsShipmentStatus { Loaded = 0, Dispatched = 1, Delivered = 2 }

/// <summary>
/// Repackaged or reworked packs going straight back to the customer who returned them: one vehicle with its loading reference
/// (RLD-yyMMdd-nnn) and waybill (RWB-yyMMdd-nnn). It has no packing list, invoice or charge.
/// </summary>
public class ReturnedGoodsShipment : BaseEntity
{
    [StringLength(50)] public string Code { get; set; }
    [StringLength(50)] public string WaybillCode { get; set; }
    public Guid CustomerId { get; set; }
    public Customer Customer { get; set; }
    [StringLength(100)] public string Vehicle { get; set; }
    [StringLength(200)] public string DriverName { get; set; }
    [StringLength(50)] public string DriverPhone { get; set; }
    public Guid LoadingSupervisorId { get; set; }
    public User LoadingSupervisor { get; set; }
    public DateTime LoadedAt { get; set; }
    public ReturnedGoodsShipmentStatus Status { get; set; }
    public DateTime? DispatchedAt { get; set; }
    public Guid? DispatchedById { get; set; }
    public DateTime? DeliveredAt { get; set; }
    public Guid? DeliveredById { get; set; }
    [StringLength(100)] public string PodReference { get; set; }
    [StringLength(200)] public string ReceivedBy { get; set; }
    [StringLength(2000)] public string DeliveryNotes { get; set; }
    /// <summary>Why the vehicle was unloaded. The record is then withdrawn (deleted).</summary>
    [StringLength(500)] public string UnloadReason { get; set; }
    public List<ReturnedGoodsShipmentLine> Lines { get; set; } = [];
}

public class ReturnedGoodsShipmentLine
{
    public Guid Id { get; set; }
    public Guid ReturnedGoodsShipmentId { get; set; }
    public ReturnedGoodsShipment ReturnedGoodsShipment { get; set; }
    public Guid FinishedGoodsExceptionId { get; set; }
    public FinishedGoodsException FinishedGoodsException { get; set; }
    public decimal Packs { get; set; }
}

/// <summary>
/// Packs one customer passed to another and told us about (CTR-yyMMdd-nnn). It moves no stock and no money: it changes who holds
/// the packs, so later returns and a recall look to the customer who has them.
/// </summary>
public class CustomerStockTransfer : BaseEntity
{
    [StringLength(50)] public string Code { get; set; }
    public Guid BatchManufacturingRecordId { get; set; }
    public BatchManufacturingRecord BatchManufacturingRecord { get; set; }
    public Guid FinishedGoodsTransferNoteId { get; set; }
    public FinishedGoodsTransferNote FinishedGoodsTransferNote { get; set; }
    public Guid FromCustomerId { get; set; }
    public Customer FromCustomer { get; set; }
    public Guid ToCustomerId { get; set; }
    public Customer ToCustomer { get; set; }
    public decimal Packs { get; set; }
    public DateTime TransferredAt { get; set; }
    /// <summary>The customers' own document for the transfer.</summary>
    [StringLength(100)] public string Reference { get; set; }
    [StringLength(2000)] public string Notes { get; set; }
}
