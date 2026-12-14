using APP.Repository;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.JobRequests;
using DOMAIN.Entities.LeaveRequests;
using DOMAIN.Entities.Materials;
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
using DOMAIN.Entities.Shipments;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using SHARED.Services.Identity;
using Xunit;

namespace APP.Tests.Repository;

/// <summary>What approving and rejecting does to each document type, so sharing one approval step cannot change it unnoticed.</summary>
public sealed class ApprovalOutcomeTests
{
    private sealed class Nobody : ICurrentUserService
    {
        public Guid? UserId => null;
        public Guid? DepartmentId => null;
        public string DepartmentType => "NonProduction";
    }

    private static readonly Guid Id = Guid.NewGuid(), First = Guid.NewGuid(), Second = Guid.NewGuid(), Workflow = Guid.NewGuid();

    private static List<T> Stages<T>() where T : ResponsibleApprovalStage, new()
    {
        T Row(int order, Guid user, DateTime? active)
        {
            var row = new T { Order = order, Required = true, UserId = user, ActivatedAt = active };
            typeof(T).GetProperty("Id")!.SetValue(row, Guid.NewGuid());
            typeof(T).GetProperty("ApprovalId")!.SetValue(row, Workflow);
            return row;
        }
        return [Row(1, First, DateTime.UtcNow), Row(2, Second, null)];
    }

    /// <summary>The document as submitted, and how its own state reads.</summary>
    private static (object Document, Func<string> State) Make(string type)
    {
        switch (type)
        {
            case "PurchaseRequisition" or "TrialRequisition":
                var request = new Requisition { Id = Id, Code = "R1", RequisitionType = type[0] == 'P' ? RequisitionType.Purchase : RequisitionType.Trial, Approvals = Stages<RequisitionApproval>() };
                return (request, () => $"{request.Approved} {request.Status}");
            case nameof(PurchaseOrder):
                var supplier = new Supplier { Id = Guid.NewGuid(), Name = "Supplier" };
                var order = new PurchaseOrder { Id = Id, Code = "P1", Supplier = supplier, SourceRequisition = new SourceRequisition { Id = Guid.NewGuid(), Supplier = supplier }, Approvals = Stages<PurchaseOrderApproval>() };
                return (order, () => $"{order.Approved} {order.Status}");
            case nameof(BillingSheet):
                var sheet = new BillingSheet { Id = Id, Code = "B1", Approvals = Stages<BillingSheetApproval>() };
                return (sheet, () => $"{sheet.Approved} {sheet.Status}");
            case nameof(LeaveRequest):
                var leave = new LeaveRequest { Id = Id, LeaveStatus = LeaveStatus.Pending, Employee = new Employee { Id = Guid.NewGuid(), FirstName = "Ama", LastName = "Test" }, Approvals = Stages<LeaveRequestApproval>() };
                return (leave, () => $"{leave.Approved} {leave.LeaveStatus}");
            case nameof(OvertimeRequest):
                var overtime = new OvertimeRequest { Id = Id, Code = "O1", Approvals = Stages<OvertimeRequestApproval>() };
                return (overtime, () => $"{overtime.Approved} {overtime.Status} {overtime.ApprovalStatus}");
            case nameof(PayrollRun):
                var run = new PayrollRun { Id = Id, Status = PayrollRunStatus.PendingApproval, Approvals = Stages<PayrollRunApproval>() };
                return (run, () => $"{run.Approved} {run.Status}");
            case nameof(PerformanceReview):
                var review = new PerformanceReview { Id = Id, Status = PerformanceReviewStatus.PendingApproval, Approvals = Stages<PerformanceReviewApproval>() };
                return (review, () => $"{review.Approved} {review.Status}");
            case nameof(ProformaInvoice):
                var invoice = new ProformaInvoice { Id = Id, AllocateProductionOrder = new AllocateProductionOrder { Id = Guid.NewGuid() }, Approvals = Stages<ProformaInvoiceApproval>() };
                return (invoice, () => $"{invoice.Approved} {invoice.AllocateProductionOrder.Approved}");
            case nameof(ShipmentDocument):
                var shipment = new ShipmentDocument { Id = Id, Code = "S1", Approvals = Stages<ShipmentDocumentApproval>() };
                return (shipment, () => $"{shipment.Approved}");
            case nameof(JobRequest):
                var job = new JobRequest { Id = Id, Code = "J1", Approvals = Stages<JobRequestApproval>() };
                return (job, () => $"{job.Approved}");
            case nameof(ProductionExtraPacking):
                var extra = new ProductionExtraPacking { Id = Id, Material = new Material { Id = Guid.NewGuid(), Code = "M1", Name = "Foil" }, Approvals = Stages<ProductionExtraPackingApproval>() };
                return (extra, () => $"{extra.Approved} {extra.Status}");
            default:
                var note = new FinishedGoodsTransferNote { Id = Id, Approvals = Stages<FinishedGoodsTransferNoteApproval>() };
                return (note, () => $"{note.Approved}");
        }
    }

    [Theory]
    [InlineData("PurchaseRequisition", "False New", "True Pending", "False New")]
    [InlineData("TrialRequisition", "False New", "True Pending", "False New")]
    [InlineData("PurchaseOrder", "False New", "True Approved", "False New")]
    [InlineData("BillingSheet", "False New", "True Pending", "False New")]
    [InlineData("LeaveRequest", "False Pending", "True Approved", "False Rejected")]
    [InlineData("OvertimeRequest", "False Pending Pending", "True Approved Approved", "False Rejected Pending")]
    [InlineData("PayrollRun", "False PendingApproval", "True Approved", "False Draft")]
    [InlineData("PerformanceReview", "False PendingApproval", "True Completed", "False ManagerReview")]
    [InlineData("ProformaInvoice", "False False", "True True", "False False")]
    [InlineData("ShipmentDocument", "False", "True", "False")]
    [InlineData("JobRequest", "False", "True", "False")]
    [InlineData("ProductionExtraPacking", "False Pending", "True InProgress", "False Pending")]
    [InlineData("FinishedGoodsTransferNote", "False", "True", "False")]
    public async Task Each_document_waits_for_every_stage_and_then_changes_once(string type, string waiting, string approved, string rejected)
    {
        foreach (var decision in new[] { ApprovalStatus.Approved, ApprovalStatus.Rejected })
        {
            await using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString())
                .ConfigureWarnings(item => item.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options, new Nobody());
            var (document, state) = Make(type);
            db.Add(document);
            await db.SaveChangesAsync();
            var repository = new ApprovalRepository(db, null!, null!, null!, NullLogger<ApprovalRepository>.Instance, null!, new NoOpProductionActivityStepEventPublisher());

            Assert.Equal(waiting, state());
            var first = await repository.ApproveItem(type, Id, First, [], "Yes");
            Assert.True(first.IsSuccess, first.IsSuccess ? "" : first.Error.ToString());
            Assert.Equal(waiting, state());
            var last = decision == ApprovalStatus.Approved ? await repository.ApproveItem(type, Id, Second, []) : await repository.RejectItem(type, Id, Second, [], "No");
            Assert.True(last.IsSuccess, last.IsSuccess ? "" : last.Error.ToString());
            Assert.Equal(decision == ApprovalStatus.Approved ? approved : rejected, state());
            Assert.Equal([ApprovalStatus.Approved, decision], (await db.ApprovalActionLogs.OrderBy(log => log.CreatedAt).ToListAsync()).Select(log => log.Status));
        }
    }
}
