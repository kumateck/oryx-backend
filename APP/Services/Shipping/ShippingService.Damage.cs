using APP.Services.FinishedGoods;
using APP.Services.Production;
using APP.Utils;
using DOMAIN.Entities.CommercialTransactions;
using DOMAIN.Entities.FinishedGoods;
using DOMAIN.Entities.ProductionOrders;
using DOMAIN.Entities.Shipping;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Shipping;

public sealed partial class ShippingService
{
    /// <summary>
    /// Takes the packs damaged in this loading off their packing list and out of stock, and sends them back to the department
    /// that made them. The customer order and the invoice do not change: the packs are owed until they are replaced.
    /// </summary>
    private async Task<Error> SendBackDamaged(LoadingRecord record, IEnumerable<CreateLoadingRecordLine> requested)
    {
        var notes = requested.ToDictionary(line => (line.AllocateProductionOrderId, line.FinishedGoodsTransferNoteId), line => line.DamageNotes?.Trim());
        var offset = 0;
        foreach (var line in record.Lines.Where(line => line.DamagedPacks > 0))
        {
            var list = await ListsWithStock.FirstAsync(item => item.Id == line.AllocateProductionOrderId);
            var left = line.DamagedPacks;
            foreach (var product in list.Products.Where(product => product.ProductId == line.ProductId && product.ProductPackingId == line.ProductPackingId))
                foreach (var held in product.FulfilledQuantities.Where(held => held.FinishedGoodsTransferNoteId == line.FinishedGoodsTransferNoteId).ToList())
                {
                    var taken = Math.Min(left, held.Quantity);
                    left -= taken;
                    held.Quantity -= taken; held.YieldQuantity = held.Quantity * held.UnitsPerPack;
                    if (held.Quantity == 0) product.FulfilledQuantities.Remove(held);
                }
            if (left > 0) return FinishedGoodsStock.Changed;
            var note = await Notes.FirstAsync(item => item.Id == line.FinishedGoodsTransferNoteId);
            var yield = line.DamagedPacks * line.UnitsPerPack;
            if (yield > note.ReservedQuantity || yield > note.PhysicalQuantity)
                return Error.Validation("Loading.Stock", $"Batch {note.BatchManufacturingRecord?.BatchNumber} no longer holds the damaged packs. Reconcile it first.");
            note.AllocatedQuantity -= yield;
            note.AdjustmentQuantity -= yield;
            var damage = await FinishedGoodsRepackagings.New(context, note, FinishedGoodsRepackagingSource.Loading, yield, 0, notes[(line.AllocateProductionOrderId, line.FinishedGoodsTransferNoteId)], offset++);
            damage.LoadingRecordId = record.Id;
            damage.AllocateProductionOrderId = list.Id;
            damage.UnitsPerPack = line.UnitsPerPack;
            context.FinishedGoodsRepackagings.Add(damage);
            await FinishedGoodsStock.Post(context, note, -yield, "FgLoadingDamage", damage.Id.ToString(), context.CurrentActorId ?? Guid.Empty,
                $"Damaged while loading {record.Code}; sent back for repackaging {damage.Code}");
        }
        return null;
    }

    /// <summary>Loads packs from stock in place of damaged ones: the same batch when it has more, or another released batch of the same product and style.</summary>
    private async Task<Error> Replace(LoadingRecord record, CommercialTransaction transaction, IReadOnlyCollection<LoadingReplacementRequest> replacements)
    {
        if (replacements.Count == 0) return null;
        if (replacements.Select(item => (item.AllocateProductionOrderId, item.FinishedGoodsTransferNoteId)).Distinct().Count() != replacements.Count)
            return Error.Validation("Loading.Replacement", "Choose each replacement batch once per packing list.");
        var listIds = transaction.PackingLists.Where(item => item.ReleasedAt == null).Select(item => item.AllocateProductionOrderId).ToList();
        var saved = await context.FinishedGoodsRepackagings.Include(item => item.FinishedGoodsTransferNote)
            .Where(item => item.Source == FinishedGoodsRepackagingSource.Loading && item.AllocateProductionOrderId != null && listIds.Contains(item.AllocateProductionOrderId.Value))
            .OrderBy(item => item.CreatedAt).ThenBy(item => item.Code).ToListAsync();
        var damages = saved.Concat(context.ChangeTracker.Entries<FinishedGoodsRepackaging>().Where(entry => entry.State == EntityState.Added).Select(entry => entry.Entity)).ToList();
        foreach (var wanted in replacements)
        {
            if (wanted.Packs <= 0 || wanted.Packs != decimal.Truncate(wanted.Packs)) return Error.Validation("Loading.Replacement", "Replace with a whole number of packs.");
            var list = listIds.Contains(wanted.AllocateProductionOrderId) ? await ListsWithStock.FirstOrDefaultAsync(item => item.Id == wanted.AllocateProductionOrderId) : null;
            var product = list?.Products.FirstOrDefault(item => item.ProductPackingId == wanted.ProductPackingId);
            if (product is null || Swappable(list) is not null) return Error.Validation("Loading.Replacement", "The replacement is not for a packing list on this transaction.");
            var owing = damages.Where(item => item.AllocateProductionOrderId == list.Id && PackingOf(item) == wanted.ProductPackingId && Owing(item) > 0).ToList();
            if (wanted.Packs > owing.Sum(Owing))
                return Error.Validation("Loading.Replacement", $"{list.Code} is owed {owing.Sum(Owing):0.####} damaged packs of {product.Product?.Name}. Replace at most that.");
            var note = await Notes.FirstOrDefaultAsync(item => item.Id == wanted.FinishedGoodsTransferNoteId);
            if (note?.BatchManufacturingRecord?.ProductionScheduleProduct?.ProductId != product.ProductId || note.ProductPackingId != product.ProductPackingId)
                return Error.Validation("Loading.Replacement", "The replacement batch must be the same product and packing style.");
            if (FinishedGoodsStock.Eligible(note) is { } problem) return problem;
            if (FinishedGoodsStock.HeldForAnother(note, transaction.CustomerId) is { } kept) return kept;
            if (FinishedGoodsUnits.UnitsPerPack(note) is not (> 0 and var units)) return Error.Validation("Loading.Packing", PackConversion.CannotConvert(note.ProductPacking));
            var yield = wanted.Packs * units;
            if (note.AvailableQuantity < yield) return Error.Validation("Loading.Replacement", $"Batch {note.BatchManufacturingRecord?.BatchNumber} does not have the packs free.");
            note.AllocatedQuantity += yield;
            var held = product.FulfilledQuantities.FirstOrDefault(item => item.FinishedGoodsTransferNoteId == note.Id);
            if (held is null)
                product.FulfilledQuantities.Add(new AllocateProductQuantity { FinishedGoodsTransferNoteId = note.Id, Quantity = wanted.Packs, YieldQuantity = yield, UnitsPerPack = units });
            else { held.Quantity += wanted.Packs; held.YieldQuantity = held.Quantity * held.UnitsPerPack; }
            var line = new LoadingRecordLine
            {
                Id = Guid.NewGuid(), LoadingRecordId = record.Id, AllocateProductionOrderId = list.Id, ProductId = product.ProductId, ProductPackingId = product.ProductPackingId,
                FinishedGoodsTransferNoteId = note.Id, PlannedPacks = wanted.Packs, LoadedPacks = wanted.Packs, UnitsPerPack = units, IsReplacement = true,
            };
            record.Lines.Add(line);
            context.Entry(line).State = EntityState.Added;
            // The oldest damage is made good first.
            var left = wanted.Packs;
            foreach (var damage in owing)
            {
                var settled = Math.Min(left, Owing(damage));
                damage.ReplacedPacks += settled;
                left -= settled;
            }
        }
        return null;
    }

    private static decimal Owing(FinishedGoodsRepackaging damage) => damage.UnitsPerPack > 0 ? damage.DamagedQuantity / damage.UnitsPerPack - damage.ReplacedPacks : 0;

    private Guid? PackingOf(FinishedGoodsRepackaging damage) =>
        (damage.FinishedGoodsTransferNote ?? context.FinishedGoodsTransferNotes.Local.FirstOrDefault(note => note.Id == damage.FinishedGoodsTransferNoteId))?.ProductPackingId;

    /// <summary>The packs damaged while loading that each packing list is still owed.</summary>
    private async Task<List<FinishedGoodsRepackaging>> Unreplaced(IReadOnlyCollection<Guid> listIds) =>
        (await context.FinishedGoodsRepackagings.AsNoTracking().Include(item => item.FinishedGoodsTransferNote)
            .Where(item => item.Source == FinishedGoodsRepackagingSource.Loading && item.AllocateProductionOrderId != null && listIds.Contains(item.AllocateProductionOrderId.Value))
            .ToListAsync()).Where(item => Owing(item) > 0).ToList();

    private async Task<List<OwedPacksDto>> Owed(CommercialTransaction transaction)
    {
        var ids = transaction.PackingLists.Where(item => item.ReleasedAt == null).Select(item => item.AllocateProductionOrderId).ToList();
        var damages = await Unreplaced(ids);
        if (damages.Count == 0) return [];
        var lists = await ListsWithStock.AsNoTracking().Where(list => ids.Contains(list.Id) && list.CancelledAt == null).ToListAsync();
        return damages.GroupBy(item => (List: item.AllocateProductionOrderId!.Value, Packing: PackingOf(item))).Select(group =>
        {
            var list = lists.FirstOrDefault(item => item.Id == group.Key.List);
            var product = list?.Products.FirstOrDefault(item => item.ProductPackingId == group.Key.Packing);
            return product is null ? null : new OwedPacksDto
            {
                AllocateProductionOrderId = list.Id, PackingListCode = list.Code, ProductId = product.ProductId, ProductName = product.Product?.Name,
                ProductPackingId = product.ProductPackingId, PackingStyle = product.ProductPacking?.Name, PacksPerShipper = product.ProductPacking?.PackPerShipper,
                Packs = group.Sum(Owing),
            };
        }).Where(item => item is not null).OrderBy(item => item.PackingListCode).ThenBy(item => item.ProductName).ToList();
    }

    /// <summary>Free packs of these packing styles that the customer may have, earliest expiry first.</summary>
    private async Task<List<ReplacementStockDto>> FreeStock(IReadOnlyCollection<Guid?> packings, Guid customerId) =>
        (await Notes.AsNoTracking().Where(note => packings.Contains(note.ProductPackingId) && note.Approved && !note.IsOnHold && !note.RequiresStockReconciliation).ToListAsync())
        .Where(note => FinishedGoodsStock.Eligible(note) is null && FinishedGoodsStock.HeldForAnother(note, customerId) is null)
        .Select(note => new ReplacementStockDto
        {
            FinishedGoodsTransferNoteId = note.Id, ProductPackingId = note.ProductPackingId, BatchNumber = note.BatchManufacturingRecord?.BatchNumber,
            ExpiryDate = note.BatchManufacturingRecord?.ExpiryDate,
            AvailablePacks = FinishedGoodsUnits.UnitsPerPack(note) is > 0 and var units ? decimal.Floor(note.AvailableQuantity / units) : 0,
        }).Where(note => note.AvailablePacks > 0).OrderBy(note => note.ExpiryDate).ThenBy(note => note.BatchNumber).ToList();
}
