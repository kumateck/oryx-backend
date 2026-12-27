using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Customers;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.Products.Production;

namespace DOMAIN.Entities.ProductionOrders;

public class ProductionOrderDto : BaseDto
{
    public DateTime? ApprovalRejectedAt { get; set; }
    public string Code { get; set; }
    public CustomerDto Customer { get; set; }
    public List<ProductionOrderProductsDto> Products { get; set; } = [];
    public decimal TotalValue { get; set; }
    public ProductionOrderStatus Status { get; set; }
    public bool Approved { get; set; }
    public DateTime? PromisedDeliveryDate { get; set; }
    public DateTime? DeliveredAt { get; set; }
    public Guid? SourceCustomerQuotationId { get; set; }
}

public class ProductionOrderListDto : BaseDto
{
    public DateTime? ApprovalRejectedAt { get; set; }
    public string Code { get; set; }
    public CustomerDto Customer { get; set; }
    public decimal TotalValue { get; set; }
    public ProductionOrderStatus Status { get; set; }
    public bool Approved { get; set; }
    public DateTime? PromisedDeliveryDate { get; set; }
    public DateTime? DeliveredAt { get; set; }
    public Guid? SourceCustomerQuotationId { get; set; }
}

public class ProductionOrderDetailDto : ProductionOrderDto
{
    public ProductionOrderInvoiceDto Invoice { get; set; }
}

public class ProductionOrderProductsDto
{
    public ProductListDto Product { get; set; }
    public int TotalOrderQuantity { get; set; }
    public decimal VolumePerPiece { get; set; }
    public Guid? UoMId { get; set; }
    public decimal? UnitPrice { get; set; }
    public decimal DiscountPercent { get; set; }
    public decimal TotalVolume { get; set; }
    public decimal TotalBatches { get; set; }
    public decimal TotalValue { get; set; }
    public List<ProductionOrderProductQuantityDto> FulfilledQuantities { get; set; } = [];
    public bool Fulfilled { get; set; }
    public decimal RemainingQuantity { get; set; }
    public ProductPackingDto ProductPacking { get; set; }
    public decimal Shippers { get; set; }
    public decimal Loose { get; set; }
}

public class ProductionOrderProductQuantityDto
{
    public decimal Quantity { get; set; }
    /// <summary>The base units this took from the transfer note's stock.</summary>
    public decimal YieldQuantity { get; set; }
    /// <summary>The units in one pack used for the conversion.</summary>
    public decimal UnitsPerPack { get; set; }
}

public class AllocateProductionOrderRequest
{
    public string FefoExceptionReason { get; set; }

    public Guid ProductionOrderId { get; set; }
    /// <summary>The department whose products the list holds. Every product must be of this department.</summary>
    public Guid? DepartmentId { get; set; }
    /// <summary>The customer request (CPO) being fulfilled; it must be the order's request for the department.</summary>
    public Guid? DepartmentProductionOrderId { get; set; }
    public DateTime? PackingDate { get; set; }
    public string Notes { get; set; }
    /// <summary>True for Submit to Costing; false saves a draft.</summary>
    public bool Submit { get; set; }
    public List<AllocateProductionOrderProductRequest> Products { get; set; } = [];
}

/// <summary>Builds packing lists from one received transfer note for the customer it was made for.</summary>
public class GeneratePackingListFromTransferNoteRequest
{
    /// <summary>Why earlier-expiring stock is not used first. Needed only when such stock is still available.</summary>
    public string FefoExceptionReason { get; set; }
}

public class AllocateProductionOrderProductRequest
{
    public Guid ProductId { get; set; }

    [Required]
    public Guid? ProductPackingId { get; set; }
    public List<AllocateProductQuantityRequest> FulfilledQuantities { get; set; } = [];
}

public class AllocateProductQuantityRequest
{
    public Guid FinishedGoodsTransferNoteId { get; set; }
    public decimal Quantity { get; set; }
}

public class AllocateProductionOrderDto
{
    /// <summary>The packing list's code (PL Ref).</summary>
    public string Code { get; set; }
    public DateTime? ApprovalRejectedAt { get; set; }
    public string FefoExceptionReason { get; set; }

    public DateTime? CostingConfirmedAt { get; set; }

    public string LoadedVehicle { get; set; }
    public string LoadedDriver { get; set; }
    public string LoadedDriverPhone { get; set; }
    public string LoadingLocation { get; set; }
    public string LoadingInspectionReference { get; set; }

    public DateTime? DispatchedAt { get; set; }
    public string ExitReference { get; set; }
    public DateTime? CommercialClearedAt { get; set; }
    public string CommercialClearanceReason { get; set; }
    public string DeliveryReceiver { get; set; }
    public string DeliveryEvidence { get; set; }
    public string DeliveryCondition { get; set; }
    public List<FinishedGoodsDeliveryLine> DeliveryLines { get; set; } = [];

    public Guid Id { get; set; }
    public ProductionOrderListDto ProductionOrder { get; set; }
    public string InvoiceCode { get; set; }
    public bool Approved { get; set; }
    public List<AllocateProductionOrderProductDto> Products { get; set; } = [];
    public AllocateProductionOrderStatus Status { get; set; }
    public DateTime? LoadedAt { get; set; }
    public DateTime? DeliveredAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public bool HasInvoice { get; set; }
    public bool HasWayBill { get; set; }
    public DateTime? CancelledAt { get; set; }
    public string CancellationReason { get; set; }
    public DateTime? RevisionRequiredAt { get; set; }
    public Guid? RevisionRequiredByQuotationId { get; set; }
    public string RevisionRequiredReason { get; set; }
    public DateTime? RevisedAt { get; set; }
    public Guid? RevisionOfId { get; set; }
    public int RevisionNumber { get; set; }
    public Guid? DepartmentId { get; set; }
    public string DepartmentName { get; set; }
    public Guid? DepartmentProductionOrderId { get; set; }
    /// <summary>The customer request's code (CPO-001).</summary>
    public string DepartmentProductionOrderCode { get; set; }
    public DateTime? PackingDate { get; set; }
    public string Notes { get; set; }
    public DateTime? SubmittedAt { get; set; }
    /// <summary>Packs on every line.</summary>
    public decimal TotalPacks { get; set; }
    /// <summary>The live commercial transaction holding the list (Costed), if any.</summary>
    public string CommercialTransactionCode { get; set; }
    /// <summary>The customer's PO is matched, so the list can no longer be edited. Before that an edit makes Costing cost it again.</summary>
    public bool CustomerPoMatched { get; set; }
}

public class AllocateProductionOrderProductDto
{
    public decimal? UnitPrice { get; set; }
    public Guid? PriceCurrencyId { get; set; }
    public Guid? PriceListRevisionId { get; set; }
    public ProductListDto Product { get; set; }
    public ProductPackingDto ProductPacking { get; set; }
    public List<AllocateProductQuantityDto> FulfilledQuantities { get; set; } = [];
}

public class AllocateProductQuantityDto
{
    public FinishedGoodsTransferNoteDto FinishedGoodsTransferNote { get; set; }
    public BatchPackagingRecordDto BatchPackagingRecord { get; set; }
    public decimal Quantity { get; set; }
    /// <summary>The base units this took from the transfer note's stock.</summary>
    public decimal YieldQuantity { get; set; }
    /// <summary>The units in one pack used for the conversion.</summary>
    public decimal UnitsPerPack { get; set; }
}
