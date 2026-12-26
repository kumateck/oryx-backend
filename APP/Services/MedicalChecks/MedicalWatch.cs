using DOMAIN.Entities.Employees;
using DOMAIN.Entities.MedicalChecks;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;

namespace APP.Services.MedicalChecks;

/// <summary>Who needs a medical check now or soon: the same answer on the list and in the reminders.</summary>
public static class MedicalWatch
{
    public sealed record Due(Employee Person, MedicalCheckType Type, MedicalCheck Last, MedicalDueState State);

    /// <summary>
    /// Only the latest check of a kind counts. A check is wanted when the kind covers the person and none was done, or when
    /// the latest one says when to come back, even if they have since moved to a department that does not need it.
    /// </summary>
    public static async Task<List<Due>> For(ApplicationDbContext context, DateTime now, CancellationToken token = default)
    {
        var types = await context.MedicalCheckTypes.AsNoTracking().Include(item => item.Departments).Where(item => item.IsActive).ToListAsync(token);
        if (types.Count == 0) return [];
        var people = await context.Employees.AsNoTracking().IgnoreAutoIncludes().Include(item => item.Department).Where(item => item.Status == EmployeeStatus.Active).ToListAsync(token);
        var latest = (await context.MedicalChecks.AsNoTracking().Where(item => item.Employee.Status == EmployeeStatus.Active).ToListAsync(token))
            .GroupBy(item => (item.EmployeeId, item.MedicalCheckTypeId)).ToDictionary(group => group.Key, group => group.OrderByDescending(item => item.CheckedOn).ThenByDescending(item => item.CreatedAt).First());
        return people.SelectMany(person => types.Select(type => (person, type, last: latest.GetValueOrDefault((person.Id, type.Id)))))
            .Select(item => (item, state: State(item.person, item.type, item.last, now))).Where(item => item.state is not null)
            .Select(item => new Due(item.item.person, item.item.type, item.item.last, item.state!.Value)).ToList();
    }

    public static MedicalDueState? State(Employee person, MedicalCheckType type, MedicalCheck last, DateTime now)
    {
        if (last is null)
            return type.ForEveryone || type.Departments.Any(item => item.DepartmentId == person.DepartmentId) ? MedicalDueState.NeverDone : null;
        if (last.NextDueOn is not { } due) return null;
        return due.Date < now.Date ? MedicalDueState.Overdue : due.Date <= now.Date.AddDays(type.ReminderDays) ? MedicalDueState.DueSoon : null;
    }
}
