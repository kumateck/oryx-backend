namespace DOMAIN.Entities.Reports.Production;

/// <summary>How long finished batches took, step by step, and which batches stand still now. Calendar time in hours. See docs/batch-time-report.md.</summary>
public class BatchTimeReportDto : ProductionReportDto
{
    public BatchTimeTotalsDto Totals { get; set; }
    public List<BatchTimeStepTotalDto> ByOperation { get; set; } = [];
    public List<BatchTimeRowDto> Rows { get; set; } = [];
    /// <summary>Batches in production at the moment of the report, whatever the period.</summary>
    public List<BatchTimeOpenDto> Open { get; set; } = [];
}

public class BatchTimeTotalsDto
{
    public int Batches { get; set; }
    public decimal? MedianHours { get; set; }
    /// <summary>The three parts of all time together. They add up to 100, apart from rounding.</summary>
    public decimal? WaitingPercent { get; set; }
    public decimal? RunningPercent { get; set; }
    public decimal? NotSplitPercent { get; set; }
    /// <summary>Batches with a step whose start or end was not recorded.</summary>
    public int Incomplete { get; set; }
    public int Open { get; set; }
}

/// <summary>One operation over all finished batches.</summary>
public class BatchTimeStepTotalDto
{
    public Guid OperationId { get; set; }
    public string Operation { get; set; }
    public int Steps { get; set; }
    /// <summary>Steps with a recorded start and end. The medians and sums of waiting and running come from these.</summary>
    public int Split { get; set; }
    public decimal? MedianWaitingHours { get; set; }
    public decimal? LongestWaitingHours { get; set; }
    public decimal? MedianRunningHours { get; set; }
    public decimal WaitingHours { get; set; }
    public decimal RunningHours { get; set; }
    public decimal NotSplitHours { get; set; }
    /// <summary>The part of all waiting that came before this operation.</summary>
    public decimal? ShareOfWaitingPercent { get; set; }
}

public enum BatchTimeRecord
{
    Complete = 0,
    NoStart = 1,
    NoEnd = 2,
}

public class BatchTimeStepDto
{
    public int Order { get; set; }
    public Guid OperationId { get; set; }
    public string Operation { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public BatchTimeRecord Record { get; set; }
    /// <summary>From the end of what came before to the start of this step.</summary>
    public decimal? WaitingHours { get; set; }
    /// <summary>From its start to its end, without time that an earlier step already covers.</summary>
    public decimal? RunningHours { get; set; }
    /// <summary>Waiting and running together, when the start was not recorded or the step before has no end.</summary>
    public decimal? NotSplitHours { get; set; }
}

public class BatchTimeRowDto : ProductionReportBatchDto
{
    public DateTime StartedAt { get; set; }
    public DateTime CompletedAt { get; set; }
    /// <summary>Waiting + running + not split.</summary>
    public decimal Hours { get; set; }
    public decimal WaitingHours { get; set; }
    public decimal RunningHours { get; set; }
    public decimal NotSplitHours { get; set; }
    public string LongestWaitBefore { get; set; }
    public decimal? LongestWaitHours { get; set; }
    public List<BatchTimeStepDto> Steps { get; set; } = [];
}

public class BatchTimeOpenDto : ProductionReportBatchDto
{
    public DateTime StartedAt { get; set; }
    public int Step { get; set; }
    public int Steps { get; set; }
    public string Operation { get; set; }
    /// <summary>The step was started and is not finished. Otherwise the batch waits for it to start.</summary>
    public bool Running { get; set; }
    /// <summary>Since when: the start of the step, or the end of what came before it.</summary>
    public DateTime Since { get; set; }
    public decimal HoursInStep { get; set; }
    public decimal HoursInProduction { get; set; }
}
