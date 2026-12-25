using APP.Services.Approvals;
using APP.Services.Authorization;
using APP.Services.Reviews;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Reviews;
using DOMAIN.Entities.StpRevisions;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

/// <summary>
/// Approval stages of a structured STP revision. The decision key depends on the revision's stored kind, so it is
/// checked here rather than by the approval controller. The final approval makes the revision the current one of its
/// STP number and supersedes the revision it was revised from.
/// </summary>
internal static class StpRevisionApprovalHandler
{
    internal const string ModelType = ReviewDocumentTypes.StpRevision;

    internal static async Task CreateAsync(ApplicationDbContext context, Guid revisionId, List<ApprovalStage> stages, Approval approval)
    {
        if (await context.StpRevisionApprovals.AnyAsync(item => item.StpRevisionId == revisionId && item.ApprovalId == approval.Id)) return;
        var rows = ApprovalSteps.Start(stages,
            () => new StpRevisionApproval { Id = Guid.NewGuid(), StpRevisionId = revisionId, ApprovalId = approval.Id }, DateTime.UtcNow);
        context.StpRevisionApprovals.AddRange(rows);
        var revision = await context.StpRevisions.Where(item => item.Id == revisionId)
            .Select(item => new { item.CreatedById, item.StpNumber, item.RevisionNumber }).SingleAsync();
        await ApprovalRoutingNotice.Stage(context, ModelType, revisionId, $"STP {revision.StpNumber} revision {revision.RevisionNumber}",
            [revision.CreatedById, context.CurrentActorId], rows);
        await context.SaveChangesAsync();
    }

    internal static async Task<Result<ApprovalDocument>> Load(ApplicationDbContext context, Guid id, Guid userId, ApprovalStatus decision)
    {
        var revision = await context.StpRevisions.Include(item => item.Approvals).FirstOrDefaultAsync(item => item.Id == id);
        if (revision is null) return Error.NotFound("StpRevision.NotFound", "STP revision not found.");
        var key = StpRevisionPermissions.Key(decision == ApprovalStatus.Approved ? StpRevisionTask.Approve : StpRevisionTask.Reject, revision.Kind);
        return new ApprovalDocument
        {
            Entity = revision, Stages = revision.Approvals, Name = $"STP {revision.StpNumber} revision {revision.RevisionNumber}",
            Refused = async () =>
            {
                if (!(await CurrentPermissionSet.Load(context, userId)).Contains(key))
                    return Error.Forbidden("StpRevision.Permission", $"You need {key} for this.");
                if (revision.Status != StpRevisionStatus.Pending)
                    return Error.Conflict("StpRevision.Status", "Only a revision awaiting approval can be approved or rejected.");
                var review = await DocumentReviewGate.LatestAsync(context, ModelType, id);
                return review?.Status == DocumentReviewStatus.Confirmed ? null
                    : Error.Conflict("StpRevision.Review", "The revision must pass review before an approval decision.");
            },
            // The approved file is made from what is stored, so the signature is saved first.
            SavedBeforeApproved = true,
            Approved = async () => ApprovalDocument.Failure(await ActivateAsync(context, revision, userId)),
            Rejected = ApprovalDocument.Do(() => revision.Status = StpRevisionStatus.Rejected),
        };
    }

    /// <summary>Makes the revision the current one of its STP number and supersedes the one before it.</summary>
    internal static async Task<Result> ActivateAsync(ApplicationDbContext context, StpRevision revision, Guid? userId)
    {
        if (revision.Status != StpRevisionStatus.Pending)
            return Error.Conflict("StpRevision.Status", "The revision is not awaiting approval.");
        var current = await context.StpRevisions.FirstOrDefaultAsync(item =>
            item.Kind == revision.Kind && item.StpNumber == revision.StpNumber && item.Status == StpRevisionStatus.Approved);
        if (current is not null && current.Id != revision.RevisedFromId)
            return Error.Conflict("StpRevision.Current",
                "The approved revision of this STP changed since this revision was prepared. Prepare a new revision of the current one.");
        var now = DateTime.UtcNow;
        if (current is not null)
        {
            current.Status = StpRevisionStatus.Superseded;
            current.SupersededAt = now;
            current.UpdatedAt = now;
            current.LastUpdatedById = userId;
            // Saved first: at most one revision of an STP number may be approved at a time.
            await context.SaveChangesAsync();
        }
        revision.Status = StpRevisionStatus.Approved;
        revision.ApprovedAt = now;
        // What was approved is this exact file: generated now, stored with its SHA-256 in the same transaction.
        await APP.Services.StpRevisions.StpRevisionFiles.StoreApprovedAsync(context, revision, userId, now);
        await context.SaveChangesAsync();
        return Result.Success();
    }
}
