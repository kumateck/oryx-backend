using APP.Services.Shifts;
using DOMAIN.Entities.ShiftAssignments;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

public partial class ShiftScheduleRepository
{
    public async Task<Result<ShiftRosterResultDto>> RosterCrews(Guid id, RosterCrewsRequest request)
    {
        if (request.Crews is not { Count: > 0 } || request.Crews.DistinctBy(crew => crew.ShiftCrewId).Count() != request.Crews.Count)
            return Error.Validation("ShiftCrew.Choose", "Choose each crew once.");

        await using var transaction = await context.Database.BeginTransactionAsync();
        var opened = await OpenRoster(id, request.Reason);
        if (opened.IsFailure) return opened.Error;
        var schedule = opened.Value;
        if (!await context.ShiftCategories.AnyAsync(item => item.Id == request.ShiftCategoryId)) return CategoryNotFound;

        var pattern = await context.ShiftPatterns.AsNoTracking().AsSplitQuery()
            .Include(item => item.Days).ThenInclude(day => day.ShiftType).FirstOrDefaultAsync(item => item.Id == request.ShiftPatternId);
        if (pattern is null) return Error.NotFound("ShiftPattern.NotFound", "Shift pattern not found.");
        var cycle = pattern.Days.OrderBy(day => day.Position).Select(day => day.ShiftType).ToList();
        var missing = cycle.Where(type => type is not null && schedule.ShiftTypes.All(item => item.Id != type.Id)).Select(type => type.ShiftName).Distinct().ToList();
        if (missing.Count > 0)
            return Error.Validation("ShiftType.NotInSchedule", $"The pattern uses shifts that are not part of this schedule: {string.Join(", ", missing)}. Add them to the schedule first.");
        if (request.Crews.Any(crew => crew.StartsOnDay < 1 || crew.StartsOnDay > cycle.Count))
            return Error.Validation("ShiftPattern.StartsOnDay", $"Each crew starts on a day from 1 to {cycle.Count} of the pattern.");

        var crewIds = request.Crews.Select(crew => crew.ShiftCrewId).ToList();
        var crews = await context.ShiftCrews.AsNoTracking().Where(crew => crewIds.Contains(crew.Id))
            .Select(crew => new { crew.Id, crew.Name, crew.DepartmentId, Members = crew.Members.Select(member => member.EmployeeId).ToList() }).ToListAsync();
        if (crews.Count != crewIds.Count) return Error.NotFound("ShiftCrew.NotFound", "Shift crew not found.");
        if (crews.Any(crew => crew.DepartmentId != schedule.DepartmentId))
            return Error.Validation("ShiftCrew.OtherDepartment", "Choose crews from the schedule's department.");
        if (crews.FirstOrDefault(crew => crew.Members.Count == 0) is { } empty)
            return Error.Validation("ShiftCrew.Empty", $"{empty.Name} has nobody in it.");

        var (from, to) = OpenPeriod(schedule);
        var people = crews.SelectMany(crew => crew.Members).ToList();
        var existing = request.ReplaceExisting
            ? await context.ShiftAssignments.Where(item => item.ShiftScheduleId == id && people.Contains(item.EmployeeId)
                && item.ScheduleDate >= from && item.ScheduleDate < to.AddDays(1)).ToListAsync()
            : [];
        var roster = await ShiftRoster.Load(context, schedule.DepartmentId, people, from, to, existing.Select(item => item.Id).ToList());

        var result = new ShiftRosterResultDto();
        var holidays = new SortedSet<DateTime>();
        var notRunning = new SortedSet<string>();
        foreach (var requested in request.Crews)
        {
            var shifts = new List<ShiftOn>();
            foreach (var day in ShiftRoster.Days(from, to))
            {
                if (ShiftPatternRules.On(cycle, request.PatternStartDate, requested.StartsOnDay, day) is not { } type) continue;
                if (!ShiftRoster.RunsOn(type, day)) notRunning.Add($"{type.ShiftName} does not run on {day.DayOfWeek}, so those days of the pattern are left free.");
                else if (roster.IsHolidayOff(type, day)) holidays.Add(day);
                else shifts.Add(new ShiftOn(day, schedule.ShiftTypes.First(item => item.Id == type.Id)));
            }
            foreach (var employeeId in crews.First(crew => crew.Id == requested.ShiftCrewId).Members)
                Add(result, schedule, request.ShiftCategoryId, employeeId, roster.Plan(employeeId, shifts));
        }
        if (result.Assigned.Count == 0) return NobodyAssigned(result.Skipped);

        var rostered = result.Assigned.Select(item => item.EmployeeId).ToHashSet();
        var replaced = existing.Where(item => rostered.Contains(item.EmployeeId)).ToList();
        context.ShiftAssignments.RemoveRange(replaced);
        result.RemovedShifts = replaced.Count;
        result.HolidaysOff = holidays.ToList();
        result.Warnings.AddRange(notRunning);
        WarnAboutNights(result);

        await SaveRoster(transaction, schedule, request.Reason);
        return result;
    }

    /// <summary>Advice only: long runs of nights are tiring but not against the working-hours policy.</summary>
    private static void WarnAboutNights(ShiftRosterResultDto result)
    {
        var tired = result.Assigned.Where(item => item.NightsInRow > ShiftPatternRules.NightsAdvised).ToList();
        if (tired.Count == 0) return;
        var names = string.Join(", ", tired.Take(ReasonsShown).Select(item => item.Name)) + (tired.Count > ReasonsShown ? $" and {tired.Count - ReasonsShown} more" : "");
        result.Warnings.Add($"More than {ShiftPatternRules.NightsAdvised} night shifts in a row: {names}.");
    }
}
