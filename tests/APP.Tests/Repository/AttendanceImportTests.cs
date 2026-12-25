using APP.Repository;
using APP.Utils;
using DOMAIN.Entities.AttendanceRecords;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.LeaveRequests;
using DOMAIN.Entities.ShiftAssignments;
using DOMAIN.Entities.ShiftRosters;
using DOMAIN.Entities.ShiftSchedules;
using DOMAIN.Entities.ShiftTypes;
using DOMAIN.Entities.Permissions;
using DOMAIN.Entities.Roles;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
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

    [Theory]
    [InlineData(15, false)]
    [InlineData(16, true)]
    public async Task Late_means_more_than_the_allowed_minutes(int minutes, bool late)
    {
        await using var w = await World.Create();
        await w.Shift(w.Ama, Monday);
        await w.Punch(("E1", Monday.AddHours(7).AddMinutes(minutes), WorkState.CheckIn), ("E1", Monday.AddHours(15), WorkState.CheckOut));
        Assert.Equal(late ? 1 : 0, (await w.Repository.AttendanceExceptions(w.Week())).Value.LateOrEarly.Count);
        var hours = (await w.Repository.AttendanceHours(w.Week())).Value;
        // The minutes are reported either way.
        Assert.Equal((late ? 1 : 0, minutes), (Assert.Single(hours.People).DaysLate, Assert.Single(hours.Days).LateMinutes));
        Assert.Equal(late ? 1 : 0, Assert.Single((await w.Repository.AttendanceTrend(w.Week())).Value.Departments).Late);
    }

    [Theory]
    [InlineData(LeaveStatus.Approved, 0)]
    [InlineData(LeaveStatus.Pending, 1)]
    public async Task An_approved_exit_pass_excuses_lateness_and_leaving_early(LeaveStatus status, int listed)
    {
        await using var w = await World.Create();
        await w.Shift(w.Ama, Monday);
        await w.Leave(w.Ama, Monday, RequestCategory.ExitPassRequest, status);
        await w.Punch(("E1", Monday.AddHours(8), WorkState.CheckIn), ("E1", Monday.AddHours(13), WorkState.CheckOut));
        Assert.Equal(listed, (await w.Repository.AttendanceExceptions(w.Week())).Value.LateOrEarly.Count);
    }

    [Fact]
    public async Task The_company_sets_when_somebody_is_late()
    {
        await using var w = await World.Create();
        await w.Shift(w.Ama, Monday);
        await w.Punch(("E1", Monday.AddHours(7).AddMinutes(20), WorkState.CheckIn), ("E1", Monday.AddHours(15), WorkState.CheckOut));
        var manager = await w.User(PermissionKeys.CanManageAttendanceSettings);
        var settings = (await w.Repository.GetAttendanceSettings()).Value;
        Assert.Equal((15, 0, 30), (settings.LateAfterMinutes, settings.EarlyBeforeMinutes, settings.OutsideShiftMinutes));
        settings.LateAfterMinutes = 20;
        Assert.Equal("AttendanceSettings.Permission", (await w.Repository.UpdateAttendanceSettings(settings, await w.User())).Error.Code);
        Assert.True((await w.Repository.UpdateAttendanceSettings(settings, manager)).IsSuccess);
        Assert.Empty((await w.Repository.AttendanceExceptions(w.Week())).Value.LateOrEarly);
        settings.LateAfterMinutes = -1;
        Assert.Equal("AttendanceSettings.Allowance", (await w.Repository.UpdateAttendanceSettings(settings, manager)).Error.Code);
    }

    [Fact]
    public async Task A_correction_completes_the_day_and_withdrawing_it_brings_the_gap_back()
    {
        await using var w = await World.Create();
        var hr = await w.User(PermissionKeys.CanCreateAttendanceCorrection, PermissionKeys.CanWithdrawAttendanceCorrection);
        await w.Shift(w.Ama, Monday);
        await w.Punch(("E1", Monday.AddHours(7), WorkState.CheckIn), ("E2", Monday.AddDays(1).AddHours(7), WorkState.CheckIn));
        Assert.Contains((await w.Repository.AttendanceExceptions(w.Week())).Value.MissingPunches, day => day.StaffNumber == "E1");

        var entered = await w.Repository.CreateAttendanceCorrection(w.Out(w.Ama, Monday.AddHours(15)), hr);
        Assert.True(entered.IsSuccess);
        Assert.DoesNotContain((await w.Repository.AttendanceExceptions(w.Week())).Value.MissingPunches, day => day.StaffNumber == "E1");
        var line = (await w.Repository.AttendanceHours(w.Week())).Value.Days.Single(day => day.StaffNumber == "E1");
        Assert.Equal((8d, true, w.Ama.Id), (line.WorkedHours, line.Corrected, line.EmployeeId));
        Assert.Equal(2, await w.Db.AttendanceRecords.CountAsync());

        Assert.True((await w.Repository.WithdrawAttendanceCorrection(entered.Value, new() { Reason = "Wrong person" }, hr)).IsSuccess);
        Assert.Contains((await w.Repository.AttendanceExceptions(w.Week())).Value.MissingPunches, day => day.StaffNumber == "E1");
        var kept = Assert.Single((await w.Repository.GetAttendanceCorrections(w.Week())).Value);
        Assert.Equal(("Forgot to clock", "Wrong person"), (kept.Reason, kept.WithdrawnReason));
        Assert.Equal("AttendanceCorrection.Withdrawn", (await w.Repository.WithdrawAttendanceCorrection(entered.Value, new() { Reason = "Again" }, hr)).Error.Code);
        // Withdrawn lines do not block the right one.
        Assert.True((await w.Repository.CreateAttendanceCorrection(w.Out(w.Ama, Monday.AddHours(15)), hr)).IsSuccess);
    }

    [Fact]
    public async Task A_correction_does_not_make_a_day_count_as_uploaded()
    {
        await using var w = await World.Create();
        var hr = await w.User(PermissionKeys.CanCreateAttendanceCorrection);
        await w.Shift(w.Ama, Monday); await w.Shift(w.Kofi, Monday);
        Assert.True((await w.Repository.CreateAttendanceCorrection(w.Out(w.Ama, Monday.AddHours(15)), hr)).IsSuccess);
        var report = (await w.Repository.AttendanceExceptions(w.Week())).Value;
        Assert.Empty(report.Absent);
        Assert.Contains(report.NotUploaded, day => day.Date == Monday);
    }

    [Fact]
    public async Task Corrections_that_should_not_be_made_are_refused()
    {
        await using var w = await World.Create();
        var hr = await w.User(PermissionKeys.CanCreateAttendanceCorrection);
        await w.Punch(("E1", Monday.AddHours(15), WorkState.CheckOut));
        async Task<string> Code(CreateAttendanceCorrectionRequest request, Guid actor) => (await w.Repository.CreateAttendanceCorrection(request, actor)).Error.Code;

        Assert.Equal("AttendanceCorrection.Permission", await Code(w.Out(w.Kofi, Monday), await w.User(PermissionKeys.CanViewAttendanceCorrections)));
        Assert.Equal("AttendanceCorrection.Exists", await Code(w.Out(w.Ama, Monday.AddHours(15).AddMinutes(4)), hr));
        Assert.Equal("AttendanceCorrection.Time", await Code(w.Out(w.Ama, DateTime.UtcNow.AddHours(1)), hr));
        Assert.Equal("AttendanceCorrection.Reason", await Code(new() { EmployeeId = w.Ama.Id, TimeStamp = Monday, Reason = " " }, hr));
        Assert.Equal("Employee.NotFound", await Code(new() { EmployeeId = Guid.NewGuid(), TimeStamp = Monday, Reason = "Forgot" }, hr));
        w.Kofi.UserId = hr;
        await w.Db.SaveChangesAsync();
        Assert.Equal("AttendanceCorrection.Own", await Code(w.Out(w.Kofi, Monday), hr));
        Assert.Empty(await w.Db.AttendanceCorrections.ToListAsync());
    }

    [Fact]
    public async Task The_summary_puts_everybody_in_one_column_and_only_no_shows_are_absent()
    {
        await using var w = await World.Create();
        var (esi, yaw, adjoa) = (await w.Add("Esi", "E3"), await w.Add("Yaw", "E4"), await w.Add("Adjoa", "E5", EmployeeType.Casual));
        await w.Shift(w.Ama, Monday); await w.Shift(w.Kofi, Monday); await w.Shift(esi, Monday); await w.Shift(adjoa, Monday, w.Night);
        await w.Leave(esi, Monday, RequestCategory.AbsenceRequest);
        await w.Punch(("E1", Monday.AddHours(7), WorkState.CheckIn), ("E1", Monday.AddHours(15), WorkState.CheckOut), ("E5", Monday.AddHours(19), WorkState.CheckIn));

        var report = (await w.Repository.GeneralAttendanceReport(date: Monday)).Value;
        Assert.Equal(Monday, report.Date);
        var row = Assert.Single(report.DepartmentReports);
        Assert.Equal((4, 1, 1, 1), (row.PermanentStaff, row.CasualStaff, row.PermanentPresent, row.CasualPresent));
        Assert.Equal((1, 1), (row.PermanentMorning, row.CasualNight));
        // Kofi did not come, Esi had permission, and Yaw had no shift.
        Assert.Equal((1, 1, 1), (row.Absences, row.ApprovedAbsences, row.NotRecorded));
        Assert.Equal((1, 0), (report.SystemStatistics.Totals.NumberOfPermanentAbsentEmployees, report.SystemStatistics.Totals.NumberOfCasualAbsentEmployees));
        Assert.True((await w.Repository.GeneralAttendanceReport(date: DateTime.UtcNow.AddDays(2))).IsFailure);

        var file = (await w.Repository.ExportAttendanceSummary(new FileFormat { FileType = "csv" }, Monday)).Value;
        Assert.Equal("AttendanceSummary_20260302.csv", file.FileName);
        Assert.Contains("\"Tablets\",4,1,1,1", System.Text.Encoding.UTF8.GetString(file.FileBytes));
        Assert.NotNull(yaw);
    }

    [Fact]
    public async Task The_dashboard_rate_leaves_out_people_who_were_not_expected()
    {
        await using var w = await World.Create();
        var esi = await w.Add("Esi", "E3");
        await w.Add("Yaw", "E4");
        await w.Shift(w.Ama, Monday); await w.Shift(w.Kofi, Monday); await w.Shift(esi, Monday);
        await w.Leave(esi, Monday, RequestCategory.LeaveRequest);
        await w.Punch(("E1", Monday.AddHours(7), WorkState.CheckIn), ("E1", Monday.AddHours(15), WorkState.CheckOut));
        var reports = new ReportRepository(w.Db, null!, null!, Microsoft.Extensions.Logging.Abstractions.NullLogger<ReportRepository>.Instance);
        var stats = (await reports.GetHumanResourceDashboardReport(new() { StartDate = Monday, EndDate = Monday }, null, null, null)).Value.AttendanceStats;
        Assert.Equal((1, 1, 50), (stats.NumberOfPresentEmployees, stats.NumberOfAbsentEmployees, stats.AttendanceRate));
        var rate = Assert.Single((await reports.GetDailyAttendanceRate(new() { StartDate = Monday }, null)).Value);
        Assert.Equal((1, 1, 2, 50m), (rate.Present, rate.Absent, rate.ExpectedTotal, rate.AttendanceRatePercent));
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
            DepartmentId = _department.Id, Status = EmployeeStatus.Active, Type = EmployeeType.Permanent,
        };

        public AttendanceReportFilter Week() => new() { StartDate = Monday, EndDate = Monday.AddDays(6) };

        public async Task Shift(Employee employee, DateTime date, ShiftType? type = null, RosterStatus roster = RosterStatus.Published)
        {
            var schedule = new ShiftSchedule { Id = Guid.NewGuid(), ScheduleName = "Week", DepartmentId = _department.Id, StartDate = date, EndDate = date, RosterStatus = roster };
            db.Add(schedule);
            db.Add(new ShiftAssignment { Id = Guid.NewGuid(), EmployeeId = employee.Id, ScheduleDate = date, ShiftTypeId = (type ?? _morning).Id, ShiftScheduleId = schedule.Id });
            await db.SaveChangesAsync();
        }

        public async Task<Employee> Add(string name, string number, EmployeeType type = EmployeeType.Permanent)
        {
            var person = Person(name, number);
            person.Type = type;
            db.Add(person);
            await db.SaveChangesAsync();
            return person;
        }

        public CreateAttendanceCorrectionRequest Out(Employee employee, DateTime time) =>
            new() { EmployeeId = employee.Id, TimeStamp = time, WorkState = WorkState.CheckOut, Reason = "Forgot to clock" };

        public async Task<Guid> User(params string[] keys)
        {
            var (user, role) = (new User { Id = Guid.NewGuid(), FirstName = "Efua", LastName = "Boateng" }, new Role { Id = Guid.NewGuid(), Name = Guid.NewGuid().ToString() });
            db.AddRange(user, role, new IdentityUserRole<Guid> { UserId = user.Id, RoleId = role.Id });
            var claimId = (await db.RoleClaims.MaxAsync(claim => (int?)claim.Id) ?? 0) + 1;
            foreach (var key in keys)
            {
                db.RoleClaims.Add(new IdentityRoleClaim<Guid> { Id = claimId, RoleId = role.Id, ClaimType = AppConstants.Permission, ClaimValue = key });
                db.PermissionTypes.Add(new PermissionType { RoleClaimId = claimId++, Key = key, Type = "Access" });
            }
            await db.SaveChangesAsync();
            return user.Id;
        }

        public async Task Leave(Employee employee, DateTime date, RequestCategory category, LeaveStatus status = LeaveStatus.Approved)
        {
            db.Add(new LeaveRequest { Id = Guid.NewGuid(), EmployeeId = employee.Id, StartDate = date, EndDate = date, RequestCategory = category, LeaveStatus = status, Approved = status == LeaveStatus.Approved });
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
