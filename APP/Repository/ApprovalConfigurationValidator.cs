using DOMAIN.Entities.Approvals;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

internal static class ApprovalConfigurationValidator
{
    internal static async Task<Result> ValidateAssignees(ApplicationDbContext context, CreateApprovalRequest request)
    {
        var department = await ApprovalDocumentPolicy.ValidateDepartmentOverride(context, request.ItemType);
        if (department.IsFailure) return department;
        var stages = request.ApprovalStages ?? [];
        var roles = stages.Where(stage => stage.RoleId.HasValue).Select(stage => stage.RoleId!.Value).Distinct().ToList();
        var users = stages.Where(stage => stage.UserId.HasValue).Select(stage => stage.UserId!.Value).Distinct().ToList();
        if (await context.Roles.CountAsync(role => roles.Contains(role.Id) && role.DeletedAt == null) != roles.Count
            || await context.Users.CountAsync(user => users.Contains(user.Id) && user.DeletedAt == null && !user.IsDisabled) != users.Count)
            return Error.Validation("Approval.ApproverUnavailable", "Choose an existing role or active user for every approval stage.");
        return Result.Success();
    }

    internal static Result Validate(CreateApprovalRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.ItemType))
            return Error.Validation("Approval.ItemType", "Approval item type is required.");

        var stages = request.ApprovalStages ?? [];
        if (stages.Any(stage => stage.UserId.HasValue == stage.RoleId.HasValue))
            return Error.Validation(
                "Approval.StageAssignment",
                "Every approval stage must be assigned to exactly one user or role.");

        if (stages.Any(stage => stage.Order < 1)
            || (!ApprovalDocumentPolicy.AllowsAlternativeRoles(request.ItemType)
                && stages.Select(stage => stage.Order).Distinct().Count() != stages.Count))
            return Error.Validation(
                "Approval.StageOrder",
                "Approval stage orders must be positive and unique.");

        foreach (var level in stages.GroupBy(stage => stage.Order).Where(level => level.Count() > 1))
        {
            if (level.Any(stage => !stage.RoleId.HasValue || stage.Required != level.First().Required)
                || level.Select(stage => stage.RoleId).Distinct().Count() != level.Count())
                return Error.Validation("Approval.StageAlternatives",
                    "Alternative approvers at the same level must be distinct roles with the same required setting.");
        }

        if (!stages.Any(stage => stage.Required))
            return Error.Validation("Approval.RequiredStage", "Mark at least one approval stage as required.");

        return Result.Success();
    }
}
