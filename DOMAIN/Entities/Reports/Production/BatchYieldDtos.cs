namespace DOMAIN.Entities.Reports.Production;

public class BatchYieldFilter : ProductionReportFilter
{
    /// <summary>A batch is marked when it gave more than this many percent above or below its expected yield. 2 is the limit of final packing.</summary>
    public decimal Limit { get; set; } = 2;
}

/// <summary>What packed batches gave against what they should have given. Counts are in the base unit of the packing style. See docs/batch-yield-report.md.</summary>
public class BatchYieldReportDto : ProductionReportDto
{
    public decimal Limit { get; set; }
    public BatchYieldTotalsDto Totals { get; set; }
    public List<BatchYieldMonthDto> Months { get; set; } = [];
    public List<BatchYieldProductDto> ByProduct { get; set; } = [];
    public List<BatchYieldRowDto> Rows { get; set; } = [];
}

/// <summary>Numbers of batches and medians only: units of different products are never added up.</summary>
public class BatchYieldTotalsDto
{
    public int Batches { get; set; }
    /// <summary>Batches with both an expected yield and a packed count.</summary>
    public int Compared { get; set; }
    public decimal? MedianYieldPercent { get; set; }
    public decimal? MedianPackingPercent { get; set; }
    public int OutsideLimit { get; set; }
    public int Rejected { get; set; }
    /// <summary>Batches whose loss cannot be split because what came to packing was not weighed, or not kept.</summary>
    public int NotSplit { get; set; }
    public int CountsDisagree { get; set; }
}

public class BatchYieldMonthDto
{
    /// <summary>The first day of the month.</summary>
    public DateOnly Month { get; set; }
    public int Batches { get; set; }
    public int Compared { get; set; }
    public decimal? MedianYieldPercent { get; set; }
    public int OutsideLimit { get; set; }
}

/// <summary>One product in one packing style.</summary>
public class BatchYieldProductDto
{
    public Guid ProductId { get; set; }
    public string ProductCode { get; set; }
    public string ProductName { get; set; }
    public Guid? PackingStyleId { get; set; }
    public string PackingStyle { get; set; }
    public string Unit { get; set; }
    public int Batches { get; set; }
    public int Compared { get; set; }
    /// <summary>Expected and packed of the compared batches only.</summary>
    public decimal? Expected { get; set; }
    public decimal? Packed { get; set; }
    public decimal? Difference { get; set; }
    public decimal? YieldPercent { get; set; }
    public decimal? LowestPercent { get; set; }
    public decimal? HighestPercent { get; set; }
    /// <summary>Compared batches whose bulk was weighed. The two parts below cover only these.</summary>
    public int Split { get; set; }
    public decimal? BeforePacking { get; set; }
    public decimal? InPacking { get; set; }
    public int OutsideLimit { get; set; }
    public int Rejected { get; set; }
    /// <summary>Units packed in batches that were rejected.</summary>
    public decimal RejectedPacked { get; set; }
}

public enum BatchYieldBulk
{
    Weighed = 0,
    /// <summary>Syrup: final packing asks for no received quantity.</summary>
    NotWeighed = 1,
    /// <summary>Recorded before ORYX kept the count that the received bulk should give.</summary>
    NotRecorded = 2,
}

public enum BatchYieldReview
{
    None = 0,
    Waiting = 1,
    Accepted = 2,
    Refused = 3,
}

public class BatchYieldRowDto : ProductionReportBatchDto
{
    public Guid? PackingStyleId { get; set; }
    public string PackingStyle { get; set; }
    public string Unit { get; set; }
    public DateTime PackedAt { get; set; }
    /// <summary>The expected yield of the packing style in force then, half of it for a half batch. Null when the style has none.</summary>
    public decimal? Expected { get; set; }
    public BatchYieldBulk Bulk { get; set; }
    /// <summary>How many units the bulk received for packing should give: its weight ÷ the average fill.</summary>
    public decimal? BulkUnits { get; set; }
    /// <summary>Everything packed, samples included. Null when the record has no count.</summary>
    public decimal? Packed { get; set; }
    public decimal QualitySamples { get; set; }
    public decimal RetainedSamples { get; set; }
    public decimal StabilitySamples { get; set; }
    public decimal? AfterSamples { get; set; }
    /// <summary>Units left after samples that do not fill a pack. Null when the recorded counts disagree or the style cannot say.</summary>
    public decimal? Loose { get; set; }
    public bool CountsDisagree { get; set; }
    /// <summary>Below zero is a loss, above zero a gain. Before packing + in packing = difference.</summary>
    public decimal? BeforePacking { get; set; }
    public decimal? InPacking { get; set; }
    public decimal? Difference { get; set; }
    public decimal? YieldPercent { get; set; }
    public decimal? PackingPercent { get; set; }
    public bool OutsideLimit { get; set; }
    /// <summary>What production wrote about the variance.</summary>
    public string Reason { get; set; }
    public BatchYieldReview Review { get; set; }
    public string ReviewComment { get; set; }
    /// <summary>Quality control rejected the batch.</summary>
    public bool Rejected { get; set; }
}
