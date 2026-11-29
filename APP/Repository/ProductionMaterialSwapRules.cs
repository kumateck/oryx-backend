using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.Requisitions;
using DOMAIN.Entities.Warehouses;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

/// <summary>Swapping a repaired allocation must not retarget issued stock or only part of a held row.</summary>
internal static class ProductionMaterialSwapRules
{
    internal static async Task<Result> Validate(ApplicationDbContext context, CreateSwapRequest request)
    {
        if (!request.StockRequisitionId.HasValue && !request.ProductionScheduleProductId.HasValue) return Result.Success();
        if (request.StockRequisitionId.HasValue && request.ProductionScheduleProductId.HasValue)
            return Error.Validation("Swap.Source", "Swap either a requisition's or a started batch's reserved stock, not both.");
        if (request.FirstWarehouseId == request.SecondWarehouseId)
            return Error.Validation("Swap.Warehouses", "Choose two different warehouses.");
        Guid batchId;
        // The materials and units the swap may retarget: the requisition's lines, or what is reserved for the batch.
        List<Guid> lineMaterials;
        if (request.StockRequisitionId.HasValue)
        {
            var requisition = await context.Requisitions.IgnoreAutoIncludes().AsNoTracking().Include(item => item.Items)
                .SingleOrDefaultAsync(item => item.Id == request.StockRequisitionId);
            if (requisition?.RequisitionType != RequisitionType.Stock)
                return Error.Validation("Swap.Requisition", "The stock requisition was not found.");
            if (requisition.Status == RequestStatus.Completed || requisition.Items.Any(item => item.Status == RequestStatus.Completed || item.QuantityReceived > 0)
                || await context.StockRequisitionIssues.IgnoreQueryFilters().AnyAsync(item => item.RequisitionId == requisition.Id)
                || await context.BinCardInformation.IgnoreQueryFilters().AnyAsync(item => item.RequisitionId == requisition.Id && item.QuantityIssued > 0)
                || await context.MaterialBatchReservedQuantities.IgnoreQueryFilters().AnyAsync(item => item.ProductionScheduleProductId == requisition.ProductionScheduleProductId
                    && item.DeletedAt != null && item.ReleasedAt == null && requisition.Items.Select(line => line.MaterialId).Contains(item.MaterialBatch.MaterialId)))
                return Error.Conflict("Swap.Issued", "Issued or consumed material cannot be retargeted by a stock swap.");
            if (!requisition.ProductionScheduleProductId.HasValue) return Result.Success();
            batchId = requisition.ProductionScheduleProductId.Value;
            lineMaterials = requisition.Items.Select(line => line.MaterialId).ToList();
        }
        else
        {
            batchId = request.ProductionScheduleProductId!.Value;
            var stock = context.Requisitions.IgnoreQueryFilters().Where(item => item.ProductionScheduleProductId == batchId && item.RequisitionType == RequisitionType.Stock);
            if (!await context.ProductionScheduleProducts.IgnoreQueryFilters().AnyAsync(item => item.Id == batchId && !item.Cancelled))
                return Error.Validation("Swap.Batch", "The production batch was not found.");
            if (await stock.AnyAsync(item => item.Status == RequestStatus.Completed || item.Items.Any(line => line.Status == RequestStatus.Completed || line.QuantityReceived > 0))
                || await context.StockRequisitionIssues.IgnoreQueryFilters().AnyAsync(issue => stock.Any(item => item.Id == issue.RequisitionId))
                || await context.MaterialBatchReservedQuantities.IgnoreQueryFilters().AnyAsync(item => item.ProductionScheduleProductId == batchId && item.DeletedAt != null && item.ReleasedAt == null))
                return Error.Conflict("Swap.Issued", "Issued or consumed material cannot be retargeted by a stock swap.");
            lineMaterials = await context.MaterialBatchReservedQuantities.IgnoreQueryFilters().AsNoTracking()
                .Where(item => item.ProductionScheduleProductId == batchId && item.DeletedAt == null && item.ReleasedAt == null && item.Quantity > 0)
                .Select(item => item.MaterialBatch.MaterialId).Distinct().ToListAsync();
        }
        // Only a material kind with an applied configuration has allocations to protect (packaging may be configured later).
        if (!await context.ProductionMaterialConfigurations.AnyAsync(item =>
                item.ProductionScheduleProductId == batchId
                && context.Materials.Any(material => lineMaterials.Contains(material.Id) && material.Kind == item.Kind))) return Result.Success();
        var first = request.FirstSwapShelfMaterialBatches;
        var second = request.SecondSwapShelfMaterialBatches;
        if (first.Count == 0 || second.Count == 0 || first.GroupBy(item => item.ShelfMaterialBatchId).Any(group => group.Count() != 1)
            || second.GroupBy(item => item.ShelfMaterialBatchId).Any(group => group.Count() != 1))
            return Error.Validation("Swap.Selection", "Select each complete source allocation and replacement shelf once.");
        var ids = first.Concat(second).Select(item => item.ShelfMaterialBatchId).ToList();
        var shelves = await context.ShelfMaterialBatches.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking()
            .Include(item => item.MaterialBatch).ThenInclude(item => item.Material)
            .Include(item => item.WarehouseLocationShelf).ThenInclude(item => item.WarehouseLocationRack)
                .ThenInclude(item => item.WarehouseLocation)
            .Where(item => ids.Contains(item.Id) && item.DeletedAt == null && item.MaterialBatch.DeletedAt == null).ToDictionaryAsync(item => item.Id);
        // Only live holds count: a released or issued hold is history and must not make a current one look ambiguous.
        var reservations = await context.MaterialBatchReservedQuantities.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking()
            .Where(item => item.ProductionScheduleProductId == batchId && item.DeletedAt == null && item.ReleasedAt == null).ToListAsync();
        foreach (var item in first)
        {
            if (!shelves.TryGetValue(item.ShelfMaterialBatchId, out var shelf)
                || shelf.MaterialBatchId != item.MaterialBatchId || shelf.UoMId != item.UoMId || item.Quantity <= 0 || shelf.Quantity < item.Quantity
                || shelf.WarehouseLocationShelf.WarehouseLocationRack.WarehouseLocation.WarehouseId != request.FirstWarehouseId
                || !lineMaterials.Contains(shelf.MaterialBatch.MaterialId)
                // One live hold on that lot and shelf, in the same unit, covering at least the quantity swapped. A swap may
                // take part of a hold (the earlier batch elsewhere may hold less); approval then splits the hold.
                || reservations.Count(row => row.MaterialBatchId == item.MaterialBatchId && row.WarehouseLocationShelfId == shelf.WarehouseLocationShelfId) != 1
                || reservations.Single(row => row.MaterialBatchId == item.MaterialBatchId && row.WarehouseLocationShelfId == shelf.WarehouseLocationShelfId) is var hold
                    && (hold.UoMId != item.UoMId || hold.Quantity < item.Quantity))
                return Error.Conflict("Swap.StaleAllocation", "The allocation changed. Reload and select a complete current allocation before swapping.");
        }
        var replacementIds = second.Select(item => item.MaterialBatchId).ToList();
        var otherHolds = await ProductionMaterialAllocator.UnissuedReservations(context).IgnoreAutoIncludes().AsNoTracking()
            .Where(item => replacementIds.Contains(item.MaterialBatchId)).ToListAsync();
        foreach (var item in second)
        {
            if (!shelves.TryGetValue(item.ShelfMaterialBatchId, out var shelf)
                || shelf.MaterialBatchId != item.MaterialBatchId || shelf.UoMId != item.UoMId || item.Quantity <= 0
                || shelf.WarehouseLocationShelf.WarehouseLocationRack.WarehouseLocation.WarehouseId != request.SecondWarehouseId
                || shelf.MaterialBatch.Status != BatchStatus.Available
                || MaterialValidity.IsExpired(shelf.MaterialBatch, DateTime.UtcNow))
                return Error.Conflict("Swap.Replacement", "The replacement shelf, units or stock eligibility changed. Reload before swapping.");
            var held = otherHolds.Where(row => row.MaterialBatchId == item.MaterialBatchId && row.WarehouseLocationShelfId == shelf.WarehouseLocationShelfId).ToList();
            if (held.Any(row => row.UoMId != item.UoMId) || shelf.Quantity - held.Sum(row => row.Quantity) < item.Quantity)
                return Error.Conflict("Swap.Reserved", "The replacement is reserved for another batch or there is too little stock on the shelf.");
        }
        return Result.Success();
    }

    internal static Result ValidateBalance(CreateSwapRequest request, IReadOnlyDictionary<Guid, ShelfMaterialBatch> shelves)
    {
        var incomingByMaterial = new Dictionary<Guid, CreateSwapShelfMaterialBatch>();
        foreach (var line in request.SecondSwapShelfMaterialBatches)
        {
            var materialId = shelves[line.ShelfMaterialBatchId].MaterialBatch.MaterialId;
            if (!incomingByMaterial.TryAdd(materialId, line))
                return Error.Validation("Swap.DuplicateMaterial", "Each material can only appear once on each side of a swap.");
        }

        var outgoingMaterials = new HashSet<Guid>();
        foreach (var line in request.FirstSwapShelfMaterialBatches)
        {
            var from = shelves[line.ShelfMaterialBatchId];
            var material = from.MaterialBatch.Material;
            if (!outgoingMaterials.Add(material.Id))
                return Error.Validation("Swap.DuplicateMaterial", "Each material can only appear once on each side of a swap.");
            if (!incomingByMaterial.TryGetValue(material.Id, out var replacement))
                return Error.Validation("Swap.MaterialMismatch", "The same materials must appear on both sides of a swap.");
            var to = shelves[replacement.ShelfMaterialBatchId];

            if (from.UoMId == to.UoMId)
            {
                if (line.Quantity != replacement.Quantity)
                    return Error.Validation("Swap.QuantityMismatch", "The quantities for each material must be equal.");
                continue;
            }

            var expected = MaterialDensity.Convert(line.Quantity, from.UoM?.Symbol, to.UoM?.Symbol, material.DensityGramsPerMilliliter);
            if (expected is not > 0)
                return Error.Validation("Swap.Units", "The shelf units cannot be reconciled. Verify the material density and shelf units.");
            if (!MaterialDensity.ConvertedQuantitiesMatch(expected.Value, replacement.Quantity))
                return Error.Validation("Swap.QuantityMismatch", "The quantities for each material must be equivalent in the two shelf units.");
        }
        return Result.Success();
    }
}
