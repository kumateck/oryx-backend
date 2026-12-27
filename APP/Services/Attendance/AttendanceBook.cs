using DOMAIN.Entities.ShiftRosters;
using DOMAIN.Entities.AttendanceRecords;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.LeaveRequests;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;

namespace APP.Services.Attendance;

/// <summary>
/// Attendance set against the roster for a period: one line per person for each planned shift and each day worked
/// without one. Every attendance report reads these lines, so they cannot disagree about who was present or late.
/// </summary>
public sealed class AttendanceBook
{
    private sealed record Person(Guid Id, string StaffNumber, string Name, string Department, EmployeeStatus Status,
        EmployeeActiveStatus? ActiveStatus, DateTime? SuspendedFrom, DateTime? SuspendedTo, DateTime? ExitDate);

    private sealed record Leave(Guid EmployeeId, DateTime StartDate, DateTime EndDate, RequestCategory Category)
    {
        public bool Covers(DateTime day) => StartDate.Date <= day && EndDate.Date >= day;
    }

    public required IReadOnlyList<AttendanceDayDto> Days { get; init; }
    public required IReadOnlyList<AttendanceNotUploadedDto> NotUploaded { get; init; }
    public bool AnyRecorded { get; private init; }
    public required AttendanceSettings Settings { get; init; }

    public static async Task<AttendanceSettings> Rules(ApplicationDbContext context) =>
        await context.AttendanceSettings.OrderBy(settings => settings.CreatedAt).FirstOrDefaultAsync() ?? new AttendanceSettings();

    public static async Task<AttendanceBook> Load(ApplicationDbContext context, DateTime from, DateTime to,
        DateTime now, Guid? departmentId = null, string departmentName = null)
    {
        var first = Utc(from);
        var last = Utc(to);
        // The day before holds a night shift that ends in the period; the days after hold the clock-out of the last one.
        var readFrom = first.AddDays(-1);
        var readTo = last.AddDays(2);

        var people = await context.Employees.AsNoTracking().IgnoreAutoIncludes()
            .Where(employee => (departmentId == null || employee.DepartmentId == departmentId)
                && (departmentName == null || employee.Department.Name == departmentName))
            .Select(employee => new Person(employee.Id, employee.StaffNumber, employee.FirstName + " " + employee.LastName,
                employee.Department == null ? null : employee.Department.Name, employee.Status, employee.ActiveStatus,
                employee.SuspensionStartDate, employee.SuspensionEndDate, employee.ExitDate))
            .ToListAsync();
        var ids = people.Select(person => person.Id).ToHashSet();

        var punches = (await context.AttendanceRecords.AsNoTracking()
                .Where(record => record.TimeStamp >= readFrom && record.TimeStamp < readTo)
                .Select(record => new { record.EmployeeId, record.TimeStamp, record.WorkState }).ToListAsync());
        // Whether a day was uploaded is a fact about the whole site, not about the people being reported on. A file can
        // end with the clock-outs of a night shift, so only a clock-in shows that the day itself was uploaded.
        var recorded = punches.Select(punch => punch.TimeStamp.Date).ToHashSet();
        var uploaded = punches.Where(punch => punch.WorkState == WorkState.CheckIn).Select(punch => punch.TimeStamp.Date).ToHashSet();
        var punchesOf = punches.Where(punch => punch.EmployeeId != null)
            .ToLookup(punch => punch.EmployeeId.Trim(), punch => new Punch(punch.TimeStamp, punch.WorkState), StringComparer.OrdinalIgnoreCase);
        // What HR entered fills a gap for one person. It does not show that a day was uploaded.
        var corrections = (await context.AttendanceCorrections.AsNoTracking()
                .Where(item => item.WithdrawnAt == null && item.TimeStamp >= readFrom && item.TimeStamp < readTo)
                .Select(item => new { item.EmployeeId, item.TimeStamp, item.WorkState }).ToListAsync())
            .ToLookup(item => item.EmployeeId, item => new Punch(item.TimeStamp, item.WorkState));
        var settings = await Rules(context);

        // A shift that was worked stays on record after its shift type or line is removed from the settings.
        var shifts = (await context.ShiftAssignments.IgnoreQueryFilters().AsNoTracking()
                .Where(item => item.DeletedAt == null && item.ShiftSchedules.DeletedAt == null && item.ShiftSchedules.RosterStatus == RosterStatus.Published && item.ScheduleDate >= readFrom && item.ScheduleDate < readTo)
                .Select(item => new { item.EmployeeId, item.ScheduleDate, item.ShiftType.ShiftName, item.ShiftType.StartTime, item.ShiftType.EndTime, item.ShiftType.UnpaidBreakMinutes, item.ShiftType.RunsOnHolidays })
                .ToListAsync())
            .Where(item => ids.Contains(item.EmployeeId))
            .ToLookup(item => item.EmployeeId, item => new PlannedShift(item.ScheduleDate.Date, item.ShiftName, item.StartTime, item.EndTime, item.UnpaidBreakMinutes, item.RunsOnHolidays));

        var leave = (await context.LeaveRequests.AsNoTracking().IgnoreAutoIncludes()
                .Where(item => item.LeaveStatus == LeaveStatus.Approved
                    && item.StartDate < readTo && item.EndDate >= readFrom)
                .Select(item => new Leave(item.EmployeeId, item.StartDate, item.EndDate, item.RequestCategory)).ToListAsync())
            .ToLookup(item => item.EmployeeId);
        var holidays = (await context.Holidays.AsNoTracking()
                .Where(holiday => holiday.Date >= readFrom && holiday.Date < readTo).Select(holiday => holiday.Date).ToListAsync())
            .Select(date => date.Date).ToHashSet();

        var days = new List<AttendanceDayDto>();
        foreach (var person in people)
        {
            var entered = corrections[person.Id].ToHashSet();
            IEnumerable<Punch> clocked = string.IsNullOrWhiteSpace(person.StaffNumber) ? [] : punchesOf[person.StaffNumber.Trim()];
            var worked = AttendanceRules.Match(clocked.Concat(entered), shifts[person.Id].ToList());
            foreach (var item in worked.Where(item => item.Date >= first && item.Date <= last))
            {
                var status = Status(item, person, leave[person.Id], holidays, uploaded, recorded, now);
                if (status is { } known) days.Add(Line(item, person, known, recorded, now, settings, leave[person.Id], entered));
            }
        }

        // A day still to come is not late; today counts once its attendance is in.
        var lastDue = last < now.Date ? last : now.Date.AddDays(-1);
        var plannedOn = days.Where(day => day.PlannedStart != null).GroupBy(day => day.Date).ToDictionary(group => group.Key, group => group.Count());
        var missing = new List<AttendanceNotUploadedDto>();
        for (var day = first; day <= lastDue; day = day.AddDays(1))
            if (!uploaded.Contains(day) && (!recorded.Contains(day) || plannedOn.ContainsKey(day)))
                missing.Add(new AttendanceNotUploadedDto { Date = day, ShiftsPlanned = plannedOn.GetValueOrDefault(day) });

        return new AttendanceBook
        {
            Days = days.OrderBy(day => day.Date).ThenBy(day => day.Department).ThenBy(day => day.StaffName).ToList(),
            NotUploaded = missing,
            Settings = settings,
            AnyRecorded = recorded.Any(day => day >= first && day <= last),
        };
    }

    /// <summary>Null when the shift says nothing about the person: they had left before it.</summary>
    private static AttendanceDayStatus? Status(WorkedShift item, Person person, IEnumerable<Leave> leave,
        HashSet<DateTime> holidays, HashSet<DateTime> uploaded, HashSet<DateTime> recorded, DateTime now)
    {
        if (item.Spells.Count > 0)
            return item.MissingIn || MissingOut(item, recorded, now) ? AttendanceDayStatus.MissingPunch
                : item.MissingOut ? AttendanceDayStatus.NotFinished : AttendanceDayStatus.Worked;

        var day = item.Date;
        if (person.ExitDate is { } exit && exit.Date < day) return null;
        if (person.Status == EmployeeStatus.Inactive && person.ExitDate is null) return null;
        // An exit pass covers hours, not a day.
        var request = leave.Where(request => request.Category != RequestCategory.ExitPassRequest && request.Covers(day))
            .Select(request => (RequestCategory?)request.Category).FirstOrDefault();
        if (request is { } category)
            return category switch
            {
                RequestCategory.OfficialDuty => AttendanceDayStatus.OfficialDuty,
                RequestCategory.AbsenceRequest => AttendanceDayStatus.ApprovedAbsence,
                _ => AttendanceDayStatus.OnLeave,
            };
        if (person.ActiveStatus == EmployeeActiveStatus.Suspension && person.SuspendedFrom?.Date <= day
            && (person.SuspendedTo is null || person.SuspendedTo.Value.Date >= day)) return AttendanceDayStatus.Suspended;
        if (!item.Shift.RunsOnHolidays && holidays.Contains(day)) return AttendanceDayStatus.Holiday;
        if (item.Shift.End > now) return AttendanceDayStatus.NotFinished;
        return uploaded.Contains(day) ? AttendanceDayStatus.Absent : AttendanceDayStatus.NotUploaded;
    }

    /// <summary>
    /// A clock-out is missing only when the day it belongs to has been uploaded. The morning after a night shift is
    /// usually in the next file.
    /// </summary>
    private static bool MissingOut(WorkedShift item, HashSet<DateTime> recorded, DateTime now)
    {
        if (!item.MissingOut) return false;
        // An earlier spell without a clock-out was followed by another clock-in, so the record is complete without it.
        if (item.Spells.SkipLast(1).Any(spell => spell.Out is null)) return true;
        var expected = item.Shift?.End ?? item.Spells[^1].From.AddHours(12);
        return expected <= now && recorded.Contains(expected.Date);
    }

    private static AttendanceDayDto Line(WorkedShift item, Person person, AttendanceDayStatus status, HashSet<DateTime> recorded, DateTime now,
        AttendanceSettings settings, IEnumerable<Leave> leave, HashSet<Punch> entered) => new()
    {
        EmployeeId = person.Id,
        Date = item.Date,
        StaffNumber = person.StaffNumber,
        StaffName = person.Name.Trim(),
        Department = person.Department ?? "Unassigned",
        ShiftName = item.Shift?.Name,
        PlannedStart = item.Shift?.Start,
        PlannedEnd = item.Shift?.End,
        ClockIn = item.ClockIn,
        ClockOut = item.ClockOut,
        Status = status,
        LateMinutes = item.LateMinutes,
        LeftEarlyMinutes = item.EarlyMinutes,
        // Any approved request for the day is permission, an exit pass included. A night shift ends on the next day.
        Late = item.LateMinutes > settings.LateAfterMinutes && !leave.Any(request => request.Covers(item.Date)),
        LeftEarly = item.EarlyMinutes > settings.EarlyBeforeMinutes
            && !leave.Any(request => request.Covers(item.Date) || request.Covers(item.Shift.End.Date)),
        MinutesBeforeShift = item.MinutesBefore,
        MinutesAfterShift = item.MinutesAfter,
        PlannedHours = item.Shift is { } shift ? Math.Round(shift.Hours, 2) : 0,
        WorkedHours = Math.Round(item.Hours, 2),
        MissingClockIn = item.MissingIn,
        MissingClockOut = MissingOut(item, recorded, now),
        Corrected = entered.Count > 0 && item.Spells.Any(spell => spell.In is { } start && entered.Contains(new Punch(start, WorkState.CheckIn))
            || spell.Out is { } end && entered.Contains(new Punch(end, WorkState.CheckOut))),
    };

    private static DateTime Utc(DateTime date) => DateTime.SpecifyKind(date.Date, DateTimeKind.Utc);
}
