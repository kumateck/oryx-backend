using System.Globalization;

namespace DOMAIN.Entities.OvertimeRequests;

/// <summary>
/// How long an overtime request is. Times are clock times on the overtime date, so an end at or before the start means
/// the next morning: 10:00 PM to 2:00 AM is four hours. Part hours count.
/// </summary>
public static class OvertimeHours
{
    /// <summary>
    /// The longest single request. A day leaves twelve hours once the twelve-hour daily rest is taken, and the limit
    /// catches a mistaken AM or PM, which would otherwise read as a very long night.
    /// </summary>
    public const decimal LongestRequest = 12;

    /// <summary>Hours between the two times, to two decimals. Zero when a time cannot be read or both are the same.</summary>
    public static decimal Between(string startTime, string endTime) =>
        TryRead(startTime, out var start) && TryRead(endTime, out var end)
            ? Math.Round((decimal)(end - start).TotalHours, 2, MidpointRounding.AwayFromZero)
            : 0;

    /// <summary>The start and end on the calendar. The end falls on the next day for overnight work.</summary>
    public static (DateTime From, DateTime To)? Period(DateTime date, string startTime, string endTime)
    {
        if (!TryRead(startTime, out var start) || !TryRead(endTime, out var end)) return null;
        var from = date.Date + start.ToTimeSpan();
        return (from, from + (end - start));
    }

    private static bool TryRead(string value, out TimeOnly time) =>
        TimeOnly.TryParse(value, CultureInfo.InvariantCulture, out time);
}
