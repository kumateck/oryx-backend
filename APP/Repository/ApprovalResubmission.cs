using System.Data;
using APP.IRepository;
using APP.Services.Authorization;
using APP.Services.Reviews;
using APP.Utils;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.JobRequests;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.ProductionOrders;
using DOMAIN.Entities.ProductionSchedules;
using DOMAIN.Entities.ProformaInvoices;
using DOMAIN.Entities.PurchaseOrders;
using DOMAIN.Entities.Requisitions;
using DOMAIN.Entities.RndProjects;
using DOMAIN.Entities.Shipments;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

/// <summary>
/// Sending a rejected document for approval again. It goes back through its review when it has one, and then to every approver
/// from the first stage. Documents with their own way back (leave, payroll, performance reviews, R&amp;D, price lists) keep it.
/// </summary>
internal static class ApprovalResubmission
{
    /// <summary>The document, when it is of a type marked by <see cref="IRejectable"/>.</summary>
    internal static async Task<IRejectable> Find(ApplicationDbContext context, string modelType, Guid id) => modelType switch
    {
        nameof(PurchaseOrder) => await context.PurchaseOrders.FirstOrDefaultAsync(item => item.Id == id),
        nameof(BillingSheet) => await context.BillingSheets.FirstOrDefaultAsync(item => item.Id == id),
        nameof(ProformaInvoice) => await context.ProformaInvoices.FirstOrDefaultAsync(item => item.Id == id),
        nameof(ShipmentDocument) => await context.ShipmentDocuments.FirstOrDefaultAsync(item => item.Id == id),
        nameof(JobRequest) => await context.JobRequests.FirstOrDefaultAsync(item => item.Id == id),
        nameof(ProductionExtraPacking) => await context.ProductionExtraPackings.FirstOrDefaultAsync(item => item.Id == id),
        nameof(FinishedGoodsTransferNote) => await context.FinishedGoodsTransferNotes.FirstOrDefaultAsync(item => item.Id == id),
        nameof(RndProject) => await context.RndProjects.FirstOrDefaultAsync(item => item.Id == id),
        nameof(AllocateProductionOrder) => await context.AllocateProductionOrders.FirstOrDefaultAsync(item => item.Id == id),
        nameof(ProductionOrder) => await context.ProductionOrders.FirstOrDefaultAsync(item => item.Id == id),
        "PurchaseRequisition" => await context.Requisitions.FirstOrDefaultAsync(item => item.Id == id && item.RequisitionType == RequisitionType.Purchase),
        "TrialRequisition" => await context.Requisitions.FirstOrDefaultAsync(item => item.Id == id && item.RequisitionType == RequisitionType.Trial),
        // A rejected stock requisition is final: its stock was released, so a new one is raised.
        _ => null,
    };

    /// <summary>Being sent for approval is what ends a rejection, whichever page sends it. A repaired stock requisition is a new revision.</summary>
    internal static async Task Clear(ApplicationDbContext context, string modelType, Guid id)
    {
        var document = modelType.EndsWith("Requisition") && modelType != "StaffRequisition"
            ? await context.Requisitions.FirstOrDefaultAsync(item => item.Id == id) : await Find(context, modelType, id);
        if (document?.ApprovalRejectedAt is null) return;
        document.ApprovalRejectedAt = null;
        await context.SaveChangesAsync();
    }

    /// <summary>The keys for correcting the document, which are the keys for sending it again.</summary>
    private static async Task<IReadOnlyList<string>> Keys(ApplicationDbContext context, string modelType, Guid id)
    {
        switch (modelType)
        {
            case nameof(PurchaseOrder):
                return (await ReviewDocumentTypes.LoadAsync(context, modelType, id))?.ResubmitKeys;
            case "PurchaseRequisition":
                var kinds = await context.RequisitionItems.Where(item => item.RequisitionId == id && item.DeletedAt == null)
                    .Select(item => item.Material.Kind).Distinct().ToListAsync();
                return kinds.Select(kind => kind == MaterialKind.Raw
                    ? PermissionKeys.CanEditRawMaterialPurchaseRequisition : PermissionKeys.CanEditPackageMaterialPurchaseRequisition).ToList();
            default:
                return modelType switch
                {
                    "TrialRequisition" => [PermissionKeys.CanCreateRndTrialBatch],
                    nameof(BillingSheet) => [PermissionKeys.CanEditBillingSheet],
                    nameof(ProformaInvoice) => [PermissionKeys.CanGenerateProformaInvoice],
                    nameof(ShipmentDocument) => [PermissionKeys.CanEditShipmentDocument],
                    nameof(JobRequest) => [PermissionKeys.CanEditJobRequest],
                    nameof(ProductionExtraPacking) => [PermissionKeys.CanRequestExtraPacking],
                    nameof(FinishedGoodsTransferNote) => [PermissionKeys.CanCreateFgtn],
                    nameof(RndProject) => [PermissionKeys.CanEditRndProject],
                    nameof(AllocateProductionOrder) => [PermissionKeys.CanGeneratePackingList],
                    nameof(ProductionOrder) => [PermissionKeys.CanEditOrder],
                    _ => null,
                };
        }
    }

    private static async Task<Error> Refused(ApplicationDbContext context, string modelType, Guid id, Guid actorId)
    {
        var keys = await Keys(context, modelType, id);
        // A document with nothing left on it has no key to check, so nobody may send it.
        if (keys is null or { Count: 0 }) return Error.Conflict("Approval.CannotResend", "This document cannot be sent for approval again.");
        return (await CurrentPermissionSet.Load(context, actorId)).IsSupersetOf(keys)
            ? null : Error.Forbidden("Approval.Permission", $"You need {string.Join(" and ", keys)} for this.");
    }

    internal static async Task<Result<ApprovalRejectionDto>> Read(ApplicationDbContext context, string modelType, Guid id, Guid actorId)
    {
        if (await Find(context, modelType, id) is not { } document) return Error.NotFound("Approval.NotFound", "The document was not found.");
        if (document.ApprovalRejectedAt is not { } at) return new ApprovalRejectionDto();
        var decision = await context.ApprovalActionLogs.AsNoTracking().Where(log => log.ModelId == id && log.Status == ApprovalStatus.Rejected)
            .OrderByDescending(log => log.CreatedAt).Select(log => new { log.User.FirstName, log.User.LastName, log.Comments }).FirstOrDefaultAsync();
        return new ApprovalRejectionDto
        {
            RejectedAt = at, RejectedBy = $"{decision?.FirstName} {decision?.LastName}".Trim(), Reason = decision?.Comments,
            CanResubmit = await Refused(context, modelType, id, actorId) is null,
        };
    }

    internal static async Task<Result> Send(ApplicationDbContext context, IApprovalRepository approvals, string modelType, Guid id, Guid actorId, string comments)
    {
        var owned = context.Database.IsRelational() && context.Database.CurrentTransaction is null;
        try
        {
            await using var transaction = owned ? await context.Database.BeginTransactionAsync(IsolationLevel.Serializable) : null;
            if (await Find(context, modelType, id) is not { } document) return Error.NotFound("Approval.NotFound", "The document was not found.");
            await context.Entry(document).ReloadAsync();
            if (document.ApprovalRejectedAt is null)
                return Error.Conflict("Approval.NotRejected", "This document is not waiting for a correction. Reload it.");
            if (await Refused(context, modelType, id, actorId) is { } refused) return refused;

            document.ApprovalRejectedAt = null;
            comments = string.IsNullOrWhiteSpace(comments) ? null : comments.Trim();
            context.ApprovalActionLogs.Add(new ApprovalActionLog
            {
                ModelId = id, UserId = actorId, Status = ApprovalStatus.Pending, CreatedAt = DateTime.UtcNow,
                Comments = comments is null ? "Sent for approval again." : $"Sent for approval again. {comments}",
            });
            if (document is PurchaseOrder order)
            {
                // An order is checked before it is approved, and its check starts the approvals.
                order.Status = PurchaseOrderStatus.PendingCheck;
                await context.SaveChangesAsync();
                await DocumentReviewGate.SubmitAsync(context, modelType, id, actorId);
            }
            else
            {
                await context.SaveChangesAsync();
                await approvals.CreateInitialApprovalsAsync(modelType, id, actorId);
            }
            if (transaction is not null) await transaction.CommitAsync();
            return Result.Success();
        }
        catch (Exception error) when (owned && ApprovalDecision.IsConflict(error))
        {
            context.ChangeTracker.Clear();
            return Error.Conflict("Approval.Changed", "Someone else changed this. Reload it and try again.");
        }
    }
}
