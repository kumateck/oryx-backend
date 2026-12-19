using System.Data;
using APP.Services.Approvals;
using APP.Services.Authorization;
using APP.Utils;
using DOMAIN.Entities.StockAdjustments;
using APP.Services.NotificationService;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Notifications;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SHARED;

namespace APP.Repository;

/// <summary>
/// One approval or rejection, whatever the document is: the stage, the document's own change, the log and the message to whoever
/// raised it are saved together or not at all.
/// </summary>
internal static class ApprovalDecision
{
    /// <param name="userId">Whose stage it is.</param>
    /// <param name="actorId">Who is deciding, when that is somebody the approver delegated to.</param>
    internal static async Task<Result> Make(ApplicationDbContext context, string modelType, Guid modelId, Guid userId, List<Guid> roleIds,
        string comments, ApprovalStatus decision, Guid? actorId = null)
    {
        comments = comments?.Trim();
        if (comments?.Length > 1000) return Error.Validation("Approval.Comments", "Keep the comment to 1,000 characters or fewer.");
        var owned = context.Database.IsRelational() && context.Database.CurrentTransaction is null;
        try
        {
            await using var transaction = owned ? await context.Database.BeginTransactionAsync(IsolationLevel.Serializable) : null;
            var loaded = await ApprovalDocument.Load(context, modelType, modelId, userId, comments, decision);
            if (loaded.IsFailure) return loaded.Error;
            var document = loaded.Value;
            // The queue check before this may have read the stages earlier in the request.
            foreach (var row in document.Stages.ToList()) await context.Entry(row).ReloadAsync();
            if (document.Refused is not null && await document.Refused() is { } refused) return refused;
            if (document.AboutUserId is { } about && (about == userId || about == actorId)) return AboutYou;
            if (!document.RaiserMayDecide && DelegatedOwnWork([document.Entity.CreatedById, .. document.RaisedBy], userId, actorId) is { } own) return own;
            // Whoever raised it decides with their own stage only. Their roles, record scope and permission are read again.
            if (actorId is null || actorId == userId)
            {
                if (OwnWork([document.Entity.CreatedById, .. document.RaisedBy], userId) is not null)
                {
                    roleIds = await context.UserRoles.Where(role => role.UserId == userId && roleIds.Contains(role.RoleId)
                        && context.Roles.Any(current => current.Id == role.RoleId)).Select(role => role.RoleId).ToListAsync();
                    var pending = await PendingApprovalQueries.For(context, userId, roleIds);
                    if (pending.SubmittedProductionOrWarehouseApprovals(modelType) is { } assigned)
                    {
                        if (!await assigned.AnyAsync(id => id == modelId))
                            return Error.Forbidden("Approval.Unauthorized", "You are not assigned to an active approval stage for this document.");
                        var approving = decision == ApprovalStatus.Approved;
                        var permission = modelType == nameof(StockDiscrepancy)
                            ? approving ? PermissionKeys.CanApproveStockDiscrepancy : PermissionKeys.CanRejectStockDiscrepancy
                            : approving ? PermissionKeys.CanApprovePendingApproval : PermissionKeys.CanRejectPendingApproval;
                        if (!(await CurrentPermissionSet.Load(context, userId)).Contains(permission))
                            return Error.Forbidden("Approval.Permission", "You do not have permission to decide this document.");
                    }
                }
            }
            // Withdrawing a stock request uses the person's roles as they are now, not as they were at sign-in.
            if (modelType == "StockRequisition" && decision == ApprovalStatus.Rejected)
                roleIds = await context.UserRoles.Where(role => role.UserId == userId).Select(role => role.RoleId).ToListAsync();
            var stage = ApprovalSteps.Current(document.Stages, userId, roleIds);
            if (stage is null)
                return Error.Validation("Approval.Unauthorized", "You are not authorized to approve or reject this at this time.");
            if (decision == ApprovalStatus.Rejected && ApprovalSteps.Complete(document.Stages)) return AlreadyApproved;

            var now = DateTime.UtcNow;
            // The document changes first: withdrawing a stock request closes its stages while they are still pending.
            if (decision == ApprovalStatus.Rejected && document.Rejected is not null) await document.Rejected();
            var completes = ApprovalSteps.Decide(document.Stages, stage, decision, userId, comments, now);
            document.Decided?.Invoke();
            (document.Entity.UpdatedAt, document.Entity.LastUpdatedById) = (now, userId);
            if (decision == ApprovalStatus.Rejected && document.Entity is IRejectable rejected) rejected.ApprovalRejectedAt = now;
            context.ApprovalActionLogs.Add(new ApprovalActionLog { ModelId = modelId, UserId = userId, Status = decision, Comments = comments, CreatedAt = now });
            if (completes)
            {
                if (document.SavedBeforeApproved) await context.SaveChangesAsync();
                if (await document.Approved() is { } blocked) { Abandon(context, owned); return blocked; }
            }
            if (decision == ApprovalStatus.Rejected)
                TellRequester(context, modelType, modelId, document.Name, [document.Entity.CreatedById, .. document.RaisedBy], actorId ?? userId, comments);
            else if (!completes)
                await ApprovalRoutingNotice.Stage(context, modelType, modelId, document.Name,
                    [document.Entity.CreatedById, .. document.RaisedBy], document.Stages, now);
            await context.SaveChangesAsync();
            if (document.Recheck is not null && await document.Recheck() is { } changed) { Abandon(context, owned); return changed; }
            if (transaction is not null) await transaction.CommitAsync();
            return Result.Success();
        }
        catch (Exception error) when (owned && IsConflict(error))
        {
            context.ChangeTracker.Clear();
            return Error.Conflict("Approval.Changed", "Someone else changed this while you were deciding. Reload it and try again.");
        }
    }

    internal static readonly Error AlreadyApproved =
        Error.Conflict("Approval.Closed", "This has already been approved, so it can no longer be rejected.");

    private static readonly Error AboutYou = Error.Forbidden("Approval.AboutYou", "This is about you, so another approver must decide it.");

    /// <summary>
    /// A person named on the open stage may decide what they raised. Deciding for somebody else is different: the workflow did not
    /// name the delegate, so neither of the two may have raised it.
    /// </summary>
    internal static Error DelegatedOwnWork(IEnumerable<Guid?> raisedBy, Guid userId, Guid? actorId) =>
        actorId.HasValue && actorId != userId ? OwnWork(raisedBy, userId, actorId) : null;

    /// <summary>Whether the assignee or their delegate raised the document, where that stops the decision.</summary>
    internal static Error OwnWork(IEnumerable<Guid?> raisedBy, Guid userId, Guid? actorId = null) =>
        raisedBy.Any(person => person == userId || (person.HasValue && person == actorId))
            ? Error.Forbidden("Approval.OwnWork", "You raised this, so another approver must decide it.") : null;

    /// <summary>Queues the message in the caller's save. People who raised it and rejected it themselves already know.</summary>
    internal static void TellRequester(ApplicationDbContext context, string modelType, Guid modelId, string name, IEnumerable<Guid?> raisedBy,
        Guid deciderId, string comments)
    {
        var people = raisedBy.Where(person => person.HasValue && person != deciderId).Select(person => new User { Id = person.Value }).DistinctBy(person => person.Id).ToList();
        if (people.Count == 0) return;
        var plain = Plain(comments);
        var reason = plain.Length == 0 ? "No reason was given." : $"Reason: {plain}";
        new AlertRequestStager(context).Stage($"{name} was rejected. {reason}", NotificationType.ApprovalRejected, users: people,
            relatedEntityType: modelType, relatedEntityId: modelId, relatedEntityName: name, relatedEntityStatus: "Rejected");
    }

    /// <summary>A comment without its formatting, for an alert.</summary>
    internal static string Plain(string comments) =>
        System.Net.WebUtility.HtmlDecode(System.Text.RegularExpressions.Regex.Replace(comments ?? "", "<[^>]+>", " ")).Trim();

    /// <summary>Nothing of a decision that was refused part way may reach a later save in the same request.</summary>
    private static void Abandon(ApplicationDbContext context, bool owned)
    {
        if (owned) context.ChangeTracker.Clear();
    }

    /// <summary>Two decisions at once. Entity Framework may wrap the database's error more than once.</summary>
    internal static bool IsConflict(Exception error)
    {
        for (var cause = error; cause is not null; cause = cause.InnerException)
            if (cause is DbUpdateConcurrencyException or PostgresException
                { SqlState: PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected or PostgresErrorCodes.UniqueViolation }) return true;
        return false;
    }
}
