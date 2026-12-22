namespace DOMAIN.Entities.Shipping;

/// <summary>A packing list batch line still to load: the packs on the list less the packs already loaded.</summary>
public class LoadableLineDto
{
    public Guid AllocateProductionOrderId { get; set; }
    public string PackingListCode { get; set; }
    public Guid ProductId { get; set; }
    public string ProductName { get; set; }
    public Guid? ProductPackingId { get; set; }
    public string PackingStyle { get; set; }
    public decimal? PacksPerShipper { get; set; }
    public Guid FinishedGoodsTransferNoteId { get; set; }
    public string BatchNumber { get; set; }
    public decimal PlannedPacks { get; set; }
}

/// <summary>Why a vehicle is unloaded before dispatch.</summary>
public class UnloadRequest
{
    public string Reason { get; set; }
}

/// <summary>Tab 1: a commercial transaction with packs still to load.</summary>
public class ReadyForLoadingDto
{
    public Guid CommercialTransactionId { get; set; }
    public string Code { get; set; }
    public Guid CustomerId { get; set; }
    public string CustomerName { get; set; }
    /// <summary>False while it waits for approval: it can be loaded, not dispatched.</summary>
    public bool OrderApproved { get; set; }
    /// <summary>Ready for Loading, or Partially Loaded once a loading record exists.</summary>
    public string Status { get; set; }
    public List<string> PackingLists { get; set; } = [];
    public List<LoadableLineDto> Lines { get; set; } = [];
    /// <summary>Packs damaged in an earlier loading that the customer is still owed, by packing list and packing style.</summary>
    public List<OwedPacksDto> Owed { get; set; } = [];
    /// <summary>Free packs of the transaction's products, earliest expiry first, to replace damaged ones: the same batch or another.</summary>
    public List<ReplacementStockDto> Stock { get; set; } = [];
}

public class OwedPacksDto
{
    public Guid AllocateProductionOrderId { get; set; }
    public string PackingListCode { get; set; }
    public Guid ProductId { get; set; }
    public string ProductName { get; set; }
    public Guid? ProductPackingId { get; set; }
    public string PackingStyle { get; set; }
    public decimal? PacksPerShipper { get; set; }
    public decimal Packs { get; set; }
}

public class ReplacementStockDto : ReplacementBatchDto
{
    public Guid? ProductPackingId { get; set; }
}

/// <summary>Packs taken from stock in place of packs damaged while loading.</summary>
public class LoadingReplacementRequest
{
    public Guid AllocateProductionOrderId { get; set; }
    public Guid ProductPackingId { get; set; }
    public Guid FinishedGoodsTransferNoteId { get; set; }
    public decimal Packs { get; set; }
}

public class CreateLoadingRecordRequest
{
    public Guid CommercialTransactionId { get; set; }
    public string Vehicle { get; set; }
    public string ContainerReference { get; set; }
    public Guid LoadingSupervisorId { get; set; }
    public string DriverName { get; set; }
    public string DriverPhone { get; set; }
    public List<CreateLoadingRecordLine> Lines { get; set; } = [];
    public List<LoadingReplacementRequest> Replacements { get; set; } = [];
}

public class CreateLoadingRecordLine
{
    public Guid AllocateProductionOrderId { get; set; }
    public Guid FinishedGoodsTransferNoteId { get; set; }
    public decimal LoadedPacks { get; set; }
    /// <summary>Packs damaged while loading. They go back for repackaging and are not part of the shortage.</summary>
    public decimal DamagedPacks { get; set; }
    public string DamageNotes { get; set; }
    public string ShortageReason { get; set; }
}

public class ShippingCreatedDto
{
    public Guid Id { get; set; }
    public string Code { get; set; }
}

public class LoadingRecordLineDto
{
    public Guid Id { get; set; }
    public string PackingListCode { get; set; }
    public string ProductName { get; set; }
    public string PackingStyle { get; set; }
    public decimal? PacksPerShipper { get; set; }
    public string BatchNumber { get; set; }
    public decimal PlannedPacks { get; set; }
    public decimal LoadedPacks { get; set; }
    public decimal DamagedPacks { get; set; }
    public bool IsReplacement { get; set; }
    public string ShortageReason { get; set; }
}

/// <summary>Tab 2: a loading record, with its waybill once issued.</summary>
public class LoadingRecordDto
{
    public Guid Id { get; set; }
    public string Code { get; set; }
    public string CommercialTransactionCode { get; set; }
    public string CustomerName { get; set; }
    public string Vehicle { get; set; }
    public string ContainerReference { get; set; }
    public string LoadingSupervisorName { get; set; }
    public string DriverName { get; set; }
    public string DriverPhone { get; set; }
    public DateTime CompletedAt { get; set; }
    /// <summary>The waybill and dispatch wait for this.</summary>
    public bool OrderApproved { get; set; }
    public bool Dispatched { get; set; }
    /// <summary>Loaded, Damage Only, or Waybill Issued.</summary>
    public string Status { get; set; }
    public string WaybillCode { get; set; }
    public decimal TotalLoaded { get; set; }
    public List<LoadingRecordLineDto> Lines { get; set; } = [];
}

public class IssueWaybillRequest
{
    public Guid LoadingRecordId { get; set; }
    public DeliveryMethod DeliveryMethod { get; set; }
}

public class ShipmentWaybillLineDto
{
    public Guid Id { get; set; }
    public string PackingListCode { get; set; }
    public Guid ProductId { get; set; }
    public string ProductName { get; set; }
    public string PackingStyle { get; set; }
    public decimal? PacksPerShipper { get; set; }
    public string BatchNumber { get; set; }
    public DateTime? ManufacturingDate { get; set; }
    public DateTime? ExpiryDate { get; set; }
    public decimal LoadedPacks { get; set; }
    public decimal? DeliveredPacks { get; set; }
}

/// <summary>Tab 3: a waybill, its dispatch and its proof of delivery.</summary>
public class ShipmentWaybillDto
{
    /// <summary>Who signed the printed document so far.</summary>
    public List<DOMAIN.Entities.Reviews.DocumentSignerDto> Signers { get; set; } = [];
    public Guid Id { get; set; }
    public string Code { get; set; }
    public string LoadingRecordCode { get; set; }
    public string CommercialTransactionCode { get; set; }
    public string CustomerName { get; set; }
    public string CustomerAddress { get; set; }
    public DeliveryMethod DeliveryMethod { get; set; }
    public ShipmentWaybillStatus Status { get; set; }
    public ShipmentStatus? ShipmentStatus { get; set; }
    public string Vehicle { get; set; }
    public string ContainerReference { get; set; }
    public string DriverName { get; set; }
    public string DriverPhone { get; set; }
    public DateTime IssuedAt { get; set; }
    public DateTime? DispatchedAt { get; set; }
    public string PodReference { get; set; }
    public string ReceivedBy { get; set; }
    public string DeliveryNotes { get; set; }
    public decimal TotalLoaded { get; set; }
    public decimal TotalDelivered { get; set; }
    public List<ShipmentWaybillLineDto> Lines { get; set; } = [];
}

public class RecordPodRequest
{
    public ShipmentStatus ShipmentStatus { get; set; }
    public string PodReference { get; set; }
    public string ReceivedBy { get; set; }
    public string DeliveryNotes { get; set; }
    public List<RecordPodLine> Lines { get; set; } = [];
}

public class RecordPodLine
{
    public Guid LineId { get; set; }
    public decimal DeliveredPacks { get; set; }
}

public class RequestBatchSubstitution
{
    public Guid AllocateProductionOrderId { get; set; }
    public Guid OriginalNoteId { get; set; }
    public Guid ReplacementNoteId { get; set; }
    public decimal Packs { get; set; }
    public string Reason { get; set; }
}

public class DecideBatchSubstitutionRequest
{
    public string Comments { get; set; }
}

public class BatchSubstitutionDto
{
    public Guid Id { get; set; }
    public string Code { get; set; }
    public Guid AllocateProductionOrderId { get; set; }
    public string PackingListCode { get; set; }
    public string ProductName { get; set; }
    public string OriginalBatch { get; set; }
    public string ReplacementBatch { get; set; }
    public decimal Packs { get; set; }
    public string Reason { get; set; }
    public string SupervisorName { get; set; }
    public BatchSubstitutionStatus Status { get; set; }
    public DateTime CreatedAt { get; set; }
    public string DecisionComments { get; set; }
}

/// <summary>A batch a packing list holds and could swap: its packs not yet dispatched and the eligible replacements.</summary>
public class SubstitutableBatchDto
{
    public Guid FinishedGoodsTransferNoteId { get; set; }
    public string BatchNumber { get; set; }
    public Guid ProductId { get; set; }
    public string ProductName { get; set; }
    public string PackingStyle { get; set; }
    public decimal Packs { get; set; }
    public List<ReplacementBatchDto> Replacements { get; set; } = [];
}

public class ReplacementBatchDto
{
    public Guid FinishedGoodsTransferNoteId { get; set; }
    public string BatchNumber { get; set; }
    public DateTime? ExpiryDate { get; set; }
    public decimal AvailablePacks { get; set; }
}

public class SubstitutablePackingListDto
{
    public Guid Id { get; set; }
    public string Code { get; set; }
    public string CustomerName { get; set; }
    public List<SubstitutableBatchDto> Batches { get; set; } = [];
}

/// <summary>A person who can be named as loading supervisor.</summary>
public class LoadingSupervisorDto
{
    public Guid Id { get; set; }
    public string Name { get; set; }
    public string DepartmentName { get; set; }
}
