using DOMAIN.Entities.Approvals;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

/// <summary>Only a current membership can confer a workflow assignment. Delegation stays within both people's normal scope.</summary>
internal sealed record ApprovalRoles(List<Guid> Current, List<Guid> Shared)
{
    internal static async Task<ApprovalRoles> Load(ApplicationDbContext context, Guid userId,
        IReadOnlyCollection<Guid> requested = null, bool delegated = false)
    {
        var links = context.UserRoles.Where(link => link.UserId == userId);
        if (requested is not null) links = links.Where(link => requested.Contains(link.RoleId));
        var roles = await (from link in links
                           join role in context.Roles on link.RoleId equals role.Id
                           select new { role.Id, role.Type }).ToListAsync();
        return new(roles.Select(role => role.Id).ToList(), delegated ? [] :
            roles.Where(role => role.Type == DepartmentType.NonProduction).Select(role => role.Id).ToList());
    }

    internal bool AcrossDepartments(CurrentApprovalStage stage) =>
        stage.UserId is null && stage.RoleId is { } role && Shared.Contains(role);
}
