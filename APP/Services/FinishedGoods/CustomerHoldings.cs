using APP.Utils;
using DOMAIN.Entities.FinishedGoods;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.Shipping;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;

namespace APP.Services.FinishedGoods;

/// <summary>
/// Which customer has how many packs of a batch: what was dispatched to them and what other customers passed on to them, less what
/// they returned or passed on. Read by transfer note, which fixes the batch and packing style. All quantities are packs.
/// </summary>
internal static class CustomerHoldings
{
    internal sealed record Holding(Guid NoteId, Guid CustomerId, decimal Dispatched, decimal Returned, decimal SentBack, decimal In, decimal Out, decimal Held, decimal Refusable);

    /// <summary>Every dispatch of the notes to a customer: on a waybill, or on the packing list itself before loading records existed.</summary>
    internal static async Task<List<BatchConsignmentDto>> Consignments(ApplicationDbContext db, IReadOnlyCollection<Guid> noteIds)
    {
        var rows = await db.ShipmentWaybillLines.AsNoTracking()
            .Where(line => line.ShipmentWaybill.DeletedAt == null && line.ShipmentWaybill.Status != ShipmentWaybillStatus.ReadyForDispatch
                && noteIds.Contains(line.LoadingRecordLine.FinishedGoodsTransferNoteId))
            .Select(line => new BatchConsignmentDto
            {
                FinishedGoodsTransferNoteId = line.LoadingRecordLine.FinishedGoodsTransferNoteId, CustomerId = line.ShipmentWaybill.LoadingRecord.CustomerId,
                PackingListId = line.LoadingRecordLine.AllocateProductionOrderId, LoadingCode = line.ShipmentWaybill.LoadingRecord.Code, WaybillCode = line.ShipmentWaybill.Code,
                DispatchedAt = line.ShipmentWaybill.DispatchedAt, DeliveredAt = line.ShipmentWaybill.Status == ShipmentWaybillStatus.Delivered ? line.ShipmentWaybill.PodRecordedAt : null,
                DispatchedPacks = line.LoadedPacks,
                ReceivedPacks = line.ShipmentWaybill.Status == ShipmentWaybillStatus.Delivered ? line.DeliveredPacks ?? line.LoadedPacks : line.LoadedPacks,
            }).ToListAsync();
        rows = rows.Where(row => row.DispatchedPacks > 0).ToList();
        var lists = await db.AllocateProductionOrders.IgnoreAutoIncludes().AsNoTracking().AsSplitQuery()
            .Include(item => item.ProductionOrder).Include(item => item.Products).ThenInclude(item => item.FulfilledQuantities)
            .Where(item => item.DispatchedAt != null && item.CancelledAt == null
                && item.Products.Any(product => product.FulfilledQuantities.Any(line => noteIds.Contains(line.FinishedGoodsTransferNoteId)))
                && !db.ShipmentWaybillLines.Any(line => line.LoadingRecordLine.AllocateProductionOrderId == item.Id && line.ShipmentWaybill.DeletedAt == null)).ToListAsync();
        if (lists.Count == 0) return rows;
        var listIds = lists.Select(item => item.Id).ToList();
        var waybills = (await db.ProductionOrderWaybills.AsNoTracking().Where(item => !item.Voided && listIds.Contains(item.AllocateProductionOrderId))
            .Select(item => new { item.AllocateProductionOrderId, item.Code, item.CreatedAt }).ToListAsync()).ToLookup(item => item.AllocateProductionOrderId);
        foreach (var list in lists.Where(item => item.ProductionOrder is not null))
            foreach (var sent in list.Products.SelectMany(product => product.FulfilledQuantities).Where(line => noteIds.Contains(line.FinishedGoodsTransferNoteId))
                         .GroupBy(line => line.FinishedGoodsTransferNoteId))
                rows.Add(new BatchConsignmentDto
                {
                    FinishedGoodsTransferNoteId = sent.Key, CustomerId = list.ProductionOrder.CustomerId, PackingListId = list.Id, DispatchedAt = list.DispatchedAt, DeliveredAt = list.DeliveredAt,
                    WaybillCode = waybills[list.Id].OrderByDescending(item => item.CreatedAt).FirstOrDefault()?.Code, DispatchedPacks = sent.Sum(line => line.Quantity), ReceivedPacks = sent.Sum(line => line.Quantity),
                });
        return rows.Where(row => row.DispatchedPacks > 0).ToList();
    }

    internal static async Task<List<Holding>> Load(ApplicationDbContext db, IReadOnlyCollection<Guid> noteIds, IReadOnlyCollection<BatchConsignmentDto> consignments = null)
    {
        consignments ??= await Consignments(db, noteIds);
        var exceptions = await db.FinishedGoodsExceptions.AsNoTracking()
            .Where(item => noteIds.Contains(item.FinishedGoodsTransferNoteId) && item.CustomerId != null && item.CancelledAt == null)
            .Select(item => new { item.FinishedGoodsTransferNoteId, CustomerId = item.CustomerId.Value, item.Type, item.Packs, item.SentBackPacks, item.RecallRecoveryId }).ToListAsync();
        var transfers = await db.CustomerStockTransfers.AsNoTracking().Where(item => noteIds.Contains(item.FinishedGoodsTransferNoteId))
            .Select(item => new { item.FinishedGoodsTransferNoteId, item.FromCustomerId, item.ToCustomerId, item.Packs }).ToListAsync();
        // Packs recovered on the recall page itself, not through an exception.
        var linked = exceptions.Select(item => item.RecallRecoveryId).OfType<Guid>().ToHashSet();
        var recovered = (await db.FinishedGoodsRecallRecoveries.AsNoTracking().Where(item => noteIds.Contains(item.FinishedGoodsTransferNoteId))
            .Select(item => new { item.Id, item.FinishedGoodsTransferNoteId, item.AllocationId, item.Quantity }).ToListAsync()).Where(item => !linked.Contains(item.Id)).ToList();
        var units = new Dictionary<Guid, decimal?>();
        if (recovered.Count > 0)
            foreach (var note in await Notes(db).AsNoTracking().Where(item => noteIds.Contains(item.Id)).ToListAsync()) units[note.Id] = FinishedGoodsUnits.UnitsPerPack(note);

        var keys = consignments.Select(item => (Note: item.FinishedGoodsTransferNoteId, Customer: item.CustomerId))
            .Concat(transfers.Select(item => (Note: item.FinishedGoodsTransferNoteId, Customer: item.ToCustomerId))).Distinct();
        return keys.Select(key =>
        {
            var sent = consignments.Where(item => item.FinishedGoodsTransferNoteId == key.Note && item.CustomerId == key.Customer).ToList();
            var back = exceptions.Where(item => item.FinishedGoodsTransferNoteId == key.Note && item.CustomerId == key.Customer).ToList();
            var refused = back.Where(item => Refusal(item.Type)).Sum(item => item.Packs);
            var listIds = sent.Select(item => item.PackingListId).ToHashSet();
            var other = back.Where(item => !Refusal(item.Type)).Sum(item => item.Packs)
                + (units.GetValueOrDefault(key.Note) is > 0 and var size
                    ? recovered.Where(item => item.FinishedGoodsTransferNoteId == key.Note && listIds.Contains(item.AllocationId)).Sum(item => item.Quantity) / size : 0);
            var dispatched = sent.Sum(item => item.DispatchedPacks);
            var incoming = transfers.Where(item => item.FinishedGoodsTransferNoteId == key.Note && item.ToCustomerId == key.Customer).Sum(item => item.Packs);
            var outgoing = transfers.Where(item => item.FinishedGoodsTransferNoteId == key.Note && item.FromCustomerId == key.Customer).Sum(item => item.Packs);
            var sentBack = back.Sum(item => item.SentBackPacks);
            var had = dispatched + incoming + sentBack - outgoing - other;
            // Packs short on delivery were never with the customer; the ones that came back damaged or rejected are usually those.
            var shortfall = sent.Sum(item => item.DispatchedPacks - item.ReceivedPacks);
            return new Holding(key.Note, key.Customer, dispatched, refused + other, sentBack, incoming, outgoing,
                Math.Max(0, had - Math.Max(shortfall, refused)), Math.Max(0, had - refused));
        }).ToList();
    }

    /// <summary>Packs that can come back without the customer ever having accepted them.</summary>
    internal static bool Refusal(FinishedGoodsExceptionType type) => type is FinishedGoodsExceptionType.TransportDamage or FinishedGoodsExceptionType.ProductRejection;

    /// <summary>Transfer notes with what turning their base units into packs needs, and the batch and product.</summary>
    internal static IQueryable<FinishedGoodsTransferNote> Notes(ApplicationDbContext db) => db.FinishedGoodsTransferNotes.IgnoreAutoIncludes().AsSplitQuery()
        .Include(note => note.ProductPacking).ThenInclude(packing => packing.PackingLists).ThenInclude(row => row.Uom)
        .Include(note => note.BatchManufacturingRecord).ThenInclude(batch => batch.ProductionScheduleProduct).ThenInclude(batch => batch.Product).ThenInclude(product => product.Department);

    internal static string Style(FinishedGoodsTransferNote note) => note?.ProductPacking?.Name ?? note?.PackingStyleSnapshot;

    /// <summary>The next code of the day, as in EX-261223-001.</summary>
    internal static async Task<string> NextCode(string kind, IQueryable<string> codes)
    {
        var prefix = $"{kind}-{DateTime.UtcNow:yyMMdd}-";
        var taken = await codes.Where(code => code != null && code.StartsWith(prefix)).ToListAsync();
        return $"{prefix}{taken.Select(code => int.TryParse(code[prefix.Length..], out var number) ? number : 0).DefaultIfEmpty(0).Max() + 1:000}";
    }

    internal static string NotHeld(string customer, string batch, decimal held) => held <= 0
        ? $"{customer} has no packs of batch {batch}." : $"{customer} has {held:0.####} packs of batch {batch}. Enter at most that.";
}
