using DOMAIN.Entities.ProductionSchedules.Packing;
using DOMAIN.Entities.Materials.Batch;
using APP.Repository;
using APP.Services.Authorization;
using APP.Services.Ehs;
using APP.Services.Shifts;
using APP.Services.Stores;
using APP.Utils;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Ehs;
using DOMAIN.Entities.Items;
using DOMAIN.Entities.JobRequests;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Materials.StockMigrations;
using DOMAIN.Entities.Products.Production;
using DOMAIN.Entities.ProductionSchedules.StockTransfers;
using DOMAIN.Entities.ShiftRosters;
using DOMAIN.Entities.ShiftSchedules;
using DOMAIN.Entities.ShiftSwaps;
using DOMAIN.Entities.StaffCases;
using DOMAIN.Entities.StepSigning;
using DOMAIN.Entities.StockEntries;
using DOMAIN.Entities.Warehouses;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;

namespace APP.Services.Approvals;

/// <summary>A document of one of these types while it waits for a decision.</summary>
internal sealed class DirectDocument
{
    public Guid Id { get; init; }
    public Guid? ParentId { get; init; }
    public string Code { get; init; }
    /// <summary>Whose it is, for the production department rule.</summary>
    public Guid? DepartmentId { get; init; }
    /// <summary>People who asked for it or prepared it.</summary>
    public List<Guid?> RaisedBy { get; init; } = [];
    public Guid? RequestedById { get; init; }
    public DateTime RaisedAt { get; init; }
    /// <summary>The material kind or store, where the permission depends on it.</summary>
    public int Variant { get; init; }
}

/// <param name="Name">The document type, as in <c>Approval.ItemType</c>.</param>
/// <param name="Waiting">The documents waiting for a decision, or only the one asked for.</param>
/// <param name="Approve">The keys needed to approve, all of them.</param>
/// <param name="Reject">The keys needed to reject, all of them.</param>
internal sealed record DirectType(string Name, string Label, Func<ApplicationDbContext, Guid?, IQueryable<DirectDocument>> Waiting,
    Func<int, string[]> Approve, Func<int, string[]> Reject)
{
    /// <summary>Every value the variant can have.</summary>
    public int[] Variants { get; init; } = [0];
    /// <summary>False when one named person decides, so a workflow has no meaning.</summary>
    public bool Staged { get; init; } = true;
    /// <summary>The document has no submit step: pressing approve hands it in, and with no workflow that is enough.</summary>
    public bool HandedInByApproving { get; init; }
    /// <summary>True when nothing else tells the requester about a rejection.</summary>
    public bool TellsRequester { get; init; }
    /// <summary>
    /// The document belongs to no one department, so a production approver's own-department limit does not hide it.
    /// Who decides is still set by the keys and the workflow stages.
    /// </summary>
    public bool SpansDepartments { get; init; }
    /// <summary>Always waits for a person: with no workflow in Settings the system does not approve it, and anybody else with the key decides.</summary>
    public bool NeverAutomatic { get; init; }
    /// <summary>
    /// Only somebody who may see the record behind it may decide it, whatever their role or whoever they decide for. Then
    /// <see cref="Reach"/> says who sees it, and no department or shared role widens or narrows that.
    /// </summary>
    public bool Private { get; init; }
    /// <summary>A narrower limit the document already had on who may decide.</summary>
    public Func<ApplicationDbContext, Guid, HashSet<string>, Task<Func<DirectDocument, bool>>> Reach { get; init; }
}

/// <summary>
/// Documents whose own page makes the decision and checks it: a roster's conflicts, the stock behind a transfer. What they share
/// is in <see cref="DirectApprovals"/>. To add one, add it here, call <c>DirectApprovals.Automatic</c> when it is submitted and
/// <c>DirectApprovals.Decide</c> just before its change, and give it a row in docs/approvals.md.
/// </summary>
internal static class DirectApprovalTypes
{
    internal const string Roster = nameof(ShiftSchedule);
    internal const string ShiftSwap = nameof(ShiftSwapRequest);
    internal const string PackingYield = nameof(PackingDeviation);
    internal const string StepExceptions = nameof(StepException);
    internal const string EhsIncident = "EhsIncidentClosure";
    internal const string EhsObservation = "EhsObservationClosure";
    internal const string EhsInspection = "EhsInspectionClosure";
    internal const string EhsAudit = "EhsAuditClosure";
    internal const string RawDisposal = "RawMaterialDisposal";
    internal const string PackagingDisposal = "PackagingMaterialDisposal";
    internal const string BmrChange = nameof(IssuedBmrRevision);
    internal const string Transfer = nameof(StockTransferSource);
    internal const string BatchSwap = nameof(SwapRequest);
    internal const string StoreReceipt = nameof(StockEntry);
    internal const string OpeningBalances = nameof(StockMigration);
    internal const string ServiceInvoice = nameof(ServiceProformaInvoice);
    internal const string StaffCases = nameof(StaffCase);
    internal const string FinishedJob = nameof(JobExecution);
    internal const string FinishedJobOrder = nameof(JobOrderExecution);
    internal const string CustomerOrder = APP.Services.CommercialTransactions.CommercialTransactionService.ModelType;
    internal const string CreditNotes = APP.Services.Costing.CreditNoteService.ModelType;
    internal const string FinishedGoodsBatchSwap = APP.Services.Shipping.ShippingService.SubstitutionModelType;

    internal static readonly IReadOnlyList<DirectType> All =
    [
        Same(Roster, "Shift roster", [PermissionKeys.CanApproveShiftRoster], (context, id) =>
        {
            var today = DateTime.UtcNow.Date;
            return context.ShiftSchedules.Where(item => (id == null || item.Id == id) && item.RosterStatus == RosterStatus.Submitted
                    && item.ScheduleStatus != ScheduleStatus.Cancelled && item.EndDate >= today)
                .Select(item => new DirectDocument
                {
                    Id = item.Id, Code = item.ScheduleName, DepartmentId = item.DepartmentId,
                    RaisedBy = context.ShiftRosterEvents.Where(step => step.ShiftScheduleId == item.Id
                        && (step.Kind == RosterEventKind.Planned || step.Kind == RosterEventKind.Submitted)).Select(step => step.CreatedById).ToList(),
                    RequestedById = context.ShiftRosterEvents.Where(step => step.ShiftScheduleId == item.Id && step.Kind == RosterEventKind.Submitted)
                        .OrderByDescending(step => step.CreatedAt).Select(step => step.CreatedById).FirstOrDefault(),
                    RaisedAt = context.ShiftRosterEvents.Where(step => step.ShiftScheduleId == item.Id && step.Kind == RosterEventKind.Submitted)
                        .Max(step => (DateTime?)step.CreatedAt) ?? item.CreatedAt,
                });
        }) with { Reach = Planner },
        Same(ShiftSwap, "Shift swap", [PermissionKeys.CanApproveShiftSwap], (context, id) =>
            context.ShiftSwapRequests.Where(item => (id == null || item.Id == id) && item.Status == ShiftSwapStatus.AwaitingApproval)
                .Select(item => new DirectDocument
                {
                    Id = item.Id, Code = item.Requester.FirstName + " " + item.Requester.LastName + " with " + item.Colleague.FirstName + " " + item.Colleague.LastName,
                    DepartmentId = item.ShiftSchedule.DepartmentId, RaisedBy = new List<Guid?> { item.Requester.UserId, item.Colleague.UserId },
                    RequestedById = item.Requester.UserId, RaisedAt = item.CreatedAt,
                })) with { Reach = Planner },
        new(PackingYield, "Packing yield deviation", (context, id) =>
            context.PackingDeviations.Where(item => (id == null || item.Id == id) && item.Status == ApprovalStatus.Pending)
                .Select(item => new DirectDocument
                {
                    Id = item.Id, Code = item.ProductName + " · batch " + item.BatchNumber,
                    DepartmentId = item.DepartmentId, RaisedBy = new List<Guid?> { item.RequestedById },
                    RequestedById = item.RequestedById, RaisedAt = item.RequestedAt,
                }),
            _ => [PermissionKeys.CanViewQaPackingDeviations, PermissionKeys.CanApproveQaPackingDeviation],
            _ => [PermissionKeys.CanViewQaPackingDeviations, PermissionKeys.CanRejectQaPackingDeviation])
            { TellsRequester = true, NeverAutomatic = true },
        EhsClosure(EhsReportKind.Incident, "Incident closure", PermissionKeys.CanCloseIncident),
        EhsClosure(EhsReportKind.Observation, "Observation closure", PermissionKeys.CanCloseObservation),
        EhsClosure(EhsInspectionKind.Inspection, "Inspection closure"),
        EhsClosure(EhsInspectionKind.Audit, "Audit closure"),
        Same(StepExceptions, "Batch step exception", [PermissionKeys.CanApproveStepException], (context, id) =>
            context.StepExceptions.IgnoreQueryFilters().Where(item => item.DeletedAt == null && (id == null || item.Id == id) && item.Status == StepExceptionStatus.Waiting)
                .Select(item => new DirectDocument
                {
                    Id = item.Id, Code = item.ProductionActivityStep.Operation.Name + " · batch " + item.ProductionActivityStep.ProductionActivity.ProductionScheduleProduct.BatchNumber,
                    DepartmentId = item.ProductionActivityStep.ProductionActivity.ProductionScheduleProduct.Product.DepartmentId,
                    RaisedBy = new List<Guid?> { item.UserId }, RequestedById = item.UserId, RaisedAt = item.CreatedAt,
                })),
        Disposal(RawDisposal, "Raw material disposal", MaterialKind.Raw),
        Disposal(PackagingDisposal, "Packaging material disposal", MaterialKind.Package),
        Same(BmrChange, "Issued BMR change", [PermissionKeys.CanViewIssuedBmrRecords, PermissionKeys.CanApproveIssuedBmrRevision], (context, id) =>
            context.IssuedBmrRevisions.IgnoreQueryFilters().Where(item => (id == null || item.Id == id) && item.Status == IssuedBmrRevisionStatus.Pending
                    && item.BatchManufacturingRecord.DeletedAt == null)
                .Select(item => new DirectDocument
                {
                    Id = item.Id, ParentId = item.BatchManufacturingRecordId, Code = "Batch " + item.BatchNumber,
                    DepartmentId = item.BatchManufacturingRecord.ProductionScheduleProduct.Product.DepartmentId,
                    RaisedBy = new List<Guid?> { item.RequestedById }, RequestedById = item.RequestedById, RaisedAt = item.RequestedAt,
                })) with { TellsRequester = true },
        new(Transfer, "Stock transfer", (context, id) =>
            context.StockTransferSources.Where(item => (id == null || item.Id == id) && item.Status == StockTransferStatus.InProgress && item.IssuedAt == null)
                .Select(item => new DirectDocument
                {
                    Id = item.Id, Code = item.StockTransfer.Code, DepartmentId = item.FromDepartmentId,
                    RaisedBy = new List<Guid?> { item.StockTransfer.CreatedById }, RequestedById = item.StockTransfer.CreatedById, RaisedAt = item.CreatedAt,
                }),
            _ => [PermissionKeys.CanApproveIncomingStockTransferRequest], _ => [PermissionKeys.CanRejectIncomingStockTransferRequest])
            { TellsRequester = true, Reach = OwnDepartment },
        new(BatchSwap, "Warehouse batch swap", (context, id) =>
            context.SwapRequests.IgnoreQueryFilters().Where(item => item.DeletedAt == null && (id == null || item.Id == id) && item.Status == SwapRequestStatus.Pending)
                .Select(item => new DirectDocument
                {
                    Id = item.Id, Code = item.FirstWarehouse.Name + " with " + item.SecondWarehouse.Name, DepartmentId = item.SecondWarehouse.DepartmentId,
                    RaisedBy = new List<Guid?> { item.CreatedById }, RequestedById = item.CreatedById, RaisedAt = item.CreatedAt,
                    Variant = item.FirstSwapShelfMaterialBatches.Any(line => line.MaterialBatch.Material.Kind == MaterialKind.Package) ? 1 : 0,
                }), IssueKey, IssueKey) { Variants = [0, 1], TellsRequester = true },
        new(StoreReceipt, "Store receipt", (context, id) =>
            context.StockEntries.Where(item => (id == null || item.Id == id) && item.Status == ApprovalStatus.Pending && item.CreatedById != null)
                .Select(item => new DirectDocument
                {
                    Id = item.Id, Code = item.Item.Name, DepartmentId = item.CreatedBy.DepartmentId, Variant = (int)item.Item.Store,
                    RaisedBy = new List<Guid?> { item.CreatedById }, RequestedById = item.CreatedById, RaisedAt = item.CreatedAt,
                }),
            store => ReceiptKeys(store, "Approve"), store => ReceiptKeys(store, "Reject"))
            { Variants = [.. StoreWorkflowAccess.Stores.Select(store => (int)store)], TellsRequester = true },
        Same(OpeningBalances, "Opening balances", [PermissionKeys.CanApproveOpeningBalances], (context, id) =>
            context.StockMigrations.Where(item => (id == null || item.Id == id) && item.Status == StockMigrationStatus.Draft
                    // A sheet with rows still to fix is not ready for anybody.
                    && item.Lines.Any(line => line.Status == StockMigrationLineStatus.Ok || line.Status == StockMigrationLineStatus.Warning)
                    && item.Lines.All(line => line.Status != StockMigrationLineStatus.Blocked))
                .Select(item => new DirectDocument
                {
                    Id = item.Id, Code = item.FileName, DepartmentId = item.DepartmentId, RaisedBy = new List<Guid?> { item.CreatedById },
                    RequestedById = item.CreatedById, RaisedAt = item.CreatedAt,
                })) with { Reach = OwnDepartmentOrNone, HandedInByApproving = true },
        Same(ServiceInvoice, "Service provider's proforma invoice", [ServiceKeys.ViewPurchaseOrders, ServiceKeys.ApproveProformaInvoice], (context, id) =>
            context.ServiceProformaInvoices.Where(item => (id == null || item.Id == id) && item.Status == ServiceProformaInvoiceStatus.ResponseReceived)
                .Select(item => new DirectDocument
                {
                    Id = item.Id, ParentId = item.JobOrderId, Code = item.InvoiceNumber ?? item.JobOrder.Code, DepartmentId = item.RequestedBy.DepartmentId,
                    RaisedBy = new List<Guid?> { item.RequestedById }, RequestedById = item.RequestedById, RaisedAt = item.ResponseReceivedDate ?? item.CreatedAt,
                })),
        // One approval of a commercial transaction's PFI, invoice and packing lists, before the customer sees them. It spans departments, so none limits it.
        new(CustomerOrder, "Customer order (PFI, invoice and packing lists)", (context, id) =>
            context.CommercialTransactions.Where(item => (id == null || item.Id == id) && item.Status == DOMAIN.Entities.CommercialTransactions.CommercialTransactionStatus.AwaitingApproval)
                .Select(item => new DirectDocument
                {
                    Id = item.Id, Code = item.Code + " · " + item.Customer.Name,
                    RaisedBy = new List<Guid?> { item.CustomerPoReconciledById ?? item.InvoiceGeneratedById }, RequestedById = item.CustomerPoReconciledById ?? item.InvoiceGeneratedById,
                    RaisedAt = item.CustomerPoReconciledAt ?? item.InvoiceGeneratedAt ?? item.CreatedAt,
                }),
            _ => [PermissionKeys.CanApproveCommercialTransaction], _ => [PermissionKeys.CanRejectCommercialTransaction])
            { TellsRequester = true, SpansDepartments = true },
        // A customer's returns can come from several departments, so none limits it.
        new(CreditNotes, "Credit note", (context, id) =>
            context.CreditNotes.Where(item => (id == null || item.Id == id) && item.Status == DOMAIN.Entities.Costing.CreditNoteStatus.AwaitingApproval)
                .Select(item => new DirectDocument
                {
                    Id = item.Id, Code = item.CustomerName + " · waybill " + item.WaybillNumbers,
                    RaisedBy = new List<Guid?> { item.CreatedById }, RequestedById = item.CreatedById, RaisedAt = item.CreatedAt,
                }),
            _ => [PermissionKeys.CanApproveCreditNote], _ => [PermissionKeys.CanRejectCreditNote])
            { TellsRequester = true, SpansDepartments = true },
        // A finished goods batch substitution on a packing list. The store serves every department, so none limits it.
        new(FinishedGoodsBatchSwap, "Batch substitution", (context, id) =>
            context.BatchSubstitutions.Where(item => (id == null || item.Id == id) && item.Status == DOMAIN.Entities.Shipping.BatchSubstitutionStatus.Pending)
                .Select(item => new DirectDocument
                {
                    Id = item.Id, ParentId = item.AllocateProductionOrderId, Code = item.Code + " · " + item.AllocateProductionOrder.Code,
                    RaisedBy = new List<Guid?> { item.CreatedById }, RequestedById = item.CreatedById, RaisedAt = item.CreatedAt,
                }),
            _ => [PermissionKeys.CanApproveBatchSubstitution], _ => [PermissionKeys.CanRejectBatchSubstitution])
            { TellsRequester = true },
        // The outcome is chosen at the hearing, so there are no stages. The person the case is about never sees it, and an appeal is
        // answered by somebody who did not make the decision.
        Same(StaffCases, "Staff case", [PermissionKeys.CanViewStaffCases, PermissionKeys.CanDecideStaffCase], (context, id) =>
            context.StaffCases.IgnoreQueryFilters().Where(item => item.DeletedAt == null && (id == null || item.Id == id)
                    && (item.Status == StaffCaseStatus.Open || item.Status == StaffCaseStatus.HearingPlanned || item.Status == StaffCaseStatus.Appealed))
                .Select(item => new DirectDocument
                {
                    Id = item.Id, Code = item.Title, DepartmentId = item.Employee.DepartmentId,
                    RaisedBy = new List<Guid?> { item.Employee.UserId, item.Status == StaffCaseStatus.Appealed ? item.DecidedById : null },
                    RequestedById = item.CreatedById, RaisedAt = item.AppealedAt ?? item.CreatedAt,
                })) with { Staged = false },
        // The requester accepts the work they asked for, so these wait for that one person.
        Same(FinishedJob, "Finished job", [ServiceKeys.ViewJobRequests], (context, id) =>
            context.JobExecutions.Where(item => (id == null || item.Id == id) && item.Status == JobExecutionStatus.VerifiedBySupervisor)
                .Select(item => new DirectDocument
                {
                    Id = item.Id, ParentId = item.JobRequestId, Code = item.JobRequest.Code, DepartmentId = item.JobRequest.IssuedBy.DepartmentId,
                    RaisedBy = new List<Guid?> { item.VerifiedById }, RequestedById = item.JobRequest.IssuedById, RaisedAt = item.VerifiedAt ?? item.CreatedAt,
                })) with { Staged = false, Reach = Requester },
        Same(FinishedJobOrder, "Finished job order", [ServiceKeys.ViewJobRequests], (context, id) =>
            context.JobOrderExecutions.Where(item => (id == null || item.Id == id) && item.Status == JobOrderExecutionStatus.VerifiedBySupervisor)
                .Select(item => new DirectDocument
                {
                    Id = item.Id, ParentId = item.JobOrderId, Code = item.JobOrder.Code, DepartmentId = item.JobOrder.JobRequest.IssuedBy.DepartmentId,
                    RaisedBy = new List<Guid?> { item.VerifiedById }, RequestedById = item.JobOrder.JobRequest.IssuedById, RaisedAt = item.VerifiedAt ?? item.CreatedAt,
                })) with { Staged = false, Reach = Requester },
    ];

    internal static string DisposalType(MaterialKind kind) => kind == MaterialKind.Raw ? RawDisposal : PackagingDisposal;

    private static DirectType Same(string name, string label, string[] keys, Func<ApplicationDbContext, Guid?, IQueryable<DirectDocument>> waiting) =>
        new(name, label, waiting, _ => keys, _ => keys);

    internal static string EhsClosureType(EhsReportKind kind) => kind == EhsReportKind.Incident ? EhsIncident : EhsObservation;

    // The name is the number and site only: a title or reason may name somebody who was hurt.
    private static DirectType EhsClosure(EhsReportKind kind, string label, string key) =>
        Same(EhsClosureType(kind), label, [key], (context, id) =>
            // A site that was deleted later must not hide the record from the people who decide.
            context.EhsReports.IgnoreQueryFilters().Where(item => item.DeletedAt == null && (id == null || item.Id == id) && item.Kind == kind && item.Status == EhsReportStatus.AwaitingClosure)
                .Select(item => new DirectDocument
                {
                    Id = item.Id, Code = item.Number + " · " + item.Site.Name, RaisedBy = new List<Guid?> { item.ClosureRequestedById },
                    RequestedById = item.ClosureRequestedById, RaisedAt = item.ClosureRequestedAt ?? item.CreatedAt,
                })) with
        {
            NeverAutomatic = true, SpansDepartments = true, Private = true,
            Reach = async (context, userId, keys) =>
            {
                var seen = await (await new EhsAccess(context, userId, keys).Visible()).Where(item => item.Kind == kind && item.Status == EhsReportStatus.AwaitingClosure).Select(item => item.Id).ToListAsync();
                return document => seen.Contains(document.Id);
            },
        };

    internal static string EhsClosureType(EhsInspectionKind kind) => kind == EhsInspectionKind.Audit ? EhsAudit : EhsInspection;

    private static DirectType EhsClosure(EhsInspectionKind kind, string label) =>
        Same(EhsClosureType(kind), label, [EhsInspectionKeys.Of(kind).Close], (context, id) =>
            context.EhsInspections.IgnoreQueryFilters().Where(item => item.DeletedAt == null && (id == null || item.Id == id) && item.Kind == kind && item.Status == EhsInspectionStatus.AwaitingClosure)
                .Select(item => new DirectDocument
                {
                    Id = item.Id, Code = item.Number + " · " + string.Join(", ", item.Sites.Where(link => link.DeletedAt == null).OrderBy(link => link.Site.Name).Select(link => link.Site.Name)),
                    RaisedBy = new List<Guid?> { item.ClosureRequestedById }, RequestedById = item.ClosureRequestedById, RaisedAt = item.ClosureRequestedAt ?? item.CreatedAt,
                })) with
        {
            NeverAutomatic = true, SpansDepartments = true, Private = true,
            Reach = async (context, userId, keys) =>
            {
                var seen = await (await new EhsAccess(context, userId, keys).VisibleInspections(kind)).Where(item => item.Status == EhsInspectionStatus.AwaitingClosure).Select(item => item.Id).ToListAsync();
                return document => seen.Contains(document.Id);
            },
        };

    private static DirectType Disposal(string name, string label, MaterialKind kind) =>
        new(name, label, (context, id) => context.MaterialDisposals
                .Where(item => (id == null || item.Id == id) && item.Kind == kind && item.Status == MaterialDisposalStatus.Pending)
                .Select(item => new DirectDocument
                {
                    Id = item.Id, Code = item.MaterialName + " · batch " + item.BatchNumber, DepartmentId = item.DepartmentId,
                    RaisedBy = new List<Guid?> { item.RequestedById }, RequestedById = item.RequestedById, RaisedAt = item.RequestedAt,
                }),
            _ => [MaterialDisposalRepository.ViewPermission(kind), MaterialDisposalRepository.DecisionPermission(kind, MaterialDisposalStatus.Approved)],
            _ => [MaterialDisposalRepository.ViewPermission(kind), MaterialDisposalRepository.DecisionPermission(kind, MaterialDisposalStatus.Rejected)])
        {
            TellsRequester = true,
            Reach = async (context, userId, keys) => keys.Contains(PermissionKeys.CanViewExpiryAcrossDepartments)
                ? _ => true : await OwnDepartment(context, userId, keys),
        };

    private static string[] IssueKey(int kind) =>
        [kind == 0 ? PermissionKeys.CanIssueRawMaterialRequisitions : PermissionKeys.CanIssuePackagingMaterialRequisitions];

    private static string[] ReceiptKeys(int store, string action)
    {
        var name = (Store)store switch
        {
            Store.ItStore => "It", Store.GeneralStore => "General", Store.EquipmentStore => "Equipment", Store.ReagentStore => "Reagent",
            _ => throw new ArgumentOutOfRangeException(nameof(store)),
        };
        return [$"CanView{name}StoreReceivingArea", $"Can{action}{name}StoreReceivingAreaEntry"];
    }

    private static async Task<Func<DirectDocument, bool>> Planner(ApplicationDbContext context, Guid userId, HashSet<string> keys)
    {
        var planner = await ShiftPlanner.Load(context, userId);
        return document => document.DepartmentId is { } department && planner.Covers(department);
    }

    private static async Task<Func<DirectDocument, bool>> OwnDepartment(ApplicationDbContext context, Guid userId, HashSet<string> keys)
    {
        var own = await DepartmentOf(context, userId);
        return document => own is not null && document.DepartmentId == own;
    }

    private static async Task<Func<DirectDocument, bool>> OwnDepartmentOrNone(ApplicationDbContext context, Guid userId, HashSet<string> keys)
    {
        var own = await DepartmentOf(context, userId);
        return document => own is null || document.DepartmentId == own;
    }

    private static Task<Func<DirectDocument, bool>> Requester(ApplicationDbContext context, Guid userId, HashSet<string> keys) =>
        Task.FromResult<Func<DirectDocument, bool>>(document => document.RequestedById == userId);

    private static Task<Guid?> DepartmentOf(ApplicationDbContext context, Guid userId) =>
        context.Users.Where(user => user.Id == userId).Select(user => user.DepartmentId).FirstOrDefaultAsync();
}
