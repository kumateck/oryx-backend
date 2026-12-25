using DOMAIN.Entities.Materials;

namespace DOMAIN.Entities.Costing;

/// <summary>
/// The raw and packaging materials used in production in one month and what they cost, in US dollars, by product. Materials only:
/// labour and overheads are not part of it.
/// </summary>
public class ProductCostingScheduleDto
{
    public int Year { get; set; }
    public int Month { get; set; }
    public decimal RawUsd { get; set; }
    public decimal PackagingUsd { get; set; }
    /// <summary>Raw and packaging materials used this month, before top-ups.</summary>
    public decimal TotalUsd { get; set; }
    /// <summary>Charges posted this month for material used before they came.</summary>
    public decimal TopUpUsd { get; set; }
    /// <summary>Lines left out of the totals because their material batch still has to be costed.</summary>
    public int LinesToCost { get; set; }
    public List<ProductCostingProductDto> Products { get; set; } = [];
    public List<ProductCostingTopUpDto> TopUps { get; set; } = [];
}

public class ProductCostingProductDto
{
    /// <summary>Empty for old records that did not keep the production batch the material was used for.</summary>
    public Guid? ProductId { get; set; }
    public string ProductName { get; set; }
    public string ProductCode { get; set; }
    /// <summary>The production batches the materials were used for.</summary>
    public List<string> BatchNumbers { get; set; } = [];
    public decimal RawUsd { get; set; }
    public decimal PackagingUsd { get; set; }
    public decimal TotalUsd { get; set; }
    public List<ProductCostingLineDto> Lines { get; set; } = [];
}

/// <summary>One material batch used for the product during the month.</summary>
public class ProductCostingLineDto
{
    public Guid? MaterialBatchId { get; set; }
    public Guid MaterialId { get; set; }
    public string MaterialName { get; set; }
    public string MaterialCode { get; set; }
    public MaterialKind Kind { get; set; }
    public string BatchNumber { get; set; }
    public decimal UsedQuantity { get; set; }
    /// <summary>Leftovers production returned this month.</summary>
    public decimal ReturnedQuantity { get; set; }
    /// <summary>Used less returned. Below zero when only leftovers of an earlier month's use were returned.</summary>
    public decimal Quantity { get; set; }
    public string Unit { get; set; }
    public decimal? UnitCostUsd { get; set; }
    public decimal? TotalUsd { get; set; }
    /// <summary>Why there is no cost; empty when costed.</summary>
    public string NotCosted { get; set; }
    /// <summary>The missing cost can still be entered. False for water and free replacements, which have none.</summary>
    public bool NeedsCost { get; set; }
}

public class ProductCostingTopUpDto
{
    public Guid LandedCostId { get; set; }
    public string InvoiceCode { get; set; }
    public string MaterialName { get; set; }
    public string MaterialCode { get; set; }
    public MaterialKind Kind { get; set; }
    public string BatchNumber { get; set; }
    public decimal UsedQuantity { get; set; }
    public string Unit { get; set; }
    public decimal PerUnitUsd { get; set; }
    public decimal UsedUsd { get; set; }
}
