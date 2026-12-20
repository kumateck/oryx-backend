using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;

namespace APP.Services.Costing;

/// <summary>
/// Activation follows approval and the effective date without a scheduler or master-data rewrite. The consolidated Price
/// List Master prices every product once one of its revisions is in force; before that, the product's division list applies.
/// </summary>
internal static class EffectiveCostingPrice
{
    internal sealed record Selection(bool HasRevision, Guid? RevisionId, decimal Price, Guid? CurrencyId);

    internal static async Task<Selection> Resolve(ApplicationDbContext context, Guid productId, Guid? packingId, DateTime asOf)
    {
        var division = await context.Products.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking()
            .Where(product => product.Id == productId && product.DeletedAt == null)
            .Select(product => (DOMAIN.Entities.Products.Division?)product.Division).FirstOrDefaultAsync();
        if (!division.HasValue) return new(false, null, 0, null);
        var corrections = CostingPriceListService.ApprovedCorrections(context, asOf);
        var revision = await CostingPriceListService.EffectiveRevision(context, division.Value, asOf)
            .Select(list => new
            {
                list.Id,
                SnapshotId = corrections.Where(item => item.CorrectionOfId == list.Id)
                    .Select(item => (Guid?)item.Id).FirstOrDefault() ?? list.Id,
            }).FirstOrDefaultAsync();
        if (revision is null) return new(false, null, 0, null);
        var line = packingId.HasValue ? await context.CostingPriceListLines.AsNoTracking()
            .Where(line => line.CostingPriceListId == revision.SnapshotId && line.ProductId == productId && line.ProductPackingId == packingId)
            .Select(line => new { line.Price, line.CurrencyId }).FirstOrDefaultAsync() : null;
        // Missing or unpriced styles on an effective revision never borrow another style's or a legacy price.
        return new(true, revision.Id, line?.Price ?? 0, line?.CurrencyId);
    }

    /// <summary>Loads only the requested products' snapshot prices once for a report; no per-row queries.</summary>
    internal static async Task<Func<Guid, Guid?, DateTime, Selection>> Load(ApplicationDbContext context, IEnumerable<Guid> productIds, DateTime through)
    {
        var ids = productIds.Distinct().ToList();
        var products = await context.Products.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking()
            .Where(product => ids.Contains(product.Id)).Select(product => new { product.Id, product.Division }).ToListAsync();
        var divisions = products.Select(product => product.Division).Distinct().ToList();
        var revisions = await CostingPriceListService.ApprovedThrough(context, through)
            .Where(list => list.Division == null || divisions.Contains(list.Division.Value))
            .Select(list => new { list.Id, list.Division, list.EffectiveFrom, list.ApprovedAt, list.DeletedAt, list.RevisionNumber, list.CorrectionOfId }).ToListAsync();
        var corrections = revisions.Where(list => list.CorrectionOfId.HasValue).OrderByDescending(list => list.ApprovedAt)
            .ThenByDescending(list => list.Id).ToLookup(list => list.CorrectionOfId.Value);
        var revisionIds = revisions.Select(list => list.Id).ToList();
        var lines = await context.CostingPriceListLines.AsNoTracking().Where(line => revisionIds.Contains(line.CostingPriceListId) && ids.Contains(line.ProductId))
            .Select(line => new { line.CostingPriceListId, line.ProductId, line.ProductPackingId, line.Price, line.CurrencyId }).ToListAsync();
        var prices = lines.ToDictionary(line => (line.CostingPriceListId, line.ProductId, line.ProductPackingId));
        var scopes = products.ToDictionary(product => product.Id, product => product.Division);
        return (product, packing, asOf) => {
            if (!scopes.TryGetValue(product, out var division)) return new(false,null,0,null);
            // The consolidated master wins once effective; earlier division lists still price earlier dates.
            var revision = revisions.Where(list => list.CorrectionOfId == null && (list.Division == null || list.Division == division)
                && list.EffectiveFrom <= asOf && list.ApprovedAt <= asOf && (!list.DeletedAt.HasValue || list.DeletedAt > asOf))
                .OrderBy(list => list.Division.HasValue).ThenByDescending(list => list.EffectiveFrom).ThenByDescending(list => list.RevisionNumber).FirstOrDefault();
            if (revision is null) return new(false,null,0,null);
            var snapshot = corrections[revision.Id].FirstOrDefault(list => list.ApprovedAt <= asOf && list.DeletedAt == null)?.Id ?? revision.Id;
            var line = packing.HasValue ? prices.GetValueOrDefault((snapshot,product,packing.Value)) : null;
            return new(true,revision.Id,line?.Price ?? 0,line?.CurrencyId);
        };
    }
}
