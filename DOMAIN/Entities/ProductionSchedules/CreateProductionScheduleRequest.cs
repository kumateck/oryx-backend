using System.ComponentModel.DataAnnotations;

namespace DOMAIN.Entities.ProductionSchedules;

public class CreateProductionScheduleRequest
{
    [StringLength(100)] public string Code { get; set; }
    public DateTime ScheduledStartTime { get; set; }
    public DateTime ScheduledEndTime { get; set; }
    public List<CreateProductionScheduleProduct> Products { get; set; } = [];
    [StringLength(1000)] public string Remarks { get; set; }
}

public class CreateProductionScheduleItemRequest
{
    public Guid MaterialId { get; set; }
    public Guid? UomId { get; set; }
    public decimal Quantity { get; set; }
}

public class CreateProductionScheduleProduct
{
    public Guid ProductId { get; set; }
    public Guid? MarketTypeId { get; set; }
    public decimal Quantity { get; set; }
    public BatchSize BatchSize { get; set; }
    public Guid? ProductPackingId { get; set; }
}

public class AddProductsToScheduleRequest
{
    public List<CreateProductionScheduleProduct> Products { get; set; } = [];
}
/// <summary>Packs wanted of products, for working out how many batches a schedule needs.</summary>
public class ScheduleBatchPlanRequest
{
    public List<ScheduleBatchPlanLineRequest> Lines { get; set; } = [];
}

public class ScheduleBatchPlanLineRequest
{
    public Guid ProductId { get; set; }
    public Guid ProductPackingId { get; set; }
    /// <summary>Packs wanted, in the packing style's packs (as orders count them).</summary>
    public decimal Packs { get; set; }
}

/// <summary>How many full batches give at least the packs wanted, or why that cannot be worked out.</summary>
public class ScheduleBatchPlanLineDto
{
    public Guid ProductId { get; set; }
    public Guid ProductPackingId { get; set; }
    public decimal Packs { get; set; }
    /// <summary>Base units (tablets, bottles…) in one pack.</summary>
    public decimal? UnitsPerPack { get; set; }
    /// <summary>Base units one full batch is expected to yield in this packing style.</summary>
    public decimal? ExpectedYieldPerBatch { get; set; }
    /// <summary>Full batches; may be 0 when a half batch alone is enough.</summary>
    public int? FullBatches { get; set; }
    /// <summary>A half batch is suggested after the full ones, because what is left needs half a batch or less.</summary>
    public bool HalfBatch { get; set; }
    /// <summary>Whole packs the suggested batches are expected to give; at least the packs wanted.</summary>
    public decimal? ExpectedPacks { get; set; }
    /// <summary>Why the batches could not be worked out; empty when they could.</summary>
    public string Problem { get; set; }
}
