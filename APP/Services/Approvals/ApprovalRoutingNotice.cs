using InAppNotifications = APP.Services.NotificationService.NotificationService;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Notifications;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;

namespace APP.Services.Approvals;

internal static class ApprovalRoutingNotice
{
    /// <summary>Names the assigned person or role on each open required stage, or the open optional stages if none are required.</summary>
    internal static Task Stage(ApplicationDbContext context, string modelType, Guid modelId, string document,
        IEnumerable<Guid?> requesters, IEnumerable<ResponsibleApprovalStage> stages, DateTime? newlyOpenedAt = null) =>
        StageDocuments(context, modelType, [modelId], document, requesters, stages, newlyOpenedAt);

    internal static async Task StageDocuments(ApplicationDbContext context, string modelType, IEnumerable<Guid> ids, string document,
        IEnumerable<Guid?> requesters, IEnumerable<ResponsibleApprovalStage> stages, DateTime? newlyOpenedAt = null)
    {
        var people = requesters.OfType<Guid>().Where(id => id != Guid.Empty).Distinct().ToList();
        if (people.Count == 0) return;

        var open = OpenStages(stages);
        if (newlyOpenedAt.HasValue) open.RemoveAll(stage => stage.ActivatedAt != newlyOpenedAt);
        if (open.Count == 0) return;

        var assigned = await Names(context, open);
        var message = assigned.Count > 0
            ? $"{document} is awaiting approval from {string.Join(", ", assigned)}."
            : $"{document} is awaiting approval. The assigned approver's name is unavailable.";

        // This confirmation belongs to the requester. Alert rules must not add other recipients or channels.
        var notifications = new InAppNotifications(context);
        var recipients = people.Select(id => new UserDto { Id = id }).ToList();
        foreach (var id in ids) notifications.StageInApp(new NotificationDto
        {
            Message = message,
            Type = NotificationType.ApprovalRouted,
            Recipients = recipients,
            RelatedEntityType = modelType,
            RelatedEntityId = id,
            RelatedEntityName = document.Length <= 255 ? document : document[..255],
            RelatedEntityStatus = "Awaiting approval",
        });
    }

    internal static List<ResponsibleApprovalStage> OpenStages(IEnumerable<ResponsibleApprovalStage> stages)
    {
        var open = stages.Where(stage => stage.Status == ApprovalStatus.Pending && stage.ActivatedAt.HasValue).ToList();
        if (open.Any(stage => stage.Required)) open.RemoveAll(stage => !stage.Required);
        return open;
    }

    internal static async Task<List<string>> Names(ApplicationDbContext context, IReadOnlyCollection<ResponsibleApprovalStage> open)
    {
        if (open.Count == 0) return [];
        var userIds = open.Select(stage => stage.UserId).OfType<Guid>().Distinct().ToList();
        var roleIds = open.Select(stage => stage.RoleId).OfType<Guid>().Distinct().ToList();
        var users = await context.Users.IgnoreAutoIncludes().AsNoTracking().Where(user => userIds.Contains(user.Id))
            .Select(user => new { user.Id, user.FirstName, user.LastName, user.UserName })
            .ToDictionaryAsync(user => user.Id, user => $"{user.FirstName} {user.LastName}".Trim() is { Length: > 0 } name ? name : user.UserName);
        var roles = await context.Roles.IgnoreAutoIncludes().AsNoTracking().Where(role => roleIds.Contains(role.Id))
            .ToDictionaryAsync(role => role.Id, role => string.IsNullOrWhiteSpace(role.DisplayName) ? role.Name : role.DisplayName);
        string Name(ResponsibleApprovalStage stage)
        {
            if (stage.UserId is { } userId) return users.GetValueOrDefault(userId);
            if (stage.RoleId is { } roleId && roles.GetValueOrDefault(roleId) is { Length: > 0 } role) return $"{role} (role)";
            return null;
        }

        return open.OrderBy(stage => stage.Order).Select(Name).Where(name => !string.IsNullOrWhiteSpace(name)).Distinct().ToList();
    }
}
