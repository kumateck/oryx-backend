using System.Linq.Expressions;
using APP.Services.Approvals;
using DOMAIN.Entities.ApprovedVendorLists;
using DOMAIN.Entities.Costing;
using DOMAIN.Entities.StpRevisions;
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
    ApprovalDepartmentScope scope = null, FinishedGoodsDivision finishedGoods = null, List<Guid> sharedRoleIds = null)
{
    private readonly ApprovalDepartmentScope departmentScope = scope ?? new ApprovalDepartmentScope();
    private readonly FinishedGoodsDivision division = finishedGoods ?? FinishedGoodsDivision.None;

    private readonly List<Guid> shared = sharedRoleIds ?? [];
    private Guid? Home => departmentScope.DepartmentId;

    internal static async Task<PendingApprovalQueries> For(ApplicationDbContext context, Guid userId, List<Guid> roleIds, Guid? viewerId = null)
    {
        var scope = await ApprovalDepartmentScope.For(context, userId, viewerId);
        var roles = await ApprovalRoles.Load(context, userId, roleIds, scope.IsDelegated);
        return new(context, userId, roles.Current, scope, await FinishedGoodsDivision.For(context, scope.Division), roles.Shared);
    }

    // Keep the assignment and scope check on the same open stage. An inactive or earlier
    // role assignment must never widen a personal assignment on the same document.
    private IQueryable<T> Assigned<T, TStage>(IQueryable<T> source, Expression<Func<T, IEnumerable<TStage>>> stages,
        Expression<Func<T, bool>> local, bool byDivision = false) where TStage : ResponsibleApprovalStage
    {
        var denied = byDivision ? departmentScope.DivisionDenied : departmentScope.Denied;
        var unrestricted = byDivision ? departmentScope.Division is null : Home is null;
        Expression<Func<IEnumerable<TStage>, bool, bool>> matches = (rows, inScope) => rows.Any(stage =>
            stage.Status == ApprovalStatus.Pending && stage.ActivatedAt.HasValue &&
            ((inScope && (stage.UserId == userId || (stage.RoleId.HasValue && roleIds.Contains(stage.RoleId.Value))))
             || (stage.UserId == null && stage.RoleId.HasValue && shared.Contains(stage.RoleId.Value))));

        // Inline both selectors so EF translates this to one EXISTS in lists and counts.
        var item = stages.Parameters[0];
        var scope = denied || unrestricted ? Expression.Constant(!denied)
            : new ApprovalDepartmentScope.Replace(local.Parameters[0], item).Visit(local.Body);
        var body = new ApprovalDepartmentScope.Replace(matches.Parameters[0], stages.Body).Visit(matches.Body);
        body = new ApprovalDepartmentScope.Replace(matches.Parameters[1], scope).Visit(body);
        return source.Where(Expression.Lambda<Func<T, bool>>(body, item));
    }

    internal IQueryable<StockDiscrepancy> StockDiscrepancies => departmentScope.NotOwn(Assigned(
        context.StockDiscrepancies.Where(item => !item.Approved && !item.Rejected), x => x.Approvals,
        x => x.ShelfMaterialBatch.WarehouseLocationShelf.WarehouseLocationRack.WarehouseLocation.Warehouse.DepartmentId == Home));

    internal IQueryable<StockRequisitionIssue> StockRequisitionIssues => departmentScope.NotOwn(Assigned(
        context.StockRequisitionIssues.Where(item => !item.Approved && !item.Rejected), x => x.Approvals,
        x => x.Requisition.DepartmentId == Home));

    internal IQueryable<ShipmentDiscrepancy> ShipmentDiscrepancies => departmentScope.NotOwn(Assigned(
        context.ShipmentDiscrepancies.Where(item => !item.Approved && !item.Rejected), x => x.Approvals,
        x => x.CreatedBy.DepartmentId == Home));

    internal IQueryable<PurchaseOrder> PurchaseOrders => departmentScope.NotOwn(Assigned(
        context.PurchaseOrders, x => x.Approvals, x => (x.DepartmentId ?? x.CreatedBy.DepartmentId) == Home));

    internal IQueryable<Requisition> Requisitions => departmentScope.NotOwn(Assigned(
        context.Requisitions.Where(r => r.RequisitionType != RequisitionType.Stock ||
            APP.Services.Production.StockRequisitionState.Active(context).Any(active => active.Id == r.Id)),
        x => x.Approvals, x => x.DepartmentId == Home), r => r.RequisitionType == RequisitionType.Stock);

    internal IQueryable<BillingSheet> BillingSheets => departmentScope.NotOwn(Assigned(
        context.BillingSheets, x => x.Approvals, x => x.CreatedBy.DepartmentId == Home));

    internal IQueryable<OvertimeRequest> OvertimeRequests => departmentScope.NotOwn(Assigned(
        context.OvertimeRequests, x => x.Approvals, x => x.DepartmentId == Home));

    internal IQueryable<LeaveRequest> LeaveRequests => departmentScope.NotOwn(Assigned(
        context.LeaveRequests, x => x.Approvals, x => x.Employee.DepartmentId == Home));

    internal IQueryable<PayrollRun> PayrollRuns => Assigned(
        context.PayrollRuns.Where(x => x.Status == PayrollRunStatus.PendingApproval),
        x => x.Approvals, x => x.CreatedBy.DepartmentId == Home);

    // Whoever wrote the review may sign it when named, but never the person it is about.
    internal IQueryable<PerformanceReview> PerformanceReviews => departmentScope.NotOwn(Assigned(
        context.PerformanceReviews.Where(review => review.Employee.UserId != userId), x => x.Approvals,
        x => x.Employee.DepartmentId == Home));

    internal IQueryable<Response> Responses => departmentScope.NotOwn(Assigned(
        context.Responses.Where(x => !x.Approved && !x.Rejected && x.CoaReturnKind == null),
        x => x.Approvals.Where(stage => stage.ApprovalRound == x.Approvals.Max(item => item.ApprovalRound)),
        x => x.CreatedBy.DepartmentId == Home));

    internal IQueryable<ProformaInvoice> ProformaInvoices => departmentScope.NotOwn(Assigned(
        context.ProformaInvoices, x => x.Approvals, x => division.ProformaInvoices.Contains(x.Id), byDivision: true));

    internal IQueryable<ShipmentDocument> ShipmentDocuments => departmentScope.NotOwn(Assigned(
        context.ShipmentDocuments, x => x.Approvals, x => x.CreatedBy.DepartmentId == Home));

    internal IQueryable<JobRequest> JobRequests => departmentScope.NotOwn(Assigned(
        context.JobRequests, x => x.Approvals, x => x.DepartmentId == Home));

    internal IQueryable<ProductionExtraPacking> ProductionExtraPackings => departmentScope.NotOwn(Assigned(
        context.ProductionExtraPackings, x => x.Approvals, x => x.ProductionScheduleProduct.ProductionSchedule.DepartmentId == Home));

    internal IQueryable<FinishedGoodsTransferNote> FinishedGoodsTransferNotes => departmentScope.NotOwn(Assigned(
        context.FinishedGoodsTransferNotes, x => x.Approvals, x => division.TransferNotes.Contains(x.Id), byDivision: true));

    internal IQueryable<StockAdjustment> StockAdjustments
    {
        get
        {
            var pending = departmentScope.NotOwn(context.StockAdjustments)
                .Where(x => !x.Approved && !x.Approvals.Any(stage => stage.Status == ApprovalStatus.Rejected));
            // Material counts follow every shelf. Finished goods follow the division of every counted note.
            var home = Home;
            var products = division.StockAdjustments;
            var finishedGoods = !departmentScope.DivisionDenied && departmentScope.Division is not null;
            var lines = context.StockAdjustmentLines.IgnoreQueryFilters().IgnoreAutoIncludes()
                .Where(line => line.DeletedAt == null);
            return Assigned(pending, x => x.Approvals, item => item.TargetType == StockAdjustmentTarget.Product
                ? finishedGoods && products.Contains(item.Id)
                : home != null && (!item.DepartmentId.HasValue || item.DepartmentId == home) && (item.TargetType == StockAdjustmentTarget.Item
                    ? (item.DepartmentId ?? item.CreatedBy.DepartmentId) == home
                    : lines.Any(line => line.StockAdjustmentId == item.Id)
                      && !lines.Any(line => line.StockAdjustmentId == item.Id
                          && line.ShelfMaterialBatch.WarehouseLocationShelf.WarehouseLocationRack.WarehouseLocation.Warehouse.DepartmentId != home)),
                byDivision: departmentScope.Denied && finishedGoods);
        }
    }

    internal IQueryable<AllocateProductionOrder> AllocateProductionOrders => departmentScope.NotOwn(Assigned(
        context.AllocateProductionOrders, x => x.Approvals, x => division.Allocations.Contains(x.Id), byDivision: true));

    internal IQueryable<CustomerQuotation> CustomerQuotations => departmentScope.NotOwn(Assigned(
        context.CustomerQuotations.Where(x => x.Status == CustomerQuotationStatus.Sent), x => x.Approvals,
        x => division.CustomerQuotations.Contains(x.Id), byDivision: true));

    internal IQueryable<SupplierPricingAgreement> SupplierPricingAgreements => departmentScope.NotOwn(Assigned(
        context.SupplierPricingAgreements.Where(x => x.Status == SupplierPricingAgreementStatus.Pending),
        x => x.Approvals, x => x.CreatedBy.DepartmentId == Home));

    // Finance prices belong to a division, not to the department of whoever typed them, so every assigned approver sees them.
    internal IQueryable<DOMAIN.Entities.Costing.CostingPriceList> CostingPriceLists => departmentScope.NotOwn(context.CostingPriceLists.Where(list =>
        list.Status == DOMAIN.Entities.Costing.CostingPriceListStatus.Pending && list.Approvals.Any(stage => stage.ActivatedAt.HasValue
            && stage.Status == ApprovalStatus.Pending && (stage.UserId == userId || stage.RoleId.HasValue && roleIds.Contains(stage.RoleId.Value)))));

    internal IQueryable<ApprovedVendorList> ApprovedVendorLists => departmentScope.NotOwn(Assigned(
        context.ApprovedVendorLists.Where(x => x.Status == ApprovedVendorListStatus.Pending),
        x => x.Approvals, x => x.CreatedBy.DepartmentId == Home));

    internal IQueryable<StpRevision> StpRevisions => departmentScope.NotOwn(Assigned(
        context.StpRevisions.Where(x => x.Status == StpRevisionStatus.Pending),
        x => x.Approvals, x => x.CreatedBy.DepartmentId == Home));

    internal IQueryable<RndProject> RndProjects => departmentScope.NotOwn(Assigned(
        context.RndProjects, x => x.Approvals, x => x.DepartmentId == Home));

    internal IQueryable<RndFormulation> RndFormulations => departmentScope.NotOwn(Assigned(
        context.RndFormulations.Where(x => x.Status == RndFormulationStatus.InReview),
        x => x.Approvals, x => x.RndProject.DepartmentId == Home));

    internal IQueryable<StaffRequisition> StaffRequisitions => departmentScope.NotOwn(Assigned(
        context.StaffRequisitions, x => x.Approvals, x => x.DepartmentId == Home));

    internal IQueryable<ProductionOrder> ProductionOrders => departmentScope.NotOwn(Assigned(
        context.ProductionOrders, x => x.Approvals, x => division.ProductionOrders.Contains(x.Id), byDivision: true));

    // A recorder the stage names decides their own payment. Nobody else sees it for them.
    internal IQueryable<Payment> Payments => Assigned(
        context.Payments.Where(x => x.Status == PaymentStatus.Pending && (!departmentScope.IsDelegated || x.RecordedById != userId)),
        x => x.Approvals, x => x.RecordedBy.DepartmentId == Home);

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

    /// <summary>
    /// A document can have a required personal stage and an optional shared stage open together.
    /// Check the ordinary scope before giving the personal or production stage priority.
    /// </summary>
    internal static async Task<TStage> CurrentStage<TStage>(ApplicationDbContext context, BaseEntity document,
        IEnumerable<TStage> stages, Guid userId, List<Guid> requested, Guid? viewerId = null) where TStage : ResponsibleApprovalStage
    {
        var scope = await ApprovalDepartmentScope.For(context, userId, viewerId);
        var roles = await ApprovalRoles.Load(context, userId, requested, scope.IsDelegated);
        var open = ApprovalSteps.Open(stages, userId, roles.Current);
        if (open.Count == 0) return null;
        if (roles.AcrossDepartments(open[0]) || (scope.DepartmentId is null && !scope.Denied)) return open[0];

        var local = new PendingApprovalQueries(context, userId, roles.Current, scope,
            await FinishedGoodsDivision.For(context, scope.Division));
        var ids = document is Requisition ? local.Requisitions.Select(item => item.Id)
            : local.Queues().First(queue => queue.Type == document.GetType()).Ids;
        return await ids.AnyAsync(id => id == document.Id) ? open[0] : open.FirstOrDefault(roles.AcrossDepartments);
    }

    internal IEnumerable<IQueryable<PendingApprovalKey>> Keys()
    {
        yield return Requisitions.Select(item => new PendingApprovalKey(item.RequisitionType == RequisitionType.Stock ? "StockRequisition"
                : item.RequisitionType == RequisitionType.Trial ? "TrialRequisition" : "PurchaseRequisition", item.Id));
        foreach (var (_, name, ids) in Queues())
            yield return ids.Select(id => new PendingApprovalKey(name, id));
    }

    private IEnumerable<(Type Type, string Name, IQueryable<Guid> Ids)> Queues()
    {
        static (Type, string, IQueryable<Guid>) Queue<T>(IQueryable<T> query, string name = null) where T : BaseEntity =>
            (typeof(T), name ?? typeof(T).Name, query.Select(item => item.Id));

        yield return Queue(StockDiscrepancies);
        yield return Queue(ShipmentDiscrepancies);
        yield return Queue(StockRequisitionIssues);
        yield return Queue(PurchaseOrders);
        yield return Queue(BillingSheets);
        yield return Queue(OvertimeRequests);
        yield return Queue(LeaveRequests);
        yield return Queue(PayrollRuns);
        yield return Queue(PerformanceReviews);
        yield return Queue(Responses);
        yield return Queue(ProformaInvoices);
        yield return Queue(ShipmentDocuments);
        yield return Queue(JobRequests);
        yield return Queue(ProductionExtraPackings);
        yield return Queue(FinishedGoodsTransferNotes);
        yield return Queue(StockAdjustments);
        yield return Queue(AllocateProductionOrders);
        yield return Queue(CustomerQuotations);
        yield return Queue(SupplierPricingAgreements);
        yield return Queue(CostingPriceLists, CostingPriceListApprovalHandler.ModelType);
        yield return Queue(ApprovedVendorLists, ApprovedVendorListApprovalHandler.ModelType);
        yield return Queue(StpRevisions, StpRevisionApprovalHandler.ModelType);
        yield return Queue(RndProjects);
        yield return Queue(RndFormulations);
        yield return Queue(StaffRequisitions);
        yield return Queue(ProductionOrders);
        yield return Queue(Payments);
    }
}
