using APP.Repository;
using APP.Services.Authorization;
using APP.Services.NotificationService;
using DOMAIN.Entities.Notifications;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;

namespace APP.Services.Reviews;

/// <summary>Tells reviewers that a record is waiting for them, and its preparer that it came back. Both are queued in the caller's save.</summary>
internal static class ReviewAlerts
{
    /// <summary>
    /// Told: whoever could open and confirm this review now, by the rules of <see cref="DocumentReviewGate.EligibilityAsync"/>.
    /// Left out: the preparer, and the person who has just sent it.
    /// </summary>
    internal static async Task AskAsync(ApplicationDbContext context, ReviewTarget target, Guid? senderId, CancellationToken cancellationToken = default)
    {
        if (target is null) return;
        string[] keys = [.. target.ViewKeys.Concat(target.ConfirmKeys).Distinct()];
        var query = context.Users.Where(user => !user.IsDisabled && user.Id != target.PreparedById && user.Id != senderId);
        foreach (var key in keys)
        {
            var holders = PermissionHolders.Query(context, [key]).Select(user => user.Id);
            query = query.Where(user => holders.Contains(user.Id));
        }
        var reviewers = new List<User>();
        foreach (var user in await query.AsNoTracking().ToListAsync(cancellationToken))
            if ((await DocumentReviewGate.EligibilityAsync(context, target, user.Id, [.. keys])).Confirm) reviewers.Add(user);
        if (reviewers.Count == 0) return;
        Stage(context, target, $"{Name(target)} is waiting for your review.", NotificationType.ReviewRequested, reviewers, "Awaiting review");
    }

    internal static void TellReturned(ApplicationDbContext context, ReviewTarget target, Guid? preparerId, Guid reviewerId, string comments)
    {
        if (preparerId is not { } preparer || preparer == reviewerId) return;
        Stage(context, target, $"{Name(target)} was returned to you to correct. Reason: {ApprovalDecision.Plain(comments)}",
            NotificationType.ReviewReturned, [new User { Id = preparer }], "Returned");
    }

    private static void Stage(ApplicationDbContext context, ReviewTarget target, string message, NotificationType type, List<User> people, string status) =>
        new AlertRequestStager(context).Stage(message, type, target.DepartmentId, people, relatedEntityType: target.ModelType,
            relatedEntityId: target.ModelId, relatedEntityCode: target.Code, relatedEntityStatus: status);

    /// <summary>The document type and its number. Some records are already named by what they are.</summary>
    private static string Name(ReviewTarget target)
    {
        var label = ReviewDocumentTypes.Label(target.ConfigurationType);
        return target.ModelType is ReviewDocumentTypes.StpRevision or ReviewDocumentTypes.CostingPriceList or ReviewDocumentTypes.PackingList
            or ReviewDocumentTypes.ApprovedVendorList ? target.Code : $"{label} {target.Code}".Trim();
    }
}
