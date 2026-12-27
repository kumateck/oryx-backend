using APP.Services.Production;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Products.Production;
using DOMAIN.Entities.Requisitions;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

/// <summary>
/// The raw materials a batch must reconcile: the lines of its stock requisitions, with the substitutes the store used,
/// and any extra raw material issued to it later.
/// </summary>
internal static class RawMaterialsToReconcile
{
    internal static async Task<List<RawMaterialToReconcileDto>> Read(ApplicationDbContext context, Guid batchId, CancellationToken token = default)
    {
        var requisitions = StockRequisitionState.Active(context).Where(item => item.ProductionScheduleProductId == batchId).Select(item => item.Id);
        var lines = await context.RequisitionItems.IgnoreAutoIncludes().AsNoTracking()
            .Where(item => requisitions.Contains(item.RequisitionId) && item.DeletedAt == null && item.RetiredByRepairId == null
                && item.Material.Kind == MaterialKind.Raw)
            .OrderBy(item => item.CreatedAt).ThenBy(item => item.Id)
            .Select(item => new
            {
                item.Id, item.MaterialId, item.Material.Name, item.Material.Code, Quantity = item.IssuedQuantity ?? item.Quantity, Unit = item.UoM.Symbol,
                Issued = item.Status == RequestStatus.Completed || item.Requisition.Status == RequestStatus.Completed,
            }).ToListAsync(token);
        var corrections = (await context.IssuedMaterialRepairLines.AsNoTracking()
                .Where(line => context.IssuedMaterialRepairs.Any(repair => repair.Id == line.IssuedMaterialRepairId && requisitions.Contains(repair.RequisitionId)))
                .Select(line => new { line.RequisitionItemId, line.Adjustment }).ToListAsync(token))
            .ToLookup(line => line.RequisitionItemId, line => line.Adjustment);
        var extras = await context.ProductionExtraPackings.IgnoreAutoIncludes().AsNoTracking()
            .Where(item => item.ProductionScheduleProductId == batchId && item.DeletedAt == null && item.IssuedAt != null
                && item.Material.Kind == MaterialKind.Raw)
            .OrderBy(item => item.CreatedAt).ThenBy(item => item.Id)
            .Select(item => new { item.MaterialId, item.Material.Name, item.Material.Code, item.Quantity, Unit = item.UoM.Symbol }).ToListAsync(token);

        return lines.Select(line => (line.MaterialId, line.Name, line.Code, Quantity: line.Quantity + corrections[line.Id].Sum(), line.Unit, line.Issued))
            .Concat(extras.Select(line => (line.MaterialId, line.Name, line.Code, line.Quantity, line.Unit, Issued: true)))
            .GroupBy(line => line.MaterialId)
            .Select(group =>
            {
                var first = group.First();
                return new RawMaterialToReconcileDto
                {
                    Material = new CollectionItemDto { Id = first.MaterialId, Name = first.Name, Code = first.Code },
                    // A material's lines share its stock unit; one recorded in another unit is not added to them.
                    Quantity = group.Where(line => line.Unit == first.Unit).Sum(line => line.Quantity), Unit = first.Unit,
                    Issued = group.All(line => line.Issued),
                };
            }).ToList();
    }
}
