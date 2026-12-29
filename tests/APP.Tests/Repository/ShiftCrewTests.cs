using APP.Repository;
using APP.Utils;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.Holidays;
using DOMAIN.Entities.ShiftAssignments;
using DOMAIN.Entities.ShiftCrews;
using DOMAIN.Entities.ShiftPatterns;
using DOMAIN.Entities.ShiftSchedules;
using DOMAIN.Entities.ShiftTypes;
using INFRASTRUCTURE.Migrations;
using Microsoft.EntityFrameworkCore;
using SHARED;
using Xunit;

namespace APP.Tests.Repository;

/// <summary>Crews follow a rotating pattern onto a schedule and meet the same limits as anyone assigned by hand.</summary>
public sealed partial class ShiftRosterTests
{
    private static readonly int?[] ThreeShiftWeeks = [0, 0, 0, 0, 0, null, null, 1, 1, 1, 1, 1, null, null, 2, 2, 2, 2, 2, null, null];

    private static async Task<ShiftType> Afternoon(World w)
    {
        var type = new ShiftType { Id = Guid.NewGuid(), ShiftName = "Afternoon", StartTime = new TimeOnly(14, 0), EndTime = new TimeOnly(22, 0), ApplicableDays = [.. World.WorkingWeek] };
        w.Db.Add(type);
        await w.Db.SaveChangesAsync();
        return type;
    }

    private static async Task<Guid> Pattern(World w, IEnumerable<ShiftType?> days)
    {
        var result = await new ShiftPatternRepository(w.Db).CreateShiftPattern(new CreateShiftPatternRequest { Name = Guid.NewGuid().ToString(), Days = days.Select(day => day?.Id).ToList() });
        Assert.True(result.IsSuccess, result.Error?.Description);
        return result.Value;
    }

    private static async Task<Guid> Crew(World w, string name, params Employee[] people)
    {
        await w.Db.SaveChangesAsync();
        var result = await new ShiftCrewRepository(w.Db).CreateShiftCrew(new CreateShiftCrewRequest { Name = name, DepartmentId = w.Department.Id, EmployeeIds = people.Select(person => person.Id).ToList() });
        Assert.True(result.IsSuccess, result.Error?.Description);
        return result.Value;
    }

    private static Task<Result<ShiftRosterResultDto>> Roster(World w, Guid schedule, Guid pattern, bool replace, params (Guid Crew, int Day)[] crews) =>
        w.Repo.RosterCrews(schedule, new RosterCrewsRequest
        {
            ShiftPatternId = pattern, ShiftCategoryId = w.Category.Id, PatternStartDate = w.Monday, ReplaceExisting = replace,
            Crews = crews.Select(crew => new RosterCrew { ShiftCrewId = crew.Crew, StartsOnDay = crew.Day }).ToList(),
        });

    [Fact]
    public async Task Three_crews_cover_three_shifts_for_a_month_in_one_step()
    {
        await using var w = await World.Create();
        var types = new[] { w.Morning, await Afternoon(w), w.Night };
        var pattern = await Pattern(w, ThreeShiftWeeks.Select(day => day is { } index ? types[index] : null));
        var people = new[] { w.Ama, w.Kofi, w.Person("Esi") };
        var crews = new List<(Guid, int)>();
        for (var index = 0; index < 3; index++) crews.Add((await Crew(w, $"Crew {index}", people[index]), 1 + 7 * index));
        var schedule = await w.Schedule(ScheduleFrequency.Month, types);

        var result = await Roster(w, schedule, pattern, false, [.. crews]);
        Assert.True(result.IsSuccess, result.Error?.Description);
        Assert.Empty(result.Value.Skipped);
        Assert.Contains("3 night shifts in a row", Assert.Single(result.Value.Warnings));

        var rows = await w.Db.ShiftAssignments.AsNoTracking().ToListAsync();
        foreach (var day in rows.GroupBy(row => row.ScheduleDate))
            Assert.Equal(types.Select(type => type.Id).Order(), day.Select(row => row.ShiftTypeId).Order());
        Assert.Equal([w.Morning.Id, types[1].Id, w.Night.Id],
            rows.Where(row => row.EmployeeId == w.Ama.Id && (row.ScheduleDate - w.Monday).Days % 7 == 0 && row.ScheduleDate < w.Monday.AddDays(21)).OrderBy(row => row.ScheduleDate).Select(row => row.ShiftTypeId));
    }

    [Fact]
    public async Task Rostering_again_replaces_only_the_people_who_pass()
    {
        await using var w = await World.Create();
        var (mornings, nights) = (await Pattern(w, [.. Enumerable.Repeat(w.Morning, 5), null, null]), await Pattern(w, [.. Enumerable.Repeat(w.Night, 5), null, null]));
        var crew = await Crew(w, "A", w.Ama, w.Kofi);
        var schedule = await w.Schedule(ScheduleFrequency.Week, w.Morning, w.Night);
        Assert.True((await Roster(w, schedule, mornings, false, (crew, 1))).IsSuccess);
        Assert.Equal("ShiftAssignment.NobodyAssigned", (await Roster(w, schedule, mornings, false, (crew, 1))).Error.Code);

        w.Kofi.Status = EmployeeStatus.Inactive;
        await w.Db.SaveChangesAsync();
        var again = await Roster(w, schedule, nights, true, (crew, 1));
        Assert.Equal((w.Ama.Id, 5), (Assert.Single(again.Value.Assigned).EmployeeId, again.Value.RemovedShifts));
        Assert.Equal(w.Kofi.Id, Assert.Single(again.Value.Skipped).EmployeeId);
        var rows = await w.Db.ShiftAssignments.AsNoTracking().ToListAsync();
        Assert.All(rows.Where(row => row.EmployeeId == w.Ama.Id), row => Assert.Equal(w.Night.Id, row.ShiftTypeId));
        Assert.Equal(5, rows.Count(row => row.EmployeeId == w.Kofi.Id && row.ShiftTypeId == w.Morning.Id));
    }

    [Fact]
    public async Task A_crew_meets_the_limits_and_belongs_to_the_schedule()
    {
        await using var w = await World.Create();
        var crew = await Crew(w, "A", w.Ama);
        var schedule = await w.Schedule(ScheduleFrequency.Week, w.EveryDay);
        Assert.Contains("weekly limit", (await Roster(w, schedule, await Pattern(w, [w.EveryDay]), false, (crew, 1))).Error.Description);
        Assert.Equal("ShiftType.NotInSchedule", (await Roster(w, schedule, await Pattern(w, [w.Night, null]), false, (crew, 1))).Error.Code);
        var halves = await Pattern(w, [w.EveryDay, null]);
        Assert.Equal("ShiftPattern.StartsOnDay", (await Roster(w, schedule, halves, false, (crew, 3))).Error.Code);
        Assert.Equal("ShiftCrew.Choose", (await Roster(w, schedule, halves, false, (crew, 1), (crew, 2))).Error.Code);
        Assert.Equal("ShiftCrew.Empty", (await Roster(w, schedule, halves, false, (await Crew(w, "Empty"), 1))).Error.Code);

        w.Kofi.DepartmentId = w.Other.Id;
        await w.Db.SaveChangesAsync();
        var stores = await new ShiftCrewRepository(w.Db).CreateShiftCrew(new CreateShiftCrewRequest { Name = "Stores", DepartmentId = w.Other.Id, EmployeeIds = [w.Kofi.Id] });
        Assert.Equal("ShiftCrew.OtherDepartment", (await Roster(w, schedule, halves, false, (stores.Value, 1))).Error.Code);
        Assert.Empty(await w.DaysOf(w.Ama));
    }

    [Fact]
    public async Task Holidays_are_worked_only_on_shifts_that_run_on_them()
    {
        await using var w = await World.Create();
        w.Db.Add(new Holiday { Id = Guid.NewGuid(), Name = "Holiday", Date = w.Monday.AddDays(1) });
        w.Night.RunsOnHolidays = true;
        await w.Db.SaveChangesAsync();
        var schedule = await w.Schedule(ScheduleFrequency.Week, w.Morning, w.Night);
        Assert.Equal([w.Monday.AddDays(1)], (await w.Assign(schedule, w.Morning, w.Ama)).Value.HolidaysOff);
        Assert.Empty((await w.Assign(schedule, w.Night, w.Kofi)).Value.HolidaysOff);
        Assert.Equal((4, 5), ((await w.DaysOf(w.Ama)).Count, (await w.DaysOf(w.Kofi)).Count));
    }

    [Fact]
    public async Task The_first_crew_can_choose_active_people_before_any_memberships_exist()
    {
        await using var w = await World.Create();
        w.Person("Inactive").Status = EmployeeStatus.Inactive;
        w.Person("Other").DepartmentId = w.Other.Id;
        await w.Db.SaveChangesAsync();
        var result = await new ShiftCrewRepository(w.Db).GetCandidates(w.Department.Id);
        Assert.Equal([w.Ama.Id, w.Kofi.Id], result.Value.Select(person => person.EmployeeId));
        Assert.All(result.Value, person => Assert.Null(person.ShiftCrewId));
    }

    [Fact]
    public async Task A_person_is_in_one_crew_and_leaves_it_when_the_crew_is_deleted()
    {
        await using var w = await World.Create();
        var crews = new ShiftCrewRepository(w.Db);
        var first = await Crew(w, "A", w.Ama);
        CreateShiftCrewRequest Request(string name, params Employee[] people) => new() { Name = name, DepartmentId = w.Department.Id, EmployeeIds = people.Select(person => person.Id).ToList() };

        var taken = await crews.CreateShiftCrew(Request("B", w.Ama));
        Assert.Equal("ShiftCrew.AlreadyInCrew", taken.Error.Code);
        Assert.Contains("Ama Test (A)", taken.Error.Description);
        Assert.Equal("ShiftCrew.Exists", (await crews.CreateShiftCrew(Request(" A "))).Error.Code);
        Assert.True((await crews.UpdateShiftCrew(first, Request("A", w.Ama, w.Kofi))).IsSuccess);
        Assert.Equal(["Ama Test", "Kofi Test"], Assert.Single((await crews.GetShiftCrews(w.Department.Id)).Value).Members.Select(member => member.Name));

        var esi = w.Person("Esi");
        await w.Db.SaveChangesAsync();
        Assert.Equal([(w.Ama.Id, (Guid?)first), (esi.Id, null), (w.Kofi.Id, first)],
            (await crews.GetCandidates(w.Department.Id)).Value.Select(person => (person.EmployeeId, person.ShiftCrewId)));

        w.Kofi.Status = EmployeeStatus.Inactive;
        await w.Db.SaveChangesAsync();
        Assert.Contains("Kofi Test", (await crews.UpdateShiftCrew(first, Request("A", w.Ama, w.Kofi))).Error.Description);
        Assert.False((await crews.GetShiftCrews(null)).Value.Single().Members.Single(member => member.EmployeeId == w.Kofi.Id).CanBeRostered);

        Assert.True((await crews.DeleteShiftCrew(first, Guid.NewGuid())).IsSuccess);
        Assert.Empty((await crews.GetShiftCrews(null)).Value);
        Assert.True((await crews.CreateShiftCrew(Request("B", w.Ama))).IsSuccess);
    }

    [Fact]
    public async Task A_pattern_reports_its_hours_and_problems_and_holds_on_to_its_shifts()
    {
        await using var w = await World.Create();
        var patterns = new ShiftPatternRepository(w.Db);
        var id = await Pattern(w, [.. Enumerable.Repeat(w.Morning, 5), null, null]);
        var good = Assert.Single((await patterns.GetShiftPatterns()).Value);
        Assert.Equal((40m, null), (good.AverageWeeklyHours, good.Problem));

        Assert.True((await patterns.UpdateShiftPattern(id, new CreateShiftPatternRequest { Name = "Daily", Days = [w.EveryDay.Id] })).IsSuccess);
        var bad = Assert.Single((await patterns.GetShiftPatterns()).Value);
        Assert.Equal((56m, 1), (bad.AverageWeeklyHours, bad.Days.Count));
        Assert.Contains("weekly limit", bad.Problem);

        Assert.Equal("ShiftPattern.NoShifts", (await patterns.CreateShiftPattern(new CreateShiftPatternRequest { Name = "Off", Days = [null, null] })).Error.Code);
        Assert.Equal("ShiftPattern.ShiftType", (await patterns.CreateShiftPattern(new CreateShiftPatternRequest { Name = "Gone", Days = [Guid.NewGuid()] })).Error.Code);
        var types = new ShiftTypeRepository(w.Db, World.Mapper);
        Assert.Equal("ShiftType.InUse", (await types.DeleteShiftType(w.EveryDay.Id, Guid.NewGuid())).Error.Code);
        Assert.True((await patterns.DeleteShiftPattern(id, Guid.NewGuid())).IsSuccess);
        Assert.True((await types.DeleteShiftType(w.EveryDay.Id, Guid.NewGuid())).IsSuccess);
    }

    [Theory]
    [InlineData(0, null)]
    [InlineData(30, "at least 60 minutes")]
    [InlineData(-5, "at least 60 minutes")]
    [InlineData(60, null)]
    [InlineData(300, "shorter than half")]
    public async Task An_unpaid_break_is_an_hour_or_more(int minutes, string? problem)
    {
        await using var w = await World.Create();
        var result = await new ShiftTypeRepository(w.Db, World.Mapper).CreateShiftType(new CreateShiftTypeRequest
        {
            ShiftName = "Office", StartTime = "08:00 AM", EndTime = "05:00 PM", ApplicableDays = [.. World.WorkingWeek], UnpaidBreakMinutes = minutes,
        });
        if (problem is null) Assert.True(result.IsSuccess); else Assert.Contains(problem, result.Error.Description);
        if (minutes != 60) return;
        var office = await w.Db.ShiftTypes.SingleAsync(type => type.Id == result.Value);
        Assert.True((await w.Assign(await w.Schedule(ScheduleFrequency.Month, office), office, w.Ama)).IsSuccess);
    }

    [Fact]
    public void New_keys_go_to_the_roles_that_plan_schedules()
    {
        var keys = PermissionUtils.GeneratePermissions().Select(permission => permission.Key).ToHashSet();
        Assert.Equal(8, AddShiftCrewsAndPatterns.Grants.Select(grant => grant.Granted).Distinct().Count());
        Assert.All(AddShiftCrewsAndPatterns.Grants, grant => Assert.True(keys.Contains(grant.Existing) && keys.Contains(grant.Granted)));
    }
}
