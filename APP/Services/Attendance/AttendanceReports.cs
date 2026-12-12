using DOMAIN.Entities.AttendanceRecords;

namespace APP.Services.Attendance;

/// <summary>The attendance reports, worked out from the lines of an <see cref="AttendanceBook"/>.</summary>
public static class AttendanceReports
{
    /// <summary>
    /// Time before or after a shift that counts as working outside it. Nobody has set this limit yet: it only keeps
    /// people who arrive a little early out of the list. The minutes themselves are always reported.
    /// </summary>
    public const int OutsideShiftMinutes = 30;

    public static AttendanceExceptionsReportDto Exceptions(AttendanceBook book, DateTime from, DateTime to) => new()
    {
        StartDate = from,
        EndDate = to,
        NotUploaded = [.. book.NotUploaded],
        LateOrEarly = book.Days.Where(day => day.LateMinutes > 0 || day.LeftEarlyMinutes > 0).ToList(),
        Absent = book.Days.Where(day => day.Status == AttendanceDayStatus.Absent).ToList(),
        MissingPunches = book.Days.Where(day => day.Status == AttendanceDayStatus.MissingPunch).ToList(),
        OutsideShift = book.Days.Where(day => day.PlannedStart is null
            || day.MinutesBeforeShift >= OutsideShiftMinutes || day.MinutesAfterShift >= OutsideShiftMinutes).ToList(),
    };

    public static AttendanceHoursReportDto Hours(AttendanceBook book, DateTime from, DateTime to) => new()
    {
        StartDate = from,
        EndDate = to,
        NotUploaded = [.. book.NotUploaded],
        Days = [.. book.Days],
        People = book.Days.GroupBy(day => (day.StaffNumber, day.StaffName, day.Department, Month: Month(day.Date)))
            .Select(group => new AttendancePersonHoursDto
            {
                StaffNumber = group.Key.StaffNumber,
                StaffName = group.Key.StaffName,
                Department = group.Key.Department,
                Month = group.Key.Month,
                ShiftsExpected = group.Count(Expected),
                ShiftsAttended = group.Count(day => Expected(day) && Attended(day)),
                DaysAbsent = group.Count(day => day.Status == AttendanceDayStatus.Absent),
                DaysWithMissingPunch = group.Count(day => day.Status == AttendanceDayStatus.MissingPunch),
                DaysLate = group.Count(day => day.LateMinutes > 0),
                PlannedHours = Sum(group.Where(Expected), day => day.PlannedHours),
                WorkedHours = Sum(group, day => day.WorkedHours),
                ExtraHours = Sum(group, day => Math.Max(0, day.WorkedHours - day.PlannedHours)),
                HoursWithoutShift = Sum(group.Where(day => day.PlannedStart is null), day => day.WorkedHours),
            })
            .OrderBy(person => person.Month).ThenBy(person => person.Department).ThenBy(person => person.StaffName).ToList(),
    };

    public static AttendanceTrendReportDto Trend(AttendanceBook book, DateTime from, DateTime to) => new()
    {
        StartDate = from,
        EndDate = to,
        NotUploaded = [.. book.NotUploaded],
        Departments = book.Days.GroupBy(day => (Month: Month(day.Date), day.Department))
            .OrderBy(group => group.Key.Month).ThenBy(group => group.Key.Department)
            .Select(group => Count(group.Key.Month, group.Key.Department, group)).ToList(),
        Days = book.Days.GroupBy(day => day.Date).OrderBy(group => group.Key)
            .Select(group => Count(group.Key, null, group)).ToList(),
    };

    private static AttendanceTrendDto Count(DateTime period, string department, IEnumerable<AttendanceDayDto> days)
    {
        var expected = days.Where(Expected).ToList();
        var attended = expected.Count(Attended);
        return new AttendanceTrendDto
        {
            Period = period,
            Department = department,
            ShiftsExpected = expected.Count,
            ShiftsAttended = attended,
            Absent = expected.Count(day => day.Status == AttendanceDayStatus.Absent),
            Late = expected.Count(day => day.LateMinutes > 0),
            LeftEarly = expected.Count(day => day.LeftEarlyMinutes > 0),
            MissingPunches = expected.Count(day => day.Status == AttendanceDayStatus.MissingPunch),
            AttendancePercent = expected.Count == 0 ? null : Math.Round(attended * 100d / expected.Count, 1),
        };
    }

    /// <summary>A planned shift whose outcome is known and which the person had no approved reason to miss.</summary>
    private static bool Expected(AttendanceDayDto day) => day.PlannedStart is not null && (Attended(day) || day.Status == AttendanceDayStatus.Absent);

    private static bool Attended(AttendanceDayDto day) => day.Status is AttendanceDayStatus.Worked or AttendanceDayStatus.MissingPunch;

    private static DateTime Month(DateTime date) => new(date.Year, date.Month, 1, 0, 0, 0, DateTimeKind.Utc);

    private static double Sum(IEnumerable<AttendanceDayDto> days, Func<AttendanceDayDto, double> read) => Math.Round(days.Sum(read), 2);
}
