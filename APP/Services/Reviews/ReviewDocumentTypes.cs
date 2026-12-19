using APP.Utils;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Procurement.Suppliers;
using DOMAIN.Entities.Requisitions;
using DOMAIN.Entities.Reviews;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;

namespace APP.Services.Reviews;

/// <summary>
/// A record as the review step sees it, with the keys for each task chosen from its stored kind. Every
/// key in a list is required. Its department is the one the approval queue uses for the same record.
/// </summary>
public sealed record ReviewTarget(
    string ModelType,
    string ConfigurationType,
    Guid ModelId,
    string Code,
    Guid? PreparedById,
    IReadOnlyList<string> ViewKeys,
    IReadOnlyList<string> ConfirmKeys,
    IReadOnlyList<string> ReturnKeys,
    IReadOnlyList<string> ResubmitKeys,
    bool AlwaysReviewed,
    int? Variant = null,
    Guid? ParentId = null,
    Guid? DepartmentId = null);

/// <summary>
/// The document types that have a review step. A type is listed only once its corrections during review
/// and its desktop Review panel exist; only listed types can be configured.
/// </summary>
public static class ReviewDocumentTypes
{
    public const string PurchaseOrder = "PurchaseOrder";
    public const string PurchaseRequisition = "PurchaseRequisition";
    public const string StockRequisition = "StockRequisition";
    public const string RawStockRequisition = "RawStockRequisition";
    public const string PackageStockRequisition = "PackageStockRequisition";
    public const string BillingSheet = "BillingSheet";
    public const string StaffRequisition = "StaffRequisition";
    public const string OvertimeRequest = "OvertimeRequest";
    public const string LeaveRequest = "LeaveRequest";
    public const string JobRequest = "JobRequest";
    /// <summary>The warehouse check of issued stock, signed on the voucher as "Checked by".</summary>
    public const string StockIssue = "StockRequisitionIssue";
    public const string RawStockIssue = "RawStockRequisitionIssue";
    public const string PackageStockIssue = "PackageStockRequisitionIssue";
    /// <summary>A QC formula revision: reviewed (with its definition hash and a reason) before it is approved.</summary>
    public const string FormulaRevision = "FormulaRevision";
    /// <summary>A packing list: the approval engine calls it an allocation of a production order.</summary>
    public const string PackingList = "AllocateProductionOrder";
    /// <summary>QA's approved vendor (manufacturer) list: always checked before it is approved.</summary>
    public const string ApprovedVendorList = "ApprovedVendorList";
    public const string CostingPriceList = "CostingPriceList";
    /// <summary>A structured STP revision: always checked before it is approved. Its keys follow its stored kind.</summary>
    public const string StpRevision = "StpRevision";

    /// <summary>Types with no kind of their own: one key per task, the same for every record.</summary>
    private sealed record SimpleType(string View, string Confirm, string Return, string Edit);
    private static readonly IReadOnlyDictionary<string, SimpleType> Simple = new Dictionary<string, SimpleType>
    {
        [BillingSheet] = new(PermissionKeys.CanViewBillingSheet, PermissionKeys.CanReviewBillingSheet, PermissionKeys.CanReturnBillingSheet, PermissionKeys.CanEditBillingSheet),
        [StaffRequisition] = new(PermissionKeys.CanViewStaffRequisition, PermissionKeys.CanReviewStaffRequisition, PermissionKeys.CanReturnStaffRequisition, PermissionKeys.CanEditStaffRequisition),
        [OvertimeRequest] = new(PermissionKeys.CanViewOvertimeManagement, PermissionKeys.CanReviewOvertimeRequest, PermissionKeys.CanReturnOvertimeRequest, PermissionKeys.CanEditOvertimeManagement),
        [LeaveRequest] = new(PermissionKeys.CanViewLeaveRequests, PermissionKeys.CanReviewLeaveRequest, PermissionKeys.CanReturnLeaveRequest, PermissionKeys.CanEditLeaveRequest),
        [JobRequest] = new(PermissionKeys.CanViewJobRequests, PermissionKeys.CanReviewJobRequest, PermissionKeys.CanReturnJobRequest, PermissionKeys.CanEditJobRequest),
        [PackingList] = new(PermissionKeys.CanViewPackingList, PermissionKeys.CanReviewPackingList, PermissionKeys.CanReturnPackingList, PermissionKeys.CanGeneratePackingList),
        [CostingPriceList] = new(PermissionKeys.CanViewCostingPriceList, PermissionKeys.CanReviewCostingPriceList, PermissionKeys.CanReturnCostingPriceList, PermissionKeys.CanSubmitCostingPriceList),
        [ApprovedVendorList] = new(PermissionKeys.CanViewApprovedVendorList, PermissionKeys.CanReviewApprovedVendorList, PermissionKeys.CanReturnApprovedVendorList, PermissionKeys.CanEditApprovedVendorList),
    };

    public static readonly IReadOnlyList<ReviewDocumentTypeDto> All =
    [
        // A purchase order has always had to be checked before approval; its check is this review.
        new(PurchaseOrder, "Purchase order", AlwaysReviewed: true),
        new(PurchaseRequisition, "Purchase requisition", AlwaysReviewed: false),
        new(StockRequisition, "Stock requisition", AlwaysReviewed: false),
        new(RawStockRequisition, "Stock requisition · raw materials", AlwaysReviewed: false),
        new(PackageStockRequisition, "Stock requisition · packaging materials", AlwaysReviewed: false),
        new(BillingSheet, "Billing sheet", AlwaysReviewed: false),
        new(StaffRequisition, "Staff requisition", AlwaysReviewed: false),
        new(OvertimeRequest, "Overtime request", AlwaysReviewed: false),
        new(LeaveRequest, "Leave request", AlwaysReviewed: false),
        new(JobRequest, "Job request", AlwaysReviewed: false),
        // Issued stock has always been checked; its check is this review.
        new(StockIssue, "Stock issue check", AlwaysReviewed: true),
        new(RawStockIssue, "Stock issue check · raw materials", AlwaysReviewed: true),
        new(PackageStockIssue, "Stock issue check · packaging materials", AlwaysReviewed: true),
        // Formula revisions have always been reviewed before approval; their review is this one.
        new(FormulaRevision, "QC formula revision", AlwaysReviewed: true),
        new(PackingList, "Packing list", AlwaysReviewed: false),
        // The paper list has always been signed Prepared, Checked and Approved by QA.
        new(ApprovedVendorList, "Approved vendor list", AlwaysReviewed: true),
        new(CostingPriceList, "Costing price list", AlwaysReviewed: true),
        // The paper STP has always been signed Prepared, Checked and Approved.
        new(StpRevision, "STP revision", AlwaysReviewed: true),
    ];

    public static bool IsConfigurable(string itemType) => All.Any(type => type.ItemType == itemType);

    public static string Label(string configurationType) =>
        All.FirstOrDefault(type => type.ItemType == configurationType)?.Label ?? configurationType;

    public static string FallbackConfigurationType(string configurationType) => configurationType switch
    {
        RawStockRequisition or PackageStockRequisition => StockRequisition,
        RawStockIssue or PackageStockIssue => StockIssue,
        _ => configurationType,
    };

    /// <summary>
    /// Types whose review is opened when their approvals would start. A purchase order's review opens when
    /// it is finalised or revised instead, because its check already sits before its approvals.
    /// </summary>
    public static bool HeldAtApprovalStart(string modelType) =>
        modelType is PurchaseRequisition or RawStockRequisition or PackageStockRequisition or StockIssue or StpRevision || Simple.ContainsKey(modelType);

    public static bool IsReviewModelType(string modelType) =>
        modelType is PurchaseOrder or PurchaseRequisition or RawStockRequisition or PackageStockRequisition or StockIssue or FormulaRevision
            or StpRevision
        || Simple.ContainsKey(modelType);

    /// <summary>True when every record of the type is reviewed, with or without named reviewers.</summary>
    public static bool AlwaysReviewedType(string configurationType) =>
        All.Any(type => type.ItemType == configurationType && type.AlwaysReviewed);

    /// <summary>
    /// Loads the record and its keys. The kind always comes from what is stored: a model type in a request
    /// that does not match the stored record finds nothing.
    /// </summary>
    public static async Task<ReviewTarget> LoadAsync(ApplicationDbContext context, string modelType, Guid id,
        CancellationToken cancellationToken = default)
    {
        switch (modelType)
        {
            case PurchaseOrder:
            {
                var order = await context.PurchaseOrders.AsNoTracking().Where(item => item.Id == id)
                    .Select(item => new { item.Code, item.CreatedById, item.Supplier.Type, DepartmentId = item.DepartmentId ?? item.CreatedBy.DepartmentId }).FirstOrDefaultAsync(cancellationToken);
                if (order is null) return null;
                var foreign = order.Type == SupplierType.Foreign;
                return new ReviewTarget(PurchaseOrder, PurchaseOrder, id, order.Code, order.CreatedById,
                    [foreign ? PermissionKeys.CanViewForeignPurchaseOrder : PermissionKeys.CanViewLocalPurchaseOrder],
                    [foreign ? PermissionKeys.CanCheckForeignPurchaseOrder : PermissionKeys.CanCheckLocalPurchaseOrder],
                    [foreign ? PermissionKeys.CanReturnForeignPurchaseOrderCheck : PermissionKeys.CanReturnLocalPurchaseOrderCheck],
                    [foreign ? PermissionKeys.CanCreateForeignPurchaseOrder : PermissionKeys.CanCreateLocalPurchaseOrder],
                    AlwaysReviewed: true, Variant: (int)order.Type, DepartmentId: order.DepartmentId);
            }
            case PurchaseRequisition or RawStockRequisition or PackageStockRequisition:
            {
                var requisition = await context.Requisitions.AsNoTracking().Where(item => item.Id == id)
                    .Select(item => new { item.Code, item.RequestedById, item.CreatedById, item.RequisitionType, item.DepartmentId }).FirstOrDefaultAsync(cancellationToken);
                if (requisition is null) return null;
                var kinds = await context.RequisitionItems.AsNoTracking()
                    .Where(item => item.RequisitionId == id && item.DeletedAt == null)
                    .Select(item => item.Material.Kind).Distinct().ToListAsync(cancellationToken);
                if (kinds.Count == 0) return null;
                var preparer = requisition.CreatedById ?? requisition.RequestedById;
                if (requisition.RequisitionType == RequisitionType.Purchase)
                {
                    if (modelType != PurchaseRequisition) return null;
                    return new ReviewTarget(PurchaseRequisition, PurchaseRequisition, id, requisition.Code, preparer,
                        Keys(kinds, PermissionKeys.CanViewRawMaterialRequisitionsForProduction, PermissionKeys.CanViewPackagingMaterialRequisitionsForProduction),
                        Keys(kinds, PermissionKeys.CanReviewRawMaterialPurchaseRequisition, PermissionKeys.CanReviewPackageMaterialPurchaseRequisition),
                        Keys(kinds, PermissionKeys.CanReturnRawMaterialPurchaseRequisition, PermissionKeys.CanReturnPackageMaterialPurchaseRequisition),
                        Keys(kinds, PermissionKeys.CanEditRawMaterialPurchaseRequisition, PermissionKeys.CanEditPackageMaterialPurchaseRequisition),
                        AlwaysReviewed: false, DepartmentId: requisition.DepartmentId);
                }
                if (requisition.RequisitionType != RequisitionType.Stock || kinds.Count != 1) return null;
                var raw = kinds[0] == MaterialKind.Raw;
                if (modelType != (raw ? RawStockRequisition : PackageStockRequisition)) return null;
                return new ReviewTarget(modelType, modelType, id, requisition.Code, preparer,
                    [raw ? PermissionKeys.CanViewRawMaterialRequisitionsForProduction : PermissionKeys.CanViewPackagingMaterialRequisitionsForProduction],
                    [raw ? PermissionKeys.CanReviewRawMaterialStockRequisition : PermissionKeys.CanReviewPackageMaterialStockRequisition],
                    [raw ? PermissionKeys.CanReturnRawMaterialStockRequisition : PermissionKeys.CanReturnPackageMaterialStockRequisition],
                    // A stock requisition is corrected through its batch (Repair) and sent back by production.
                    [PermissionKeys.CanUpdateProductionStep],
                    AlwaysReviewed: false, DepartmentId: requisition.DepartmentId);
            }
            case FormulaRevision:
            {
                var revision = await context.FormulaRevisions.AsNoTracking().Where(item => item.Id == id)
                    .Select(item => new { item.Revision, item.CreatedById, item.FormulaDefinitionId, item.CreatedBy.DepartmentId }).FirstOrDefaultAsync(cancellationToken);
                if (revision is null) return null;
                var question = await context.QuestionFormulaDefinitions.AsNoTracking()
                    .Where(item => item.FormulaDefinitionId == revision.FormulaDefinitionId)
                    .Select(item => new { item.QuestionId, item.Question.Label }).FirstOrDefaultAsync(cancellationToken);
                if (question is null) return null;
                return new ReviewTarget(FormulaRevision, FormulaRevision, id, $"{question.Label} · revision {revision.Revision}", revision.CreatedById,
                    [PermissionKeys.CanViewReviewFormulaRevision], [PermissionKeys.CanReviewFormulaRevision], [PermissionKeys.CanReturnFormulaRevision],
                    // A returned revision is corrected as a draft and submitted for review again from its question.
                    [PermissionKeys.CanEditQuestions], AlwaysReviewed: true, ParentId: question.QuestionId, DepartmentId: revision.DepartmentId);
            }
            case StockIssue:
            {
                var issue = await context.StockRequisitionIssues.AsNoTracking().Where(item => item.Id == id)
                    .Select(item => new { item.RequisitionId, item.Requisition.Code, item.IssuedById, item.Requisition.DepartmentId }).FirstOrDefaultAsync(cancellationToken);
                if (issue is null) return null;
                var kinds = await context.RequisitionItems.AsNoTracking()
                    .Where(item => item.RequisitionId == issue.RequisitionId && item.DeletedAt == null)
                    .Select(item => item.Material.Kind).Distinct().ToListAsync(cancellationToken);
                if (kinds.Count != 1) return null;
                var raw = kinds[0] == MaterialKind.Raw;
                return new ReviewTarget(StockIssue, raw ? RawStockIssue : PackageStockIssue, id, issue.Code, issue.IssuedById,
                    [raw ? PermissionKeys.CanViewRawMaterialRequisitions : PermissionKeys.CanViewPackagingMaterialRequisitions],
                    [raw ? PermissionKeys.CanCheckRawMaterialIssue : PermissionKeys.CanCheckPackagingMaterialIssue],
                    [raw ? PermissionKeys.CanReturnRawMaterialIssue : PermissionKeys.CanReturnPackagingMaterialIssue],
                    // A returned issue is corrected through the issued-material repair, then sent back for check.
                    [raw ? PermissionKeys.CanRepairIssuedBom : PermissionKeys.CanRepairIssuedPackaging],
                    AlwaysReviewed: true, Variant: raw ? 0 : 1, ParentId: issue.RequisitionId, DepartmentId: issue.DepartmentId);
            }
            case StpRevision:
            {
                // A draft is not in review; only a submitted revision has a review target.
                var revision = await context.StpRevisions.AsNoTracking()
                    .Where(item => item.Id == id && item.Status != DOMAIN.Entities.StpRevisions.StpRevisionStatus.Draft)
                    .Select(item => new { item.Kind, item.StpNumber, item.RevisionNumber, item.CreatedById, item.CreatedBy.DepartmentId }).FirstOrDefaultAsync(cancellationToken);
                if (revision is null) return null;
                string Key(APP.Services.Authorization.StpRevisionTask task) => APP.Services.Authorization.StpRevisionPermissions.Key(task, revision.Kind);
                return new ReviewTarget(StpRevision, StpRevision, id, $"STP {revision.StpNumber} · revision {revision.RevisionNumber}", revision.CreatedById,
                    [Key(APP.Services.Authorization.StpRevisionTask.View)], [Key(APP.Services.Authorization.StpRevisionTask.Review)],
                    [Key(APP.Services.Authorization.StpRevisionTask.Return)], [Key(APP.Services.Authorization.StpRevisionTask.Edit)],
                    AlwaysReviewed: true, Variant: (int)revision.Kind, DepartmentId: revision.DepartmentId);
            }
            default:
                if (!Simple.TryGetValue(modelType, out var keys)) return null;
                var record = await SimpleRecordAsync(context, modelType, id, cancellationToken);
                return record is null ? null : new ReviewTarget(modelType, modelType, id, record.Value.Code, record.Value.PreparedById,
                    [keys.View], [keys.Confirm], [keys.Return], [keys.Edit], AlwaysReviewed: AlwaysReviewedType(modelType),
                    DepartmentId: record.Value.DepartmentId);
        }
    }

    /// <summary>A record's display number (or, without one, what names it), who prepared it and whose department it belongs to.</summary>
    private static async Task<(string Code, Guid? PreparedById, Guid? DepartmentId)?> SimpleRecordAsync(ApplicationDbContext context, string modelType, Guid id,
        CancellationToken cancellationToken)
    {
        switch (modelType)
        {
            case BillingSheet:
            {
                var row = await context.BillingSheets.AsNoTracking().Where(item => item.Id == id)
                    .Select(item => new { item.Code, item.CreatedById, item.CreatedBy.DepartmentId }).FirstOrDefaultAsync(cancellationToken);
                return row is null ? null : (row.Code, row.CreatedById, row.DepartmentId);
            }
            case StaffRequisition:
            {
                var row = await context.StaffRequisitions.AsNoTracking().Where(item => item.Id == id)
                    .Select(item => new { Name = item.Designation.Name, item.StaffRequired, item.CreatedById, item.DepartmentId }).FirstOrDefaultAsync(cancellationToken);
                return row is null ? null : ($"{row.StaffRequired} × {row.Name}", row.CreatedById, row.DepartmentId);
            }
            case OvertimeRequest:
            {
                var row = await context.OvertimeRequests.AsNoTracking().Where(item => item.Id == id)
                    .Select(item => new { item.Code, item.CreatedById, item.DepartmentId }).FirstOrDefaultAsync(cancellationToken);
                return row is null ? null : (row.Code, row.CreatedById, row.DepartmentId);
            }
            case LeaveRequest:
            {
                var row = await context.LeaveRequests.AsNoTracking().Where(item => item.Id == id)
                    .Select(item => new { item.Employee.FirstName, item.Employee.LastName, item.StartDate, item.CreatedById, item.Employee.DepartmentId }).FirstOrDefaultAsync(cancellationToken);
                return row is null ? null : ($"{row.FirstName} {row.LastName} · {row.StartDate:d MMM yyyy}".Trim(), row.CreatedById, row.DepartmentId);
            }
            case JobRequest:
            {
                var row = await context.JobRequests.AsNoTracking().Where(item => item.Id == id)
                    .Select(item => new { item.Code, item.CreatedById, item.DepartmentId }).FirstOrDefaultAsync(cancellationToken);
                return row is null ? null : (row.Code, row.CreatedById, row.DepartmentId);
            }
            case PackingList:
            {
                var row = await context.AllocateProductionOrders.AsNoTracking().Where(item => item.Id == id)
                    .Select(item => new { item.ProductionOrder.Code, item.CreatedById, item.CreatedBy.DepartmentId }).FirstOrDefaultAsync(cancellationToken);
                return row is null ? null : ($"Packing list · {row.Code}", row.CreatedById, row.DepartmentId);
            }
            case CostingPriceList:
            {
                var row = await context.CostingPriceLists.AsNoTracking().Where(item => item.Id == id && item.Status != DOMAIN.Entities.Costing.CostingPriceListStatus.Draft)
                    .Select(item => new { item.DocumentNumber, item.RevisionNumber, item.CreatedById }).FirstOrDefaultAsync(cancellationToken);
                // No department: prices are not one department's work, whoever prepared them.
                return row is null ? null : ($"Price list {row.DocumentNumber} · revision {row.RevisionNumber}", row.CreatedById, null);
            }
            case ApprovedVendorList:
            {
                var row = await context.ApprovedVendorLists.AsNoTracking().Where(item => item.Id == id)
                    .Select(item => new { item.RevisionNumber, item.CreatedById, item.CreatedBy.DepartmentId, item.PendingCorrectionAnnexureNumber }).FirstOrDefaultAsync(cancellationToken);
                if (row is null) return null;
                var correctionReview = row.PendingCorrectionAnnexureNumber != null
                    ? await DocumentReviewGate.LatestAsync(context, modelType, id, cancellationToken) : null;
                return ($"Approved vendor list · revision {row.RevisionNumber}", correctionReview?.PreparedById ?? row.CreatedById, row.DepartmentId);
            }
            default:
                return null;
        }
    }

    private static List<string> Keys(IEnumerable<MaterialKind> kinds, string raw, string package) =>
        kinds.Select(kind => kind == MaterialKind.Raw ? raw : package).Distinct().ToList();

    /// <summary>The person who gave the record's final approval, when a person did.</summary>
    public static async Task<(Guid? UserId, DateTime? At)> FinalApproverAsync(ApplicationDbContext context, string modelType, Guid id,
        CancellationToken cancellationToken = default)
    {
        if (modelType == ApprovedVendorList)
        {
            var signedAt = await context.ApprovedVendorLists.AsNoTracking().Where(item => item.Id == id
                    && (item.Status == DOMAIN.Entities.ApprovedVendorLists.ApprovedVendorListStatus.Approved
                        || item.Status == DOMAIN.Entities.ApprovedVendorLists.ApprovedVendorListStatus.Superseded))
                .Select(item => item.ApprovedAt).SingleOrDefaultAsync(cancellationToken);
            if (!signedAt.HasValue) return (null, null);
            var submission = await context.DocumentReviews.AsNoTracking().Where(item => item.ModelType == modelType && item.ModelId == id
                    && item.Status == DocumentReviewStatus.Confirmed && item.ReviewedAt <= signedAt)
                .OrderByDescending(item => item.Submission).Select(item => (int?)item.Submission).FirstOrDefaultAsync(cancellationToken);
            return await VendorListApprover(context, id, submission ?? 1, cancellationToken);
        }
        if (modelType == PurchaseOrder)
        {
            if (!await context.PurchaseOrders.AnyAsync(item => item.Id == id && item.Approved, cancellationToken)) return (null, null);
            var stage = await context.PurchaseOrderApprovals.AsNoTracking()
                .Where(item => item.PurchaseOrderId == id && item.Status == ApprovalStatus.Approved && item.ApprovedById != null)
                .OrderByDescending(item => item.Order).ThenByDescending(item => item.ApprovalTime)
                .Select(item => new { item.ApprovedById, item.ApprovalTime }).FirstOrDefaultAsync(cancellationToken);
            return (stage?.ApprovedById, stage?.ApprovalTime);
        }
        if (modelType is PurchaseRequisition or RawStockRequisition or PackageStockRequisition)
        {
            var requisition = await context.Requisitions.AsNoTracking().Where(item => item.Id == id && item.Approved)
                .Select(item => new { item.ContentRevision }).FirstOrDefaultAsync(cancellationToken);
            if (requisition is null) return (null, null);
            var stage = await context.RequisitionApprovals.AsNoTracking()
                .Where(item => item.RequisitionId == id && item.ContentRevision == requisition.ContentRevision
                    && item.Status == ApprovalStatus.Approved && item.ApprovedById != null)
                .OrderByDescending(item => item.Order).ThenByDescending(item => item.ApprovalTime)
                .Select(item => new { item.ApprovedById, item.ApprovalTime }).FirstOrDefaultAsync(cancellationToken);
            return (stage?.ApprovedById, stage?.ApprovalTime);
        }
        // The highest approved stage of a record that is approved: its final approver.
        IQueryable<DOMAIN.Entities.Approvals.ResponsibleApprovalStage> stages = modelType switch
        {
            BillingSheet when await context.BillingSheets.AnyAsync(item => item.Id == id && item.Approved, cancellationToken) =>
                context.BillingSheetApprovals.Where(item => item.BillingSheetId == id),
            StaffRequisition when await context.StaffRequisitions.AnyAsync(item => item.Id == id && item.Approved, cancellationToken) =>
                context.StaffRequisitionApprovals.Where(item => item.StaffRequisitionId == id),
            OvertimeRequest when await context.OvertimeRequests.AnyAsync(item => item.Id == id && item.Approved, cancellationToken) =>
                context.OvertimeRequestApprovals.Where(item => item.OvertimeRequestId == id),
            LeaveRequest when await context.LeaveRequests.AnyAsync(item => item.Id == id && item.Approved, cancellationToken) =>
                context.LeaveRequestApprovals.Where(item => item.LeaveRequestId == id),
            JobRequest when await context.JobRequests.AnyAsync(item => item.Id == id && item.Approved, cancellationToken) =>
                context.JobRequestApprovals.Where(item => item.JobRequestId == id),
            PackingList when await context.AllocateProductionOrders.AnyAsync(item => item.Id == id && item.Approved, cancellationToken) =>
                context.AllocateProductionOrderApprovals.Where(item => item.AllocateProductionOrderId == id),
            CostingPriceList when await context.CostingPriceLists.AnyAsync(item => item.Id == id && item.Status == DOMAIN.Entities.Costing.CostingPriceListStatus.Approved, cancellationToken) =>
                context.CostingPriceListApprovals.Where(item => item.CostingPriceListId == id),
            StpRevision when await context.StpRevisions.AnyAsync(item => item.Id == id
                    && (item.Status == DOMAIN.Entities.StpRevisions.StpRevisionStatus.Approved
                        || item.Status == DOMAIN.Entities.StpRevisions.StpRevisionStatus.Superseded), cancellationToken) =>
                context.StpRevisionApprovals.Where(item => item.StpRevisionId == id),
            _ => null,
        };
        if (stages is null) return (null, null);
        var last = await stages.AsNoTracking().Where(item => item.Status == ApprovalStatus.Approved && item.ApprovedById != null)
            .OrderByDescending(item => item.Order).ThenByDescending(item => item.ApprovalTime)
            .Select(item => new { item.ApprovedById, item.ApprovalTime }).FirstOrDefaultAsync(cancellationToken);
        return (last?.ApprovedById, last?.ApprovalTime);
    }

    internal static async Task<(Guid? UserId, DateTime? At)> VendorListApprover(ApplicationDbContext context, Guid id, int submission,
        CancellationToken cancellationToken = default)
    {
        var last = await context.ApprovedVendorListApprovals.AsNoTracking().Where(item => item.ApprovedVendorListId == id
                && item.ReviewSubmission == submission && item.Status == ApprovalStatus.Approved && item.ApprovedById != null)
            .OrderByDescending(item => item.Order).ThenByDescending(item => item.ApprovalTime)
            .Select(item => new { item.ApprovedById, item.ApprovalTime }).FirstOrDefaultAsync(cancellationToken);
        return (last?.ApprovedById, last?.ApprovalTime);
    }
}
