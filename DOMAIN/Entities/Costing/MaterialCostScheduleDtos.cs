using DOMAIN.Entities.Materials;

namespace DOMAIN.Entities.Costing;

/// <summary>
/// The materials costed in one month, in US dollars. A cost belongs to the month it was posted and a top-up to the month it was
/// posted, so the amounts of a closed month do not change.
/// </summary>
public class MaterialCostScheduleDto
{
    public int Year { get; set; }
    public int Month { get; set; }
    public decimal AmountUsd { get; set; }
    public decimal AllocationUsd { get; set; }
    /// <summary>Invoice value and shared charges of the materials costed this month, before top-ups.</summary>
    public decimal TotalUsd { get; set; }
    public decimal TopUpUsd { get; set; }
    /// <summary>Invoices whose goods were cleared or arrived by the end of the month and that are still not costed.</summary>
    public int InvoicesToCost { get; set; }
    public List<MaterialCostScheduleLineDto> Lines { get; set; } = [];
    public List<MaterialCostScheduleTopUpDto> TopUps { get; set; } = [];
}

/// <summary>One material batch, or the part of an invoice line that has no batch in stock records.</summary>
public class MaterialCostScheduleLineDto
{
    public Guid LandedCostId { get; set; }
    public string InvoiceCode { get; set; }
    public string SupplierName { get; set; }
    public ConsignmentMode Mode { get; set; }
    public DateTime CostedAt { get; set; }
    public Guid MaterialId { get; set; }
    public string MaterialName { get; set; }
    public string MaterialCode { get; set; }
    public MaterialKind Kind { get; set; }
    /// <summary>Empty when the quantity is not in stock records yet.</summary>
    public string BatchNumber { get; set; }
    public decimal Quantity { get; set; }
    public string Unit { get; set; }
    public decimal RateUsd { get; set; }
    public decimal AmountUsd { get; set; }
    public decimal AllocationUsd { get; set; }
    public decimal AllocationPerUnitUsd { get; set; }
    public decimal UnitCostUsd { get; set; }
    public decimal TotalUsd { get; set; }
}

/// <summary>Charges posted this month against an invoice costed earlier: the part for stock still on hand and the part for stock already used.</summary>
public class MaterialCostScheduleTopUpDto
{
    public Guid LandedCostId { get; set; }
    public string InvoiceCode { get; set; }
    public string SupplierName { get; set; }
    public DateTime PostedAt { get; set; }
    public string MaterialName { get; set; }
    public string MaterialCode { get; set; }
    public MaterialKind Kind { get; set; }
    public string BatchNumber { get; set; }
    public string Unit { get; set; }
    public decimal OnHandQuantity { get; set; }
    public decimal UsedQuantity { get; set; }
    public decimal PerUnitUsd { get; set; }
    public decimal OnHandUsd { get; set; }
    public decimal UsedUsd { get; set; }
    public decimal TotalUsd { get; set; }
}
