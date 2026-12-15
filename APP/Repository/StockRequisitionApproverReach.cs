using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

/// <summary>
/// Refuses a stock requisition that nobody could approve. In production the approval queue shows a document only to people
/// of its own production department (<see cref="ApprovalDepartmentScope"/>); the person who raised it counts. When no holder
/// of a required stage is left, the requisition would wait at New with no one able to see it.
/// </summary>
internal static class StockRequisitionApproverReach
{
    /// <summary>Fails when a required stage of the workflow this requisition would use has no eligible approver.</summary>
    internal static async Task<Result> Check(ApplicationDbContext context, string modelType, string label, Guid departmentId)
    {
        var types = ApprovalDocumentPolicy.StockRequisitionTypes(modelType, departmentId);
        var configurations = await context.Approvals.AsNoTracking().Where(item => types.Contains(item.ItemType))
            .Select(item => new { item.Id, item.ItemType }).ToListAsync();
        var approval = types.Select(type => configurations.FirstOrDefault(item => item.ItemType == type)).FirstOrDefault(item => item is not null);
        // Without a workflow, or without required stages, the requisition is approved automatically or by anyone named.
        if (approval is null) return Result.Success();
        var stages = await context.ApprovalStages.AsNoTracking().Where(stage => stage.ApprovalId == approval.Id && stage.Required)
            .OrderBy(stage => stage.Order)
            .Select(stage => new { stage.Order, stage.UserId, stage.RoleId, Role = stage.Role.Name, stage.User.FirstName, stage.User.LastName })
            .ToListAsync();
        if (stages.Count == 0) return Result.Success();

        var department = await context.Departments.IgnoreQueryFilters().AsNoTracking().Where(item => item.Id == departmentId)
            .Select(item => item.Name).FirstOrDefaultAsync() ?? "this department";
        foreach (var stage in stages)
        {
            var holders = context.Users.AsNoTracking().Where(user => user.DeletedAt == null && !user.IsDisabled
                && (user.Id == stage.UserId || stage.RoleId.HasValue && context.UserRoles.Any(grant => grant.UserId == user.Id && grant.RoleId == stage.RoleId)));
            // The same rule as the approval queue: outside production anyone may approve; in production only the requisition's department.
            var inScope = holders.Where(user => !context.Departments.IgnoreQueryFilters()
                .Any(home => home.Id == user.DepartmentId && home.Type == DepartmentType.Production && home.Id != departmentId));
            // The requester counts: whoever raised a stock requisition may approve it with their own role.
            if (await inScope.AnyAsync()) continue;

            var who = stage.RoleId.HasValue ? $"the {stage.Role} role" : string.Join(" ", new[] { stage.FirstName, stage.LastName }.Where(part => !string.IsNullOrWhiteSpace(part)));
            var reason = stage.RoleId.HasValue ? $"nobody in {department} has {who}" : $"{who} cannot approve requisitions of {department}";
            return Error.Validation("StockRequisition.NoApprover",
                $"No one can approve this {label}: {reason}. Ask an administrator to give {(stage.RoleId.HasValue ? "that role" : "this approval")} to someone in {department}, or to set an approval workflow for {department}, then raise it again.");
        }
        return Result.Success();
    }
}
