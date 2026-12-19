using DOMAIN.Entities.Base;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Customers;
using DOMAIN.Entities.Forms;
using DOMAIN.Entities.JobRequests;
using DOMAIN.Entities.LeaveRequests;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.OvertimeRequests;
using DOMAIN.Entities.Payments;
using DOMAIN.Entities.Payroll;
using DOMAIN.Entities.Performance;
using DOMAIN.Entities.ProductionOrders;
using DOMAIN.Entities.ProductionSchedules;
using DOMAIN.Entities.Products.Production;
using DOMAIN.Entities.ProformaInvoices;
using DOMAIN.Entities.PurchaseOrders;
using DOMAIN.Entities.Procurement.Suppliers;
using DOMAIN.Entities.Requisitions;
using DOMAIN.Entities.RndProjects;
using DOMAIN.Entities.RndFormulations;
using DOMAIN.Entities.Shipments;
using DOMAIN.Entities.StaffRequisitions;
using DOMAIN.Entities.StockAdjustments;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

/// <summary>
/// Shared queue predicates for the list and statistics. Statistics project only document keys;
/// entity AutoIncludes and audit history must never be loaded just to count a queue.
/// </summary>
internal sealed class PendingApprovalQueries(ApplicationDbContext context, Guid userId, List<Guid> roleIds,
    ApprovalDepartmentScope scope = null, FinishedGoodsDivision finishedGoods = null)
{
    private readonly ApprovalDepartmentScope departmentScope = scope ?? new ApprovalDepartmentScope();
    private readonly FinishedGoodsDivision division = finishedGoods ?? FinishedGoodsDivision.None;

    /// <summary>
    /// Queries for this user, limited to their own production department where <see cref="ApprovalDepartmentScope"/> applies,
    /// and for finished goods to their production division.
    /// </summary>
    internal static async Task<PendingApprovalQueries> For(ApplicationDbContext context, Guid userId, List<Guid> roleIds, Guid? viewerId = null)
    {
        var scope = await ApprovalDepartmentScope.For(context, userId, viewerId);
        return new(context, userId, roleIds, scope, await FinishedGoodsDivision.For(context, scope.Division));
    }

    /// <summary>Finished goods of the approver's division, whichever production department made or holds them. Others see every division.</summary>
    private IQueryable<T> InDivision<T>(IQueryable<T> query, List<Guid> documents) where T : BaseEntity
    {
        if (departmentScope.DivisionDenied) return query.Where(_ => false);
        return departmentScope.Division is null ? query : query.Where(item => documents.Contains(item.Id));
    }

    internal IQueryable<StockDiscrepancy> StockDiscrepancies => departmentScope.NotOwn(departmentScope.Apply(context.StockDiscrepancies
        .Where(item => !item.Approved && !item.Rejected && item.Approvals.Any(stage =>
            stage.Status == ApprovalStatus.Pending && stage.ActivatedAt.HasValue &&
            (stage.UserId == userId ||
                (stage.RoleId.HasValue && roleIds.Contains(stage.RoleId.Value))))),
        x => x.ShelfMaterialBatch.WarehouseLocationShelf.WarehouseLocationRack.WarehouseLocation.Warehouse.DepartmentId));

    internal IQueryable<StockRequisitionIssue> StockRequisitionIssues => departmentScope.NotOwn(departmentScope.Apply(context.StockRequisitionIssues
        .Where(item => !item.Approved && !item.Rejected && item.Approvals.Any(stage =>
            stage.Status == ApprovalStatus.Pending && stage.ActivatedAt.HasValue &&
            (stage.UserId == userId ||
                (stage.RoleId.HasValue && roleIds.Contains(stage.RoleId.Value))))),
        x => x.Requisition.DepartmentId));

    internal IQueryable<ShipmentDiscrepancy> ShipmentDiscrepancies => departmentScope.NotOwn(departmentScope.Apply(context.ShipmentDiscrepancies
        .Where(item => !item.Approved && !item.Rejected && item.Approvals.Any(stage =>
            stage.Status == ApprovalStatus.Pending && stage.ActivatedAt.HasValue &&
            (stage.UserId == userId ||
                (stage.RoleId.HasValue && roleIds.Contains(stage.RoleId.Value))))),
        x => x.CreatedBy.DepartmentId));

    internal IQueryable<PurchaseOrder> PurchaseOrders => departmentScope.NotOwn(departmentScope.Apply(context.PurchaseOrders
        .Where(po =>
            po.Approvals.Any(a =>
                (a.UserId == userId || (a.RoleId.HasValue && roleIds.Contains(a.RoleId.Value)))
                && a.Status == ApprovalStatus.Pending
                && a.ActivatedAt.HasValue
            )
        ),
        x => x.DepartmentId ?? x.CreatedBy.DepartmentId));

    // Whoever raised a stock requisition may approve it when their role is on the stage (ApprovalDocument.RaiserMayDecide).
    internal IQueryable<Requisition> Requisitions => departmentScope.NotOwn(departmentScope.Apply(context.Requisitions
        .Where(r => r.RequisitionType != RequisitionType.Stock || APP.Services.Production.StockRequisitionState.Active(context).Any(active => active.Id == r.Id))
        .Where(po =>
            po.Approvals.Any(a =>
                (a.UserId == userId || (a.RoleId.HasValue && roleIds.Contains(a.RoleId.Value)))
                && a.Status == ApprovalStatus.Pending
                && a.ActivatedAt.HasValue
            )
        ),
        x => x.DepartmentId), r => r.RequisitionType == RequisitionType.Stock);

    internal IQueryable<BillingSheet> BillingSheets => departmentScope.NotOwn(departmentScope.Apply(context.BillingSheets
        .Where(bs =>
            bs.Approvals.Any(a =>
                (a.UserId == userId || (a.RoleId.HasValue && roleIds.Contains(a.RoleId.Value)))
                && a.Status == ApprovalStatus.Pending
                && a.ActivatedAt.HasValue
            )
        ),
        x => x.CreatedBy.DepartmentId));

    internal IQueryable<OvertimeRequest> OvertimeRequests => departmentScope.NotOwn(departmentScope.Apply(context.OvertimeRequests
        .Where(bs =>
            bs.Approvals.Any(a =>
                (a.UserId == userId || (a.RoleId.HasValue && roleIds.Contains(a.RoleId.Value)))
                && a.Status == ApprovalStatus.Pending
                && a.ActivatedAt.HasValue
            )
        ),
        x => x.DepartmentId));

    internal IQueryable<LeaveRequest> LeaveRequests => departmentScope.NotOwn(departmentScope.Apply(context.LeaveRequests
        .Where(bs =>
            bs.Approvals.Any(a =>
                (a.UserId == userId || (a.RoleId.HasValue && roleIds.Contains(a.RoleId.Value)))
                && a.Status == ApprovalStatus.Pending
                && a.ActivatedAt.HasValue
            )
        ),
        x => x.Employee.DepartmentId));

    internal IQueryable<PayrollRun> PayrollRuns => departmentScope.Apply(context.PayrollRuns
        .Where(bs =>
            bs.Status == PayrollRunStatus.PendingApproval && bs.Approvals.Any(a =>
                (a.UserId == userId || (a.RoleId.HasValue && roleIds.Contains(a.RoleId.Value)))
                && a.Status == ApprovalStatus.Pending
                && a.ActivatedAt.HasValue
            )
        ),
        x => x.CreatedBy.DepartmentId);

    // Whoever wrote the review may sign it when named, but never the person it is about.
    internal IQueryable<PerformanceReview> PerformanceReviews => departmentScope.NotOwn(departmentScope.Apply(context.PerformanceReviews
        .Where(bs =>
            bs.Approvals.Any(a =>
                (a.UserId == userId || (a.RoleId.HasValue && roleIds.Contains(a.RoleId.Value)))
                && a.Status == ApprovalStatus.Pending
                && a.ActivatedAt.HasValue
            )
        ),
        x => x.Employee.DepartmentId)).Where(review => review.Employee.UserId != userId);

    internal IQueryable<Response> Responses
    {
        get
        {
            if (departmentScope.Denied) return context.Responses.Where(_ => false);
            var home = departmentScope.DepartmentId;
            // QC may prepare certificates for a different department. Only a current member of
            // the non-production role assigned to this open stage may cross that boundary.
            var sharedRoles = from link in context.UserRoles
                              join role in context.Roles on link.RoleId equals role.Id
                              where link.UserId == userId && role.Type == DepartmentType.NonProduction
                              select role.Id;

            return departmentScope.NotOwn(context.Responses.Where(response =>
                !response.Approved && !response.Rejected && response.CoaReturnKind == null &&
                response.Approvals.Any(stage =>
                    stage.ApprovalRound == response.Approvals.Max(item => item.ApprovalRound)
                    && stage.Status == ApprovalStatus.Pending && stage.ActivatedAt.HasValue
                    && (stage.UserId == userId || (stage.RoleId.HasValue && roleIds.Contains(stage.RoleId.Value)))
                    && (home == null || response.CreatedBy.DepartmentId == home
                        || (!departmentScope.IsDelegated && stage.UserId == null && stage.RoleId.HasValue
                            && sharedRoles.Contains(stage.RoleId.Value))))));
        }
    }

    internal IQueryable<ProformaInvoice> ProformaInvoices => departmentScope.NotOwn(InDivision(context.ProformaInvoices
        .Where(bs =>
            bs.Approvals.Any(a =>
                (a.UserId == userId || (a.RoleId.HasValue && roleIds.Contains(a.RoleId.Value)))
                && a.Status == ApprovalStatus.Pending
                && a.ActivatedAt.HasValue
            )
        ),
        division.ProformaInvoices));

    internal IQueryable<ShipmentDocument> ShipmentDocuments => departmentScope.NotOwn(departmentScope.Apply(context.ShipmentDocuments
        .Where(bs =>
            bs.Approvals.Any(a =>
                (a.UserId == userId || (a.RoleId.HasValue && roleIds.Contains(a.RoleId.Value)))
                && a.Status == ApprovalStatus.Pending
                && a.ActivatedAt.HasValue
            )
        ),
        x => x.CreatedBy.DepartmentId));

    internal IQueryable<JobRequest> JobRequests => departmentScope.NotOwn(departmentScope.Apply(context.JobRequests
        .Where(bs =>
            bs.Approvals.Any(a =>
                (a.UserId == userId || (a.RoleId.HasValue && roleIds.Contains(a.RoleId.Value)))
                && a.Status == ApprovalStatus.Pending
                && a.ActivatedAt.HasValue
            )
        ),
        x => x.DepartmentId));

    internal IQueryable<ProductionExtraPacking> ProductionExtraPackings => departmentScope.NotOwn(departmentScope.Apply(context.ProductionExtraPackings
        .Where(bs =>
            bs.Approvals.Any(a =>
                (a.UserId == userId || (a.RoleId.HasValue && roleIds.Contains(a.RoleId.Value)))
                && a.Status == ApprovalStatus.Pending
                && a.ActivatedAt.HasValue
            )
        ),
        x => x.ProductionScheduleProduct.ProductionSchedule.DepartmentId));

    internal IQueryable<FinishedGoodsTransferNote> FinishedGoodsTransferNotes => departmentScope.NotOwn(InDivision(context.FinishedGoodsTransferNotes
        .Where(bs =>
            bs.Approvals.Any(a =>
                (a.UserId == userId || (a.RoleId.HasValue && roleIds.Contains(a.RoleId.Value)))
                && a.Status == ApprovalStatus.Pending
                && a.ActivatedAt.HasValue
            )
        ),
        division.TransferNotes));

    internal IQueryable<StockAdjustment> StockAdjustments
    {
        get
        {
            var pending = departmentScope.NotOwn(context.StockAdjustments)
                .Where(bs =>
            !bs.Approved && !bs.Approvals.Any(stage => stage.Status == ApprovalStatus.Rejected)
            && bs.Approvals.Any(a =>
                (a.UserId == userId || (a.RoleId.HasValue && roleIds.Contains(a.RoleId.Value)))
                && a.Status == ApprovalStatus.Pending
                && a.ActivatedAt.HasValue
            )
        );
            if (departmentScope.DepartmentId is null && departmentScope.Division is null
                && !departmentScope.Denied && !departmentScope.DivisionDenied) return pending;

            // An item or material adjustment acts on the owning store or shelves: all counted lines must belong
            // to this department. A finished goods adjustment follows the division of its products instead.
            var home = departmentScope.DepartmentId;
            var products = division.StockAdjustments;
            var finishedGoods = !departmentScope.DivisionDenied && departmentScope.Division is not null;
            var lines = context.StockAdjustmentLines.IgnoreQueryFilters().IgnoreAutoIncludes()
                .Where(line => line.DeletedAt == null);
            return pending.Where(item => item.TargetType == StockAdjustmentTarget.Product
                ? finishedGoods && products.Contains(item.Id)
                : home != null && (!item.DepartmentId.HasValue || item.DepartmentId == home) && (item.TargetType == StockAdjustmentTarget.Item
                    ? (item.DepartmentId ?? item.CreatedBy.DepartmentId) == home
                    : lines.Any(line => line.StockAdjustmentId == item.Id)
                      && !lines.Any(line => line.StockAdjustmentId == item.Id
                          && line.ShelfMaterialBatch.WarehouseLocationShelf.WarehouseLocationRack.WarehouseLocation.Warehouse.DepartmentId != home)));
        }
    }

    internal IQueryable<AllocateProductionOrder> AllocateProductionOrders => departmentScope.NotOwn(InDivision(context.AllocateProductionOrders
        .Where(item => item.Approvals.Any(stage =>
            (stage.UserId == userId
                || stage.RoleId.HasValue && roleIds.Contains(stage.RoleId.Value))
            && stage.Status == ApprovalStatus.Pending
            && stage.ActivatedAt.HasValue)),
        division.Allocations));

    internal IQueryable<CustomerQuotation> CustomerQuotations => departmentScope.NotOwn(InDivision(context.CustomerQuotations
        .Where(item => item.Status == CustomerQuotationStatus.Sent
            && item.Approvals.Any(stage =>
                stage.ActivatedAt.HasValue
                && stage.Status == ApprovalStatus.Pending
                && (stage.UserId == userId
                    || stage.RoleId.HasValue && roleIds.Contains(stage.RoleId.Value)))),
        division.CustomerQuotations));

    internal IQueryable<SupplierPricingAgreement> SupplierPricingAgreements => departmentScope.NotOwn(departmentScope.Apply(context.SupplierPricingAgreements
        .Where(item => item.Status == SupplierPricingAgreementStatus.Pending
            && item.Approvals.Any(stage => stage.ActivatedAt.HasValue
                && stage.Status == ApprovalStatus.Pending
                && (stage.UserId == userId
                    || stage.RoleId.HasValue && roleIds.Contains(stage.RoleId.Value)))),
        x => x.CreatedBy.DepartmentId));

    // Finance prices belong to a division, not to the department of whoever typed them, so every assigned approver sees them.
    internal IQueryable<DOMAIN.Entities.Costing.CostingPriceList> CostingPriceLists => departmentScope.NotOwn(context.CostingPriceLists.Where(list =>
        list.Status == DOMAIN.Entities.Costing.CostingPriceListStatus.Pending && list.Approvals.Any(stage => stage.ActivatedAt.HasValue
            && stage.Status == ApprovalStatus.Pending && (stage.UserId == userId || stage.RoleId.HasValue && roleIds.Contains(stage.RoleId.Value)))));

    internal IQueryable<DOMAIN.Entities.ApprovedVendorLists.ApprovedVendorList> ApprovedVendorLists => departmentScope.NotOwn(departmentScope.Apply(context.ApprovedVendorLists
        .Where(item => item.Status == DOMAIN.Entities.ApprovedVendorLists.ApprovedVendorListStatus.Pending
            && item.Approvals.Any(stage => stage.ActivatedAt.HasValue
                && stage.Status == ApprovalStatus.Pending
                && (stage.UserId == userId
                    || stage.RoleId.HasValue && roleIds.Contains(stage.RoleId.Value)))),
        x => x.CreatedBy.DepartmentId));

    internal IQueryable<DOMAIN.Entities.StpRevisions.StpRevision> StpRevisions => departmentScope.NotOwn(departmentScope.Apply(context.StpRevisions
        .Where(item => item.Status == DOMAIN.Entities.StpRevisions.StpRevisionStatus.Pending
            && item.Approvals.Any(stage => stage.ActivatedAt.HasValue
                && stage.Status == ApprovalStatus.Pending
                && (stage.UserId == userId
                    || stage.RoleId.HasValue && roleIds.Contains(stage.RoleId.Value)))),
        x => x.CreatedBy.DepartmentId));

    internal IQueryable<RndProject> RndProjects => departmentScope.NotOwn(departmentScope.Apply(context.RndProjects
        .Where(item =>
            item.Approvals.Any(a =>
                (a.UserId == userId || (a.RoleId.HasValue && roleIds.Contains(a.RoleId.Value)))
                && a.Status == ApprovalStatus.Pending
                && a.ActivatedAt.HasValue
            )
        ), item => item.DepartmentId));

    internal IQueryable<RndFormulation> RndFormulations => departmentScope.NotOwn(departmentScope.Apply(context.RndFormulations
        .Where(item => item.Status == RndFormulationStatus.InReview && item.Approvals.Any(stage =>
            stage.ActivatedAt.HasValue && stage.Status == ApprovalStatus.Pending
            && (stage.UserId == userId || stage.RoleId.HasValue && roleIds.Contains(stage.RoleId.Value)))), item => item.RndProject.DepartmentId));

    internal IQueryable<StaffRequisition> StaffRequisitions => departmentScope.NotOwn(departmentScope.Apply(context.StaffRequisitions
        .Where(item => item.Approvals.Any(stage =>
            (stage.UserId == userId || stage.RoleId.HasValue && roleIds.Contains(stage.RoleId.Value))
            && stage.Status == ApprovalStatus.Pending && stage.ActivatedAt.HasValue)),
        x => x.DepartmentId));

    internal IQueryable<ProductionOrder> ProductionOrders => departmentScope.NotOwn(InDivision(context.ProductionOrders
        .Where(item => item.Approvals.Any(stage =>
            (stage.UserId == userId || stage.RoleId.HasValue && roleIds.Contains(stage.RoleId.Value))
            && stage.Status == ApprovalStatus.Pending && stage.ActivatedAt.HasValue)),
        division.ProductionOrders));

    internal IQueryable<Payment> Payments => departmentScope.Apply(PaymentApprovalQueue.Query(context, userId, roleIds)
            // A recorder the stage names decides their own payment. Nobody else sees it for them.
            .Where(payment => !departmentScope.IsDelegated || payment.RecordedById != userId),
        x => x.RecordedBy.DepartmentId);

    /// <summary>Rechecks the active stage and record scope for an assigned submitter before approval.</summary>
    internal IQueryable<Guid> SubmittedProductionOrWarehouseApprovals(string modelType) => modelType switch
    {
        nameof(StockDiscrepancy) => StockDiscrepancies.Select(item => item.Id),
        nameof(ProductionExtraPacking) => ProductionExtraPackings.Select(item => item.Id),
        nameof(FinishedGoodsTransferNote) => FinishedGoodsTransferNotes.Select(item => item.Id),
        nameof(AllocateProductionOrder) => AllocateProductionOrders.Select(item => item.Id),
        nameof(ProductionOrder) => ProductionOrders.Select(item => item.Id),
        _ => null,
    };

    internal IEnumerable<IQueryable<PendingApprovalKey>> Keys()
    {
        yield return StockDiscrepancies.Select(item => new PendingApprovalKey(nameof(StockDiscrepancy), item.Id));
        yield return ShipmentDiscrepancies.Select(item => new PendingApprovalKey(nameof(ShipmentDiscrepancy), item.Id));
        yield return StockRequisitionIssues.Select(item => new PendingApprovalKey(nameof(StockRequisitionIssue), item.Id));
        yield return PurchaseOrders.Select(item => new PendingApprovalKey(nameof(PurchaseOrder), item.Id));
        yield return Requisitions.Select(item => new PendingApprovalKey(item.RequisitionType == RequisitionType.Stock ? "StockRequisition"
                : item.RequisitionType == RequisitionType.Trial ? "TrialRequisition" : "PurchaseRequisition", item.Id));
        yield return BillingSheets.Select(item => new PendingApprovalKey(nameof(BillingSheet), item.Id));
        yield return OvertimeRequests.Select(item => new PendingApprovalKey(nameof(OvertimeRequest), item.Id));
        yield return LeaveRequests.Select(item => new PendingApprovalKey(nameof(LeaveRequest), item.Id));
        yield return PayrollRuns.Select(item => new PendingApprovalKey(nameof(PayrollRun), item.Id));
        yield return PerformanceReviews.Select(item => new PendingApprovalKey(nameof(PerformanceReview), item.Id));
        yield return Responses.Select(item => new PendingApprovalKey(nameof(Response), item.Id));
        yield return ProformaInvoices.Select(item => new PendingApprovalKey(nameof(ProformaInvoice), item.Id));
        yield return ShipmentDocuments.Select(item => new PendingApprovalKey(nameof(ShipmentDocument), item.Id));
        yield return JobRequests.Select(item => new PendingApprovalKey(nameof(JobRequest), item.Id));
        yield return ProductionExtraPackings.Select(item => new PendingApprovalKey(nameof(ProductionExtraPacking), item.Id));
        yield return FinishedGoodsTransferNotes.Select(item => new PendingApprovalKey(nameof(FinishedGoodsTransferNote), item.Id));
        yield return StockAdjustments.Select(item => new PendingApprovalKey(nameof(StockAdjustment), item.Id));
        yield return AllocateProductionOrders.Select(item => new PendingApprovalKey(nameof(AllocateProductionOrder), item.Id));
        yield return CustomerQuotations.Select(item => new PendingApprovalKey(nameof(CustomerQuotation), item.Id));
        yield return SupplierPricingAgreements.Select(item => new PendingApprovalKey(nameof(SupplierPricingAgreement), item.Id));
        yield return CostingPriceLists.Select(item => new PendingApprovalKey(CostingPriceListApprovalHandler.ModelType, item.Id));
        yield return ApprovedVendorLists.Select(item => new PendingApprovalKey(ApprovedVendorListApprovalHandler.ModelType, item.Id));
        yield return StpRevisions.Select(item => new PendingApprovalKey(StpRevisionApprovalHandler.ModelType, item.Id));
        yield return RndProjects.Select(item => new PendingApprovalKey(nameof(RndProject), item.Id));
        yield return RndFormulations.Select(item => new PendingApprovalKey(nameof(RndFormulation), item.Id));
        yield return StaffRequisitions.Select(item => new PendingApprovalKey(nameof(StaffRequisition), item.Id));
        yield return ProductionOrders.Select(item => new PendingApprovalKey(nameof(ProductionOrder), item.Id));
        yield return Payments.Select(item => new PendingApprovalKey(nameof(Payment), item.Id));
    }
}
