namespace DOMAIN.Entities.Products;

public class ProductPackingRevision
{
    public Guid Id { get; set; }
    public Guid ProductId { get; set; }
    // Retain the style identity and its history when an unused style is removed.
    public Guid ProductPackingId { get; set; }
    public int RevisionNumber { get; set; }
    public string Name { get; set; }
    public string Description { get; set; }
    public int PackPerShipper { get; set; }
    public Guid? BasePackingUomId { get; set; }
    public string BasePackingUomName { get; set; }
    public string BasePackingUomSymbol { get; set; }
    public decimal BasePackingQuantity { get; set; }
    public decimal ExpectedYield { get; set; }
    public bool IsDefault { get; set; }
    public string UnitRows { get; set; }
    public decimal? UnitsPerPack { get; set; }
    public Guid? ChangedById { get; set; }
    public string ChangedByName { get; set; }
    public DateTime ChangedAt { get; set; }
    public string Reason { get; set; }
}

public record ProductPackingRevisionUnit(Guid UomId, string Name, string Symbol, decimal Quantity, int Order);

public record ProductPackingRevisionDto(
    Guid ProductPackingId,
    int RevisionNumber,
    string Name,
    string Description,
    int PackPerShipper,
    Guid? BasePackingUomId,
    string BasePackingUomName,
    string BasePackingUomSymbol,
    decimal BasePackingQuantity,
    decimal ExpectedYield,
    bool IsDefault,
    IReadOnlyList<ProductPackingRevisionUnit> Units,
    decimal? UnitsPerPack,
    Guid? ChangedById,
    string ChangedByName,
    DateTime ChangedAt,
    string Reason);
