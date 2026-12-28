using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.Products.Production;

namespace DOMAIN.Entities.ProductionSchedules.Packing;

public class CreateFinalPacking
{
    public Guid ProductionScheduleProductId { get; set; }
    public Guid? ProductionActivityStepId { get; set; }

    /// <summary>Why the person signs although they are off shift or not trained. Only asked for while the step check warns.</summary>
    public string SigningReason { get; set; }
    public List<CreateFinalPackingMaterial> Materials { get; set; } = [];
    public decimal NumberOfBottlesPerShipper { get; set; }
    public decimal NUmberOfFullShipperPacked { get; set; }
    public decimal LeftOver { get; set; }
    public decimal BatchSize { get; set; }
    public decimal AverageVolumeFilledPerBottle { get; set; }
    public Guid? ProductPackingId { get; set; }
    public decimal TotalQuantityPacked { get; set; }
    public decimal QualityControlAnalyticalSample { get; set; }
    public decimal RetainedSamples { get; set; }
    public decimal StabilitySamples { get; set; }
    public decimal TotalNumberOfBottles { get; set; }
    public decimal YieldTotalQuantityPacked { get; set; }
    public decimal TotalGainOrLoss { get; set; }
    public decimal TotalWeightReceived { get; set; }

    /// <summary>Send both measurements with their selected unit symbols. Older clients send kg and mg in the numeric fields.</summary>
    public MeasuredQuantity ReceivedWeight { get; set; }
    public MeasuredQuantity AverageFillWeight { get; set; }

    [StringLength(10000000, ErrorMessage = "Description must be less than 10000000 characters.")]
    public string PercentageVarianceDescription { get; set; }
}

public class CreateFinalPackingMaterial
{
    public Guid MaterialId { get; set; }
    public decimal ReceivedQuantity { get; set; }
    public decimal SubsequentDeliveredQuantity { get; set; }
    public decimal TotalReceivedQuantity { get; set; }
    public decimal PackedQuantity { get; set; }
    public decimal ReturnedQuantity { get; set; }
    public decimal RejectedQuantity { get; set; }
    public decimal SampledQuantity { get; set; }
    public decimal TotalAccountedForQuantity { get; set; }
    public decimal PercentageLoss { get; set; }

    [StringLength(10000000, ErrorMessage = "Description must be less than 10000000 characters.")]
    public string PercentageVarianceDescription { get; set; }
}

public class FinalPacking : BaseEntity
{
    public Guid ProductionScheduleProductId { get; set; }
    public ProductionScheduleProduct ProductionScheduleProduct { get; set; }
    public Guid? ProductionActivityStepId { get; set; }
    public ProductionActivityStep ProductionActivityStep { get; set; }
    public List<FinalPackingMaterial> Materials { get; set; } = [];
    public decimal NumberOfBottlesPerShipper { get; set; }
    public decimal NUmberOfFullShipperPacked { get; set; }
    public decimal LeftOver { get; set; }
    public decimal BatchSize { get; set; }
    public decimal AverageVolumeFilledPerBottle { get; set; }
    public Guid? ProductPackingId { get; set; }
    public ProductPacking ProductPacking { get; set; }
    public decimal ExpectedYield { get; set; }
    public decimal TotalQuantityPacked { get; set; }
    public decimal QualityControlAnalyticalSample { get; set; }
    public decimal RetainedSamples { get; set; }
    public decimal StabilitySamples { get; set; }
    public decimal TotalNumberOfBottles { get; set; }
    public decimal YieldTotalQuantityPacked { get; set; }
    public decimal TotalGainOrLoss { get; set; }
    public decimal TotalWeightReceived { get; set; }

    [StringLength(100000)]
    public string Comment { get; set; }

    [StringLength(10000000)]
    public string PercentageVarianceDescription { get; set; }
}

public class FinalPackingMaterial : BaseEntity
{
    public Guid FinalPackingId { get; set; }
    public FinalPacking FinalPacking { get; set; }
    public Guid MaterialId { get; set; }
    public Material Material { get; set; }
    public decimal ReceivedQuantity { get; set; }
    public decimal SubsequentDeliveredQuantity { get; set; }
    public decimal TotalReceivedQuantity { get; set; }
    public decimal PackedQuantity { get; set; }
    public decimal ReturnedQuantity { get; set; }
    public decimal RejectedQuantity { get; set; }
    public decimal SampledQuantity { get; set; }
    public decimal TotalAccountedForQuantity { get; set; }
    public decimal PercentageLoss { get; set; }

    [StringLength(10000000)]
    public string PercentageVarianceDescription { get; set; }
}

public class FinalPackingDto : BaseDto
{
    public ProductionScheduleProductDto ProductionScheduleProduct { get; set; }
    public List<FinalPackingMaterialDto> Materials { get; set; } = [];
    public decimal NumberOfBottlesPerShipper { get; set; }
    public decimal NUmberOfFullShipperPacked { get; set; }
    public decimal LeftOver { get; set; }
    public decimal BatchSize { get; set; }
    public decimal AverageVolumeFilledPerBottle { get; set; }
    public ProductPackingDto ProductPacking { get; set; }
    public decimal ExpectedYield { get; set; }
    public decimal TotalQuantityPacked { get; set; }
    public decimal QualityControlAnalyticalSample { get; set; }
    public decimal RetainedSamples { get; set; }
    public decimal StabilitySamples { get; set; }
    public decimal TotalNumberOfBottles { get; set; }
    public decimal YieldTotalQuantityPacked { get; set; }
    public decimal TotalGainOrLoss { get; set; }
    public decimal TotalWeightReceived { get; set; }
    public string Comment { get; set; }
    public string PercentageVarianceDescription { get; set; }
}

public class FinalPackingMaterialDto : BaseDto
{
    public MaterialDto Material { get; set; }
    public decimal ReceivedQuantity { get; set; }
    public decimal SubsequentDeliveredQuantity { get; set; }
    public decimal TotalReceivedQuantity { get; set; }
    public decimal PackedQuantity { get; set; }
    public decimal ReturnedQuantity { get; set; }
    public decimal RejectedQuantity { get; set; }
    public decimal SampledQuantity { get; set; }
    public decimal TotalAccountedForQuantity { get; set; }
    public decimal PercentageLoss { get; set; }
    public string PercentageVarianceDescription { get; set; }
}
