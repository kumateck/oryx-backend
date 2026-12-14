using APP.Extensions;
using APP.Repository;
using APP.Utils;
using DOMAIN.Entities.RndDocuments;
using DOMAIN.Entities.RndTechnologyTransfers;
using DOMAIN.Entities.RndTrialBatches;
using Microsoft.EntityFrameworkCore;
using SHARED;

using DOMAIN.Entities.Notifications;
namespace APP.Services.Rnd;

/// <summary>
/// The hand-over. Production signs first and Quality second. Nothing in Production changes before both have signed, and
/// then only through the ordinary bill of materials path.
/// </summary>
public sealed partial class RndTransferService
{
    private IQueryable<RndProductionDraft> DraftRows() => context.RndProductionDrafts.AsNoTracking().IgnoreQueryFilters().Where(item => item.DeletedAt == null)
        .Include(item => item.RndTechnologyTransfer).ThenInclude(item => item.RndProject).Include(item => item.Product)
        .Include(item => item.ProductionApprovedBy).Include(item => item.QualityApprovedBy).Include(item => item.RejectedBy);

    private static T Fill<T>(T dto, RndProductionDraft item) where T : RndProductionDraftSummaryDto
    {
        (dto.Id, dto.RndTechnologyTransferId, dto.TransferCode, dto.ProjectTitle) = (item.Id, item.RndTechnologyTransferId, item.RndTechnologyTransfer?.Code, item.RndTechnologyTransfer?.RndProject?.Title);
        (dto.ProductId, dto.ProductName, dto.ProductCode) = (item.ProductId, item.Product?.Name, item.Product?.Code);
        (dto.Kind, dto.Status, dto.CreatedAt, dto.BillOfMaterialId) = (item.Kind, item.Status, item.CreatedAt, item.BillOfMaterialId);
        (dto.ProductionApprovedAt, dto.ProductionApprovedBy) = (item.ProductionApprovedAt, RndPeople.Person(item.ProductionApprovedBy));
        (dto.QualityApprovedAt, dto.QualityApprovedBy) = (item.QualityApprovedAt, RndPeople.Person(item.QualityApprovedBy));
        (dto.RejectedAt, dto.RejectedBy, dto.RejectReason) = (item.RejectedAt, RndPeople.Person(item.RejectedBy), item.RejectReason);
        return dto;
    }

    public async Task<Result<Paginateable<IEnumerable<RndProductionDraftSummaryDto>>>> GetDrafts(int page, int pageSize, string searchQuery, RndProductionDraftStatus? status, RndProductionDraftKind? kind)
    {
        var query = DraftRows();
        if (status is { } state) query = query.Where(item => item.Status == state);
        if (kind is { } type) query = query.Where(item => item.Kind == type);
        if (!string.IsNullOrWhiteSpace(searchQuery)) query = query.WhereSearch(searchQuery, item => item.Product.Name, item => item.Product.Code, item => item.RndTechnologyTransfer.Code);
        return await PaginationHelper.GetPaginatedResultAsync(query.OrderByDescending(item => item.CreatedAt), page, pageSize, item => Fill(new RndProductionDraftSummaryDto(), item));
    }

    public async Task<Result<RndProductionDraftDto>> GetDraft(Guid id)
    {
        var draft = await DraftRows().SingleOrDefaultAsync(item => item.Id == id);
        if (draft is null) return RndErrors.NotFound;
        var dto = Fill(new RndProductionDraftDto(), draft);
        if (draft.Kind == RndProductionDraftKind.Procedure) dto.Procedure = RndJson.Read<RndDocumentContent>(draft.ContentJson).Procedure;
        else
        {
            dto.BillOfMaterials = RndJson.Read<RndDraftBomContent>(draft.ContentJson).Lines;
            dto.CurrentBillOfMaterials = (await RndProjectApproval.ActiveBom(context, draft.ProductId)).Lines;
        }
        dto.Signatures = (await RndLedger.For(context, RndSubject.ProductionDraft, id)).Signatures;
        return dto;
    }

    private async Task<Result> OnDraft(Guid id, Guid userId, string password, string permission, Func<RndWork, RndProductionDraft, Task<Error>> change)
    {
        var proof = await signatures.VerifyAsync(userId, password);
        if (proof.IsFailure) return proof;
        var project = await context.RndProductionDrafts.IgnoreQueryFilters().Where(item => item.Id == id).Select(item => (Guid?)item.RndTechnologyTransfer.RndProjectId).SingleOrDefaultAsync();
        // Takes the production locks before the project row, in the same order as every other bill of materials change.
        return await ProductionMaterialTransaction.Run(context, () => RndWork.Run(context, project, userId, permission, async work =>
            await change(work, await context.RndProductionDrafts.IgnoreQueryFilters().Include(item => item.RndTechnologyTransfer).SingleAsync(item => item.Id == id))));
    }

    private static string Name(RndProductionDraft draft) => draft.Kind == RndProductionDraftKind.Procedure ? "procedure" : "bill of materials";

    public Task<Result> ApproveForProduction(Guid draftId, SignRndRequest request, Guid userId) =>
        OnDraft(draftId, userId, request.Password, PermissionKeys.CanApproveRndProductionDraft, async (work, draft) =>
        {
            if (draft.Status != RndProductionDraftStatus.WaitingForProduction) return RndErrors.State("DraftStatus", "This draft is not waiting for Production.");
            if (draft.RndTechnologyTransfer.CompletedById == userId) return RndErrors.State("DraftOwn", "You completed the transfer, so someone else must approve it for Production.");
            (draft.Status, draft.ProductionApprovedAt, draft.ProductionApprovedById) = (RndProductionDraftStatus.WaitingForQuality, work.Now, userId);
            work.Log(RndAction.DraftProductionApproved, RndSubject.ProductionDraft, draftId, $"Production approved the {Name(draft)} from {draft.RndTechnologyTransfer.Code}.", request.Comment?.Trim());
            Sign(work, draft, RndSignatureMeaning.ProductionApproved, request.Comment);
            await RndAlerts.Ask(context, NotificationType.RndDraftWaiting, PermissionKeys.CanReleaseRndProductionDraft, userId, $"The {Name(draft)} from {draft.RndTechnologyTransfer.Code} waits for Quality to release it.");
            return null;
        });

    private static void Sign(RndWork work, RndProductionDraft draft, RndSignatureMeaning meaning, string comment) =>
        work.Sign(meaning, RndSubject.ProductionDraft, draft.Id, $"{draft.RndTechnologyTransfer.Code} {Name(draft)}", new { draft.Kind, draft.ProductId, draft.ContentHash, Comment = comment?.Trim() });

    public Task<Result> Release(Guid draftId, SignRndRequest request, Guid userId) =>
        OnDraft(draftId, userId, request.Password, PermissionKeys.CanReleaseRndProductionDraft, async (work, draft) =>
        {
            if (draft.Status != RndProductionDraftStatus.WaitingForQuality) return RndErrors.State("DraftStatus", "This draft is not waiting for Quality.");
            if (draft.ProductionApprovedById == userId) return RndErrors.State("DraftBoth", "You approved this for Production, so someone else must release it for Quality.");
            if (draft.RndTechnologyTransfer.CompletedById == userId) return RndErrors.State("DraftOwn", "You completed the transfer, so someone else must release it.");
            if (RndJson.Hash(draft.ContentJson) != draft.ContentHash) return RndErrors.State("DraftChanged", "The draft is not what Production approved. Do not release it, and report this.");

            if (draft.Kind == RndProductionDraftKind.BillOfMaterials)
            {
                var content = RndJson.Read<RndDraftBomContent>(draft.ContentJson);
                var units = await UnitsPerFullBatch(draft.ProductId);
                if (units is null || content.Request.Items.Any(item => Math.Abs(item.PrescribedQuantity - item.BaseQuantity * units.Value) > item.PrescribedQuantity * 0.0001m))
                    return RndErrors.State("DraftBatchSize", "The product's full batch size changed after this bill of materials was written, so its quantities no longer fit. Refuse it, and have R&D transfer the formula again.");
                var created = await billsOfMaterials.CreateBillOfMaterial(content.Request, userId, productionDraftId: draftId);
                if (created.IsFailure) return created.Errors[0];
                draft.BillOfMaterialId = created.Value;
                var product = await context.Products.IgnoreQueryFilters().SingleAsync(item => item.Id == draft.ProductId);
                (product.MasterFormulaNumber, product.RevisionNumber, product.LastUpdatedById) = (content.MasterFormulaNumber, content.FormulaVersion, userId);
            }
            foreach (var earlier in await context.RndProductionDrafts.IgnoreQueryFilters().Where(item => item.ProductId == draft.ProductId && item.Kind == draft.Kind
                && item.Id != draft.Id && item.Status == RndProductionDraftStatus.Released && item.DeletedAt == null).ToListAsync())
                earlier.Status = RndProductionDraftStatus.Superseded;
            (draft.Status, draft.QualityApprovedAt, draft.QualityApprovedById) = (RndProductionDraftStatus.Released, work.Now, userId);
            work.Log(RndAction.DraftReleased, RndSubject.ProductionDraft, draftId, $"Quality released the {Name(draft)} from {draft.RndTechnologyTransfer.Code} to Production.", request.Comment?.Trim());
            Sign(work, draft, RndSignatureMeaning.QualityApproved, request.Comment);
            RndAlerts.Tell(context, draft.RndTechnologyTransfer.CompletedById, userId, $"Quality released the {Name(draft)} from {draft.RndTechnologyTransfer.Code}.");
            return null;
        });

    /// <summary>Whoever would sign next is the one who may refuse.</summary>
    public async Task<Result> Reject(Guid draftId, RndProductionDraftStatus waiting, RejectRndProductionDraftRequest request, Guid userId)
    {
        var permission = waiting == RndProductionDraftStatus.WaitingForQuality ? PermissionKeys.CanReleaseRndProductionDraft : PermissionKeys.CanApproveRndProductionDraft;
        return await OnDraft(draftId, userId, request.Password, permission, (work, draft) =>
        {
            if (draft.Status != waiting || waiting is not (RndProductionDraftStatus.WaitingForProduction or RndProductionDraftStatus.WaitingForQuality))
                return Task.FromResult(RndErrors.State("DraftStatus", "This draft is no longer waiting for a decision."));
            if (string.IsNullOrWhiteSpace(request.Reason)) return Task.FromResult(RndErrors.Invalid("Reason", "Say why it is refused."));
            (draft.Status, draft.RejectedAt, draft.RejectedById, draft.RejectReason) = (RndProductionDraftStatus.Rejected, work.Now, userId, request.Reason.Trim());
            work.Log(RndAction.DraftRejected, RndSubject.ProductionDraft, draftId, $"Refused the {Name(draft)} from {draft.RndTechnologyTransfer.Code}.", draft.RejectReason);
            Sign(work, draft, RndSignatureMeaning.DraftRejected, draft.RejectReason);
            RndAlerts.Tell(context, draft.RndTechnologyTransfer.CompletedById, userId, $"The {Name(draft)} from {draft.RndTechnologyTransfer.Code} was refused. Reason: {draft.RejectReason}");
            return Task.FromResult<Error>(null);
        });
    }
}
