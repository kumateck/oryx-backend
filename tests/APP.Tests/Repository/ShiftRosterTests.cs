using System.Reflection;
using APP.Mapper;
using APP.Repository;
using APP.Services.Background;
using APP.Utils;
using AutoMapper;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.Holidays;
using DOMAIN.Entities.LeaveRequests;
using DOMAIN.Entities.LeaveTypes;
using DOMAIN.Entities.ShiftAssignments;
using DOMAIN.Entities.ShiftSchedules;
using DOMAIN.Entities.ShiftTypes;
using DOMAIN.Entities.Permissions;
using DOMAIN.Entities.Roles;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;
using OfficeOpenXml;
using SHARED;
using SHARED.Services.Identity;
using Xunit;

namespace APP.Tests.Repository;

/// <summary>Assigning, importing, swapping and editing a roster all pass the same check on the server.</summary>
public sealed partial class ShiftRosterTests
{
    [Theory]
    [InlineData(ScheduleFrequency.Week, 5)]
    [InlineData(ScheduleFrequency.Month, 0)]
    public async Task A_Monday_to_Friday_shift_is_rostered_on_its_working_days_only(ScheduleFrequency frequency, int expected)
    {
        await using var w = await World.Create();
        var schedule = await w.Schedule(frequency, w.Morning);
        var result = await w.Assign(schedule, w.Morning, w.Ama);

        Assert.True(result.IsSuccess);
        var days = await w.DaysOf(w.Ama);
        Assert.All(days, day => Assert.InRange(day.DayOfWeek, DayOfWeek.Monday, DayOfWeek.Friday));
        Assert.Equal(days.Count, Assert.Single(result.Value.Assigned).Days);
        if (expected > 0) Assert.Equal(expected, days.Count); else Assert.True(days.Count >= 20);
    }

    [Fact]
    public async Task Public_holidays_are_left_free_and_reported()
    {
        await using var w = await World.Create();
        w.Db.Add(new Holiday { Id = Guid.NewGuid(), Name = "Holiday", Date = w.Monday.AddDays(1) });
        await w.Db.SaveChangesAsync();
        var result = await w.Assign(await w.Schedule(ScheduleFrequency.Week, w.Morning), w.Morning, w.Ama);

        Assert.Equal([w.Monday.AddDays(1)], result.Value.HolidaysOff);
        Assert.DoesNotContain(w.Monday.AddDays(1), await w.DaysOf(w.Ama));
        Assert.Equal(4, (await w.DaysOf(w.Ama)).Count);
    }

    [Fact]
    public async Task Rosters_over_the_daily_or_weekly_limit_are_refused_with_the_reason()
    {
        await using var w = await World.Create();
        var weekly = await w.Assign(await w.Schedule(ScheduleFrequency.Week, w.EveryDay), w.EveryDay, w.Ama);
        Assert.Contains("weekly limit", weekly.Error.Description);
        var daily = await w.Assign(await w.Schedule(ScheduleFrequency.Week, w.Long), w.Long, w.Ama);
        Assert.Contains("daily limit", daily.Error.Description);
        Assert.Empty(await w.DaysOf(w.Ama));
    }

    [Fact]
    public async Task Leave_takes_out_those_days_and_not_the_whole_period()
    {
        await using var w = await World.Create();
        await w.Leave(w.Ama, w.Monday.AddDays(2), w.Monday.AddDays(2));
        await w.Leave(w.Kofi, w.Monday.AddDays(3), w.Monday.AddDays(3), RequestCategory.ExitPassRequest);
        var result = await w.Assign(await w.Schedule(ScheduleFrequency.Month, w.Morning), w.Morning, w.Ama, w.Kofi);

        var (ama, kofi) = (await w.DaysOf(w.Ama), await w.DaysOf(w.Kofi));
        Assert.DoesNotContain(w.Monday.AddDays(2), ama);
        Assert.Contains(w.Monday.AddDays(3), kofi);
        Assert.Equal(kofi.Count - 1, ama.Count);
        Assert.Equal(1, result.Value.Assigned.Single(item => item.EmployeeId == w.Ama.Id).DaysAway);
    }

    [Fact]
    public async Task Inactive_suspended_and_other_department_staff_are_skipped_and_named()
    {
        await using var w = await World.Create();
        w.Kofi.Status = EmployeeStatus.Inactive;
        var (elsewhere, suspended) = (w.Person("Esi"), w.Person("Yaw"));
        elsewhere.DepartmentId = w.Other.Id;
        (suspended.ActiveStatus, suspended.SuspensionStartDate, suspended.SuspensionEndDate) = (EmployeeActiveStatus.Suspension, w.Monday, w.Monday.AddDays(30));
        await w.Db.SaveChangesAsync();

        var result = await w.Assign(await w.Schedule(ScheduleFrequency.Week, w.Morning), w.Morning, w.Ama, w.Kofi, elsewhere, suspended);
        Assert.Equal(w.Ama.Id, Assert.Single(result.Value.Assigned).EmployeeId);
        var reasons = result.Value.Skipped.ToDictionary(item => item.EmployeeId!.Value, item => item.Reason);
        Assert.Equal("Not an active employee.", reasons[w.Kofi.Id]);
        Assert.Equal("Not in the schedule's department.", reasons[elsewhere.Id]);
        Assert.Contains("suspended", reasons[suspended.Id]);
    }

    [Fact]
    public async Task A_shift_type_from_outside_the_schedule_is_refused()
    {
        await using var w = await World.Create();
        Assert.Equal("ShiftType.NotInSchedule", (await w.Assign(await w.Schedule(ScheduleFrequency.Week, w.Morning), w.Night, w.Ama)).Error.Code);
    }

    [Fact]
    public async Task People_can_join_a_shift_that_has_staff_and_nobody_is_saved_twice()
    {
        await using var w = await World.Create();
        var schedule = await w.Schedule(ScheduleFrequency.Week, w.Morning);
        var first = await w.Assign(schedule, w.Morning, w.Ama);
        Assert.True(first.IsSuccess, first.Error?.Description);
        var second = await w.Assign(schedule, w.Morning, w.Ama, w.Kofi);

        Assert.Equal(w.Kofi.Id, Assert.Single(second.Value.Assigned).EmployeeId);
        Assert.Contains("Already on a shift", Assert.Single(second.Value.Skipped).Reason);
        Assert.Equal(5, (await w.DaysOf(w.Ama)).Count);
    }

    [Fact]
    public async Task A_swap_meets_the_same_limits_as_an_assignment()
    {
        await using var w = await World.Create();
        var nights = await w.Schedule(ScheduleFrequency.Week, w.Night);
        Assert.True((await w.Assign(nights, w.Night, w.Ama)).IsSuccess);
        await w.Save(await w.Schedule(ScheduleFrequency.Week, w.Dawn), w.Dawn, w.Kofi, w.Monday.AddDays(1));

        var overlap = await w.Swap(nights, w.Night, w.Ama, w.Kofi, w.Monday);
        Assert.Contains("Already on a shift", overlap.Error.Description);
        Assert.Contains("16 hours", (await w.Swap(nights, w.Night, w.Ama, w.Kofi, w.Monday.AddDays(1))).Error.Description);
        Assert.True((await w.Swap(nights, w.Night, w.Ama, w.Kofi, w.Monday.AddDays(3))).IsSuccess);
        Assert.Contains(w.Monday.AddDays(3), await w.DaysOf(w.Kofi));

        var away = w.Person("Esi");
        var left = w.Person("Yaw");
        left.Status = EmployeeStatus.Inactive;
        await w.Leave(away, w.Monday, w.Monday);
        Assert.Contains("leave", (await w.Swap(nights, w.Night, w.Ama, away, w.Monday)).Error.Description);
        Assert.Contains("active", (await w.Swap(nights, w.Night, w.Ama, left, w.Monday)).Error.Description);
        Assert.Contains(w.Monday, await w.DaysOf(w.Ama));
    }

    [Fact]
    public async Task People_are_taken_off_and_added_for_the_days_asked()
    {
        await using var w = await World.Create();
        var schedule = await w.Schedule(ScheduleFrequency.Week, w.Morning);
        await w.Assign(schedule, w.Morning, w.Ama);

        var removed = await w.Repo.UpdateShiftAssignment(schedule, new UpdateShiftAssignment { ShiftCategoryId = w.Category.Id, ScheduleDate = w.Monday, RemoveEmployeeIds = [w.Ama.Id] });
        Assert.Equal(1, removed.Value.RemovedShifts);
        Assert.Equal(4, (await w.DaysOf(w.Ama)).Count);
        var view = await w.Repo.GetShiftScheduleDayView(schedule, w.Monday);
        Assert.DoesNotContain(view.Value, item => item.ScheduleDate == w.Monday);

        var added = await w.Repo.UpdateShiftAssignment(schedule, new UpdateShiftAssignment
        {
            ShiftCategoryId = w.Category.Id, ScheduleDate = w.Monday.AddDays(1), EndDate = w.Monday.AddDays(6), AddEmployeeIds = [w.Kofi.Id], RemoveEmployeeIds = [w.Ama.Id],
        });
        Assert.True(added.IsSuccess);
        Assert.Empty(await w.DaysOf(w.Ama));
        Assert.Equal(Enumerable.Range(1, 4).Select(day => w.Monday.AddDays(day)), await w.DaysOf(w.Kofi));
        Assert.All(w.Db.ShiftAssignments.Where(item => item.EmployeeId == w.Kofi.Id), item => Assert.Equal(w.Morning.Id, item.ShiftTypeId));
    }

    [Fact]
    public async Task Only_days_still_to_come_can_change()
    {
        await using var w = await World.Create();
        var running = await w.Schedule(ScheduleFrequency.Month, w.Morning);
        var row = await w.Db.ShiftSchedules.SingleAsync(item => item.Id == running);
        var today = DateTime.SpecifyKind(DateTime.UtcNow.Date, DateTimeKind.Utc);
        (row.StartDate, row.EndDate) = (today.AddDays(-10), today.AddDays(20));
        await w.Db.SaveChangesAsync();

        Assert.True((await w.Assign(running, w.Morning, w.Ama)).IsSuccess);
        Assert.All(await w.DaysOf(w.Ama), day => Assert.True(day >= today));
        Assert.Equal("ShiftAssignment.Past", (await w.Swap(running, w.Morning, w.Ama, w.Kofi, today.AddDays(-1))).Error.Code);

        row.EndDate = today.AddDays(-1);
        await w.Db.SaveChangesAsync();
        Assert.Equal("ShiftSchedule.Closed", (await w.Assign(running, w.Morning, w.Kofi)).Error.Code);
    }

    [Fact]
    public async Task Moving_a_schedule_moves_its_end_and_is_refused_once_people_are_on_it()
    {
        await using var w = await World.Create();
        var id = await w.Schedule(ScheduleFrequency.Week, w.Morning);
        CreateShiftScheduleRequest Request(string name, int start, ScheduleFrequency frequency, params ShiftType[] types) =>
            new() { ScheduleName = name, DepartmentId = w.Department.Id, Frequency = frequency, StartDate = w.Monday.AddDays(start), ShiftTypeIds = types.Select(item => item.Id).ToList() };

        Assert.True((await w.Repo.UpdateShiftSchedule(id, Request("Moved", 14, ScheduleFrequency.Biweek, w.Morning))).IsSuccess);
        var row = await w.Db.ShiftSchedules.SingleAsync(item => item.Id == id);
        Assert.Equal((w.Monday.AddDays(14), w.Monday.AddDays(27)), (row.StartDate, row.EndDate));

        Assert.True((await w.Assign(id, w.Morning, w.Ama)).IsSuccess);
        Assert.Equal("ShiftSchedule.HasAssignments", (await w.Repo.UpdateShiftSchedule(id, Request("Moved", 21, ScheduleFrequency.Biweek, w.Morning))).Error.Code);
        Assert.Equal("ShiftSchedule.HasAssignments", (await w.Repo.UpdateShiftSchedule(id, Request("Moved", 14, ScheduleFrequency.Biweek, w.Night))).Error.Code);
        Assert.True((await w.Repo.UpdateShiftSchedule(id, Request("Renamed", 14, ScheduleFrequency.Biweek, w.Morning, w.Night))).IsSuccess);
        Assert.Equal("Renamed", (await w.Db.ShiftSchedules.SingleAsync(item => item.Id == id)).ScheduleName);
    }

    [Fact]
    public async Task A_deleted_policy_stops_applying()
    {
        await using var w = await World.Create();
        var policies = new WorkingHoursPolicyRepository(w.Db, World.Mapper);
        Assert.True((await policies.DeletePolicy((await w.Db.WorkingHoursPolicies.SingleAsync()).Id, Guid.NewGuid())).IsSuccess);
        Assert.Empty((await policies.GetPolicies()).Value);
        Assert.True((await w.Assign(await w.Schedule(ScheduleFrequency.Week, w.Long), w.Long, w.Ama)).IsSuccess);
    }

    [Fact]
    public async Task A_rostered_shift_keeps_its_hours_and_days()
    {
        await using var w = await World.Create();
        await w.Assign(await w.Schedule(ScheduleFrequency.Week, w.Morning), w.Morning, w.Ama);
        var types = new ShiftTypeRepository(w.Db, World.Mapper);
        CreateShiftTypeRequest Request(string name, string end) => new() { ShiftName = name, StartTime = "06:00 AM", EndTime = end, ApplicableDays = [.. World.WorkingWeek] };
        Assert.Equal("ShiftType.Rostered", (await types.UpdateShiftType(w.Morning.Id, Request("Morning", "08:00 PM"))).Error.Code);
        Assert.True((await types.UpdateShiftType(w.Morning.Id, Request("Early", "02:00 PM"))).IsSuccess);
        Assert.Equal("ShiftType.InvalidTime", (await types.UpdateShiftType(w.Night.Id, Request("Night", "06:00 AM"))).Error.Code);
    }

    [Fact]
    public async Task An_import_saves_the_good_rows_and_lists_the_others()
    {
        await using var w = await World.Create();
        var schedule = await w.Schedule(ScheduleFrequency.Week, w.Morning, w.Long);
        var file = Workbook(["Ama", "Packing", "Morning"], ["Nobody", "Packing", "Morning"], ["Kofi", "Packing", "Long"], ["", "", ""],
            ["Kofi", "Packing", "Night"], ["Kofi", "Cleaning", "Morning"], ["ama", "packing", "morning"]);
        var result = await w.Repo.ImportShiftAssignmentsFromExcel(file, w.Department.Id, schedule);

        Assert.Equal(w.Ama.Id, Assert.Single(result.Value.Assigned).EmployeeId);
        Assert.Equal([3, 4, 6, 7, 8], result.Value.Skipped.Select(item => item.Row!.Value));
        Assert.Collection(result.Value.Skipped.Select(item => item.Reason),
            reason => Assert.Contains("No employee", reason), reason => Assert.Contains("daily limit", reason),
            reason => Assert.Contains("not part of the schedule", reason), reason => Assert.Contains("'Cleaning' was not found", reason),
            reason => Assert.Contains("Already on a shift", reason));
        Assert.Equal(5, (await w.DaysOf(w.Ama)).Count);

        Assert.Equal("ShiftAssignment.NobodyAssigned", (await w.Repo.ImportShiftAssignmentsFromExcel(Workbook(["Nobody", "Packing", "Morning"]), w.Department.Id, schedule)).Error.Code);
        Assert.Equal("ShiftSchedule.OtherDepartment", (await w.Repo.ImportShiftAssignmentsFromExcel(file, w.Other.Id, schedule)).Error.Code);
    }

    [Fact]
    public async Task The_list_to_choose_from_holds_active_staff_and_for_a_day_only_those_free()
    {
        await using var w = await World.Create();
        var (away, left) = (w.Person("Esi"), w.Person("Yaw"));
        left.Status = EmployeeStatus.Inactive;
        await w.Leave(away, w.Monday, w.Monday);
        var schedule = await w.Schedule(ScheduleFrequency.Week, w.Morning);
        await w.Assign(schedule, w.Morning, w.Ama);
        var employees = w.Employees;

        async Task<string[]> Names(DateTime? date) => (await employees.GetAvailableEmployeesByDepartment(schedule, date)).Value.Select(item => item.FirstName).Order().ToArray();
        Assert.Equal(["Ama", "Esi", "Kofi"], await Names(null));
        Assert.Equal(["Kofi"], await Names(new DateTime(w.Monday.Ticks)));
        Assert.Equal(["Ama", "Esi", "Kofi"], await Names(w.Monday.AddDays(5)));
    }

    [Fact]
    public async Task A_schedule_starts_tomorrow_or_later()
    {
        await using var w = await World.Create();
        foreach (var days in new[] { -30, 0 })
            Assert.Equal("ShiftSchedule.StartTooEarly", (await w.Repo.CreateShiftSchedule(new CreateShiftScheduleRequest
            {
                ScheduleName = "Early", DepartmentId = w.Department.Id, StartDate = DateTime.UtcNow.Date.AddDays(days), ShiftTypeIds = [w.Morning.Id],
            })).Error.Code);
    }

    /// <summary>Set <c>ORYX_SHIFT_TEST_CONNECTION</c> to a disposable local database named oryx_shift_test.</summary>
    [LocalShiftFact]
    public async Task PostgreSQL_runs_every_roster_change_and_lets_one_of_two_planners_through()
    {
        var connection = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable(LocalShiftFactAttribute.Variable));
        if (connection.Host is not ("127.0.0.1" or "localhost") || connection.Database != "oryx_shift_test")
            throw new InvalidOperationException("Only the dedicated local disposable fixture is permitted.");
        var actor = new Actor();
        ApplicationDbContext Open() => new(new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(connection.ConnectionString).Options, actor);
        await using var w = await World.Create(Open(), actor);

        var schedule = await w.Schedule(ScheduleFrequency.Month, w.Morning, w.Night);
        var requests = Enumerable.Range(0, 2).Select(async _ =>
        {
            await using var db = Open();
            return await World.Repository(db, actor).AssignEmployeesToShift(new AssignShiftRequest { ShiftScheduleId = schedule, ShiftCategoryId = w.Category.Id, ShiftTypeId = w.Morning.Id, EmployeeIds = [w.Ama.Id] });
        });
        var results = await Task.WhenAll(requests);
        Assert.Single(results, result => result.IsSuccess);
        Assert.Contains("Already on a shift", results.Single(result => result.IsFailure).Error.Description);
        var days = await w.DaysOf(w.Ama);
        Assert.Equal(days.Distinct().Count(), days.Count);

        await w.Leave(w.Kofi, w.Monday, w.Monday);
        Assert.Contains("leave", (await w.Swap(schedule, w.Morning, w.Ama, w.Kofi, w.Monday)).Error.Description);
        Assert.True((await w.Swap(schedule, w.Morning, w.Ama, w.Kofi, w.Monday.AddDays(1))).IsSuccess);
        Assert.Equal(4, (await w.Repo.UpdateShiftAssignment(schedule, new UpdateShiftAssignment
        {
            ShiftCategoryId = w.Category.Id, ShiftTypeId = w.Morning.Id, ScheduleDate = w.Monday.AddDays(2), EndDate = w.Monday.AddDays(7), RemoveEmployeeIds = [w.Ama.Id],
        })).Value.RemovedShifts);
        var next = await w.Schedule(ScheduleFrequency.Week, w.Night);
        var esi = w.Person("Esi");
        await w.Db.SaveChangesAsync();
        Assert.Single((await w.Repo.ImportShiftAssignmentsFromExcel(Workbook([esi.StaffNumber, "Packing", "Night"]), w.Department.Id, next)).Value.Assigned);
        Assert.Equal(["Ama"], (await w.Employees.GetAvailableEmployeesByDepartment(next, new DateTime(w.Monday.AddDays(2).Ticks))).Value.Select(item => item.FirstName).Where(name => name == "Ama"));
        Assert.Equal("ShiftSchedule.HasAssignments", (await w.Repo.UpdateShiftSchedule(next, new CreateShiftScheduleRequest
        {
            ScheduleName = "Later", DepartmentId = w.Department.Id, Frequency = ScheduleFrequency.Month, StartDate = w.Monday.AddDays(7), ShiftTypeIds = [w.Night.Id],
        })).Error.Code);
    }

    private static IFormFile Workbook(params string[][] rows)
    {
        ExcelPackage.License.SetNonCommercialPersonal("Oryx");
        using var package = new ExcelPackage();
        var sheet = package.Workbook.Worksheets.Add("Shifts");
        string[][] all = [["STAFF ID", "CATEGORY", "SHIFT TYPE"], .. rows];
        for (var row = 0; row < all.Length; row++)
            for (var column = 0; column < 3; column++)
                sheet.Cells[row + 1, column + 1].Value = all[row][column];
        var bytes = package.GetAsByteArray();
        return new FormFile(new MemoryStream(bytes), 0, bytes.Length, "file", "shifts.xlsx");
    }

    private sealed class World : IAsyncDisposable
    {
        public static readonly List<DayOfWeek> WorkingWeek = [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];
        public static readonly IMapper Mapper = HrTestWorld.Mapper;
        private readonly IBackgroundWorkerService _background = DispatchProxy.Create<IBackgroundWorkerService, Mailbox>();

        public IBackgroundWorkerService Background => _background;
        public required ApplicationDbContext Db { get; init; }
        public required Actor Actor { get; init; }

        /// <summary>The messages sent, with the login of everyone they went to.</summary>
        public List<(string Message, List<Guid> To)> Sent => ((Mailbox)(object)_background).Sent;
        public Guid Planner { get; private set; }
        public Department Department { get; } = new() { Id = Guid.NewGuid(), Name = "Production" };
        public Department Other { get; } = new() { Id = Guid.NewGuid(), Name = "Stores" };
        public ShiftCategory Category { get; } = new() { Id = Guid.NewGuid(), Name = "Packing" };
        public ShiftType Morning { get; } = Type("Morning", 6, 14);
        public ShiftType Night { get; } = Type("Night", 22, 6);
        public ShiftType Long { get; } = Type("Long", 6, 18);
        public ShiftType Dawn { get; } = Type("Dawn", 4, 12);
        public ShiftType EveryDay { get; } = Type("Every day", 6, 14, Enum.GetValues<DayOfWeek>());
        public Employee Ama { get; private set; } = null!;
        public Employee Kofi { get; private set; } = null!;
        public DateTime Monday { get; } = NextMonday();
        public ShiftScheduleRepository Repo => new(Db, Mapper, _background, Actor);
        public ShiftSwapRepository Swaps => new(Db, _background, Actor);
        public EmployeeRepository Employees
        {
            get
            {
                var constructor = typeof(EmployeeRepository).GetConstructors().Single();
                return (EmployeeRepository)constructor.Invoke(constructor.GetParameters().Select(object? (item) =>
                    item.ParameterType == typeof(ApplicationDbContext) ? Db : item.ParameterType == typeof(IMapper) ? Mapper : null).ToArray());
            }
        }

        public static ShiftScheduleRepository Repository(ApplicationDbContext db, Actor actor) =>
            new(db, Mapper, DispatchProxy.Create<IBackgroundWorkerService, Mailbox>(), actor);

        public static async Task<World> Create(ApplicationDbContext? db = null, Actor? actor = null)
        {
            actor ??= new Actor();
            db ??= new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString())
                .ConfigureWarnings(item => item.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options, actor);
            if (db.Database.IsRelational()) { await db.Database.EnsureDeletedAsync(); await db.Database.EnsureCreatedAsync(); }
            var w = new World { Db = db, Actor = actor };
            db.AddRange(w.Department, w.Other, w.Category, w.Morning, w.Night, w.Long, w.Dawn, w.EveryDay);
            db.Add(new WorkingHoursPolicy
            {
                Id = Guid.NewGuid(), MaxHoursPerDay = 8, MaxHoursPerWeek = 40, MinDailyRestHours = 12, MinWeeklyRestHours = 48,
                EffectiveFrom = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            });
            (w.Ama, w.Kofi) = (w.Person("Ama"), w.Person("Kofi"));
            await db.SaveChangesAsync();
            w.Actor.UserId = w.Planner = await w.User(null, PermissionKeys.CanPlanAllDepartmentShifts);
            return w;
        }

        /// <summary>A login whose role holds exactly these keys.</summary>
        public async Task<Guid> User(Guid? department, params string[] keys)
        {
            var user = new User { Id = Guid.NewGuid(), UserName = Guid.NewGuid().ToString(), FirstName = "Login", LastName = "Test", DepartmentId = department };
            var role = new Role { Id = Guid.NewGuid(), Name = Guid.NewGuid().ToString() };
            Db.AddRange(user, role, new IdentityUserRole<Guid> { UserId = user.Id, RoleId = role.Id });
            var claimId = (await Db.RoleClaims.MaxAsync(claim => (int?)claim.Id) ?? 0) + 1;
            foreach (var key in keys)
            {
                Db.RoleClaims.Add(new IdentityRoleClaim<Guid> { Id = claimId, RoleId = role.Id, ClaimType = AppConstants.Permission, ClaimValue = key });
                Db.PermissionTypes.Add(new PermissionType { RoleClaimId = claimId++, Key = key, Type = "Access" });
            }
            await Db.SaveChangesAsync();
            return user.Id;
        }

        /// <summary>Gives a person their own login, as staff have.</summary>
        public async Task<Guid> Login(Employee person)
        {
            var user = await User(person.DepartmentId, PermissionKeys.CanViewOwnShifts, PermissionKeys.CanRequestShiftSwap);
            (await Db.Employees.SingleAsync(item => item.Id == person.Id)).UserId = user;
            await Db.SaveChangesAsync();
            return user;
        }

        public Employee Person(string name)
        {
            var person = new Employee { Id = Guid.NewGuid(), FirstName = name, LastName = "Test", StaffNumber = name, Status = EmployeeStatus.Active, DepartmentId = Department.Id };
            Db.Add(person);
            return person;
        }

        public async Task Leave(Employee person, DateTime from, DateTime to, RequestCategory kind = RequestCategory.LeaveRequest)
        {
            var type = new LeaveType { Id = Guid.NewGuid(), Name = "Annual" };
            Db.AddRange(type, new LeaveRequest { Id = Guid.NewGuid(), EmployeeId = person.Id, LeaveTypeId = type.Id, StartDate = from, EndDate = to, LeaveStatus = LeaveStatus.Approved, RequestCategory = kind });
            await Db.SaveChangesAsync();
        }

        public async Task<Guid> Schedule(ScheduleFrequency frequency, params ShiftType[] types)
        {
            var result = await Repo.CreateShiftSchedule(new CreateShiftScheduleRequest
            {
                ScheduleName = Guid.NewGuid().ToString(), DepartmentId = Department.Id, Frequency = frequency, StartDate = Monday, ShiftTypeIds = types.Select(item => item.Id).ToList(),
            });
            Assert.True(result.IsSuccess);
            return result.Value;
        }

        public Task<Result<ShiftRosterResultDto>> Assign(Guid schedule, ShiftType type, params Employee[] people) => Repo.AssignEmployeesToShift(new AssignShiftRequest
        {
            ShiftScheduleId = schedule, ShiftTypeId = type.Id, ShiftCategoryId = Category.Id, EmployeeIds = people.Select(item => item.Id).ToList(),
        });

        public Task<Result> Swap(Guid schedule, ShiftType type, Employee from, Employee to, DateTime day) => Repo.SwapShift(new SwapShiftRequest
        {
            ShiftScheduleId = schedule, ShiftTypeId = type.Id, ShiftCategoryId = Category.Id, EmployeeId = from.Id, NewEmployeeId = to.Id, ScheduleDate = day,
        });

        public async Task Save(Guid schedule, ShiftType type, Employee person, DateTime day)
        {
            Db.Add(new ShiftAssignment { Id = Guid.NewGuid(), ShiftScheduleId = schedule, ShiftTypeId = type.Id, ShiftCategoryId = Category.Id, EmployeeId = person.Id, ScheduleDate = day });
            await Db.SaveChangesAsync();
        }

        public Task<List<DateTime>> DaysOf(Employee person) => Db.ShiftAssignments.AsNoTracking()
            .Where(item => item.EmployeeId == person.Id).Select(item => item.ScheduleDate).OrderBy(day => day).ToListAsync();

        public ValueTask DisposeAsync() => Db.DisposeAsync();

        private static ShiftType Type(string name, int start, int end, params DayOfWeek[] days) => new()
        {
            Id = Guid.NewGuid(), ShiftName = name, StartTime = new TimeOnly(start, 0), EndTime = new TimeOnly(end, 0), ApplicableDays = days.Length > 0 ? [.. days] : [.. WorkingWeek],
        };

        private static DateTime NextMonday()
        {
            var day = DateTime.SpecifyKind(DateTime.UtcNow.Date, DateTimeKind.Utc).AddDays(30);
            while (day.DayOfWeek != DayOfWeek.Monday) day = day.AddDays(1);
            return day;
        }
    }

    private sealed class Actor : ICurrentUserService
    {
        public Guid? UserId { get; set; }
        public Guid? DepartmentId => null;
        public string DepartmentType => "NonProduction";
    }

    public class Mailbox : DispatchProxy
    {
        public List<(string Message, List<Guid> To)> Sent { get; } = [];

        protected override object? Invoke(MethodInfo? method, object?[]? arguments)
        {
            if (method?.Name == nameof(IBackgroundWorkerService.EnqueueNotification))
                Sent.Add(((string)arguments![0]!, ((List<User>?)arguments[3] ?? []).Select(user => user.Id).ToList()));
            return method?.ReturnType == typeof(Task) ? Task.CompletedTask : null;
        }
    }

    private sealed class LocalShiftFactAttribute : FactAttribute
    {
        public const string Variable = "ORYX_SHIFT_TEST_CONNECTION";
        public LocalShiftFactAttribute()
        {
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(Variable))) Skip = "Set the dedicated local disposable shift fixture connection.";
        }
    }
}
