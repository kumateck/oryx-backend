using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.StockAdjustments;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;

namespace APP.Repository;

/// <summary>
/// Finished goods are approved by division, not by department: Beta work goes to the Beta department, and
/// non-Beta work to every non-Beta production department together. The division comes from the products.
/// </summary>
/// <remarks>
/// Each set is read in its own query. Production users see only their own department's products and warehouses
/// through the global filters, and <c>IgnoreQueryFilters</c> inside the queue query would drop every other filter
/// of that query too. Only documents with an open stage are read, so the sets stay small.
/// </remarks>
internal sealed record FinishedGoodsDivision(
    List<Guid> TransferNotes, List<Guid> StockAdjustments, List<Guid> Allocations,
    List<Guid> ProformaInvoices, List<Guid> CustomerQuotations, List<Guid> ProductionOrders)
{
    internal static readonly FinishedGoodsDivision None = new([], [], [], [], [], []);

    internal static async Task<FinishedGoodsDivision> For(ApplicationDbContext context, Division? division)
    {
        if (division is not { } own) return None;
        var sets = new List<List<Guid>>();
        foreach (var query in Queries(context, own)) sets.Add(await query.ToListAsync());
        return new(sets[0], sets[1], sets[2], sets[3], sets[4], sets[5]);
    }

    /// <summary>In the order of the record's sets.</summary>
    internal static IQueryable<Guid>[] Queries(ApplicationDbContext context, Division own)
    {
        // Every counted finished goods line must be of this division.
        var lines = context.StockAdjustmentLines.IgnoreQueryFilters().Where(line => line.DeletedAt == null);
        return
        [
            context.FinishedGoodsTransferNotes.IgnoreQueryFilters().AsNoTracking()
                .Where(note => note.DeletedAt == null && note.Approvals.Any(stage => stage.Status == ApprovalStatus.Pending)
                    && note.BatchManufacturingRecord.ProductionScheduleProduct.Product.Division == own)
                .Select(note => note.Id),
            context.StockAdjustments.IgnoreQueryFilters().AsNoTracking()
                .Where(item => item.DeletedAt == null && item.TargetType == StockAdjustmentTarget.Product && !item.Approved
                    && item.Approvals.Any(stage => stage.Status == ApprovalStatus.Pending)
                    && lines.Any(line => line.StockAdjustmentId == item.Id)
                    && !lines.Any(line => line.StockAdjustmentId == item.Id && (line.FinishedGoodsTransferNoteId == null
                        || line.FinishedGoodsTransferNote.BatchManufacturingRecord.ProductionScheduleProduct.Product.Division != own)))
                .Select(item => item.Id),
            // An order may mix divisions; each division sees it for its own lines.
            context.AllocateProductionOrders.IgnoreQueryFilters().AsNoTracking()
                .Where(item => item.DeletedAt == null && item.Approvals.Any(stage => stage.Status == ApprovalStatus.Pending)
                    && item.Products.Any(line => line.Product.Division == own))
                .Select(item => item.Id),
            context.ProformaInvoices.IgnoreQueryFilters().AsNoTracking()
                .Where(item => item.DeletedAt == null && item.Approvals.Any(stage => stage.Status == ApprovalStatus.Pending)
                    && item.Products.Any(line => line.DeletedAt == null && line.Product.Division == own))
                .Select(item => item.Id),
            context.CustomerQuotations.IgnoreQueryFilters().AsNoTracking()
                .Where(item => item.DeletedAt == null && item.Approvals.Any(stage => stage.Status == ApprovalStatus.Pending)
                    && item.Items.Any(line => line.DeletedAt == null && line.Product.Division == own))
                .Select(item => item.Id),
            context.ProductionOrders.IgnoreQueryFilters().AsNoTracking()
                .Where(item => item.DeletedAt == null && item.Approvals.Any(stage => stage.Status == ApprovalStatus.Pending)
                    && item.Products.Any(line => line.Product.Division == own))
                .Select(item => item.Id),
        ];
    }
}
