using DOMAIN.Entities.Employees;
using DOMAIN.Entities.LeaveRequests;
using DOMAIN.Entities.ShiftAssignments;
using DOMAIN.Entities.ShiftSchedules;
using DOMAIN.Entities.ShiftTypes;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;

namespace APP.Services.Shifts;

/// <summary>A shift on a day, before it belongs to anyone.</summary>
public readonly record struct ShiftOn(DateTime Day, ShiftType Type);

/// <summary>What one person would work: the shifts to save, the days they are away, or why they are refused.</summary>
public sealed record ShiftPlan(Employee Employee, List<ShiftOn> Shifts, List<DateTime> DaysAway, string Problem);

/// <summary>
/// The saved roster, leave, holidays and limits around a period, read once for a group of people. Every roster change
/// asks <see cref="Plan"/>, and shifts it accepts count towards the next question in the same request.
/// </summary>
public sealed class ShiftRoster
{
    // Long enough to see the whole run of work a new shift could join, and the four weeks hours can be averaged over.
    private const int DaysEitherSide = 28;

    private readonly Guid _departmentId;
    private readonly Dictionary<Guid, Employee> _employees;
    private readonly Dictionary<Guid, List<RosteredShift>> _shifts;
    private readonly ILookup<Guid, LeaveRequest> _leave;
    private readonly List<WorkingHoursPolicy> _policies;
    private readonly HashSet<DateTime> _holidays;

    private ShiftRoster(Guid departmentId, List<Employee> employees, Dictionary<Guid, List<RosteredShift>> shifts,
        List<LeaveRequest> leave, List<WorkingHoursPolicy> policies, HashSet<DateTime> holidays)
    {
        _departmentId = departmentId;
        _employees = employees.ToDictionary(employee => employee.Id);
        _shifts = shifts;
        _leave = leave.ToLookup(item => item.EmployeeId);
        _policies = policies;
        _holidays = holidays;
    }

    public static async Task<ShiftRoster> Load(ApplicationDbContext context, Guid departmentId,
        IReadOnlyCollection<Guid> employeeIds, DateTime from, DateTime to, IReadOnlyCollection<Guid> leavingOut = null)
    {
        var first = Utc(from).AddDays(-DaysEitherSide);
        var end = Utc(to).AddDays(DaysEitherSide + 1);
        var ignored = leavingOut ?? [];

        var employees = await context.Employees.AsNoTracking().IgnoreAutoIncludes()
            .Where(employee => employeeIds.Contains(employee.Id)).ToListAsync();
        var saved = await context.ShiftAssignments.AsNoTracking()
            .Where(item => employeeIds.Contains(item.EmployeeId) && !ignored.Contains(item.Id)
                && item.ScheduleDate >= first && item.ScheduleDate < end)
            .Select(item => new { item.EmployeeId, item.ScheduleDate, item.ShiftType.StartTime, item.ShiftType.EndTime, item.ShiftType.UnpaidBreakMinutes })
            .ToListAsync();
        var leave = await Away(context.LeaveRequests.AsNoTracking().IgnoreAutoIncludes(), Utc(from), Utc(to))
            .Where(item => employeeIds.Contains(item.EmployeeId)).ToListAsync();
        var policies = await context.WorkingHoursPolicies.AsNoTracking().ToListAsync();
        var holidays = await context.Holidays.AsNoTracking()
            .Where(holiday => holiday.Date >= first && holiday.Date < end).Select(holiday => holiday.Date).ToListAsync();

        return new ShiftRoster(departmentId, employees,
            saved.GroupBy(item => item.EmployeeId).ToDictionary(group => group.Key,
                group => group.Select(item => new RosteredShift(item.ScheduleDate.Date, item.StartTime, item.EndTime, item.UnpaidBreakMinutes)).ToList()),
            leave, policies, holidays.Select(date => date.Date).ToHashSet());
    }

    /// <summary>Approved requests that keep a person from work between two days. An exit pass covers hours, not a day.</summary>
    public static IQueryable<LeaveRequest> Away(IQueryable<LeaveRequest> requests, DateTime from, DateTime to)
    {
        var end = Utc(to).AddDays(1);
        var start = Utc(from);
        return requests.Where(item => item.LeaveStatus == LeaveStatus.Approved
            && item.RequestCategory != RequestCategory.ExitPassRequest
            && item.StartDate < end && item.EndDate >= start);
    }

    /// <summary>The days a shift runs: its own working days, without public holidays unless it runs on them.</summary>
    public List<DateTime> WorkingDays(ShiftType type, DateTime from, DateTime to) =>
        Days(from, to).Where(day => RunsOn(type, day) && !IsHolidayOff(type, day)).ToList();

    /// <summary>Public holidays that fall on a day the shift would otherwise run.</summary>
    public List<DateTime> HolidaysOff(ShiftType type, DateTime from, DateTime to) =>
        Days(from, to).Where(day => RunsOn(type, day) && IsHolidayOff(type, day)).ToList();

    public bool IsHolidayOff(ShiftType type, DateTime day) => !type.RunsOnHolidays && _holidays.Contains(day);

    /// <summary>Checks one person for one shift on these days and, when they pass, counts the shifts as theirs.</summary>
    public ShiftPlan Plan(Guid employeeId, ShiftType type, IEnumerable<DateTime> days) =>
        Plan(employeeId, days.Select(day => new ShiftOn(day, type)).ToList());

    /// <summary>The same for shifts that change from day to day, as in a rotation.</summary>
    public ShiftPlan Plan(Guid employeeId, IReadOnlyCollection<ShiftOn> shifts)
    {
        if (!_employees.TryGetValue(employeeId, out var employee))
            return new ShiftPlan(null, [], [], "Employee not found.");
        if (employee.Status != EmployeeStatus.Active)
            return Refuse("Not an active employee.");
        if (employee.DepartmentId != _departmentId)
            return Refuse("Not in the schedule's department.");

        var away = shifts.Where(shift => IsAway(employee, shift.Day)).Select(shift => shift.Day).ToList();
        var working = shifts.Where(shift => !away.Contains(shift.Day)).ToList();
        if (working.Count == 0)
            return Refuse(away.Count > 0 ? "On approved leave or suspended for the whole period." : "The shift does not run on these days.");

        var planned = working.Select(shift => RosteredShift.On(shift.Day, shift.Type)).ToList();
        var saved = _shifts.GetValueOrDefault(employeeId) ?? [];
        var problem = ShiftRules.Problem(saved, planned, _policies);
        if (problem is not null) return Refuse(problem);

        _shifts[employeeId] = [.. saved, .. planned];
        return new ShiftPlan(employee, working, away, null);

        ShiftPlan Refuse(string reason) => new(employee, [], [], reason);
    }

    private bool IsAway(Employee employee, DateTime day) =>
        _leave[employee.Id].Any(item => item.StartDate.Date <= day && item.EndDate.Date >= day)
        || (employee.ActiveStatus == EmployeeActiveStatus.Suspension
            && employee.SuspensionStartDate?.Date <= day && employee.SuspensionEndDate?.Date >= day);

    public static bool RunsOn(ShiftType type, DateTime day) =>
        type.ApplicableDays is not { Count: > 0 } || type.ApplicableDays.Contains(day.DayOfWeek);

    public static IEnumerable<DateTime> Days(DateTime from, DateTime to)
    {
        for (var day = Utc(from); day <= to.Date; day = day.AddDays(1)) yield return day;
    }

    public static DateTime Utc(DateTime date) => DateTime.SpecifyKind(date.Date, DateTimeKind.Utc);

    /// <summary>One roster change at a time per department, so two planners cannot pass the check together.</summary>
    public static async Task Lock(ApplicationDbContext context, Guid departmentId)
    {
        if (!context.Database.IsRelational()) return;
        var key = $"shift-roster:{departmentId}";
        await context.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))");
    }
}
