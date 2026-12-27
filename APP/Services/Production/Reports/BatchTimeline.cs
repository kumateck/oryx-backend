using DOMAIN.Entities.Reports.Production;

namespace APP.Services.Production.Reports;

/// <summary>Splits the time of one batch into waiting and running, step by step. The parts add up to the time from its start to its last recorded end.</summary>
public static class BatchTimeline
{
    public static decimal Hours(TimeSpan time) => Math.Round((decimal)time.Ticks / TimeSpan.TicksPerHour, 4, MidpointRounding.AwayFromZero);

    /// <summary>Fills the hours of each step. <paramref name="steps"/> are in the order of the procedure.</summary>
    /// <returns>When the last step ended, or the start when no step has an end.</returns>
    public static DateTime Split(DateTime started, IReadOnlyList<BatchTimeStepDto> steps)
    {
        var reached = started;
        var gap = false;
        foreach (var step in steps)
        {
            if (step.CompletedAt is not { } end)
            {
                // Its time cannot be told from the wait of the step after it.
                step.Record = BatchTimeRecord.NoEnd;
                gap = true;
                continue;
            }
            // A start after the end belongs to a step that was opened again; it says nothing about when the work began.
            var start = step.StartedAt is { } at && at <= end ? at : (DateTime?)null;
            step.Record = start is null ? BatchTimeRecord.NoStart : BatchTimeRecord.Complete;
            // Steps may overlap. Time already counted is not counted again.
            var until = end > reached ? end : reached;
            if (start is null || gap) step.NotSplitHours = Hours(until - reached);
            else
            {
                var from = start.Value < reached ? reached : start.Value;
                step.WaitingHours = Hours((from > until ? until : from) - reached);
                step.RunningHours = Hours(until - (from > until ? until : from));
            }
            reached = until;
            gap = false;
        }
        return reached;
    }
}
