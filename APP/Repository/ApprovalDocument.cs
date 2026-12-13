using APP.Services.Approvals;
using APP.Services;
using APP.Services.Authorization;
using APP.Services.Leave;
using APP.Services.Production;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Customers;
using DOMAIN.Entities.JobRequests;
using DOMAIN.Entities.LeaveRequests;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.OvertimeRequests;
using DOMAIN.Entities.Payroll;
using DOMAIN.Entities.Performance;
using DOMAIN.Entities.Procurement.Suppliers;
using DOMAIN.Entities.ProductionOrders;
using DOMAIN.Entities.ProductionSchedules;
using DOMAIN.Entities.Products.Production;
using DOMAIN.Entities.ProformaInvoices;
using DOMAIN.Entities.PurchaseOrders;
using DOMAIN.Entities.Requisitions;
using DOMAIN.Entities.RndFormulations;
using DOMAIN.Entities.RndProjects;
using DOMAIN.Entities.RndTechnologyTransfers;
using DOMAIN.Entities.Shipments;
using DOMAIN.Entities.StaffRequisitions;
using DOMAIN.Entities.StockAdjustments;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

/// <summary>
/// What the shared approval step needs to know about one document: its stages, and what is particular to its type. A new
/// document type is one entry in <see cref="Load"/>; the order of stages, who may decide and the record of it are not its concern.
/// </summary>
internal sealed class ApprovalDocument
{
    public required IReadOnlyCollection<ResponsibleApprovalStage> Stages { get; init; }
    /// <summary>The record itself.</summary>
    public required BaseEntity Entity { get; init; }
    /// <summary>What the requester knows it by, for messages.</summary>
    public required string Name { get; init; }
    /// <summary>Who else raised it, besides the person who created the record. None of them may decide it.</summary>
    public Guid?[] RaisedBy { get; init; } = [];
    /// <summary>Whether the person who raised it may still reject it, to take it back.</summary>
    public bool RaiserMayReject { get; init; }
    /// <summary>What happens to the document when its last required stage is approved, or why it cannot be.</summary>
    public required Func<Task<Error>> Approved { get; init; }
    /// <summary>Whether the signature must be in the database before <see cref="Approved"/> runs.</summary>
    public bool SavedBeforeApproved { get; init; }
    /// <summary>What every decision changes on the document, approved or rejected.</summary>
    public Action Decided { get; init; }
    /// <summary>What happens to the document when a stage is rejected. Without it only the stage is rejected.</summary>
    public Func<Task> Rejected { get; init; }
    /// <summary>Why this person may not decide it now, beyond whose stage it is. Null when they may.</summary>
    public Func<Task<Error>> Refused { get; init; }
    /// <summary>Asked again once the decision is saved and before it is committed.</summary>
    public Func<Task<Error>> Recheck { get; init; }

    internal static async Task<Result<ApprovalDocument>> Load(ApplicationDbContext context, string type, Guid id, Guid userId, string comments, ApprovalStatus decision)
    {
        switch (type)
        {
            case "PurchaseRequisition" or "StockRequisition" or "TrialRequisition":
                return await Requisition(context, type, id, userId, comments, decision);
            case nameof(PurchaseOrder):
                return await context.PurchaseOrders.Include(item => item.Approvals).FirstOrDefaultAsync(item => item.Id == id) is { } order
                    ? new ApprovalDocument
                    {
                        Entity = order, Stages = order.Approvals, Name = $"Purchase order {order.Code}",
                        Approved = Then(() => (order.Approved, order.Status) = (true, PurchaseOrderStatus.Approved)),
                    }
                    : Error.Validation("PurchaseOrder.NotFound", $"Purchase Order {id} not found.");
            case nameof(BillingSheet):
                return await context.BillingSheets.Include(item => item.Approvals).FirstOrDefaultAsync(item => item.Id == id) is { } sheet
                    ? new ApprovalDocument
                    {
                        Entity = sheet, Stages = sheet.Approvals, Name = $"Billing sheet {sheet.Code}",
                        Approved = Then(() => (sheet.Approved, sheet.Status) = (true, BillingSheetStatus.Pending)),
                    }
                    : Error.Validation("BillingSheet.NotFound", $"Billing Sheet {id} not found.");
            case nameof(LeaveRequest):
                return await context.LeaveRequests.Include(item => item.Approvals).Include(item => item.Employee).FirstOrDefaultAsync(item => item.Id == id) is { } leave
                    ? new ApprovalDocument
                    {
                        Entity = leave, Stages = leave.Approvals, Name = $"Leave request from {leave.StartDate:d MMM yyyy}",
                        RaisedBy = [leave.Employee?.UserId],
                        Refused = () => Task.FromResult(LeaveDecision.Refused(leave, userId)),
                        Approved = Then(() => (leave.Approved, leave.LeaveStatus) = (true, LeaveStatus.Approved)),
                        Rejected = async () =>
                        {
                            var ledger = new LeaveLedger(context);
                            await ledger.Lock(leave.EmployeeId);
                            leave.LeaveStatus = LeaveStatus.Rejected;
                            await ledger.Settle(leave, "Request rejected", DateTime.UtcNow);
                        },
                    }
                    : Error.Validation("LeaveRequest.NotFound", $"Leave Request {id} not found.");
            case nameof(OvertimeRequest):
                return await context.OvertimeRequests.Include(item => item.Approvals).FirstOrDefaultAsync(item => item.Id == id) is { } overtime
                    ? new ApprovalDocument
                    {
                        Entity = overtime, Stages = overtime.Approvals, Name = $"Overtime request {overtime.Code}",
                        Approved = Then(() => (overtime.Approved, overtime.Status, overtime.ApprovalStatus) = (true, OvertimeStatus.Approved, ApprovalStatus.Approved)),
                        Rejected = Do(() => overtime.Status = OvertimeStatus.Rejected),
                    }
                    : Error.Validation("OvertimeRequest.NotFound", $"Overtime Request {id} not found.");
            case nameof(PayrollRun):
                return await context.PayrollRuns.Include(item => item.Approvals).FirstOrDefaultAsync(item => item.Id == id) is { } run
                    ? new ApprovalDocument
                    {
                        Entity = run, Stages = run.Approvals, Name = "Payroll run", RaiserMayReject = true,
                        Refused = async () => decision == ApprovalStatus.Approved ? await PayrollControls.MayNotApprove(context, run, userId)
                            : run.Status == PayrollRunStatus.PendingApproval ? null
                            : Error.Conflict("PayrollRun.InvalidStatus", "Only a payroll run waiting for approval can be rejected."),
                        Approved = Then(() => (run.Approved, run.Status) = (true, PayrollRunStatus.Approved)),
                        Rejected = Do(() => run.Status = PayrollRunStatus.Draft),
                    }
                    : Error.Validation("PayrollRun.NotFound", $"Payroll run {id} not found.");
            case nameof(PerformanceReview):
                return await context.PerformanceReviews.Include(item => item.Approvals).FirstOrDefaultAsync(item => item.Id == id) is { } review
                    ? new ApprovalDocument
                    {
                        Entity = review, Stages = review.Approvals, Name = "Performance review",
                        // Neither the manager who wrote it nor the person it is about signs it off.
                        RaisedBy = [review.ReviewerId, await context.Employees.IgnoreQueryFilters().Where(person => person.Id == review.EmployeeId)
                            .Select(person => person.UserId).FirstOrDefaultAsync()],
                        Approved = Then(() => (review.Approved, review.Status) = (true, PerformanceReviewStatus.Completed)),
                        Rejected = Do(() => review.Status = PerformanceReviewStatus.ManagerReview),
                    }
                    : Error.Validation("PerformanceReview.NotFound", $"Performance review {id} not found.");
            case nameof(ProformaInvoice):
                return await context.ProformaInvoices.AsSplitQuery().Include(item => item.Approvals).Include(item => item.AllocateProductionOrder)
                        .FirstOrDefaultAsync(item => item.Id == id) is { } invoice
                    ? new ApprovalDocument
                    {
                        Entity = invoice, Stages = invoice.Approvals, Name = $"Proforma invoice {invoice.Code}",
                        Approved = Then(() => invoice.Approved = invoice.AllocateProductionOrder.Approved = true),
                    }
                    : Error.Validation("Proforma.NotFound", $"Invoice {id} not found.");
            case nameof(ShipmentDocument):
                return await context.ShipmentDocuments.AsSplitQuery().Include(item => item.Approvals).FirstOrDefaultAsync(item => item.Id == id) is { } shipment
                    ? new ApprovalDocument
                    {
                        Entity = shipment, Stages = shipment.Approvals, Name = $"Shipment document {shipment.Code}",
                        Approved = Then(() => shipment.Approved = true),
                    }
                    : Error.Validation("ShipmentDocument.NotFound", $"Shipment document {id} not found.");
            case nameof(JobRequest):
                return await context.JobRequests.AsSplitQuery().Include(item => item.Approvals).FirstOrDefaultAsync(item => item.Id == id) is { } job
                    ? new ApprovalDocument
                    {
                        Entity = job, Stages = job.Approvals, Name = $"Job request {job.Code}", RaisedBy = [job.IssuedById],
                        Approved = Then(() => job.Approved = true),
                    }
                    : Error.Validation("JobRequest.NotFound", $"Job request {id} not found.");
            case nameof(ProductionExtraPacking):
                return await context.ProductionExtraPackings.AsSplitQuery().Include(item => item.Approvals).Include(item => item.Material)
                        .FirstOrDefaultAsync(item => item.Id == id) is { } extra
                    ? new ApprovalDocument
                    {
                        Entity = extra, Stages = extra.Approvals, Name = $"Extra material request for {extra.Material?.Name}",
                        Approved = Then(() => (extra.Approved, extra.Status) = (true, ProductionExtraPackingStatus.InProgress)),
                    }
                    : Error.Validation("ProductionExtraPacking.NotFound", $"Production extra packing {id} not found.");
            case nameof(FinishedGoodsTransferNote):
                return await context.FinishedGoodsTransferNotes.AsSplitQuery().Include(item => item.Approvals).FirstOrDefaultAsync(item => item.Id == id) is { } note
                    ? new ApprovalDocument
                    {
                        Entity = note, Stages = note.Approvals, Name = $"Finished goods transfer note {note.TransferNoteNumber}",
                        Approved = Then(() => note.Approved = true),
                    }
                    : Error.Validation("FinishedGoodsTransferNote.NotFound", $"Finished goods transfer note {id} not found.");
            case nameof(StaffRequisition):
                return await context.StaffRequisitions.Include(item => item.Approvals).FirstOrDefaultAsync(item => item.Id == id) is { } staff
                    ? new ApprovalDocument
                    {
                        Entity = staff, Stages = staff.Approvals, Name = "Staff requisition",
                        Approved = Then(() => (staff.Approved, staff.StaffRequisitionStatus) = (true, StaffRequisitionStatus.Approved)),
                        Rejected = Do(() => (staff.Approved, staff.StaffRequisitionStatus) = (false, StaffRequisitionStatus.Rejected)),
                    }
                    : Error.NotFound("StaffRequisition.NotFound", "Staff requisition not found.");
            case nameof(ProductionOrder):
                return await context.ProductionOrders.Include(item => item.Approvals).FirstOrDefaultAsync(item => item.Id == id) is { } customerOrder
                    ? new ApprovalDocument
                    {
                        Entity = customerOrder, Stages = customerOrder.Approvals, Name = $"Production order {customerOrder.Code}",
                        Approved = Then(() => customerOrder.Approved = true),
                        Rejected = Do(() => customerOrder.Approved = false),
                    }
                    : Error.NotFound("ProductionOrder.NotFound", "Production order not found.");
            case nameof(AllocateProductionOrder):
                return await context.AllocateProductionOrders.Include(item => item.Approvals)
                        .SingleOrDefaultAsync(item => item.Id == id) is { } allocation
                    ? new ApprovalDocument
                    {
                        Entity = allocation, Stages = allocation.Approvals, Name = "Packing list for " + await context.ProductionOrders.IgnoreQueryFilters().Where(item => item.Id == allocation.ProductionOrderId)
                            .Select(item => item.Code).FirstOrDefaultAsync(),
                        Approved = Then(() => allocation.Approved = true),
                    }
                    : Error.NotFound("AllocateProductionOrder.NotFound", $"Allocation {id} was not found.");
            case nameof(CustomerQuotation):
                return await context.CustomerQuotations.Include(item => item.Approvals).FirstOrDefaultAsync(item => item.Id == id) is { } quotation
                    ? new ApprovalDocument
                    {
                        Entity = quotation, Stages = quotation.Approvals, Name = $"Quotation {quotation.Code}",
                        Refused = Unless(quotation.Status != CustomerQuotationStatus.Sent
                            ? Error.Conflict("CustomerQuotation.Status", "Only a sent quotation can be reviewed.")
                            : quotation.ValidUntil < DateTime.UtcNow
                                ? Error.Validation("CustomerQuotation.Expired", "An expired quotation cannot be reviewed.") : null),
                        Approved = Then(() => (quotation.Approved, quotation.Status) = (true, CustomerQuotationStatus.Accepted)),
                        Rejected = Do(() => (quotation.Approved, quotation.Status) = (false, CustomerQuotationStatus.Rejected)),
                    }
                    : Error.NotFound("CustomerQuotation.NotFound", "Quotation not found.");
            case nameof(SupplierPricingAgreement):
                return await context.SupplierPricingAgreements.Include(item => item.Approvals).FirstOrDefaultAsync(item => item.Id == id) is { } agreement
                    ? new ApprovalDocument
                    {
                        Entity = agreement, Stages = agreement.Approvals, Name = "Supplier price agreement",
                        Refused = Unless(agreement.Status != SupplierPricingAgreementStatus.Pending
                            ? Error.Conflict("SupplierPricingAgreement.Status", "Only a pending agreement can be reviewed.") : null),
                        Approved = async () => Failure(await SupplierPricingActivation.ActivateAsync(context, agreement, userId)),
                        Rejected = Do(() => agreement.Status = SupplierPricingAgreementStatus.Rejected),
                    }
                    : Error.NotFound("SupplierPricingAgreement.NotFound", "Agreement proposal not found.");
            case nameof(RndProject):
                return await context.RndProjects.Include(item => item.Approvals).SingleOrDefaultAsync(item => item.Id == id) is { } project
                    ? new ApprovalDocument
                    {
                        Entity = project, Stages = project.Approvals, Name = $"R&D project {project.Code}", RaisedBy = [project.RequestedById],
                        Approved = Then(() => (project.Approved, project.Status) = (true, RndProjectStatus.InDevelopment)),
                    }
                    : Error.NotFound("RndProject.NotFound", $"R&D project {id} was not found.");
            case nameof(RndFormulation):
                return await context.RndFormulations.Include(item => item.Approvals).SingleOrDefaultAsync(item => item.Id == id) is { } formulation
                    ? new ApprovalDocument
                    {
                        Entity = formulation, Stages = formulation.Approvals, Name = $"Formulation version {formulation.Version}",
                        Refused = Unless(formulation.Status != RndFormulationStatus.InReview
                            ? Error.Conflict("RndFormulation.Status", "Only a formulation in review can be decided.") : null),
                        Approved = Then(() => (formulation.Approved, formulation.Status) = (true, RndFormulationStatus.Approved)),
                        Rejected = Do(() => (formulation.Approved, formulation.Status) = (false, RndFormulationStatus.Draft)),
                    }
                    : Error.NotFound("RndFormulation.NotFound", "Formulation not found.");
            case nameof(RndTechnologyTransfer):
                return await context.RndTechnologyTransfers.Include(item => item.Approvals).SingleOrDefaultAsync(item => item.Id == id) is { } transfer
                    ? new ApprovalDocument
                    {
                        Entity = transfer, Stages = transfer.Approvals, Name = "Technology transfer protocol",
                        Refused = Unless(transfer.Status != RndTechnologyTransferStatus.ProtocolInReview
                            ? Error.Conflict("RndTechnologyTransfer.Status", "Only a submitted protocol can be decided.") : null),
                        Approved = Then(() =>
                        {
                            (transfer.Approved, transfer.Status) = (true, RndTechnologyTransferStatus.ProtocolApproved);
                            (transfer.ProtocolApprovedAt, transfer.ProtocolApprovedById, transfer.ProtocolApprovalComments) = (DateTime.UtcNow, userId, comments);
                        }),
                        Rejected = Do(() => (transfer.Approved, transfer.Status) = (false, RndTechnologyTransferStatus.GapAnalysis)),
                    }
                    : Error.NotFound("RndTechnologyTransfer.NotFound", "Technology transfer not found.");
            case nameof(ShipmentDiscrepancy):
                return await context.ShipmentDiscrepancies.Include(item => item.Approvals).SingleOrDefaultAsync(item => item.Id == id) is { } discrepancy
                    ? new ApprovalDocument
                    {
                        Entity = discrepancy, Stages = discrepancy.Approvals, Name = "Shipment discrepancy report",
                        Refused = Unless(discrepancy.Approved || discrepancy.Rejected
                            ? Error.Validation("ShipmentDiscrepancy.Final", "This discrepancy has a final decision.") : null),
                        Approved = Then(() => discrepancy.Approved = true),
                        Rejected = Do(() => discrepancy.Rejected = true),
                    }
                    : Error.NotFound("ShipmentDiscrepancy.NotFound", "Shipment discrepancy not found.");
            case nameof(StockDiscrepancy):
                return await context.StockDiscrepancies.Include(item => item.Approvals).SingleOrDefaultAsync(item => item.Id == id) is { } report
                    ? new ApprovalDocument
                    {
                        Entity = report, Stages = report.Approvals, Name = "Stock discrepancy report",
                        Refused = Unless(report.Approved || report.Rejected
                            ? Error.Validation("StockDiscrepancy.Final", "Report already has a final decision.") : null),
                        Approved = Then(() => report.Approved = true),
                        Rejected = Do(() => report.Rejected = true),
                    }
                    : Error.NotFound("StockDiscrepancy.NotFound", "Report not found.");
            case CostingPriceListApprovalHandler.ModelType:
                return await CostingPriceListApprovalHandler.Load(context, id, userId, decision);
            case ApprovedVendorListApprovalHandler.ModelType:
                return await ApprovedVendorListApprovalHandler.Load(context, id, userId, decision);
            case StpRevisionApprovalHandler.ModelType:
                return await StpRevisionApprovalHandler.Load(context, id, userId, decision);
            case var own when DirectApprovals.Handles(own):
                return Error.Validation("Approval.OwnPage", "Open this record to decide it, because its own page checks it first.");
            default:
                return Error.Validation("Approval.InvalidType", $"Unsupported model type: {type}");
        }
    }

    internal static Func<Task<Error>> Then(Action change) => () => { change(); return Task.FromResult<Error>(null); };
    internal static Func<Task> Do(Action change) => () => { change(); return Task.CompletedTask; };
    internal static Func<Task<Error>> Unless(Error refused) => () => Task.FromResult(refused);
    internal static Error Failure(Result result) => result.IsFailure ? result.Error : null;

    private static async Task<Result<ApprovalDocument>> Requisition(ApplicationDbContext context, string type, Guid id, Guid userId, string comments, ApprovalStatus decision)
    {
        var request = await context.Requisitions.AsSplitQuery().Include(item => item.Approvals).Include(item => item.Items).ThenInclude(item => item.Material)
            .FirstOrDefaultAsync(item => item.Id == id);
        if (request is null) return RequisitionErrors.NotFound(id);
        var expected = type switch
        {
            "PurchaseRequisition" => RequisitionType.Purchase,
            "StockRequisition" => RequisitionType.Stock,
            _ => RequisitionType.Trial,
        };
        if (request.RequisitionType != expected)
            return Error.Validation("Approval.TypeMismatch", $"Requisition type mismatch. Expected {expected} but got {request.RequisitionType}.");

        var stock = expected == RequisitionType.Stock;
        return new ApprovalDocument
        {
            Entity = request, Stages = request.Approvals, RaisedBy = [request.RequestedById],
            Name = $"{expected} requisition {request.Code}",
            Refused = async () =>
            {
                if (!stock) return null;
                if (decision == ApprovalStatus.Rejected)
                    return await StockRequisitionRejection.Validate(context, request, userId, comments) is { IsFailure: true } refused ? refused.Error : null;
                if (request.Status == RequestStatus.Rejected)
                    return Error.Conflict("StockRequisition.Rejected", "This request was rejected. Raise and approve a new stock requisition.");
                return request.Status == RequestStatus.Completed
                    || request.Items.Any(item => item.Status == RequestStatus.Completed || item.QuantityReceived > 0)
                    || await StockRequisitionState.HasIssueEvidence(context, id)
                    ? Error.Conflict("StockRequisition.AlreadyIssued", "This stock requisition has already been issued. Use the existing issue for its warehouse check.")
                    : null;
            },
            Approved = Then(() =>
            {
                (request.Approved, request.Status) = (true, RequestStatus.Pending);
                foreach (var item in request.Items) item.Status = RequestStatus.Pending;
            }),
            Rejected = Do(() => { if (stock) StockRequisitionRejection.Apply(request); }),
            Recheck = async () => stock && decision == ApprovalStatus.Rejected
                && !(await CurrentPermissionSet.Load(context, userId)).Contains(StockRequisitionRejection.Key(request.Items[0].Material.Kind))
                ? Error.Forbidden("StockRequisition.Permission", "Your current permissions changed before recording the rejection.") : null,
        };
    }
}
