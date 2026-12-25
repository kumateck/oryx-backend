using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.CommercialTransactions;
using DOMAIN.Entities.Customers;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.ProductionOrders;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.Users;

namespace DOMAIN.Entities.Shipping;

/// <summary>
/// One loading of an approved commercial transaction onto a vehicle (LD-yyMMdd-nnn). A transaction can be loaded in several
/// records; each line records the packs planned from a packing list's batch and the packs actually loaded, with the reason
/// for any shortage. Waybills are made from the loaded packs, never the planned ones.
/// </summary>
public class LoadingRecord : BaseEntity
{
    [StringLength(50)] public string Code { get; set; }
    public Guid CommercialTransactionId { get; set; }
    public CommercialTransaction CommercialTransaction { get; set; }
    public Guid CustomerId { get; set; }
    public Customer Customer { get; set; }
    [StringLength(100)] public string Vehicle { get; set; }
    [StringLength(100)] public string ContainerReference { get; set; }
    public Guid LoadingSupervisorId { get; set; }
    public User LoadingSupervisor { get; set; }
    [StringLength(200)] public string DriverName { get; set; }
    [StringLength(50)] public string DriverPhone { get; set; }
    public DateTime CompletedAt { get; set; }
    /// <summary>Why the vehicle was unloaded. The record is then withdrawn (deleted), with who and when.</summary>
    [StringLength(500)] public string UnloadReason { get; set; }
    public List<LoadingRecordLine> Lines { get; set; } = [];
}

public class LoadingRecordLine
{
    public Guid Id { get; set; }
    public Guid LoadingRecordId { get; set; }
    public LoadingRecord LoadingRecord { get; set; }
    public Guid AllocateProductionOrderId { get; set; }
    public AllocateProductionOrder AllocateProductionOrder { get; set; }
    public Guid ProductId { get; set; }
    public Product Product { get; set; }
    public Guid? ProductPackingId { get; set; }
    public ProductPacking ProductPacking { get; set; }
    public Guid FinishedGoodsTransferNoteId { get; set; }
    public FinishedGoodsTransferNote FinishedGoodsTransferNote { get; set; }
    public decimal PlannedPacks { get; set; }
    public decimal LoadedPacks { get; set; }
    /// <summary>The base units in one pack when it was loaded.</summary>
    public decimal UnitsPerPack { get; set; }
    /// <summary>Packs damaged while loading: taken off the packing list and the stock, and sent back for repackaging.</summary>
    public decimal DamagedPacks { get; set; }
    /// <summary>The line replaces packs damaged while loading, from stock.</summary>
    public bool IsReplacement { get; set; }
    [StringLength(500)] public string ShortageReason { get; set; }
}

public enum DeliveryMethod { CompanyTransport = 0, CustomerPickup = 1, ThirdPartyCarrier = 2 }

public enum ShipmentWaybillStatus { ReadyForDispatch = 0, Dispatched = 1, Delivered = 2 }

public enum ShipmentStatus { InTransit = 0, PartiallyDelivered = 1, Delivered = 2, DeliveryExceptions = 3, Closed = 4 }

/// <summary>
/// The waybill of one loading record (WB-yyMMdd-nnn), from the packs actually loaded. Issuing it moves no stock and marks
/// nothing delivered: Dispatch issues the stock, and the proof of delivery records what the customer received.
/// </summary>
public class ShipmentWaybill : BaseEntity
{
    [StringLength(50)] public string Code { get; set; }
    public Guid LoadingRecordId { get; set; }
    public LoadingRecord LoadingRecord { get; set; }
    public DeliveryMethod DeliveryMethod { get; set; }
    public ShipmentWaybillStatus Status { get; set; }
    public DateTime IssuedAt { get; set; }
    public Guid? IssuedById { get; set; }
    public DateTime? DispatchedAt { get; set; }
    public Guid? DispatchedById { get; set; }
    public ShipmentStatus? ShipmentStatus { get; set; }
    [StringLength(100)] public string PodReference { get; set; }
    [StringLength(200)] public string ReceivedBy { get; set; }
    [StringLength(2000)] public string DeliveryNotes { get; set; }
    public DateTime? PodRecordedAt { get; set; }
    public Guid? PodRecordedById { get; set; }
    public List<ShipmentWaybillLine> Lines { get; set; } = [];
}

public class ShipmentWaybillLine
{
    public Guid Id { get; set; }
    public Guid ShipmentWaybillId { get; set; }
    public ShipmentWaybill ShipmentWaybill { get; set; }
    public Guid LoadingRecordLineId { get; set; }
    public LoadingRecordLine LoadingRecordLine { get; set; }
    public decimal LoadedPacks { get; set; }
    /// <summary>Packs the customer confirmed on the proof of delivery.</summary>
    public decimal? DeliveredPacks { get; set; }
}

public enum BatchSubstitutionStatus { Pending = 0, Approved = 1, Rejected = 2 }

/// <summary>
/// A request to swap packs of a packing list from its allocated batch to another eligible batch of the same product and
/// packing style (BS-yyMMdd-nnn). It changes nothing until approved through its approval document; approval moves the
/// reservation and corrects any loading or waybill line not yet dispatched.
/// </summary>
public class BatchSubstitution : BaseEntity
{
    [StringLength(50)] public string Code { get; set; }
    public Guid AllocateProductionOrderId { get; set; }
    public AllocateProductionOrder AllocateProductionOrder { get; set; }
    public Guid OriginalNoteId { get; set; }
    public FinishedGoodsTransferNote OriginalNote { get; set; }
    public Guid ReplacementNoteId { get; set; }
    public FinishedGoodsTransferNote ReplacementNote { get; set; }
    public decimal Packs { get; set; }
    [StringLength(1000)] public string Reason { get; set; }
    public BatchSubstitutionStatus Status { get; set; }
    public DateTime? DecidedAt { get; set; }
    public Guid? DecidedById { get; set; }
    [StringLength(1000)] public string DecisionComments { get; set; }
}
