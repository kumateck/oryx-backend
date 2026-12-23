using DOMAIN.Entities.Products.Production;

namespace DOMAIN.Entities.FinishedGoods;

/// <summary>A batch found by its number.</summary>
public class ExceptionBatchDto
{
    public Guid BatchManufacturingRecordId { get; set; }
    public string BatchNumber { get; set; }
    public Guid ProductId { get; set; }
    public string ProductName { get; set; }
    public string ProductCode { get; set; }
    public string DepartmentName { get; set; }
    public DateTime? ManufacturingDate { get; set; }
    public DateTime? ExpiryDate { get; set; }
    public BatchManufacturingStatus Status { get; set; }
    public string RecallCode { get; set; }
    public bool RecallOpen { get; set; }
}

/// <summary>Everything known about where a batch went: the store's stock, the customers sent it, returns and customer transfers.</summary>
public class ExceptionBatchHistoryDto : ExceptionBatchDto
{
    public List<BatchStockDto> Stocks { get; set; } = [];
    public List<BatchConsignmentDto> Consignments { get; set; } = [];
    public List<CustomerHoldingDto> Holdings { get; set; } = [];
    public List<FinishedGoodsExceptionDto> Exceptions { get; set; } = [];
    public List<CustomerStockTransferDto> Transfers { get; set; } = [];
}

public class BatchStockDto
{
    public Guid FinishedGoodsTransferNoteId { get; set; }
    public string TransferNoteNumber { get; set; }
    public string PackingStyle { get; set; }
    public decimal? PacksPerShipper { get; set; }
    public decimal ReceivedPacks { get; set; }
    /// <summary>In the store and not reserved for a packing list: what can be set aside without a customer.</summary>
    public decimal FreePacks { get; set; }
    public decimal ReservedPacks { get; set; }
    public decimal RestrictedPacks { get; set; }
}

public class BatchConsignmentDto
{
    public Guid FinishedGoodsTransferNoteId { get; set; }
    public Guid CustomerId { get; set; }
    public string CustomerName { get; set; }
    public Guid PackingListId { get; set; }
    public string PackingListCode { get; set; }
    public string LoadingCode { get; set; }
    public string WaybillCode { get; set; }
    public string InvoiceNumber { get; set; }
    public string PackingStyle { get; set; }
    public decimal? PacksPerShipper { get; set; }
    public DateTime? DispatchedAt { get; set; }
    public DateTime? DeliveredAt { get; set; }
    public decimal DispatchedPacks { get; set; }
    /// <summary>What the customer confirmed, or what was dispatched while the proof of delivery is still to come.</summary>
    public decimal ReceivedPacks { get; set; }
}

/// <summary>What one customer has of one batch and packing style.</summary>
public class CustomerHoldingDto
{
    public Guid BatchManufacturingRecordId { get; set; }
    public string BatchNumber { get; set; }
    public string ProductName { get; set; }
    public DateTime? ExpiryDate { get; set; }
    public Guid FinishedGoodsTransferNoteId { get; set; }
    public string PackingStyle { get; set; }
    public decimal? PacksPerShipper { get; set; }
    public Guid CustomerId { get; set; }
    public string CustomerName { get; set; }
    public decimal DispatchedPacks { get; set; }
    public decimal ReturnedPacks { get; set; }
    public decimal SentBackPacks { get; set; }
    public decimal TransferredInPacks { get; set; }
    public decimal TransferredOutPacks { get; set; }
    /// <summary>Packs with the customer now.</summary>
    public decimal HeldPacks { get; set; }
    /// <summary>Packs that can come back damaged in transport or rejected: those with the customer and those short on delivery.</summary>
    public decimal RefusablePacks { get; set; }
}

public class FinishedGoodsExceptionDto
{
    public Guid Id { get; set; }
    public string Code { get; set; }
    public FinishedGoodsExceptionType Type { get; set; }
    public FinishedGoodsExceptionStatus Status { get; set; }
    public Guid BatchManufacturingRecordId { get; set; }
    public string BatchNumber { get; set; }
    public string ProductName { get; set; }
    public string PackingStyle { get; set; }
    public decimal? PacksPerShipper { get; set; }
    public string DepartmentName { get; set; }
    public Guid? CustomerId { get; set; }
    public string CustomerName { get; set; }
    public string PackingListCode { get; set; }
    public string OriginalWaybill { get; set; }
    /// <summary>The batch has a recall, so the packs can only be destroyed.</summary>
    public bool Recalled { get; set; }
    public decimal Packs { get; set; }
    public decimal RestrictedPacks { get; set; }
    public decimal WithDepartmentPacks { get; set; }
    public decimal ReadyPacks { get; set; }
    public decimal LoadedPacks { get; set; }
    public decimal SentBackPacks { get; set; }
    public decimal DestroyedPacks { get; set; }
    public decimal ReturnedToDepartmentPacks { get; set; }
    public string Reason { get; set; }
    public string Notes { get; set; }
    public string DestructionEvidence { get; set; }
    public DateTime? DestroyedAt { get; set; }
    public string CancellationReason { get; set; }
    public DateTime CreatedAt { get; set; }
    public string CreatedByName { get; set; }
    public List<ExceptionRepackagingDto> Repackagings { get; set; } = [];
    public List<ExceptionShipmentDto> Shipments { get; set; } = [];
}

public class ExceptionRepackagingDto
{
    public Guid Id { get; set; }
    public string Code { get; set; }
    public bool Rework { get; set; }
    public decimal Packs { get; set; }
    /// <summary>Empty until the department finishes.</summary>
    public decimal? RepackedPacks { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
}

public class ExceptionShipmentDto
{
    public Guid Id { get; set; }
    public string WaybillCode { get; set; }
    public ReturnedGoodsShipmentStatus Status { get; set; }
    public decimal Packs { get; set; }
}

public class LogFinishedGoodsExceptionRequest
{
    public FinishedGoodsExceptionType Type { get; set; }
    public Guid FinishedGoodsTransferNoteId { get; set; }
    /// <summary>Who returned the packs. Leave empty for packs taken from the store's own stock.</summary>
    public Guid? CustomerId { get; set; }
    public Guid? PackingListId { get; set; }
    public string OriginalWaybill { get; set; }
    public decimal Packs { get; set; }
    public string Reason { get; set; }
    public string Notes { get; set; }
}

/// <summary>Gives restricted packs to the department that made them, for repackaging or rework.</summary>
public class SendExceptionToDepartmentRequest
{
    public decimal Packs { get; set; }
    public string Notes { get; set; }
}

public class DestroyExceptionRequest
{
    public decimal Packs { get; set; }
    /// <summary>The destruction reference and who authorised it.</summary>
    public string Evidence { get; set; }
}

public class CancelExceptionRequest { public string Reason { get; set; } }

public class CompleteRepackagingRequest
{
    /// <summary>Packs that can go back to the customer. The rest returns to restricted stock.</summary>
    public decimal RepackedPacks { get; set; }
    public string Notes { get; set; }
}

public class LoadReturnedGoodsRequest
{
    public Guid CustomerId { get; set; }
    public string Vehicle { get; set; }
    public string DriverName { get; set; }
    public string DriverPhone { get; set; }
    public Guid LoadingSupervisorId { get; set; }
    public List<LoadReturnedGoodsLine> Lines { get; set; } = [];
}

public class LoadReturnedGoodsLine
{
    public Guid ExceptionId { get; set; }
    public decimal Packs { get; set; }
}

public class UnloadReturnedGoodsRequest { public string Reason { get; set; } }

public class DeliverReturnedGoodsRequest
{
    public string PodReference { get; set; }
    public string ReceivedBy { get; set; }
    public string Notes { get; set; }
}

public class ReturnedGoodsShipmentDto
{
    public Guid Id { get; set; }
    public string Code { get; set; }
    public string WaybillCode { get; set; }
    public ReturnedGoodsShipmentStatus Status { get; set; }
    public Guid CustomerId { get; set; }
    public string CustomerName { get; set; }
    public string DeliveryAddress { get; set; }
    public string CustomerPhone { get; set; }
    public string Vehicle { get; set; }
    public string DriverName { get; set; }
    public string DriverPhone { get; set; }
    public string LoadingSupervisorName { get; set; }
    public DateTime LoadedAt { get; set; }
    public DateTime? DispatchedAt { get; set; }
    public DateTime? DeliveredAt { get; set; }
    public string PodReference { get; set; }
    public string ReceivedBy { get; set; }
    public string DeliveryNotes { get; set; }
    public List<ReturnedGoodsShipmentLineDto> Lines { get; set; } = [];
}

public class ReturnedGoodsShipmentLineDto
{
    public Guid ExceptionId { get; set; }
    public string ExceptionCode { get; set; }
    public string ProductName { get; set; }
    public string PackingStyle { get; set; }
    public decimal? PacksPerShipper { get; set; }
    public string BatchNumber { get; set; }
    public DateTime? ExpiryDate { get; set; }
    public decimal Packs { get; set; }
}

public class CustomerStockTransferDto
{
    public Guid Id { get; set; }
    public string Code { get; set; }
    public Guid BatchManufacturingRecordId { get; set; }
    public string BatchNumber { get; set; }
    public string ProductName { get; set; }
    public string PackingStyle { get; set; }
    public decimal? PacksPerShipper { get; set; }
    public Guid FromCustomerId { get; set; }
    public string FromCustomerName { get; set; }
    public Guid ToCustomerId { get; set; }
    public string ToCustomerName { get; set; }
    /// <summary>How to reach the customer who has the packs now.</summary>
    public string ToCustomerContact { get; set; }
    public decimal Packs { get; set; }
    public DateTime TransferredAt { get; set; }
    public string Reference { get; set; }
    public string Notes { get; set; }
    public DateTime CreatedAt { get; set; }
    public string CreatedByName { get; set; }
}

public class TransferCustomerDto
{
    public Guid Id { get; set; }
    public string Name { get; set; }
}

public class LogCustomerStockTransferRequest
{
    public Guid FinishedGoodsTransferNoteId { get; set; }
    public Guid FromCustomerId { get; set; }
    public Guid ToCustomerId { get; set; }
    public decimal Packs { get; set; }
    public DateTime TransferredAt { get; set; }
    public string Reference { get; set; }
    public string Notes { get; set; }
}
