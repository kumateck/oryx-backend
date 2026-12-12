using APP.Services.Training;
using DOMAIN.Entities.ShiftSchedules;
using DOMAIN.Entities.StaffingNeeds;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;

namespace APP.Services.Shifts;

/// <summary>
/// Compares a roster with the smallest team each line needs. People on the department's other schedules count too, because
/// a line can be covered from more than one.
/// </summary>
public static class StaffingCheck
{
    public static async Task<List<StaffingGapDto>> Gaps(ApplicationDbContext context, ShiftSchedule schedule, DateTime from, DateTime to)
    {
        var needs = await context.StaffingNeeds.AsNoTracking().Include(item => item.ShiftCategory).Include(item => item.Skills).ThenInclude(item => item.Skill)
            .Where(item => item.DepartmentId == schedule.DepartmentId).ToListAsync();
        if (needs.Count == 0 || from > to) return [];

        var types = await context.ShiftSchedules.AsNoTracking().Where(item => item.Id == schedule.Id).SelectMany(item => item.ShiftTypes).ToListAsync();
        var end = ShiftRoster.Utc(to).AddDays(1);
        var shifts = await context.ShiftAssignments.AsNoTracking()
            .Where(item => item.ShiftSchedules.DepartmentId == schedule.DepartmentId && item.ShiftSchedules.ScheduleStatus != ScheduleStatus.Cancelled
                && item.ScheduleDate >= from && item.ScheduleDate < end)
            .Select(item => new { item.ScheduleDate, item.ShiftCategoryId, item.ShiftTypeId, item.EmployeeId }).ToListAsync();
        var teams = shifts.ToLookup(item => (item.ScheduleDate.Date, item.ShiftCategoryId, item.ShiftTypeId), item => item.EmployeeId);

        var supervisory = await context.Skills.Where(item => item.IsSupervisory).Select(item => item.Id).ToListAsync();
        var training = await CurrentTraining.Load(context, shifts.Select(item => item.EmployeeId).Distinct().ToList(),
            supervisory.Concat(needs.SelectMany(item => item.Skills).Select(item => item.SkillId)).Distinct().ToList());
        var days = await ShiftRoster.Load(context, schedule.DepartmentId, [], from, to);

        var gaps = new List<StaffingGapDto>();
        foreach (var line in needs.GroupBy(item => item.ShiftCategoryId))
        foreach (var type in types.OrderBy(item => item.StartTime))
        {
            // A need for this shift replaces the one for every shift.
            var need = line.FirstOrDefault(item => item.ShiftTypeId == type.Id) ?? line.FirstOrDefault(item => item.ShiftTypeId is null);
            if (need is null) continue;
            var found = new Dictionary<string, List<DateTime>>();
            foreach (var day in days.WorkingDays(type, from, to))
            {
                var team = teams[(day.Date, need.ShiftCategoryId, type.Id)].Distinct().ToList();
                foreach (var reason in Short(need, team, employee => supervisory.Any(skill => training.Holds(employee, skill, day)),
                             (employee, skill) => training.Holds(employee, skill, day)))
                {
                    if (!found.TryGetValue(reason, out var list)) found[reason] = list = [];
                    list.Add(day);
                }
            }
            gaps.AddRange(found.Select(item => new StaffingGapDto
            {
                LineName = need.ShiftCategory?.Name, ShiftName = type.ShiftName, Reason = item.Key, Days = item.Value,
            }));
        }
        return gaps.OrderBy(item => item.Days[0]).ThenBy(item => item.LineName).ToList();
    }

    private static IEnumerable<string> Short(StaffingNeed need, List<Guid> team, Func<Guid, bool> supervises, Func<Guid, Guid, bool> trained)
    {
        if (team.Count == 0)
        {
            yield return $"Nobody is on it. It needs {need.MinimumPeople}.";
            yield break;
        }
        if (team.Count < need.MinimumPeople) yield return $"{team.Count} of {need.MinimumPeople} people.";
        var supervisors = team.Count(supervises);
        if (supervisors < need.MinimumSupervisors) yield return $"{supervisors} of {need.MinimumSupervisors} supervisors.";
        foreach (var skill in need.Skills.OrderBy(item => item.Skill?.Name))
        {
            var held = team.Count(employee => trained(employee, skill.SkillId));
            if (held < skill.MinimumPeople) yield return $"{held} of {skill.MinimumPeople} trained in {skill.Skill?.Name}.";
        }
    }
}
