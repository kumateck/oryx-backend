using System.Linq.Expressions;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.ApprovedVendorLists;
using DOMAIN.Entities.Costing;
using DOMAIN.Entities.Customers;
using DOMAIN.Entities.Forms;
using DOMAIN.Entities.JobRequests;
using DOMAIN.Entities.LeaveRequests;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.OvertimeRequests;
using DOMAIN.Entities.Payments;
using DOMAIN.Entities.Payroll;
using DOMAIN.Entities.Performance;
using DOMAIN.Entities.Procurement.Suppliers;
using DOMAIN.Entities.ProductionOrders;
using DOMAIN.Entities.ProductionSchedules;
using DOMAIN.Entities.ProformaInvoices;
using DOMAIN.Entities.PurchaseOrders;
using DOMAIN.Entities.QcWorksheets;
using DOMAIN.Entities.Requisitions;
using DOMAIN.Entities.RndFormulations;
using DOMAIN.Entities.RndProjects;
using DOMAIN.Entities.Shipments;
using DOMAIN.Entities.StaffRequisitions;
using DOMAIN.Entities.StockAdjustments;
using DOMAIN.Entities.StpRevisions;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;

namespace APP.Services.Approvals;

/// <summary>
/// A document copies its approvers from the workflow when it is submitted. When the workflow's approvers change, this gives the
/// unsigned stages of documents still waiting to the new approvers. Signed stages and decided documents never change, and no
/// stage is added to or taken from a document.
/// </summary>
internal static class PendingApprovalAssignees
{
    /// <summary>One table of stages: which document a row belongs to, and which round of it.</summary>
    internal sealed record Table(Type Row, Func<ApplicationDbContext, Guid, IReadOnlyCollection<CreateApprovalStageRequest>, Task<int>> Reassign);

    internal static readonly IReadOnlyList<Table> Tables =
    [
        Of<RequisitionApproval>(row => row.RequisitionId, row => row.ContentRevision),
        Of<PurchaseOrderApproval>(row => row.PurchaseOrderId),
        Of<BillingSheetApproval>(row => row.BillingSheetId),
        Of<ShipmentDocumentApproval>(row => row.ShipmentDocumentId),
        Of<ShipmentDiscrepancyApproval>(row => row.ShipmentDiscrepancyId),
        Of<StockDiscrepancyApproval>(row => row.StockDiscrepancyId),
        Of<StockAdjustmentApproval>(row => row.StockAdjustmentId, alternatives: true),
        Of<StockRequisitionIssueApproval>(row => row.StockRequisitionIssueId),
        Of<StaffRequisitionApproval>(row => row.StaffRequisitionId),
        Of<LeaveRequestApproval>(row => row.LeaveRequestId),
        Of<OvertimeRequestApproval>(row => row.OvertimeRequestId),
        Of<PayrollRunApproval>(row => row.PayrollRunId),
        Of<PerformanceReviewApproval>(row => row.PerformanceReviewId),
        Of<JobRequestApproval>(row => row.JobRequestId),
        Of<ServiceMemoApproval>(row => row.ServiceMemoId),
        Of<ProformaInvoiceApproval>(row => row.ProformaInvoiceId),
        Of<ProductionOrderApprovals>(row => row.ProductionOrderId),
        Of<AllocateProductionOrderApprovals>(row => row.AllocateProductionOrderId),
        Of<ProductionExtraPackingApproval>(row => row.ProductionExtraPackingId),
        Of<FinishedGoodsTransferNoteApproval>(row => row.FinishedGoodsTransferNoteId),
        Of<CustomerQuotationApproval>(row => row.CustomerQuotationId),
        Of<SupplierPricingAgreementApproval>(row => row.SupplierPricingAgreementId),
        Of<ApprovedVendorListApproval>(row => row.ApprovedVendorListId, row => row.ReviewSubmission),
        Of<CostingPriceListApproval>(row => row.CostingPriceListId),
        Of<PaymentApproval>(row => row.PaymentId),
        Of<RndProjectApprovals>(row => row.RndProjectId),
        Of<RndFormulationApprovals>(row => row.RndFormulationId),
        Of<StpRevisionApproval>(row => row.StpRevisionId),
        Of<ResponseApproval>(row => row.ResponseId, row => row.ApprovalRound),
        Of<QcApproval>(row => row.EntityId, row => row.ApprovalRound),
        Of<DocumentApproval>(row => row.ModelId, row => row.Round),
    ];

    /// <summary>Changes the waiting documents that were submitted under this workflow, for the caller to save. Returns how many.</summary>
    internal static async Task<int> Update(ApplicationDbContext context, Guid approvalId, IReadOnlyCollection<CreateApprovalStageRequest> workflow)
    {
        var documents = 0;
        foreach (var table in Tables) documents += await table.Reassign(context, approvalId, workflow);
        return documents;
    }

    private static Table Of<T>(Expression<Func<T, Guid>> document, Func<T, int> round = null, bool alternatives = false)
        where T : ResponsibleApprovalStage => new(typeof(T), async (context, approvalId, workflow) =>
    {
        var waiting = context.Set<T>().Where(row => EF.Property<Guid>(row, "ApprovalId") == approvalId && row.Status == ApprovalStatus.Pending)
            .Select(document).Distinct();
        // Every stage of those documents, because what is signed already decides whether and how the rest may change.
        var rows = await context.Set<T>().IgnoreAutoIncludes().Join(waiting, document, id => id, (row, _) => row).ToListAsync();
        var changed = 0;
        foreach (var stages in rows.GroupBy(document.Compile()))
        {
            var latest = round is null ? 0 : stages.Max(round);
            var current = stages.Where(row => round is null || round(row) == latest).ToList();
            if (current.Any(row => context.Entry(row).Property<Guid>("ApprovalId").CurrentValue != approvalId)) continue;
            if (ApprovalSteps.Waiting(current, alternatives) && Reassign(current, workflow)) changed++;
        }
        return changed;
    });

    /// <summary>
    /// Gives each unsigned stage the approver its level has in the workflow. When levels were added or removed, the same level no
    /// longer means the same step, so only an approver who left the workflow is replaced, and only by someone new to the document.
    /// </summary>
    internal static bool Reassign(IReadOnlyCollection<ResponsibleApprovalStage> round, IReadOnlyCollection<CreateApprovalStageRequest> workflow)
    {
        var sameLevels = round.Select(stage => stage.Order).Order().SequenceEqual(workflow.Select(stage => stage.Order).Order());
        var named = workflow.Select(stage => (stage.UserId, stage.RoleId)).ToHashSet();
        var changed = false;
        foreach (var level in round.GroupBy(stage => stage.Order).ToList())
        {
            var wanted = workflow.Where(stage => stage.Order == level.Key).Select(stage => (stage.UserId, stage.RoleId)).ToList();
            var replaced = level.Where(stage => stage.Status == ApprovalStatus.Pending && !wanted.Contains(Assignee(stage))).ToList();
            var replacements = wanted.Except(level.Select(Assignee)).ToList();
            foreach (var (stage, next) in replaced.Zip(replacements))
            {
                var stays = named.Contains(Assignee(stage));
                // Reordering the workflow must not ask somebody who has signed to sign again in place of somebody who has not.
                var skip = sameLevels
                    ? stays && round.Any(other => other.Status == ApprovalStatus.Approved && Assignee(other) == next)
                    : stays || round.Any(other => Assignee(other) == next);
                if (skip) continue;
                (stage.UserId, stage.RoleId) = next;
                changed = true;
            }
        }
        return changed;
    }

    private static (Guid? UserId, Guid? RoleId) Assignee(ResponsibleApprovalStage stage) => (stage.UserId, stage.RoleId);
}
