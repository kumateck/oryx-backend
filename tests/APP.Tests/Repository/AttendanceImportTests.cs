using APP.Repository;
using DOMAIN.Entities.AttendanceRecords;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.LeaveRequests;
using DOMAIN.Entities.ShiftAssignments;
using DOMAIN.Entities.ShiftRosters;
using DOMAIN.Entities.ShiftSchedules;
using DOMAIN.Entities.ShiftTypes;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using OfficeOpenXml;
using SHARED;
using SHARED.Services.Identity;
using Xunit;

namespace APP.Tests.Repository;

/// <summary>Uploading the attendance export and the reports read from it.</summary>
public sealed class AttendanceImportTests
{
    private static readonly DateTime Monday = new(2026, 3, 2, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Several_days_are_saved_and_bad_rows_are_listed_with_their_reason()
    {
        await using var w = await World.Create();
        var result = await w.Upload(
            ["E1", "Ama", "02/03/2026 07:00:00", "Check In"],
            ["E1", "Ama", new DateTime(2026, 3, 3, 15, 0, 0), "C/Out"],
            ["E9", "Nobody", "02/03/2026 07:00:00", "Check In"],
            ["E1", "Ama", "2 March, 7am", "Check In"],
            ["E1", "Ama", "02/03/2026 09:00:00", "Break"],
            ["E1", "Ama", "02/03/2999 09:00:00", "Check In"],
            ["", "Ama", "02/03/2026 09:00:00", "Check In"]);

        Assert.True(result.IsSuccess);
        Assert.Equal((2, 0), (result.Value.Saved, result.Value.AlreadySaved));
        Assert.Equal([Monday, Monday.AddDays(1)], result.Value.Days.Select(day => day.Date));
        Assert.Equal([4, 5, 6, 7, 8], result.Value.Skipped.Select(row => row.Row));
        Assert.Contains("E9", result.Value.Skipped[0].Reason);
        Assert.Contains("future", result.Value.Skipped[3].Reason);
        Assert.Contains(Monday.AddDays(1).AddHours(15), await w.Db.AttendanceRecords.Select(record => record.TimeStamp).ToListAsync());
    }

    [Fact]
    public async Task The_same_file_twice_changes_nothing()
    {
        await using var w = await World.Create();
        object[][] rows = [["e1", "Ama", "02/03/2026 07:00:00", "Check In"], ["E1", "Ama", "02/03/2026 07:00:00", "Check In"], ["E1", "Ama", "02/03/2026 15:00:00", "Check Out"]];
        Assert.Equal((2, 1), Counts(await w.Upload(rows)));
        var before = await w.Db.AttendanceRecords.Select(record => record.Id).ToListAsync();
        Assert.Equal((0, 3), Counts(await w.Upload(rows)));
        Assert.Equal(before.Order(), (await w.Db.AttendanceRecords.IgnoreQueryFilters().Select(record => record.Id).ToListAsync()).Order());
        Assert.All(await w.Db.AttendanceRecords.ToListAsync(), record => Assert.Equal("E1", record.EmployeeId));
    }

    [Fact]
    public async Task Columns_are_found_by_heading_wherever_they_are()
    {
        await using var w = await World.Create();
        var result = await w.Upload(["Time", "WorkState", "EmpId"], null, (object[])["02/03/2026 07:00", "In", "E1"]);
        Assert.Equal((1, 0), Counts(result));
    }

    [Fact]
    public async Task A_client_that_names_one_day_gets_all_or_nothing()
    {
        await using var w = await World.Create();
        var result = await w.Upload(null, Monday, ["E1", "Ama", "02/03/2026 07:00:00", "Check In"], ["E1", "Ama", "03/03/2026 07:00:00", "Check In"]);
        Assert.Contains("Row 3", result.Error.Description);
        Assert.Empty(await w.Db.AttendanceRecords.ToListAsync());
    }

    [Fact]
    public async Task The_exceptions_report_separates_late_absent_missing_and_unplanned_work()
    {
        await using var w = await World.Create();
        await w.Shift(w.Ama, Monday); await w.Shift(w.Ama, Monday.AddDays(1)); await w.Shift(w.Kofi, Monday); await w.Shift(w.Kofi, Monday.AddDays(2));
        await w.Punch(("E1", Monday.AddHours(7.5), WorkState.CheckIn), ("E1", Monday.AddHours(15), WorkState.CheckOut),
            ("E1", Monday.AddDays(1).AddHours(7), WorkState.CheckIn), ("E2", Monday.AddDays(1).AddHours(8), WorkState.CheckIn), ("E2", Monday.AddDays(1).AddHours(12), WorkState.CheckOut));

        var report = (await w.Repository.AttendanceExceptions(w.Week())).Value;
        Assert.Equal(("E1", 30), (Assert.Single(report.LateOrEarly).StaffNumber, report.LateOrEarly[0].LateMinutes));
        // Kofi's Wednesday was never uploaded, so nobody can say he was absent.
        Assert.Equal(("E2", Monday), (Assert.Single(report.Absent).StaffNumber, report.Absent[0].Date));
        Assert.Equal(("E1", Monday.AddDays(1)), (Assert.Single(report.MissingPunches).StaffNumber, report.MissingPunches[0].Date));
        Assert.Equal(("E2", (string)null!), (Assert.Single(report.OutsideShift).StaffNumber, report.OutsideShift[0].ShiftName));
        Assert.Equal(1, report.NotUploaded.Single(day => day.Date == Monday.AddDays(2)).ShiftsPlanned);
    }

    [Fact]
    public async Task A_shift_counts_only_once_its_roster_is_published()
    {
        await using var w = await World.Create();
        await w.Shift(w.Ama, Monday, roster: RosterStatus.Draft); await w.Shift(w.Kofi, Monday);
        await w.Punch(("E2", Monday.AddHours(7), WorkState.CheckIn), ("E2", Monday.AddHours(15), WorkState.CheckOut));
        Assert.Empty((await w.Repository.AttendanceExceptions(w.Week())).Value.Absent);
        Assert.Equal(1, Assert.Single((await w.Repository.AttendanceTrend(w.Week())).Value.Departments).ShiftsExpected);
    }

    [Fact]
    public async Task Approved_leave_is_not_absence()
    {
        await using var w = await World.Create();
        await w.Shift(w.Ama, Monday); await w.Shift(w.Kofi, Monday);
        await w.Leave(w.Ama, Monday, RequestCategory.OfficialDuty);
        await w.Punch(("E2", Monday.AddHours(7), WorkState.CheckIn), ("E2", Monday.AddHours(15), WorkState.CheckOut));
        Assert.Empty((await w.Repository.AttendanceExceptions(w.Week())).Value.Absent);
        var trend = Assert.Single((await w.Repository.AttendanceTrend(w.Week())).Value.Departments);
        Assert.Equal((1, 1, 100d), (trend.ShiftsExpected, trend.ShiftsAttended, trend.AttendancePercent));
    }

    [Fact]
    public async Task Hours_compare_the_plan_with_the_clock_for_each_month()
    {
        await using var w = await World.Create();
        await w.Shift(w.Ama, Monday, w.Night);
        await w.Punch(("E1", Monday.AddHours(19), WorkState.CheckIn), ("E1", Monday.AddDays(1).AddHours(8), WorkState.CheckOut),
            ("E1", Monday.AddDays(3).AddHours(9), WorkState.CheckIn), ("E1", Monday.AddDays(3).AddHours(12), WorkState.CheckOut));
        var person = Assert.Single((await w.Repository.AttendanceHours(w.Week())).Value.People);
        Assert.Equal((12d, 16d, 4d, 3d), (person.PlannedHours, person.WorkedHours, person.ExtraHours, person.HoursWithoutShift));
        Assert.Equal((1, 1, 0), (person.ShiftsExpected, person.ShiftsAttended, person.DaysAbsent));
    }

    [Fact]
    public async Task Reports_cover_the_chosen_department_and_refuse_a_period_that_is_too_long()
    {
        await using var w = await World.Create();
        await w.Punch(("E1", Monday.AddHours(7), WorkState.CheckIn));
        Assert.Empty((await w.Repository.AttendanceHours(new AttendanceReportFilter { StartDate = Monday, EndDate = Monday, DepartmentId = Guid.NewGuid() })).Value.People);
        Assert.True((await w.Repository.AttendanceHours(new AttendanceReportFilter { StartDate = Monday, EndDate = Monday.AddDays(92) })).IsFailure);
        Assert.True((await w.Repository.AttendanceTrend(new AttendanceReportFilter { StartDate = Monday, EndDate = Monday.AddDays(92) })).IsSuccess);
        Assert.True((await w.Repository.AttendanceHours(new AttendanceReportFilter { EndDate = Monday })).IsFailure);
    }

    [Fact]
    public async Task The_daily_view_shows_a_night_shift_whole_and_people_without_a_shift()
    {
        await using var w = await World.Create();
        await w.Shift(w.Ama, Monday, w.Night);
        await w.Punch(("E1", Monday.AddHours(19), WorkState.CheckIn), ("E1", Monday.AddDays(1).AddHours(7), WorkState.CheckOut),
            ("E2", Monday.AddHours(8), WorkState.CheckIn));
        var rows = (await w.Repository.DepartmentDailySummaryAttendance("Tablets", Monday)).Value;
        Assert.Equal((12d, "Night"), (rows.Single(row => row.EmployeeId == "E1").WorkHours, rows.Single(row => row.EmployeeId == "E1").ShiftName));
        Assert.Equal(("No shift planned", "Not recorded"), (rows.Single(row => row.EmployeeId == "E2").ShiftName, rows.Single(row => row.EmployeeId == "E2").ClockOutTime));
    }

    [Fact]
    public async Task The_general_summary_survives_official_duty_without_a_leave_type()
    {
        await using var w = await World.Create();
        await w.Leave(w.Ama, DateTime.UtcNow.Date, RequestCategory.OfficialDuty);
        var report = await w.Repository.GeneralAttendanceReport();
        Assert.Equal(1, report.Value.SystemStatistics.Totals.NumberOfPermanentOfficialDuty + report.Value.SystemStatistics.Totals.NumberOfCasualOfficialDuty);
    }

    private static (int, int) Counts(Result<AttendanceUploadResultDto> result) => (result.Value.Saved, result.Value.AlreadySaved);

    private sealed class Actor : ICurrentUserService
    {
        public Guid? UserId => null;
        public Guid? DepartmentId => null;
        public string DepartmentType => string.Empty;
    }

    private sealed class World(ApplicationDbContext db) : IAsyncDisposable
    {
        private readonly Department _department = new() { Id = Guid.NewGuid(), Name = "Tablets" };
        private readonly ShiftType _morning = new() { Id = Guid.NewGuid(), ShiftName = "Morning", StartTime = new TimeOnly(7, 0), EndTime = new TimeOnly(15, 0) };
        public ApplicationDbContext Db => db;
        public AttendanceRepository Repository { get; } = new(db);
        public ShiftType Night { get; } = new() { Id = Guid.NewGuid(), ShiftName = "Night", StartTime = new TimeOnly(19, 0), EndTime = new TimeOnly(7, 0) };
        public Employee Ama { get; private set; } = null!;
        public Employee Kofi { get; private set; } = null!;

        public static async Task<World> Create()
        {
            var w = new World(new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, new Actor()));
            w.Ama = w.Person("Ama", "E1"); w.Kofi = w.Person("Kofi", "E2");
            w.Db.AddRange(w._department, w._morning, w.Night, w.Ama, w.Kofi);
            await w.Db.SaveChangesAsync();
            return w;
        }

        private Employee Person(string name, string number) => new()
        {
            Id = Guid.NewGuid(), FirstName = name, LastName = "Mensah", StaffNumber = number, Email = $"{number}@example.com",
            DepartmentId = _department.Id, Status = EmployeeStatus.Active,
        };

        public AttendanceReportFilter Week() => new() { StartDate = Monday, EndDate = Monday.AddDays(6) };

        public async Task Shift(Employee employee, DateTime date, ShiftType? type = null, RosterStatus roster = RosterStatus.Published)
        {
            var schedule = new ShiftSchedule { Id = Guid.NewGuid(), ScheduleName = "Week", DepartmentId = _department.Id, StartDate = date, EndDate = date, RosterStatus = roster };
            db.Add(schedule);
            db.Add(new ShiftAssignment { Id = Guid.NewGuid(), EmployeeId = employee.Id, ScheduleDate = date, ShiftTypeId = (type ?? _morning).Id, ShiftScheduleId = schedule.Id });
            await db.SaveChangesAsync();
        }

        public async Task Leave(Employee employee, DateTime date, RequestCategory category)
        {
            db.Add(new LeaveRequest { Id = Guid.NewGuid(), EmployeeId = employee.Id, StartDate = date, EndDate = date, RequestCategory = category, LeaveStatus = LeaveStatus.Approved, Approved = true });
            await db.SaveChangesAsync();
        }

        public async Task Punch(params (string Staff, DateTime Time, WorkState State)[] punches)
        {
            db.AddRange(punches.Select(punch => new AttendanceRecords { Id = Guid.NewGuid(), EmployeeId = punch.Staff, TimeStamp = punch.Time, WorkState = punch.State }));
            await db.SaveChangesAsync();
        }

        public Task<Result<AttendanceUploadResultDto>> Upload(params object[][] rows) => Upload(null, null, rows);

        public async Task<Result<AttendanceUploadResultDto>> Upload(string[]? headings, DateTime? date, params object[][] rows)
        {
            ExcelPackage.License.SetNonCommercialPersonal("Oryx");
            using var package = new ExcelPackage();
            var sheet = package.Workbook.Worksheets.Add("Attendance");
            var first = headings ?? ["Staff number", "Name", "Time", "State"];
            for (var column = 0; column < first.Length; column++) sheet.Cells[1, column + 1].Value = first[column];
            for (var row = 0; row < rows.Length; row++)
                for (var column = 0; column < rows[row].Length; column++)
                {
                    sheet.Cells[row + 2, column + 1].Value = rows[row][column];
                    if (rows[row][column] is DateTime) sheet.Cells[row + 2, column + 1].Style.Numberformat.Format = "m/d/yy h:mm";
                }
            var bytes = await package.GetAsByteArrayAsync();
            return await Repository.UploadAttendance(new CreateAttendanceRequest { Attendance = new FormFile(new MemoryStream(bytes), 0, bytes.Length, "attendance", "attendance.xlsx") }, date);
        }

        public ValueTask DisposeAsync() => db.DisposeAsync();
    }
}
