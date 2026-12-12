using APP.Services.Attendance;
using DOMAIN.Entities.AttendanceRecords;
using SHARED;

namespace APP.Repository;

public partial class AttendanceRepository
{
    // The day lists grow with every person and day, so they cover a quarter; the trend only counts.
    private const int LongestListDays = 92;
    private const int LongestTrendDays = 366;

    public async Task<Result<List<AttendanceRecordDepartmentDto>>> DepartmentDailySummaryAttendance(string departmentName, DateTime date)
    {
        if (date == default) return Error.Validation("Attendance.Period", "Choose a date.");
        var book = await AttendanceBook.Load(context, date, date, DateTime.UtcNow, departmentName: departmentName);
        if (!book.AnyRecorded)
            return Error.NotFound("Attendance.NotFound", $"No attendance records found for {date:yyyy-MM-dd}");

        return book.Days.Where(day => day.ClockIn is not null || day.ClockOut is not null)
            .Select(day => new AttendanceRecordDepartmentDto
            {
                StaffName = day.StaffName,
                EmployeeId = day.StaffNumber,
                ShiftName = day.ShiftName ?? "No shift planned",
                ClockInTime = Clock(day.ClockIn, day.Date),
                ClockOutTime = Clock(day.ClockOut, day.Date),
                WorkHours = day.WorkedHours,
            }).ToList();
    }

    public Task<Result<AttendanceExceptionsReportDto>> AttendanceExceptions(AttendanceReportFilter filter) =>
        Report(filter, LongestListDays, AttendanceReports.Exceptions);

    public Task<Result<AttendanceHoursReportDto>> AttendanceHours(AttendanceReportFilter filter) =>
        Report(filter, LongestListDays, AttendanceReports.Hours);

    public Task<Result<AttendanceTrendReportDto>> AttendanceTrend(AttendanceReportFilter filter) =>
        Report(filter, LongestTrendDays, AttendanceReports.Trend);

    private async Task<Result<T>> Report<T>(AttendanceReportFilter filter, int longest, Func<AttendanceBook, DateTime, DateTime, T> build)
    {
        if (filter.StartDate is not { } start || filter.EndDate is not { } end)
            return Error.Validation("Attendance.Period", "Choose a start date and an end date.");
        var from = DateTime.SpecifyKind(start.Date, DateTimeKind.Utc);
        var to = DateTime.SpecifyKind(end.Date, DateTimeKind.Utc);
        if (to < from) return Error.Validation("Attendance.Period", "The end date must be on or after the start date.");
        if ((to - from).TotalDays >= longest)
            return Error.Validation("Attendance.Period", $"Choose a period of {longest} days or fewer for this report.");
        var book = await AttendanceBook.Load(context, from, to, DateTime.UtcNow, filter.DepartmentId);
        return build(book, from, to);
    }

    private static string Clock(DateTime? time, DateTime day) => time is not { } value ? "Not recorded"
        : value.Date == day.Date ? value.ToString("hh:mm tt") : value.ToString("hh:mm tt (dd MMM)");
}
