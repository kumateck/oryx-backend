using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Checklists;
using DOMAIN.Entities.FinishedGoods;
using DOMAIN.Entities.Grns;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.ProductionOrders;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.ProformaInvoices;
using DOMAIN.Entities.Reviews;
using DOMAIN.Entities.RndDocuments;
using DOMAIN.Entities.Shipments;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;

namespace APP.Services.Reviews;

/// <summary>
/// Who signed each printed document, from what its record holds. Every document gives its signers with its own read,
/// under that read's permission. A line the record has no person for is left out and signed by hand.
/// </summary>
internal static partial class DocumentSigners
{
    internal static Task<List<DocumentSignerDto>> Of(ApplicationDbContext context, FinishedGoodsTransferNote note) => Resolve(context,
        [new(DocumentSignerRole.Prepared, note.CreatedById, note.CreatedAt), new(DocumentSignerRole.Received, note.IsApproved ? note.AcceptedById : null, note.AcceptedAt)]);

    internal static Task<List<DocumentSignerDto>> Of(ApplicationDbContext context, DepartmentProductionOrder order) =>
        Resolve(context, [new(DocumentSignerRole.Prepared, order.CreatedById, order.CreatedAt)]);

    internal static Task<List<DocumentSignerDto>> Of(ApplicationDbContext context, MaterialReturnNote note) =>
        Resolve(context, [new(DocumentSignerRole.Prepared, note.CreatedById, note.CreatedAt)]);

    internal static Task<List<DocumentSignerDto>> Of(ApplicationDbContext context, ShipmentInvoice invoice) =>
        Resolve(context, [new(DocumentSignerRole.Prepared, invoice.CreatedById, invoice.CreatedAt)]);

    internal static Task<List<DocumentSignerDto>> Of(ApplicationDbContext context, Checklist checklist) =>
        Resolve(context, [new(DocumentSignerRole.Checked, checklist.CreatedById, checklist.CheckedAt ?? checklist.CreatedAt)]);

    internal static async Task<List<DocumentSignerDto>> Of(ApplicationDbContext context, ShipmentDocument document) => await Resolve(context,
        [new(DocumentSignerRole.Prepared, document.CreatedById, document.CreatedAt),
            await LastApprover(document.Approved, context.ShipmentDocumentApprovals.Where(stage => stage.ShipmentDocumentId == document.Id))]);

    internal static async Task<List<DocumentSignerDto>> Of(ApplicationDbContext context, ProformaInvoice invoice) => await Resolve(context,
        [new(DocumentSignerRole.Prepared, invoice.CreatedById, invoice.CreatedAt),
            await LastApprover(invoice.Approved, context.ProformaInvoiceApprovals.Where(stage => stage.ProformaInvoiceId == invoice.Id))]);

    /// <summary>The bill of materials in use, and the check of the product. A check made before this version did not cover it.</summary>
    internal static Task<List<DocumentSignerDto>> Of(ApplicationDbContext context, Product product)
    {
        var bom = product.BillOfMaterials.Where(item => item.IsActive && item.DeletedAt == null).MaxBy(item => item.Version);
        var verified = product.IsVerified && (bom is null || product.VerifiedAt >= bom.CreatedAt);
        return Resolve(context, [new(DocumentSignerRole.Prepared, bom?.CreatedById, bom?.CreatedAt), new(DocumentSignerRole.Checked, verified ? product.VerifiedById : null, product.VerifiedAt)]);
    }

    /// <summary>Who received the delivery, and who checked it when one person checked every batch.</summary>
    internal static Task<List<DocumentSignerDto>> Of(ApplicationDbContext context, Grn grn)
    {
        var checks = grn.MaterialBatches.Select(batch => batch.Checklist).ToList();
        var checker = OnePerson(checks.Select(check => check?.CreatedById));
        return Resolve(context, [new(DocumentSignerRole.Received, grn.CreatedById, grn.CreatedAt),
            new(DocumentSignerRole.Checked, checker, checker is null ? null : checks.Max(check => check.CheckedAt ?? check.CreatedAt))]);
    }

    /// <summary>Who opened and closed the recall, and who decided the recovered goods when one person decided them all.</summary>
    internal static Task<List<DocumentSignerDto>> Of(ApplicationDbContext context, FinishedGoodsRecall recall)
    {
        var decider = OnePerson(recall.Recoveries.Select(item => item.Disposed ? item.DisposedById : null));
        return Resolve(context, [new(DocumentSignerRole.Prepared, recall.CreatedById, recall.CreatedAt),
            new(DocumentSignerRole.Disposition, decider, decider is null ? null : recall.Recoveries.Max(item => item.DisposedAt)),
            new(DocumentSignerRole.Closed, recall.Closed ? recall.ClosedById : null, recall.ClosedAt)]);
    }

    /// <summary>The author signs by submitting the document.</summary>
    internal static Task<List<DocumentSignerDto>> Of(ApplicationDbContext context, RndDocument document) => Resolve(context,
        [new(DocumentSignerRole.Prepared, document.SubmittedAt is null ? null : document.AuthorId, document.SubmittedAt),
            new(DocumentSignerRole.Checked, document.ReviewedById, document.ReviewedAt), new(DocumentSignerRole.Approved, document.ApprovedById, document.ApprovedAt)]);

    /// <summary>Signers of a page of waybills, by waybill. The customer's receiver has no account: the proof of delivery gives the name only.</summary>
    internal static async Task<Dictionary<Guid, List<DocumentSignerDto>>> OfWaybills(ApplicationDbContext context, IReadOnlyCollection<Guid> ids)
    {
        var rows = await context.ShipmentWaybills.AsNoTracking().Where(item => ids.Contains(item.Id))
            .Select(item => new { item.Id, item.IssuedById, item.IssuedAt, item.DispatchedById, item.DispatchedAt, item.ReceivedBy, item.PodRecordedAt }).ToListAsync();
        var people = await People(context, rows.SelectMany(row => new[] { row.IssuedById, row.DispatchedById }));
        return rows.ToDictionary(row => row.Id, row => Name(people, [new(DocumentSignerRole.Prepared, row.IssuedById, row.IssuedAt),
            new(DocumentSignerRole.Dispatched, row.DispatchedById, row.DispatchedAt), new(DocumentSignerRole.Received, null, row.PodRecordedAt, row.ReceivedBy)]));
    }

    /// <summary>One line holds one person. When several acted, or one part has nobody, the line is signed by hand.</summary>
    private static Guid? OnePerson(IEnumerable<Guid?> ids) => ids.Distinct().ToList() is [{ } only] ? only : null;

    /// <summary>The last person to approve a document that is approved.</summary>
    private static async Task<SignerEntry> LastApprover(bool approved, IQueryable<ResponsibleApprovalStage> stages)
    {
        var last = !approved ? null : await stages.AsNoTracking().Where(stage => stage.Status == ApprovalStatus.Approved && stage.ApprovedById != null)
            .OrderByDescending(stage => stage.Order).ThenByDescending(stage => stage.ApprovalTime)
            .Select(stage => new { stage.ApprovedById, stage.ApprovalTime }).FirstOrDefaultAsync();
        return new(DocumentSignerRole.Approved, last?.ApprovedById, last?.ApprovalTime);
    }
}
