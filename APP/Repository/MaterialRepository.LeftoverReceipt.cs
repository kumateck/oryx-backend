using APP.Services.Authorization;
using APP.Utils;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.Warehouses;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

public partial class MaterialRepository
{
    /// <summary>
    /// Shelves a leftover that production returned after a batch. Everything issued was counted as used when the step started, so
    /// the leftover first comes off what was used on the production floor, then moves from that floor to the store.
    /// </summary>
    private Task<Result> ReceiveLeftover(SupplyMaterialBatchRequest request, Guid actor) =>
        ProductionMaterialTransaction.Run(context, async () =>
        {
            var note = await context.MaterialReturnNotes.IgnoreQueryFilters().IgnoreAutoIncludes()
                .Include(row => row.ProductionScheduleProduct).ThenInclude(row => row.Product)
                .Include(row => row.PartialReturns).ThenInclude(row => row.UoM)
                .SingleOrDefaultAsync(row => row.Id == request.MaterialReturnNoteId && row.DeletedAt == null);
            var lines = note?.PartialReturns.Where(row => row.DeletedAt == null && row.MaterialBatchId == request.MaterialBatchId).ToList();
            var lot = await context.MaterialBatches.IgnoreAutoIncludes().Include(row => row.Material).Include(row => row.UoM)
                .SingleOrDefaultAsync(row => row.Id == request.MaterialBatchId);
            if (note is null || lot is null || lines is null || lines.Count == 0)
                return Error.NotFound("LeftoverReturn.NotFound", "The material is not on this return note.");
            var key = lot.Material.Kind == MaterialKind.Raw
                ? PermissionKeys.CanAssignRawMaterialsStockToShelves : PermissionKeys.CanAssignPackagingMaterialsStockToShelves;
            async Task<bool> Allowed() => (await CurrentPermissionSet.Load(context, actor)).Contains(key);
            var department = await context.Users.Where(row => row.Id == actor && !row.IsDisabled).Select(row => row.DepartmentId).SingleOrDefaultAsync();
            if (!await Allowed() || !department.HasValue || department != note.ProductionScheduleProduct.Product.DepartmentId)
                return Error.Forbidden("LeftoverReturn.Permission", "You cannot receive this material return in your department.");
            var waiting = lines.Where(row => !row.Returned).ToList();
            if (waiting.Count == 0) return Error.Conflict("LeftoverReturn.Received", "This leftover is already back on the shelves.");

            var moves = request.ShelfMaterialBatches;
            if (moves is not { Count: > 0 } || moves.Any(row => row.Quantity <= 0)
                || moves.Select(row => row.WarehouseLocationShelfId).Distinct().Count() != moves.Count)
                return Error.Validation("LeftoverReturn.Shelves", "Choose distinct shelves and positive quantities.");
            // The same lot can be on the note twice, so the quantity and unit say which line is being shelved.
            var line = waiting.FirstOrDefault(row => row.Quantity == moves.Sum(move => move.Quantity)
                && moves.All(move => move.UomId is null || move.UomId == (row.UoMId ?? lot.UoMId)));
            if (line is null)
                return Error.Validation("LeftoverReturn.Quantity", "Put exactly the returned quantity on the shelves, in the unit on the return note.");

            var allocation = await context.MaterialBatchReservedQuantities.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking()
                .Where(row => row.ReleasedAt == null && row.MaterialBatchId == lot.Id && row.ProductionScheduleProductId == note.ProductionScheduleProductId)
                .OrderByDescending(row => row.CreatedAt).ThenBy(row => row.Id).FirstOrDefaultAsync();
            if (allocation is null)
                return Error.Conflict("LeftoverReturn.IssueEvidence", "This lot was not issued to the batch on the return note.");
            var density = allocation.DensityGramsPerMilliliter ?? await MaterialDensity.Load(context, lot.MaterialId);
            if (MaterialDensity.Convert(line.Quantity, line.UoM?.Symbol ?? lot.UoM.Symbol, lot.UoM.Symbol, density) is not { } total)
                return Error.Conflict("LeftoverReturn.Unit", "The returned quantity cannot be converted to this lot's stock unit.");
            // Unlimited materials keep no used total, only the entries.
            if (!lot.Material.IsUnlimited && lot.ConsumedQuantity < total)
                return Error.Conflict("LeftoverReturn.NotUsed", "The leftover is more than what was recorded as used from this lot. Reconcile the lot's consumption first.");

            var type = lot.Material.Kind == MaterialKind.Raw ? WarehouseType.RawMaterialStorage : WarehouseType.PackagedStorage;
            var shelfIds = moves.Select(row => row.WarehouseLocationShelfId).ToList();
            var stores = await context.WarehouseLocationShelves.IgnoreQueryFilters().IgnoreAutoIncludes()
                .Where(row => shelfIds.Contains(row.Id) && row.DeletedAt == null && row.WarehouseLocationRack.DeletedAt == null
                    && row.WarehouseLocationRack.WarehouseLocation.DeletedAt == null
                    && row.WarehouseLocationRack.WarehouseLocation.Warehouse.DeletedAt == null
                    && row.WarehouseLocationRack.WarehouseLocation.Warehouse.DepartmentId == department
                    && row.WarehouseLocationRack.WarehouseLocation.Warehouse.Type == type)
                .Select(row => new { row.Id, row.WarehouseLocationRack.WarehouseLocation.WarehouseId })
                .ToDictionaryAsync(row => row.Id, row => row.WarehouseId);
            if (stores.Count != moves.Count)
                return Error.Validation("LeftoverReturn.ShelfWarehouse", "Choose active shelves in your department's store for this kind of material.");
            var existing = await context.ShelfMaterialBatches.Where(row => row.MaterialBatchId == lot.Id && shelfIds.Contains(row.WarehouseLocationShelfId)).ToListAsync();
            if (existing.Any(row => row.UoMId.HasValue && row.UoMId != lot.UoMId)
                || existing.GroupBy(row => row.WarehouseLocationShelfId).Any(group => group.Count() > 1))
                return Error.Conflict("LeftoverReturn.ShelfUnit", "The shelf's stock unit or duplicate entries need reconciliation first.");

            var now = DateTime.UtcNow;
            var remaining = total;
            var placed = new List<(Guid Warehouse, decimal Quantity)>();
            for (var index = 0; index < moves.Count; index++)
            {
                var move = moves[index];
                // The last shelf takes any division remainder, so the shelves add up to exactly the leftover.
                var physical = index == moves.Count - 1 ? remaining : total * move.Quantity / line.Quantity;
                remaining -= physical;
                placed.Add((stores[move.WarehouseLocationShelfId], physical));
            }
            var byStore = placed.GroupBy(row => row.Warehouse).Select(group => (Warehouse: group.Key, Quantity: group.Sum(row => row.Quantity))).ToList();
            var ledger = await StockTransferLedger.Prepare(context, byStore.Select(row => new StockTransferLedger.Posting(lot, row.Warehouse, row.Quantity, 0,
                $"Leftover return · {note.BatchNumber} · {note.Id}", actor, now, density)));
            if (ledger.IsFailure) return ledger.Error;
            if (!await Allowed()) return Error.Forbidden("LeftoverReturn.Permission", "Your current permissions do not allow this receipt.");

            for (var index = 0; index < moves.Count; index++)
            {
                var move = moves[index];
                var shelf = existing.SingleOrDefault(row => row.WarehouseLocationShelfId == move.WarehouseLocationShelfId);
                if (shelf is null) context.ShelfMaterialBatches.Add(new() { MaterialBatchId = lot.Id, UoMId = lot.UoMId,
                    WarehouseLocationShelfId = move.WarehouseLocationShelfId, Quantity = placed[index].Quantity, Note = move.Note });
                else shelf.Quantity += placed[index].Quantity;
            }
            // A negative consumption keeps every total that adds up consumption entries in agreement with the lot.
            context.MaterialBatchEvents.Add(new() { BatchId = lot.Id, Quantity = -total, Type = EventType.Consumed, UserId = actor,
                ConsumptionWarehouseId = allocation.WarehouseId, ConsumedAt = now, ProductionScheduleProductId = note.ProductionScheduleProductId });
            foreach (var store in byStore)
            {
                context.MassMaterialBatchMovements.Add(new() { BatchId = lot.Id, FromWarehouseId = allocation.WarehouseId, ToWarehouseId = store.Warehouse,
                    Quantity = store.Quantity, MovedAt = now, MovedById = actor, MovementType = MovementType.ToWarehouse });
                context.MaterialBatchEvents.Add(new() { BatchId = lot.Id, Quantity = store.Quantity, Type = EventType.Moved, UserId = actor, CreatedAt = now,
                    ProductionScheduleProductId = note.ProductionScheduleProductId });
            }
            context.BinCardInformation.AddRange(ledger.Value);
            if (!lot.Material.IsUnlimited) lot.ConsumedQuantity -= total;
            lot.QuantityAssigned += total;
            // A lot marked used up has stock again.
            if (lot.Status == BatchStatus.Consumed) lot.Status = BatchStatus.Available;
            lot.ReturnDate = now;
            line.Returned = true;
            if (note.PartialReturns.Where(row => row.DeletedAt == null).All(row => row.Returned)) note.Status = MaterialReturnStatus.Completed;
            await context.SaveChangesAsync();
            return Result.Success();
        });
}
