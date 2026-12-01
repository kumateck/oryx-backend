using APP.Services.Materials;
using DOMAIN.Entities.Materials;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;

namespace APP.Repository;

internal sealed record ProductionScheduleStockLots(Dictionary<Guid, StoreStockLevel> Stock,
    ILookup<Guid, MaterialStockLotDto> Free, ILookup<Guid, MaterialStockLotDto> Reserved)
{
    private sealed record Quantity(Guid MaterialId, Guid LotId, decimal Value, string Unit);

    internal static async Task<ProductionScheduleStockLots> Read(
        ApplicationDbContext db, Guid productionBatchId, Guid storageId, Guid productionId,
        IReadOnlyDictionary<Guid, (string? Unit, decimal? Density)> stockUnits)
    {
        var materialIds = stockUnits.Keys.ToList();
        var shelves = await StoreStock.MeasureShelves(db, storageId, stockUnits);
        var free = shelves.Where(row => row.Level.Free > 0)
            .Select(row => new Quantity(row.MaterialId, row.LotId, row.Level.Free, row.Unit)).ToList();
        var reserved = await db.MaterialBatchReservedQuantities.IgnoreAutoIncludes().AsNoTracking()
            .Where(row => row.ProductionScheduleProductId == productionBatchId && row.WarehouseId == productionId
                && row.DeletedAt == null && row.ReleasedAt == null && row.Quantity > 0
                && materialIds.Contains(row.MaterialBatch.MaterialId))
            .Select(row => new Quantity(row.MaterialBatch.MaterialId, row.MaterialBatchId, row.Quantity, row.UoM.Symbol))
            .ToListAsync();

        var lotIds = free.Concat(reserved).Select(row => row.LotId).Distinct().ToList();
        var lotNumbers = await db.MaterialBatches.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking()
            .Where(row => lotIds.Contains(row.Id)).ToDictionaryAsync(row => row.Id, row => row.BatchNumber);
        var arNumbers = await MigrationBatchReferences.CurrentByBatch(db, lotIds);
        ILookup<Guid, MaterialStockLotDto> Lots(IEnumerable<Quantity> rows) =>
            rows.GroupBy(row => (row.MaterialId, row.LotId, row.Unit))
                .Select(group => (group.Key.MaterialId, Lot: new MaterialStockLotDto(group.Key.LotId,
                    lotNumbers.GetValueOrDefault(group.Key.LotId), arNumbers.GetValueOrDefault(group.Key.LotId),
                    group.Sum(row => row.Value), group.Key.Unit)))
                .OrderBy(row => row.Lot.BatchNumber).ThenBy(row => row.Lot.MaterialBatchId)
                .ToLookup(row => row.MaterialId, row => row.Lot);
        return new(StoreStock.Totals(shelves), Lots(free), Lots(reserved));
    }
}
