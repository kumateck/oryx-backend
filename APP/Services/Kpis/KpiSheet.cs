using DOMAIN.Entities.Reports.Kpis;
using SHARED;

namespace APP.Services.Kpis;

/// <summary>What a KPI is: its words, formula and source stay the same whatever the period.</summary>
internal sealed record KpiDefinition(string Code, string Group, string Name, KpiUnit Unit, KpiBetter Better, string TopLabel, string BottomLabel, string Formula, string Standard);

/// <summary>One figure of one period, with what it was worked out from.</summary>
internal sealed record KpiFigure(decimal? Value, decimal? Top = null, decimal? Bottom = null, string Missing = null, string Note = null)
{
    internal const string Nothing = "Nothing to measure in this period.";

    internal static KpiFigure None(string why, string note = null) => new(null, Missing: why, Note: note);
    internal static KpiFigure Of(decimal value, string note = null) => new(value, Note: note);

    /// <summary>A share in percent. Nothing to divide by gives no value, never 0% or 100%.</summary>
    internal static KpiFigure Share(decimal top, decimal bottom, string note = null, string missing = Nothing) => Ratio(top, bottom, 100, 1, note, missing);

    internal static KpiFigure Ratio(decimal top, decimal bottom, decimal times = 1, int decimals = 2, string note = null, string missing = Nothing) =>
        bottom > 0 ? new(Math.Round(top / bottom * times, decimals, MidpointRounding.AwayFromZero), top, bottom, Note: note) : new(null, top, bottom, missing, note);

    internal static decimal? Median(IEnumerable<decimal> values)
    {
        var sorted = values.Order().ToList();
        if (sorted.Count == 0) return null;
        var middle = sorted.Count / 2;
        return sorted.Count % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2;
    }
}

/// <summary>Whole months, with the same number of months to compare with.</summary>
internal sealed record KpiPeriod(DateOnly From, DateOnly To)
{
    /// <summary>The period as moments: from the first, up to but not including the second.</summary>
    internal DateTime Start => From.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
    internal DateTime End => To.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
    internal int Days => To.DayNumber - From.DayNumber + 1;
    /// <summary>The day the state of things is read on: the last day, or today while the period still runs.</summary>
    internal DateOnly AsOf { get { var today = DateOnly.FromDateTime(DateTime.UtcNow); return To < today ? To : today; } }

    internal static Result<(KpiPeriod Now, KpiPeriod Then)> Read(KpiQuery query)
    {
        if (query.Months is not (1 or 3 or 6 or 12)) return Error.Validation("Kpi.Months", "Choose 1, 3, 6 or 12 months.");
        if (query.Year is < 2001 or > 2100 || query.Month is < 1 or > 12 || new DateTime(query.Year, query.Month, 1, 0, 0, 0, DateTimeKind.Utc) > DateTime.UtcNow)
            return Error.Validation("Kpi.Month", "Choose a last month up to the current one.");
        if (!Enum.IsDefined(query.Comparison)) return Error.Validation("Kpi.Comparison", "Choose what to compare with from the list.");
        var next = new DateOnly(query.Year, query.Month, 1).AddMonths(1);
        KpiPeriod Ending(DateOnly end) => new(end.AddMonths(-query.Months), end.AddDays(-1));
        return (Ending(next), Ending(next.AddMonths(query.Comparison == KpiComparison.YearBefore ? -12 : -query.Months)));
    }
}

internal static class KpiSheet
{
    internal static KpiReportDto Report(KpiPeriod now, KpiPeriod then, string scope) => new()
    {
        From = now.From, To = now.To, CompareFrom = then.From, CompareTo = then.To, GeneratedAt = DateTime.UtcNow, Scope = scope,
    };

    /// <summary>The definitions in their order and groups, filled with the figures of both periods.</summary>
    internal static List<KpiGroupDto> Groups(IEnumerable<KpiDefinition> definitions, IReadOnlyDictionary<string, KpiFigure> now, IReadOnlyDictionary<string, KpiFigure> then) =>
        definitions.GroupBy(item => item.Group).Select(group => new KpiGroupDto
        {
            Name = group.Key,
            Kpis = group.Select(item =>
            {
                var figure = now[item.Code];
                return new KpiDto
                {
                    Code = item.Code, Name = item.Name, Unit = item.Unit, Better = item.Better, Formula = item.Formula, Standard = item.Standard,
                    Value = figure.Value, Previous = then.GetValueOrDefault(item.Code)?.Value, Missing = figure.Missing, Note = figure.Note,
                    TopLabel = item.TopLabel, Top = item.TopLabel is null ? null : figure.Top, BottomLabel = item.BottomLabel, Bottom = item.BottomLabel is null ? null : figure.Bottom,
                };
            }).ToList(),
        }).ToList();
}
