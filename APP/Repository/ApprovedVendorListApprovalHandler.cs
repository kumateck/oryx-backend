using APP.Services.Approvals;
using APP.Services.Authorization;
using APP.Services.Reviews;
using APP.Services.Transactions;
using APP.Utils;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.ApprovedVendorLists;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

/// <summary>Approval stages of an approved vendor list. Its final approval makes it the current list.</summary>
internal static class ApprovedVendorListApprovalHandler
{
    internal const string ModelType = "ApprovedVendorList";

    internal static async Task CreateAsync(ApplicationDbContext context, Guid listId, List<ApprovalStage> stages, Approval approval)
    {
        var review = await DocumentReviewGate.LatestAsync(context, ModelType, listId);
        var submission = review?.Submission ?? 1;
        if (await context.ApprovedVendorListApprovals.AnyAsync(item => item.ApprovedVendorListId == listId
                && item.ApprovalId == approval.Id && item.ReviewSubmission == submission)) return;
        var rows = ApprovalSteps.Start(stages, () => new ApprovedVendorListApproval
            { Id = Guid.NewGuid(), ApprovedVendorListId = listId, ApprovalId = approval.Id, ReviewSubmission = submission }, DateTime.UtcNow);
        context.ApprovedVendorListApprovals.AddRange(rows);
        var list = await context.ApprovedVendorLists.Where(item => item.Id == listId)
            .Select(item => new { item.CreatedById, item.RevisionNumber }).SingleAsync();
        await ApprovalRoutingNotice.Stage(context, ModelType, listId, $"Approved vendor list revision {list.RevisionNumber}",
            [list.CreatedById, review?.PreparedById, context.CurrentActorId], rows);
        await context.SaveChangesAsync();
    }

    internal static async Task<Result<ApprovalDocument>> Load(ApplicationDbContext context, Guid id, Guid userId, ApprovalStatus decision)
    {
        var list = await context.ApprovedVendorLists.Include(item => item.Approvals).FirstOrDefaultAsync(item => item.Id == id);
        if (list is null) return Error.NotFound("ApprovedVendorList.NotFound", "Approved vendor list not found.");
        if (list.Status != ApprovedVendorListStatus.Pending)
            return Error.Conflict("ApprovedVendorList.Status", "Only a list awaiting approval can be approved or rejected.");
        var review = await DocumentReviewGate.LatestAsync(context, ModelType, id);
        var permission = decision == ApprovalStatus.Approved ? PermissionKeys.CanApproveApprovedVendorList : PermissionKeys.CanRejectApprovedVendorList;
        return new ApprovalDocument
        {
            Entity = list, Name = $"Approved vendor list revision {list.RevisionNumber}", RaisedBy = [review?.PreparedById],
            Stages = list.Approvals.Where(item => item.ReviewSubmission == (review?.Submission ?? 1)).ToList(),
            Refused = async () => (await CurrentPermissionSet.Load(context, userId)).Contains(permission) ? null : Refused(permission),
            // Making the list current saves in steps, so the signature is saved first.
            SavedBeforeApproved = true,
            Approved = async () => ApprovalDocument.Failure(await ActivateAsync(context, list, userId)),
            Rejected = async () =>
            {
                if (list.PendingCorrectionAnnexureNumber == null) { list.Status = ApprovedVendorListStatus.Rejected; return; }
                // Only the correction is dropped; the list it would have corrected stays in use.
                context.ApprovedVendorListLines.RemoveRange(await context.ApprovedVendorListLines
                    .Where(line => line.ApprovedVendorListId == id && line.IsProposedCorrection).ToListAsync());
                (list.Status, list.PendingCorrectionAnnexureNumber) = (ApprovedVendorListStatus.Approved, null);
            },
        };
    }

    /// <summary>Makes the list the current approved list and supersedes the one before it.</summary>
    internal static async Task<Result> ActivateAsync(ApplicationDbContext context, ApprovedVendorList list, Guid? userId)
    {
        if (list.Status != ApprovedVendorListStatus.Pending)
            return Error.Conflict("ApprovedVendorList.Status", "The list is not awaiting approval.");
        var current = await context.ApprovedVendorLists.FirstOrDefaultAsync(item => item.Status == ApprovedVendorListStatus.Approved);
        if (current is not null && current.Id != list.PreviousRevisionId)
            return Error.Conflict("ApprovedVendorList.Current", "The approved list changed since this revision was prepared. Prepare a new revision of the current list.");
        var now = DateTime.UtcNow;
        if (list.PendingCorrectionAnnexureNumber != null)
        {
            var lines = await context.ApprovedVendorListLines.Where(line => line.ApprovedVendorListId == list.Id).ToListAsync();
            if (!await MayActivate(context, userId)) return Refused(PermissionKeys.CanApproveApprovedVendorList);
            context.ApprovedVendorListLines.RemoveRange(lines.Where(line => !line.IsProposedCorrection));
            // Remove the previous signed lines from use before promoting matching proposed lines.
            await context.SaveChangesAsync();
            if (!await MayActivate(context, userId)) return Refused(PermissionKeys.CanApproveApprovedVendorList);
            foreach (var line in lines.Where(line => line.IsProposedCorrection)) line.IsProposedCorrection = false;
            list.AnnexureNumber = list.PendingCorrectionAnnexureNumber;
            list.PendingCorrectionAnnexureNumber = null;
        }
        if (current is not null)
        {
            if (!await MayActivate(context, userId)) return Refused(PermissionKeys.CanApproveApprovedVendorList);
            current.Status = ApprovedVendorListStatus.Superseded;
            current.SupersededAt = now;
            current.UpdatedAt = now;
            current.LastUpdatedById = userId;
            // Saved first: at most one list may be approved at a time.
            await context.SaveChangesAsync();
            if (!await MayActivate(context, userId)) return Refused(PermissionKeys.CanApproveApprovedVendorList);
        }
        list.Status = ApprovedVendorListStatus.Approved;
        list.ApprovedAt = now;
        await context.SaveChangesAsync();
        return Result.Success();
    }

    private static async Task<bool> MayActivate(ApplicationDbContext context, Guid? userId) =>
        !userId.HasValue || (await CurrentPermissionSet.Load(context, userId)).Contains(PermissionKeys.CanApproveApprovedVendorList);

    private static Error Refused(string key) => Error.Forbidden("ApprovedVendorList.Permission", $"You need {key} for this.");
}
