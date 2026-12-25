using System.ComponentModel.DataAnnotations;

namespace DOMAIN.Entities.Customers;

/// <summary>The status a CRM quotation shows: Draft, Submitted (PO generated), Hold, Partial Fulfillment, Fully Fulfillment.</summary>
public enum CrmQuotationStatus
{
    Draft = 0,
    Submitted = 1,
    Hold = 2,
    PartialFulfillment = 3,
    FullyFulfillment = 4,
}

/// <summary>One row of Customer Quotations & Orders.</summary>
public class CrmQuotationRowDto
{
    public Guid Id { get; set; }
    public string Code { get; set; }
    public Guid CustomerId { get; set; }
    public string CustomerName { get; set; }
    public DateTime? QuotationDate { get; set; }
    public DateTime? RequiredDeliveryDate { get; set; }
    public int Products { get; set; }
    public int TotalPacks { get; set; }
    public CrmQuotationStatus Status { get; set; }
    /// <summary>The note of the last hold or release.</summary>
    public string HoldNote { get; set; }
}

public class CrmQuotationLineDto
{
    public Guid ProductId { get; set; }
    public string ProductName { get; set; }
    public string ProductCode { get; set; }
    public Guid ProductPackingId { get; set; }
    public string PackingStyle { get; set; }
    public int PackPerShipper { get; set; }
    public int Shippers { get; set; }
    public int Loose { get; set; }
    public int TotalPacks { get; set; }
    public string DepartmentName { get; set; }
}

public class CrmQuotationHoldDto
{
    public bool Held { get; set; }
    public string Note { get; set; }
    public string By { get; set; }
    public DateTime At { get; set; }
}

public class CrmQuotationDto : CrmQuotationRowDto
{
    public string Notes { get; set; }
    public List<CrmQuotationLineDto> Lines { get; set; } = [];
    /// <summary>The Customer Production Orders the quotation made, one per department.</summary>
    public List<CrmProductionOrderRefDto> ProductionOrders { get; set; } = [];
    public List<CrmQuotationHoldDto> Holds { get; set; } = [];
}

public class CrmProductionOrderRefDto
{
    public Guid Id { get; set; }
    public string Code { get; set; }
    public string DepartmentName { get; set; }
    public int Products { get; set; }
}

/// <summary>Create Quotation, and Edit: the customer, dates, product lines and order notes.</summary>
public class SaveCrmQuotationRequest
{
    public Guid CustomerId { get; set; }
    public DateTime QuotationDate { get; set; }
    public DateTime RequiredDeliveryDate { get; set; }
    public List<SaveCrmQuotationLineRequest> Lines { get; set; } = [];
    [StringLength(2000)] public string Notes { get; set; }
    /// <summary>"Submit & generate production orders" instead of "Save as Draft".</summary>
    public bool Submit { get; set; }
}

public class SaveCrmQuotationLineRequest
{
    public Guid ProductId { get; set; }
    public Guid ProductPackingId { get; set; }
    [Range(0, int.MaxValue)] public int Shippers { get; set; }
    [Range(0, int.MaxValue)] public int Loose { get; set; }
}

public class CrmQuotationNoteRequest
{
    [StringLength(1000)] public string Note { get; set; }
}

/// <summary>One product on the Production Orders page: every customer's open request for it.</summary>
public class CrmProductionProductDto
{
    public Guid ProductId { get; set; }
    public string ProductName { get; set; }
    public string ProductCode { get; set; }
    public Guid? ProductPackingId { get; set; }
    public string PackingStyle { get; set; }
    public Guid DepartmentId { get; set; }
    public string DepartmentName { get; set; }
    public List<CrmProductionRequestDto> Customers { get; set; } = [];
    public int TotalRequestedPacks { get; set; }
    /// <summary>Whole packs one standard batch yields in this packing style; null when the style has no expected yield.</summary>
    public decimal? StandardYieldPerBatch { get; set; }
    public int? FullBatches { get; set; }
    public bool HalfBatch { get; set; }
    /// <summary>Why the batches could not be suggested.</summary>
    public string Problem { get; set; }
}

public class CrmProductionRequestDto
{
    public Guid CustomerId { get; set; }
    public string CustomerName { get; set; }
    public Guid QuotationId { get; set; }
    public string QuotationCode { get; set; }
    public string ProductionOrderCode { get; set; }
    public int Packs { get; set; }
    public CrmQuotationStatus Status { get; set; }
}
