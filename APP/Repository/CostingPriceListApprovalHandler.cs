using APP.Services.Approvals;
using APP.Services.Authorization;
using APP.Services.Reviews;
using APP.Utils;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Costing;
using DOMAIN.Entities.Reviews;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

internal static class CostingPriceListApprovalHandler
{
    internal const string ModelType = "CostingPriceList";

    internal static async Task CreateAsync(ApplicationDbContext context, Guid id, List<ApprovalStage> stages, Approval approval, Guid? actor)
    {
        if (await context.CostingPriceListApprovals.AnyAsync(stage => stage.CostingPriceListId == id)) return;
        if (!actor.HasValue || !(await CurrentPermissionSet.Load(context, actor.Value)).Contains(PermissionKeys.CanReviewCostingPriceList))
            throw new UnauthorizedAccessException("The price-list reviewer grant changed before approval stages could be created.");
        var rows = ApprovalSteps.Start(stages,
            () => new CostingPriceListApproval { Id = Guid.NewGuid(), CostingPriceListId = id, ApprovalId = approval.Id }, DateTime.UtcNow);
        context.CostingPriceListApprovals.AddRange(rows);
        var list = await context.CostingPriceLists.Where(item => item.Id == id)
            .Select(item => new { item.CreatedById, item.DocumentNumber, item.RevisionNumber }).SingleAsync();
        var review = await DocumentReviewGate.LatestAsync(context, ModelType, id);
        await ApprovalRoutingNotice.Stage(context, ModelType, id, $"Costing price list {list.DocumentNumber} revision {list.RevisionNumber}",
            [list.CreatedById, review?.PreparedById, actor], rows);
        if (!(await CurrentPermissionSet.Load(context, actor.Value)).Contains(PermissionKeys.CanReviewCostingPriceList))
            throw new UnauthorizedAccessException("The price-list reviewer grant changed before approval stages could be created.");
        await context.SaveChangesAsync();
    }

    internal static async Task<Result<ApprovalDocument>> Load(ApplicationDbContext context, Guid id, Guid actor, ApprovalStatus decision)
    {
        var approve = decision == ApprovalStatus.Approved;
        var key = approve ? PermissionKeys.CanApproveCostingPriceList : PermissionKeys.CanRejectCostingPriceList;
        async Task<Error> Permitted() => (await CurrentPermissionSet.Load(context, actor)).Contains(key)
            ? null : Error.Forbidden("CostingPriceList.Permission", $"You need {key}.");
        if (await Permitted() is { } denied) return denied;
        var list = await context.CostingPriceLists.Include(item => item.Approvals).FirstOrDefaultAsync(item => item.Id == id);
        if (list is null) return Error.NotFound("CostingPriceList.NotFound", "Price-list revision not found.");
        return new ApprovalDocument
        {
            Entity = list, Stages = list.Approvals, Name = $"Costing price list {list.DocumentNumber} revision {list.RevisionNumber}",
            Refused = async () =>
            {
                var review = await DocumentReviewGate.LatestAsync(context, ModelType, id);
                return list.Status != CostingPriceListStatus.Pending || review?.Status != DocumentReviewStatus.Confirmed
                    ? Error.Conflict("CostingPriceList.Review", "The revision must pass review before an approval decision.") : null;
            },
            Decided = () => list.Version++,
            Approved = async () =>
            {
                if (list.CorrectionOfId is { } revisionId)
                {
                    var corrected = await context.CostingPriceLists.SingleOrDefaultAsync(item => item.Id == revisionId
                        && item.Status == CostingPriceListStatus.Approved && item.CorrectionOfId == null);
                    if (corrected is null) return Error.Conflict("CostingPriceList.Correction", "The revision to correct is no longer available.");
                    corrected.Version++;
                }
                else
                {
                    var latest = await context.CostingPriceLists.AsNoTracking().Where(item => item.Division == list.Division
                            && item.CorrectionOfId == null && item.Status == CostingPriceListStatus.Approved)
                        .OrderByDescending(item => item.RevisionNumber).FirstOrDefaultAsync();
                    if (latest?.Id != list.PreviousRevisionId || latest is not null &&
                        (latest.RevisionNumber >= list.RevisionNumber || latest.EffectiveFrom >= list.EffectiveFrom))
                        return Error.Conflict("CostingPriceList.Previous", "The approved predecessor changed. Prepare a new revision from the latest list.");
                }
                (list.Status, list.ApprovedAt) = (CostingPriceListStatus.Approved, DateTime.UtcNow);
                return null;
            },
            Rejected = ApprovalDocument.Do(() => list.Status = CostingPriceListStatus.Rejected),
            Recheck = Permitted,
        };
    }
}
