using DOMAIN.Entities.StaffTraining;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;

namespace APP.Services.Training;

/// <summary>Which training people hold. The batch-step check, the staffing check and the lists all read it here.</summary>
public sealed class CurrentTraining
{
    private readonly ILookup<(Guid Employee, Guid Skill), (DateTime From, DateTime? To)> _held;

    private CurrentTraining(IEnumerable<(Guid Employee, Guid Skill, DateTime From, DateTime? To)> held) =>
        _held = held.ToLookup(item => (item.Employee, item.Skill), item => (item.From, item.To));

    public static async Task<CurrentTraining> Load(ApplicationDbContext context, IReadOnlyCollection<Guid> employees, IReadOnlyCollection<Guid> skills,
        CancellationToken token = default)
    {
        var records = await context.TrainingRecords.AsNoTracking()
            .Where(item => employees.Contains(item.EmployeeId) && skills.Contains(item.SkillId) && item.WithdrawnAt == null)
            .Select(item => new { item.EmployeeId, item.SkillId, item.CompletedOn, item.ExpiresOn }).ToListAsync(token);
        return new CurrentTraining(records.Select(item => (item.EmployeeId, item.SkillId, item.CompletedOn.Date, item.ExpiresOn?.Date)));
    }

    /// <summary>Training counts from the day it was completed to the last day it is valid, both included.</summary>
    public bool Holds(Guid employee, Guid skill, DateTime day) =>
        _held[(employee, skill)].Any(item => item.From <= day.Date && (item.To is null || item.To >= day.Date));

    /// <summary>The same rule for a query.</summary>
    public static IQueryable<TrainingRecord> On(IQueryable<TrainingRecord> records, DateTime day) =>
        records.Where(item => item.WithdrawnAt == null && item.CompletedOn <= day && (item.ExpiresOn == null || item.ExpiresOn >= day));
}
