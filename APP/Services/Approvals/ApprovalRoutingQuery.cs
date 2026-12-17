using APP.Repository;
using APP.Repository.QcWorksheets;
using APP.Services.Authorization;
using APP.Services.Reviews;
using APP.Utils;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Costing;
using DOMAIN.Entities.Forms;
using DOMAIN.Entities.Payments;
using DOMAIN.Entities.QcWorksheets;
using DOMAIN.Entities.Requisitions;
using DOMAIN.Entities.Reviews;
using DOMAIN.Entities.StockAdjustments;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Approvals;

public sealed class ApprovalRoutingQuery(ApplicationDbContext context)
{
    public async Task<Result<ApprovalRoutingDto>> Read(string modelType, Guid modelId, Guid actor)
    {
        if (!(await CurrentPermissionSet.Load(context, actor)).Contains(PermissionKeys.CanViewOwnApprovalRouting))
            return Error.Forbidden("ApprovalRouting.Permission", "You do not have permission to view your approval assignments.");

        var stages = await RequesterStages(modelType, modelId, actor);
        if (stages is null) return Error.NotFound("ApprovalRouting.NotFound", "Approval assignment not found.");
        var open = ApprovalRoutingNotice.OpenStages(stages);
        return new ApprovalRoutingDto(open.Count > 0, await ApprovalRoutingNotice.Names(context, open));
    }

    // A null result deliberately covers both an unknown document and a document the actor did not raise.
    private async Task<IReadOnlyCollection<ResponsibleApprovalStage>> RequesterStages(string modelType, Guid id, Guid actor)
    {
        if (DirectApprovals.Handles(modelType))
            return await DirectApprovals.RequesterStages(context, modelType, id, actor);

        switch (modelType)
        {
            case nameof(Response):
                var response = await context.Responses.AsNoTracking().IgnoreAutoIncludes().Include(item => item.Approvals)
                    .SingleOrDefaultAsync(item => item.Id == id && (item.CheckedById == actor || item.CreatedById == actor));
                if (response is null) return null;
                return response.Approved || response.Rejected || response.CoaReturnKind.HasValue
                    ? [] : Waiting(ResponseApprovalRoundManager.Current(response.Approvals));
            case nameof(StockAdjustment):
                var adjustment = await context.StockAdjustments.AsNoTracking().IgnoreAutoIncludes().Include(item => item.Approvals)
                    .SingleOrDefaultAsync(item => item.Id == id && item.CreatedById == actor);
                if (adjustment is null) return null;
                return adjustment.Approved ? [] : Waiting(adjustment.Approvals, alternatives: true);
            case nameof(Payment):
                var payment = await context.Payments.AsNoTracking().IgnoreAutoIncludes().Include(item => item.Approvals)
                    .SingleOrDefaultAsync(item => item.Id == id && item.RecordedById == actor);
                if (payment is null) return null;
                return payment.Status == PaymentStatus.Pending ? Waiting(payment.Approvals) : [];
            case nameof(StockRequisitionIssue):
                var issue = await context.StockRequisitionIssues.AsNoTracking().IgnoreAutoIncludes().Include(item => item.Approvals)
                    .SingleOrDefaultAsync(item => item.Id == id && (item.IssuedById == actor || item.CreatedById == actor));
                if (issue is null) return null;
                return issue.Approved || issue.Rejected ? [] : Waiting(issue.Approvals);
            case CostingPriceListApprovalHandler.ModelType:
                var list = await context.CostingPriceLists.AsNoTracking().IgnoreAutoIncludes().Include(item => item.Approvals)
                    .SingleOrDefaultAsync(item => item.Id == id);
                var review = await DocumentReviewGate.LatestAsync(context, modelType, id);
                if (list is null || (list.CreatedById != actor && review?.PreparedById != actor)) return null;
                return list.Status == CostingPriceListStatus.Pending && review?.Status == DocumentReviewStatus.Confirmed
                    ? Waiting(list.Approvals) : [];
        }

        if (QcWorksheetModelTypes.IsQcWorksheetModelType(modelType))
        {
            var entityType = QcApprovalEntityTypes.FromModelType(modelType);
            if (!(await QcApprovalHandler.RaisedByAsync(context, entityType, id)).Contains(actor)) return null;
            var stages = await context.QcApprovals.AsNoTracking().Where(row => row.EntityType == entityType && row.EntityId == id).ToListAsync();
            var round = stages.Max(row => (int?)row.ApprovalRound);
            return Waiting(stages.Where(row => row.ApprovalRound == round).ToList());
        }

        var loaded = await ApprovalDocument.Load(context, modelType, id, actor, null, ApprovalStatus.Pending);
        if (loaded.IsFailure) return null;
        var request = loaded.Value;
        var reviewTypes = modelType == "StockRequisition"
            ? new[] { "RawStockRequisition", "PackageStockRequisition", "StockRequisition" } : [modelType];
        var latest = await context.DocumentReviews.AsNoTracking()
            .Where(review => review.ModelId == id && reviewTypes.Contains(review.ModelType))
            .OrderByDescending(review => review.Submission).FirstOrDefaultAsync();
        if (request.Entity.CreatedById != actor && !request.RaisedBy.Contains(actor) && latest?.PreparedById != actor) return null;
        if (request.Entity is IRequireApproval { Approved: true } ||
            request.Entity is IRejectable { ApprovalRejectedAt: not null } ||
            latest is { Status: not DocumentReviewStatus.Confirmed }) return [];
        if (request.Entity is Requisition requisition)
            return requisition.Status == RequestStatus.New
                ? Waiting(requisition.Approvals.Where(stage => stage.ContentRevision == requisition.ContentRevision).ToList()) : [];
        return Waiting(request.Stages);
    }

    private static IReadOnlyCollection<ResponsibleApprovalStage> Waiting(
        IReadOnlyCollection<ResponsibleApprovalStage> stages, bool alternatives = false) =>
        ApprovalSteps.Waiting(stages, alternatives) ? stages : [];
}
