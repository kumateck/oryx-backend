using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;

namespace APP.Services.Leave;

/// <summary>The leave year, named by the calendar year it starts in.</summary>
public static class LeaveYear
{
    public static int Of(DateTime day, int startMonth) => day.Month >= startMonth ? day.Year : day.Year - 1;

    public static DateTime Start(int year, int startMonth) => new(year, startMonth, 1, 0, 0, 0, DateTimeKind.Utc);

    public static DateTime End(int year, int startMonth) => Start(year + 1, startMonth).AddDays(-1);

    /// <summary>0 for the first month of the leave year, 11 for the last.</summary>
    public static int Month(DateTime day, int startMonth) => (day.Month - startMonth + 12) % 12;

    public static string Name(int year, int startMonth) => startMonth == 1 ? $"{year}" : $"{year}/{(year + 1) % 100:00}";
}

/// <summary>
/// The days a leave request costs: the company's working days, without public holidays. The Labour Act does not let a holiday
/// count as leave.
/// </summary>
public sealed class LeaveCalendar
{
    private static readonly DayOfWeek[] Weekdays = [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];

    private readonly HashSet<DayOfWeek> working;
    private readonly HashSet<DateTime> holidays;

    public LeaveCalendar(IEnumerable<DayOfWeek> workingDays, IEnumerable<DateTime> publicHolidays)
    {
        working = workingDays.ToHashSet();
        if (working.Count == 0) working.UnionWith(Weekdays);
        holidays = publicHolidays.Select(day => day.Date).ToHashSet();
    }

    public static async Task<LeaveCalendar> Load(ApplicationDbContext context, CancellationToken token = default) => new(
        await context.CompanyWorkingDays.AsNoTracking().Where(d => d.IsWorkingDay).Select(d => d.Day).ToListAsync(token),
        await context.Holidays.AsNoTracking().Select(h => h.Date).ToListAsync(token));

    public IEnumerable<DateTime> Days(DateTime from, DateTime to) => Working(from, to).Where(day => !holidays.Contains(day));

    /// <summary>Counts holidays too. Used for the shortest and longest request, which a holiday should not change.</summary>
    public int Length(DateTime from, DateTime to) => Working(from, to).Count();

    private IEnumerable<DateTime> Working(DateTime from, DateTime to)
    {
        for (var day = from.Date; day <= to.Date; day = day.AddDays(1))
            if (working.Contains(day.DayOfWeek)) yield return day;
    }
}
