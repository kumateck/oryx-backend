namespace DOMAIN.Entities.Reports.Production;

/// <summary>Batches planned to end in the period, what they were to give and what was packed. See docs/planned-output-report.md.</summary>
public class PlannedOutputReportDto : ProductionReportDto
{
    /// <summary>The day "late" is counted to.</summary>
    public DateOnly AsOf { get; set; }
    public PlannedOutputTotalsDto Totals { get; set; }
    public List<PlannedOutputProductDto> ByProduct { get; set; } = [];
    public List<PlannedOutputRowDto> Rows { get; set; } = [];
}

public enum PlannedOutputState
{
    PackedOnTime = 0,
    PackedLate = 1,
    /// <summary>Not packed, and its planned end has passed.</summary>
    Overdue = 2,
    /// <summary>Not packed, and its planned end has not passed.</summary>
    NotDue = 3,
    Cancelled = 4,
}

/// <summary>Numbers of batches only: units of different products are never added up.</summary>
public class PlannedOutputTotalsDto
{
    public int Batches { get; set; }
    public int PackedOnTime { get; set; }
    public int PackedLate { get; set; }
    public int Overdue { get; set; }
    /// <summary>Overdue batches that were not started at all.</summary>
    public int OverdueNotStarted { get; set; }
    public int NotDue { get; set; }
    public int Cancelled { get; set; }
    /// <summary>Packed on time ÷ batches packed or overdue. Cancelled batches and batches not due yet are left out.</summary>
    public decimal? OnTimePercent { get; set; }
    public decimal? MedianDaysLate { get; set; }
    public int NoPlannedQuantity { get; set; }
}

/// <summary>
/// One product in one packing style. Planned = made + overdue + not due + cancelled + yield below plan. Batches without a planned or a packed
/// quantity are in the counts but in no quantity.
/// </summary>
public class PlannedOutputProductDto
{
    public Guid ProductId { get; set; }
    public string ProductCode { get; set; }
    public string ProductName { get; set; }
    public Guid? PackingStyleId { get; set; }
    public string PackingStyle { get; set; }
    public string Unit { get; set; }
    public int Batches { get; set; }
    public int Packed { get; set; }
    public int Overdue { get; set; }
    public int NotDue { get; set; }
    public int Cancelled { get; set; }
    /// <summary>Batches in no quantity below.</summary>
    public int NotCounted { get; set; }
    public decimal? Planned { get; set; }
    public decimal? Made { get; set; }
    public decimal? MissingOverdue { get; set; }
    public decimal? StillToCome { get; set; }
    public decimal? MissingCancelled { get; set; }
    /// <summary>Planned less made of the packed batches. Below zero when they gave more than planned.</summary>
    public decimal? BelowPlan { get; set; }
    /// <summary>Made ÷ planned, without the batches that are not due yet.</summary>
    public decimal? OutputPercent { get; set; }
}

public class PlannedOutputRowDto : ProductionReportBatchDto
{
    public string ScheduleCode { get; set; }
    public Guid? PackingStyleId { get; set; }
    public string PackingStyle { get; set; }
    public string Unit { get; set; }
    public DateTime PlannedStart { get; set; }
    public DateTime PlannedEnd { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? PackedAt { get; set; }
    public PlannedOutputState State { get; set; }
    /// <summary>Days from the planned end to packing, or to today when it is overdue. Below zero is early. Null when not due or cancelled.</summary>
    public int? DaysLate { get; set; }
    public decimal? Planned { get; set; }
    /// <summary>Everything packed, samples included. Null when not packed.</summary>
    public decimal? Made { get; set; }
    public string CancelReason { get; set; }
}
