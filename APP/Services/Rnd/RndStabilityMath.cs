using DOMAIN.Entities.RndDocuments;
using DOMAIN.Entities.RndStabilityStudies;
using DOMAIN.Entities.RndTestRequests;

namespace APP.Services.Rnd;

/// <summary>Significant change and trend, as ICH Q1 describes them. Support for a decision, never the decision itself.</summary>
internal static class RndStabilityMath
{
    /// <summary>The furthest month the trend line is followed to.</summary>
    internal const int Horizon = 60;

    /// <summary>Student's t for 95% one-sided, by degrees of freedom from 1.</summary>
    private static readonly double[] OneSided =
    [
        6.3138, 2.9200, 2.3534, 2.1318, 2.0150, 1.9432, 1.8946, 1.8595, 1.8331, 1.8125, 1.7959, 1.7823, 1.7709, 1.7613, 1.7531,
        1.7459, 1.7396, 1.7341, 1.7291, 1.7247, 1.7207, 1.7171, 1.7139, 1.7109, 1.7081, 1.7056, 1.7033, 1.7011, 1.6991, 1.6973,
    ];

    /// <summary>The same for 95% two-sided, used when a test has both a lower and an upper limit.</summary>
    private static readonly double[] TwoSided =
    [
        12.7062, 4.3027, 3.1824, 2.7764, 2.5706, 2.4469, 2.3646, 2.3060, 2.2622, 2.2281, 2.2010, 2.1788, 2.1604, 2.1448, 2.1314,
        2.1199, 2.1098, 2.1009, 2.0930, 2.0860, 2.0796, 2.0739, 2.0687, 2.0639, 2.0595, 2.0555, 2.0518, 2.0484, 2.0452, 2.0423,
    ];

    internal static RndStabilityTrendDto Trend(IReadOnlyList<(int Month, decimal Value)> points, decimal? lower, decimal? upper)
    {
        if (points.Count < 3 || points.Select(item => item.Month).Distinct().Count() < 2) return null;
        var x = points.Select(item => (double)item.Month).ToArray();
        var y = points.Select(item => (double)item.Value).ToArray();
        var (n, meanX, meanY) = (points.Count, x.Average(), y.Average());
        var spread = x.Sum(value => (value - meanX) * (value - meanX));
        var slope = x.Zip(y, (a, b) => (a - meanX) * (b - meanY)).Sum() / spread;
        var intercept = meanY - slope * meanX;
        var residual = Math.Sqrt(x.Zip(y, (a, b) => Math.Pow(b - intercept - slope * a, 2)).Sum() / (n - 2));
        var t = (lower.HasValue && upper.HasValue ? TwoSided : OneSided)[Math.Min(n - 2, OneSided.Length) - 1];

        bool Inside(int month)
        {
            var mean = intercept + slope * month;
            var bound = t * residual * Math.Sqrt(1.0 / n + (month - meanX) * (month - meanX) / spread);
            return !(lower.HasValue && mean - bound < (double)lower.Value) && !(upper.HasValue && mean + bound > (double)upper.Value);
        }
        int? supported = null;
        if (lower.HasValue || upper.HasValue)
            supported = Math.Max(0, Enumerable.Range(0, Horizon + 1).TakeWhile(Inside).Count() - 1);
        return new RndStabilityTrendDto { SlopePerMonth = Round(slope), Intercept = Round(intercept), SupportedMonths = supported };
    }

    private static decimal Round(double value) => Math.Round((decimal)value, 6);

    /// <summary>
    /// Follows every test at every condition. Only results QC has decided are used. Month 0 is tested once and is the first
    /// point of every condition.
    /// </summary>
    internal static List<RndStabilitySeriesDto> Series(RndStabilityProtocolContent protocol, IReadOnlyList<RndStabilityPullPoint> pulls)
    {
        var rows = new List<RndStabilitySeriesDto>();
        foreach (var condition in protocol.Conditions)
            for (var index = 0; index < protocol.Tests.Count; index++)
            {
                var plan = protocol.Tests[index];
                var points = pulls.Where(item => (item.TimePointMonths == 0 || item.ConditionKey == condition.Key)
                        && item.RndTestRequest?.Status is RndTestRequestStatus.Released or RndTestRequestStatus.ReleasedForDevelopment or RndTestRequestStatus.Rejected)
                    .OrderBy(item => item.TimePointMonths)
                    .Select(item => (item.TimePointMonths, Result: item.RndTestRequest.Tests.SingleOrDefault(test => test.Number == index + 1) is { } test ? RndTestRequestService.Current(test) : null))
                    .Where(item => item.Result is not null).ToList();
                var first = points.FirstOrDefault(item => item.TimePointMonths == 0).Result?.Value;
                var row = new RndStabilitySeriesDto
                {
                    ConditionKey = condition.Key, TestKey = plan.Key, TestName = plan.Test.Name, Unit = plan.Test.Unit, LowerLimit = plan.Test.LowerLimit, UpperLimit = plan.Test.UpperLimit,
                    Points = points.Select(item => new RndStabilityPointDto
                    {
                        Months = item.TimePointMonths, Value = item.Result.Value, Observation = item.Result.Observation, Passed = item.Result.Passed,
                        ChangePercent = item.TimePointMonths > 0 && first is { } start && start != 0 && item.Result.Value is { } value ? Math.Round((value - start) / Math.Abs(start) * 100, 4) : null,
                    }).ToList(),
                    Trend = Trend(points.Where(item => item.Result.Value.HasValue).Select(item => (item.TimePointMonths, item.Result.Value.Value)).ToList(), plan.Test.LowerLimit, plan.Test.UpperLimit),
                };
                var failed = row.Points.FirstOrDefault(item => item.Passed == false);
                var moved = row.Points.FirstOrDefault(item => plan.SignificantChangePercent is { } most && item.ChangePercent is { } change && Math.Abs(change) >= most);
                (row.SignificantChange, row.SignificantChangeReason) = failed is not null ? (true, $"Outside its limit at month {failed.Months}.")
                    : moved is not null ? (true, $"Changed by {Math.Abs(moved.ChangePercent.Value):0.##}% at month {moved.Months}. {RndStageRules.Number(plan.SignificantChangePercent.Value)}% or more is significant.")
                    : (false, null);
                rows.Add(row);
            }
        return rows;
    }
}
