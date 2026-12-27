using APP.IRepository;
using APP.Services.Shifts;
using APP.Services.Training;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.StaffTraining;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;
using SHARED.Services.Identity;

namespace APP.Repository;

/// <summary>What people can be trained for, and who has been trained and until when.</summary>
public partial class TrainingRepository(ApplicationDbContext context, ICurrentUserService currentUser) : ITrainingRepository
{
    private const int LongestValidity = 120;

    private static readonly Error SkillNotFound = TrainingRecords.NoSkill;

    public async Task<Result<List<SkillDto>>> GetSkills()
    {
        var today = ShiftRoster.Utc(DateTime.UtcNow);
        var held = CurrentTraining.On(context.TrainingRecords, today).Where(item => item.Employee.Status == EmployeeStatus.Active);
        return await context.Skills.AsNoTracking().AsSplitQuery().OrderBy(item => item.Name).Select(item => new SkillDto
        {
            Id = item.Id, Name = item.Name, Description = item.Description, ValidMonths = item.ValidMonths, IsSupervisory = item.IsSupervisory,
            IsSafetyCertificate = item.IsSafetyCertificate, UsuallyIssuedBy = item.UsuallyIssuedBy,
            Operations = item.Operations.OrderBy(link => link.Operation.Order).ThenBy(link => link.Operation.Name)
                .Select(link => new NamedItemDto { Id = link.OperationId, Name = link.Operation.Name }).ToList(),
            PeopleTrained = held.Where(record => record.SkillId == item.Id).Select(record => record.EmployeeId).Distinct().Count(),
        }).ToListAsync();
    }

    public async Task<Result<List<SkillOptionDto>>> GetSkillOptions() =>
        await context.Skills.AsNoTracking().OrderBy(item => item.Name)
            .Select(item => new SkillOptionDto
            {
                Id = item.Id, Name = item.Name, ValidMonths = item.ValidMonths, IsSupervisory = item.IsSupervisory,
                IsSafetyCertificate = item.IsSafetyCertificate, UsuallyIssuedBy = item.UsuallyIssuedBy,
            }).ToListAsync();

    public async Task<Result<List<NamedItemDto>>> GetOperations() =>
        await context.Operations.AsNoTracking().OrderBy(item => item.Order).ThenBy(item => item.Name)
            .Select(item => new NamedItemDto { Id = item.Id, Name = item.Department == null ? item.Name : item.Name + " (" + item.Department.Name + ")" }).ToListAsync();

    public async Task<Result<Guid>> CreateSkill(SaveSkillRequest request)
    {
        if (await Problem(request, null) is { } problem) return problem;
        var skill = new Skill { Id = Guid.NewGuid() };
        Fill(skill, request);
        context.Skills.Add(skill);
        await context.SaveChangesAsync();
        return skill.Id;
    }

    /// <summary>Waits for training that is being recorded in this skill, so none is recorded as a safety certificate after the mark is gone.</summary>
    public async Task<Result> UpdateSkill(Guid id, SaveSkillRequest request) => await TrainingRecords.Locked(context, id, () => Update(id, request));

    private async Task<Result> Update(Guid id, SaveSkillRequest request)
    {
        var skill = await context.Skills.Include(item => item.Operations).FirstOrDefaultAsync(item => item.Id == id);
        if (skill is null) return SkillNotFound;
        if (await Problem(request, id) is { } problem) return problem;
        Fill(skill, request);
        await context.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<Result> DeleteSkill(Guid id, Guid userId) => await TrainingRecords.Locked(context, id, () => Delete(id, userId));

    private async Task<Result> Delete(Guid id, Guid userId)
    {
        var skill = await context.Skills.Include(item => item.Operations).FirstOrDefaultAsync(item => item.Id == id);
        if (skill is null) return SkillNotFound;
        if (await context.TrainingRecords.AnyAsync(item => item.SkillId == id))
            return Error.Conflict("Skill.HasRecords", "People have training records for this skill, and those must be kept. To stop using it, take its production steps off.");
        if (await context.StaffingNeeds.AnyAsync(item => item.Skills.Any(need => need.SkillId == id)))
            return Error.Conflict("Skill.Needed", "A staffing need asks for this skill. Take it off there first.");
        skill.Operations.Clear();
        skill.DeletedAt = DateTime.UtcNow;
        skill.LastDeletedById = userId;
        await context.SaveChangesAsync();
        return Result.Success();
    }

    private static void Fill(Skill skill, SaveSkillRequest request)
    {
        skill.Name = request.Name.Trim();
        skill.Description = Clean(request.Description);
        skill.ValidMonths = request.ValidMonths;
        skill.IsSupervisory = request.IsSupervisory;
        skill.IsSafetyCertificate = request.IsSafetyCertificate ?? skill.IsSafetyCertificate;
        if (request.UsuallyIssuedBy is not null) skill.UsuallyIssuedBy = Clean(request.UsuallyIssuedBy);
        var wanted = request.OperationIds.ToHashSet();
        skill.Operations.RemoveAll(item => !wanted.Contains(item.OperationId));
        skill.Operations.AddRange(wanted.Except(skill.Operations.Select(item => item.OperationId)).ToList()
            .Select(operation => new SkillOperation { SkillId = skill.Id, OperationId = operation }));
    }

    private async Task<Error> Problem(SaveSkillRequest request, Guid? id)
    {
        var name = request.Name?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 200) return Error.Validation("Skill.Name", "Enter a name of up to 200 characters.");
        if (request.Description?.Trim().Length > 1000) return Error.Validation("Skill.Description", "Keep the description under 1000 characters.");
        if (request.UsuallyIssuedBy?.Trim().Length > 200) return Error.Validation("Skill.UsuallyIssuedBy", "Keep who usually issues it under 200 characters.");
        if (request.ValidMonths is < 1 or > LongestValidity) return Error.Validation("Skill.ValidMonths", $"Training can last 1 to {LongestValidity} months. Leave it empty when it does not run out.");
        if (await context.Skills.AnyAsync(item => item.Name.ToLower() == name.ToLower() && item.Id != id))
            return Error.Conflict("Skill.Exists", "There is already a skill with this name.");
        request.OperationIds = (request.OperationIds ?? []).Distinct().ToList();
        return await context.Operations.CountAsync(item => request.OperationIds.Contains(item.Id)) == request.OperationIds.Count ? null
            : Error.Validation("Skill.Operation", "One or more of the production steps no longer exist.");
    }

    private static string Clean(string text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
