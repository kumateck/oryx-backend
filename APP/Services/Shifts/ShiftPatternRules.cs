using DOMAIN.Entities.ShiftAssignments;
using DOMAIN.Entities.ShiftTypes;

namespace APP.Services.Shifts;

/// <summary>
/// What can be said about a repeating pattern before anyone is put on it. Advice follows the UK HSE guide to shift work
/// (HSG256): few nights in a row, and rotation that moves from morning to afternoon to night.
/// </summary>
public static class ShiftPatternRules
{
    public const int LongestCycle = 56;
    public const int NightsAdvised = 3;

    /// <summary>The shift of each pattern day, or null on a day off. Day 1 is first.</summary>
    public static ShiftType On(IReadOnlyList<ShiftType> cycle, DateTime start, int startsOnDay, DateTime day)
    {
        var position = ((int)(day.Date - start.Date).TotalDays + startsOnDay - 1) % cycle.Count;
        return cycle[position < 0 ? position + cycle.Count : position];
    }

    public static decimal AverageWeeklyHours(IReadOnlyList<ShiftType> cycle) => cycle.Count == 0 ? 0
        : Math.Round((decimal)cycle.Where(type => type is not null).Sum(type => RosteredShift.On(default, type).WorkedHours) * 7 / cycle.Count, 2);

    /// <summary>Whether the pattern, repeated from a Monday, would be refused by the working-hours policy.</summary>
    public static string Problem(IReadOnlyList<ShiftType> cycle, DateTime monday, IReadOnlyCollection<WorkingHoursPolicy> policies)
    {
        var shifts = Enumerable.Range(0, cycle.Count + 28)
            .Select(offset => monday.AddDays(offset))
            .Select(day => (Day: day, Type: On(cycle, monday, 1, day)))
            .Where(item => item.Type is not null && ShiftRoster.RunsOn(item.Type, item.Day))
            .Select(item => RosteredShift.On(item.Day, item.Type)).ToList();
        return ShiftRules.Problem([], shifts, policies) is { } problem ? $"Starting on {ShiftRules.Day(monday)}: {problem}" : null;
    }

    public static List<string> Warnings(IReadOnlyList<ShiftType> cycle)
    {
        var warnings = new List<string>();
        var nights = LongestRun(cycle.Concat(cycle).Select(type => type is not null && IsNight(type)));
        if (nights > NightsAdvised)
            warnings.Add(nights >= cycle.Count ? "Every day is a night shift."
                : $"{nights} night shifts in a row. No more than {NightsAdvised} is advised.");

        // With only two kinds of shift there is no direction to turn in.
        var parts = cycle.Where(type => type is not null).Select(PartOfDay).ToList();
        if (parts.Distinct().Count() == 3 && parts.Where((part, index) => parts[(index + 1) % parts.Count] == (part + 2) % 3).Any())
            warnings.Add("The rotation goes backwards. Moving from morning to afternoon to night is easier to sleep around.");
        return warnings;
    }

    public static int LongestRun(IEnumerable<bool> days)
    {
        var (longest, current) = (0, 0);
        foreach (var day in days) longest = Math.Max(longest, current = day ? current + 1 : 0);
        return longest;
    }

    /// <summary>A shift with at least three hours between midnight and 05:00.</summary>
    public static bool IsNight(ShiftType type)
    {
        var start = type.StartTime.ToTimeSpan().TotalHours;
        var end = start + (RosteredShift.On(default, type).Length).TotalHours;
        return Math.Max(0, Math.Min(end, 5) - start) + Math.Max(0, Math.Min(end, 29) - Math.Max(start, 24)) >= 3;
    }

    /// <summary>0 morning, 1 afternoon, 2 night.</summary>
    private static int PartOfDay(ShiftType type) => IsNight(type) ? 2 : type.StartTime.Hour < 12 ? 0 : 1;
}
