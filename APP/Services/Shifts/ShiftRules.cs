using System.Globalization;
using APP.Utils;
using DOMAIN.Entities.ShiftAssignments;
using DOMAIN.Entities.ShiftTypes;

namespace APP.Services.Shifts;

/// <summary>One shift on one day. An overnight shift belongs to the day it starts.</summary>
public sealed record RosteredShift(DateTime Date, TimeOnly StartTime, TimeOnly EndTime, int UnpaidBreakMinutes = 0)
{
    public DateTime Starts { get; } = Date.Date + StartTime.ToTimeSpan();
    public TimeSpan Length { get; } = ShiftTimeHelper.Duration(StartTime, EndTime);
    public DateTime Ends => Starts + Length;
    /// <summary>Counts towards the hour limits. Rest is still measured from when the shift ends.</summary>
    public double WorkedHours => Length.TotalHours - UnpaidBreakMinutes / 60d;

    public static RosteredShift On(DateTime date, ShiftType type) => new(date.Date, type.StartTime, type.EndTime, type.UnpaidBreakMinutes);
}

/// <summary>
/// The limits every roster change must meet, whichever screen or file it comes from. The planned shifts are judged
/// together with the saved ones, so a long batch cannot pass one day at a time.
/// </summary>
public static class ShiftRules
{
    private static readonly TimeSpan Week = TimeSpan.FromDays(7);

    /// <summary>Why the planned shifts cannot be added for one person, or null when they can.</summary>
    public static string Problem(
        IReadOnlyCollection<RosteredShift> saved,
        IReadOnlyCollection<RosteredShift> planned,
        IReadOnlyCollection<WorkingHoursPolicy> policies)
    {
        var all = saved.Select(shift => (Shift: shift, Planned: false))
            .Concat(planned.Select(shift => (Shift: shift, Planned: true)))
            .OrderBy(item => item.Shift.Starts)
            .ToList();

        // A shift lasts 24 hours at most, so only the days either side can clash.
        var byDay = all.ToLookup(item => item.Shift.Date, item => item.Shift);
        foreach (var shift in all.Where(item => item.Planned).Select(item => item.Shift))
        {
            for (var offset = -1; offset <= 1; offset++)
            {
                var clash = byDay[shift.Date.AddDays(offset)].FirstOrDefault(other =>
                    !ReferenceEquals(other, shift) && other.Starts < shift.Ends && shift.Starts < other.Ends);
                if (clash is not null)
                    return $"Already on a shift at that time on {Day(shift.Date)}.";
            }
        }

        var hoursByWeek = all.GroupBy(item => WeekStart(item.Shift.Date))
            .ToDictionary(group => group.Key, group => group.Sum(item => item.Shift.WorkedHours));
        var stretches = new Dictionary<TimeSpan, List<(DateTime From, DateTime To)>>();

        for (var index = 0; index < all.Count; index++)
        {
            if (!all[index].Planned) continue;
            var shift = all[index].Shift;
            var policy = PolicyOn(policies, shift.Date);
            if (policy is null) continue;

            var dayHours = byDay[shift.Date].Sum(item => item.WorkedHours);
            if (dayHours > (double)policy.MaxHoursPerDay)
                return $"{Hours(dayHours)} hours on {Day(shift.Date)} is over the daily limit of {Hours(policy.MaxHoursPerDay)}.";

            if (OverWeeklyLimit(hoursByWeek, WeekStart(shift.Date), policy) is { } over) return over;

            var dailyRest = TimeSpan.FromHours((double)policy.MinDailyRestHours);
            if ((index > 0 && shift.Starts - all[index - 1].Shift.Ends < dailyRest)
                || (index < all.Count - 1 && all[index + 1].Shift.Starts - shift.Ends < dailyRest))
                return $"Less than {Hours(policy.MinDailyRestHours)} hours' rest before or after the shift on {Day(shift.Date)}.";

            var weeklyRest = TimeSpan.FromHours((double)policy.MinWeeklyRestHours);
            if (weeklyRest <= TimeSpan.Zero) continue;
            if (!stretches.TryGetValue(weeklyRest, out var runs))
                stretches[weeklyRest] = runs = Stretches(all.Select(item => item.Shift), weeklyRest);
            var run = runs.First(item => item.From <= shift.Starts && item.To >= shift.Ends);
            if (run.To - run.From + weeklyRest > Week)
                return $"No {Hours(policy.MinWeeklyRestHours)}-hour rest within seven days of {Day(run.From)}.";
        }

        return null;
    }

    /// <summary>
    /// Every stretch of weeks the policy averages over must meet the limit, not only fixed four-week blocks, so a heavy
    /// end of one block cannot run into a heavy start of the next.
    /// </summary>
    private static string OverWeeklyLimit(Dictionary<DateTime, double> hoursByWeek, DateTime week, WorkingHoursPolicy policy)
    {
        var weeks = Math.Max(1, policy.AveragingWeeks);
        for (var back = weeks - 1; back >= 0; back--)
        {
            var first = week.AddDays(-7 * back);
            var total = Enumerable.Range(0, weeks).Sum(offset => hoursByWeek.GetValueOrDefault(first.AddDays(7 * offset)));
            if (total <= (double)policy.MaxHoursPerWeek * weeks + 0.001) continue;
            return weeks == 1
                ? $"{Hours(total)} hours in the week of {Day(week)} is over the weekly limit of {Hours(policy.MaxHoursPerWeek)}."
                : $"An average of {Hours(total / weeks)} hours a week over the {weeks} weeks from {Day(first)} is over the weekly limit of {Hours(policy.MaxHoursPerWeek)}.";
        }
        return null;
    }

    /// <summary>
    /// Runs of shifts with no weekly rest between them. Measuring runs, not calendar weeks, catches ten days worked
    /// across two weeks and does not cut a night shift's weekend rest at midnight on Sunday.
    /// </summary>
    private static List<(DateTime From, DateTime To)> Stretches(IEnumerable<RosteredShift> ordered, TimeSpan rest)
    {
        var runs = new List<(DateTime From, DateTime To)>();
        foreach (var shift in ordered)
        {
            if (runs.Count > 0 && shift.Starts - runs[^1].To < rest)
                runs[^1] = (runs[^1].From, shift.Ends > runs[^1].To ? shift.Ends : runs[^1].To);
            else
                runs.Add((shift.Starts, shift.Ends));
        }
        return runs;
    }

    public static WorkingHoursPolicy PolicyOn(IEnumerable<WorkingHoursPolicy> policies, DateTime date) =>
        policies.Where(policy => policy.EffectiveFrom.Date <= date.Date
                && (policy.EffectiveTo is null || policy.EffectiveTo.Value.Date > date.Date))
            .OrderByDescending(policy => policy.EffectiveFrom)
            .ThenByDescending(policy => policy.CreatedAt)
            .FirstOrDefault();

    private static DateTime WeekStart(DateTime date) => date.Date.AddDays(-(((int)date.DayOfWeek + 6) % 7));

    public static string Day(DateTime date) => date.ToString("d MMM yyyy", CultureInfo.InvariantCulture);
    private static string Hours(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);
    private static string Hours(decimal value) => value.ToString("0.##", CultureInfo.InvariantCulture);
}
