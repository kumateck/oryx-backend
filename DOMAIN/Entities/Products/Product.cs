using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.BillOfMaterials;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.Products.Equipments;
using DOMAIN.Entities.Routes;
using Microsoft.EntityFrameworkCore;

namespace DOMAIN.Entities.Products;

public class Product : BaseEntity, IVerifiable
{
    [StringLength(255)]
    public string Code { get; set; }

    [StringLength(99)]
    public string BatchStem { get; set; }

    [StringLength(255)]
    public string Name { get; set; }

    [StringLength(255)]
    public string GenericName { get; set; }

    [StringLength(255)]
    public string StorageCondition { get; set; }

    [StringLength(255)]
    public string PackageStyle { get; set; }

    [StringLength(255)]
    public string FilledWeight { get; set; }

    [StringLength(255)]
    public string ShelfLife { get; set; }

    [StringLength(255)]
    public string ActionUse { get; set; }

    [StringLength(255)]
    public string Description { get; set; }

    [StringLength(255)]
    public string FdaRegistrationNumber { get; set; }

    [StringLength(255)]
    public string MasterFormulaNumber { get; set; }

    [StringLength(1000000)]
    public string PrimaryPackDescription { get; set; }

    [StringLength(1000000)]
    public string SecondaryPackDescription { get; set; }

    [StringLength(1000000)]
    public string TertiaryPackDescription { get; set; }

    [StringLength(1000000)]
    public string LabelClaim { get; set; }
    public Guid? CategoryId { get; set; }
    public ProductCategory Category { get; set; }
    public decimal BaseQuantity { get; set; }
    public Guid? BaseUomId { get; set; }
    public UnitOfMeasure BaseUoM { get; set; }
    public Guid? EquipmentId { get; set; }
    public Equipment Equipment { get; set; }
    public Guid? DepartmentId { get; set; }
    public Department Department { get; set; }
    public decimal FullBatchSize { get; set; }
    public List<FinishedProduct> FinishedProducts { get; set; } = [];
    public List<ProductBillOfMaterial> BillOfMaterials { get; set; } = [];
    public List<ProductPackage> Packages { get; set; } = [];
    public List<Route> Routes { get; set; } = [];
    public decimal Price => Prices.OrderByDescending(p => p.Date).FirstOrDefault()?.Price ?? 0;
    public string PriceUoM => Prices.OrderByDescending(p => p.Date).FirstOrDefault()?.PriceUoM;

    /// <summary>The currency the current list price is in; null only on rows saved before currencies were recorded.</summary>
    public Guid? PriceCurrencyId => Prices.OrderByDescending(p => p.Date).FirstOrDefault()?.CurrencyId;
    public Division Division { get; set; }
    public List<ProductPrices> Prices { get; set; } = [];
    public List<ProductPacking> Packings { get; set; } = [];
    public bool IsVerified { get; set; }
    public DateTime? VerifiedAt { get; set; }
    public Guid? VerifiedById { get; set; }

    [StringLength(1000)]
    public string DocumentNumber { get; set; }
    public int RevisionNumber { get; set; }
}

[Owned]
public class ProductPrices
{
    public decimal Price { get; set; }
    public string PriceUoM { get; set; }
    public DateTime Date { get; set; }

    /// <summary>The currency this list price is in. Prices are never converted between currencies.</summary>
    public Guid? CurrencyId { get; set; }
}

public class ProductPacking : BaseEntity
{
    public Guid ProductId { get; set; }
    public Product Product { get; set; }

    [StringLength(10000)]
    public string Name { get; set; }

    [StringLength(10000)]
    public string Description { get; set; }
    public int PackPerShipper { get; set; }
    public Guid? BasePackingUomId { get; set; }
    public UnitOfMeasure BasePackingUoM { get; set; }
    public decimal BasePackingQuantity { get; set; }
    public decimal ExpectedYield { get; set; }
    public bool IsDefault { get; set; }
    public int CurrentRevisionNumber { get; set; } = 1;
    public List<ProductPackingList> PackingLists { get; set; } = [];
}

[Owned]
public class ProductPackingList
{
    public Guid UomId { get; set; }
    public UnitOfMeasure Uom { get; set; }
    public decimal Quantity { get; set; }
    public int Order { get; set; }
}

public enum Division
{
    BetaLactam = 0,
    NonBetaLactam = 1,
}

public class ProductCategory : BaseEntity
{
    [StringLength(255)]
    public string Name { get; set; }

    [StringLength(1000)]
    public string Description { get; set; }
}

public class ProductBillOfMaterial : BaseEntity
{
    public Guid ProductId { get; set; }
    public Product Product { get; set; } // The final product this BOM is for
    public Guid BillOfMaterialId { get; set; }
    public BillOfMaterial BillOfMaterial { get; set; }
    public decimal Quantity { get; set; } // Quantity of the component needed
    public int Version { get; set; } // Version of the BOM
    public DateTime EffectiveDate { get; set; }
    public bool IsActive { get; set; } = true;
}

public class ProductBatch : BaseEntity
{
    public Guid ProductId { get; set; }
    public Product Product { get; set; }
    public DateTime DateReceived { get; set; }
    public DateTime? DateApproved { get; set; }
    public DateTime? DateRejected { get; set; }
    public DateTime? ExpiryDate { get; set; }
    public DateTime? ManufacturingDate { get; set; }
    public DateTime? RetestDate { get; set; }
}
