using APP.IRepository;
using DOMAIN.Entities.StaffingNeeds;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

/// <summary>The smallest team each line or room needs, which every roster is compared with.</summary>
public class StaffingNeedRepository(ApplicationDbContext context) : IStaffingNeedRepository
{
    private const int LargestTeam = 500;

    private static readonly Error NotFound = Error.NotFound("StaffingNeed.NotFound", "Staffing need not found.");

    public async Task<Result<List<StaffingNeedDto>>> GetNeeds() =>
        await context.StaffingNeeds.AsNoTracking().AsSplitQuery()
            .OrderBy(item => item.Department.Name).ThenBy(item => item.ShiftCategory.Name).ThenBy(item => item.ShiftType.StartTime)
            .Select(item => new StaffingNeedDto
            {
                Id = item.Id, DepartmentId = item.DepartmentId, DepartmentName = item.Department.Name, ShiftCategoryId = item.ShiftCategoryId,
                LineName = item.ShiftCategory.Name, ShiftTypeId = item.ShiftTypeId, ShiftName = item.ShiftType == null ? null : item.ShiftType.ShiftName,
                MinimumPeople = item.MinimumPeople, MinimumSupervisors = item.MinimumSupervisors,
                Skills = item.Skills.OrderBy(need => need.Skill.Name)
                    .Select(need => new StaffingNeedSkillDto { SkillId = need.SkillId, SkillName = need.Skill.Name, MinimumPeople = need.MinimumPeople }).ToList(),
            }).ToListAsync();

    public async Task<Result<Guid>> CreateNeed(SaveStaffingNeedRequest request)
    {
        if (await Problem(request, null) is { } problem) return problem;
        var need = new StaffingNeed { Id = Guid.NewGuid() };
        Fill(need, request);
        context.StaffingNeeds.Add(need);
        await context.SaveChangesAsync();
        return need.Id;
    }

    public async Task<Result> UpdateNeed(Guid id, SaveStaffingNeedRequest request)
    {
        var need = await context.StaffingNeeds.Include(item => item.Skills).FirstOrDefaultAsync(item => item.Id == id);
        if (need is null) return NotFound;
        if (await Problem(request, id) is { } problem) return problem;
        Fill(need, request);
        await context.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<Result> DeleteNeed(Guid id, Guid userId)
    {
        var need = await context.StaffingNeeds.FirstOrDefaultAsync(item => item.Id == id);
        if (need is null) return NotFound;
        need.DeletedAt = DateTime.UtcNow;
        need.LastDeletedById = userId;
        await context.SaveChangesAsync();
        return Result.Success();
    }

    private static void Fill(StaffingNeed need, SaveStaffingNeedRequest request)
    {
        need.DepartmentId = request.DepartmentId;
        need.ShiftCategoryId = request.ShiftCategoryId;
        need.ShiftTypeId = request.ShiftTypeId;
        need.MinimumPeople = request.MinimumPeople;
        need.MinimumSupervisors = request.MinimumSupervisors;
        need.Skills.RemoveAll(item => request.Skills.All(wanted => wanted.SkillId != item.SkillId));
        foreach (var wanted in request.Skills)
        {
            var skill = need.Skills.FirstOrDefault(item => item.SkillId == wanted.SkillId);
            if (skill is null) need.Skills.Add(skill = new StaffingNeedSkill { StaffingNeedId = need.Id, SkillId = wanted.SkillId });
            skill.MinimumPeople = wanted.MinimumPeople;
        }
    }

    private async Task<Error> Problem(SaveStaffingNeedRequest request, Guid? id)
    {
        request.Skills ??= [];
        if (!await context.Departments.AnyAsync(item => item.Id == request.DepartmentId)) return Error.Validation("Department.NotFound", "Choose a department.");
        if (!await context.ShiftCategories.AnyAsync(item => item.Id == request.ShiftCategoryId)) return Error.Validation("StaffingNeed.Line", "Choose a line or room.");
        if (request.ShiftTypeId is { } type && !await context.ShiftTypes.AnyAsync(item => item.Id == type)) return Error.Validation("StaffingNeed.Shift", "Choose a shift.");
        if (request.MinimumPeople is < 1 or > LargestTeam) return Error.Validation("StaffingNeed.People", $"The team can be 1 to {LargestTeam} people.");
        if (request.MinimumSupervisors < 0 || request.MinimumSupervisors > request.MinimumPeople)
            return Error.Validation("StaffingNeed.Supervisors", "Supervisors are part of the team, so there cannot be more of them than people.");

        var skills = request.Skills.Select(item => item.SkillId).ToList();
        if (skills.Distinct().Count() != skills.Count) return Error.Validation("StaffingNeed.Skills", "Each skill can be listed once.");
        if (request.Skills.Any(item => item.MinimumPeople < 1 || item.MinimumPeople > request.MinimumPeople))
            return Error.Validation("StaffingNeed.Skills", "Each skill needs at least one person and no more than the team.");
        if (await context.Skills.CountAsync(item => skills.Contains(item.Id)) != skills.Count) return Error.Validation("StaffingNeed.Skills", "One or more of the skills no longer exist.");

        return await context.StaffingNeeds.AnyAsync(item => item.DepartmentId == request.DepartmentId && item.ShiftCategoryId == request.ShiftCategoryId
                && item.ShiftTypeId == request.ShiftTypeId && item.Id != id)
            ? Error.Conflict("StaffingNeed.Exists", "This line already has a need for that shift. Change that one instead.") : null;
    }
}
