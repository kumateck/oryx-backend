using APP.Extensions;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>
/// Goods bought from another company of the group. The dealing brings them into the books under the seller's batch, and the store
/// receives a batch of its own. A person says which belong together; from then on daily work moves the seller's batch.
/// </summary>
public sealed class FinanceGroupGoods(ApplicationDbContext db)
{
    private const string Bought = "group:";
    private static readonly Error NoLot = Error.NotFound("FinanceLedger.GroupGoods", "The goods were not found.");
    private static readonly Error NoLink = Error.NotFound("FinanceLedger.GroupGoodsLink", "The link was not found.");
    private static readonly FinanceDailyKind[] OfBatch = [FinanceDailyKind.MaterialReceived, FinanceDailyKind.MaterialDecided, FinanceDailyKind.MaterialCounted];

    // ---- Reading ----

    /// <param name="open">Only goods of which a part is not linked yet.</param>
    public async Task<Result<Paginateable<List<FinanceGroupGoodsDto>>>> List(Guid companyId, bool open, string searchQuery, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var search = searchQuery?.Trim().ToLower() ?? "";
        var rows = Goods(companyId).Where(item => search == "" || item.Lot.Number.ToLower().Contains(search) || item.Lot.ItemName.ToLower().Contains(search));
        rows = open ? rows.Where(item => item.Bought > item.Linked) : rows.Where(item => item.Bought > 0 || item.Links > 0);
        var found = await FinanceLedgerPages.Of(rows.OrderByDescending(item => item.Lot.CreatedAt).ThenBy(item => item.Lot.Id), page, pageSize);
        var ids = found.Data.Select(item => item.Lot.Id).ToList();
        var links = (await db.FinanceGroupGoodsLinks.AsNoTracking().IgnoreQueryFilters().Where(item => ids.Contains(item.LotId)).OrderBy(item => item.CreatedAt).Select(item => new { item.LotId, Dto = new FinanceGroupGoodsLinkDto
        {
            Id = item.Id, BatchId = item.MaterialBatchId, BatchNumber = item.MaterialBatch.BatchNumber, Material = item.MaterialBatch.Material.Name, GrnNumber = item.MaterialBatch.Grn.GrnNumber, Quantity = item.Quantity, Note = item.Note,
            CreatedAt = item.CreatedAt, CreatedBy = item.CreatedBy.FirstName + " " + item.CreatedBy.LastName, UndoneAt = item.UndoneAt, UndoneBy = item.UndoneBy == null ? null : item.UndoneBy.FirstName + " " + item.UndoneBy.LastName, UndoReason = item.UndoReason,
        } }).ToListAsync()).ToLookup(item => item.LotId, item => item.Dto);
        var sold = found.Data.Select(item => SellerLot(item.Lot.Key)).ToList();
        var sellers = await db.FinanceLots.AsNoTracking().Where(item => sold.Contains(item.Id)).Select(item => new { item.Id, item.Company.LegalName }).ToDictionaryAsync(item => item.Id, item => item.LegalName);
        return new Paginateable<List<FinanceGroupGoodsDto>>
        {
            PageIndex = found.PageIndex, PageCount = found.PageCount, TotalRecordCount = found.TotalRecordCount, NumberOfPagesToShow = found.NumberOfPagesToShow, StartPageIndex = found.StartPageIndex, StopPageIndex = found.StopPageIndex,
            Data = found.Data.Select(item => new FinanceGroupGoodsDto
            {
                LotId = item.Lot.Id, Number = item.Lot.Number, ItemName = item.Lot.ItemName, Unit = item.Lot.Unit, Seller = sellers.GetValueOrDefault(SellerLot(item.Lot.Key)), Bought = item.Bought, Linked = item.Linked, InQuarantine = item.InQuarantine,
                Links = links[item.Lot.Id].ToList(),
            }).ToList(),
        };
    }

    private sealed class Row
    {
        public FinanceLot Lot { get; init; }
        public decimal Bought { get; init; }
        public decimal Linked { get; init; }
        public decimal InQuarantine { get; init; }
        public int Links { get; init; }
    }

    private IQueryable<Row> Goods(Guid companyId) => db.FinanceLots.AsNoTracking().Where(lot => lot.CompanyId == companyId && lot.Key.StartsWith(Bought)).Select(lot => new Row
    {
        Lot = lot,
        // A cancelled dealing takes its goods back with the reversal of its entry.
        Bought = db.FinanceStockMoves.Where(move => move.LotId == lot.Id && (move.Entry.EventId != null && move.Entry.Event.Type == FinanceEventType.GroupGoodsBought
            || move.Entry.ReversesEntryId != null && move.Entry.ReversesEntry.EventId != null && move.Entry.ReversesEntry.Event.Type == FinanceEventType.GroupGoodsBought)).Sum(move => move.Quantity),
        Linked = db.FinanceGroupGoodsLinks.Where(link => link.LotId == lot.Id && link.UndoneAt == null).Sum(link => link.Quantity),
        InQuarantine = db.FinanceStockMoves.Where(move => move.LotId == lot.Id && move.Place == FinanceAccountRole.QuarantineStock).Sum(move => move.Quantity),
        Links = db.FinanceGroupGoodsLinks.Count(link => link.LotId == lot.Id),
    });

    private static Guid SellerLot(string key) => Guid.TryParse(key[Bought.Length..], out var id) ? id : Guid.Empty;

    /// <summary>The batches daily work brought to this company that are not linked, those with the same number first.</summary>
    public async Task<Result<Paginateable<List<FinanceReceivedBatchDto>>>> Received(Guid companyId, Guid lotId, string searchQuery, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        if (await Goods(companyId).FirstOrDefaultAsync(item => item.Lot.Id == lotId) is not { } goods) return NoLot;
        var (search, number) = (searchQuery?.Trim().ToLower() ?? "", goods.Lot.Number.Trim().ToLower());
        var found = await FinanceLedgerPages.Of(Heard(companyId).Where(item => !db.FinanceGroupGoodsLinks.Any(link => link.MaterialBatchId == item.Id && link.UndoneAt == null)
                && (search == "" || item.Number.ToLower().Contains(search) || item.Material.ToLower().Contains(search) || item.Grn.ToLower().Contains(search)))
            .OrderByDescending(item => item.Number.ToLower() == number).ThenByDescending(item => item.ReceivedAt).ThenBy(item => item.Id), page, pageSize);
        var list = new List<FinanceReceivedBatchDto>();
        foreach (var batch in found.Data)
        {
            var fits = Fits(goods, batch);
            list.Add(new()
            {
                BatchId = batch.Id, BatchNumber = batch.Number, Material = batch.Material, GrnNumber = batch.Grn, ReceivedOn = DateOnly.FromDateTime(batch.ReceivedAt), Quantity = batch.Quantity, Unit = batch.Unit,
                InLedgerUnit = fits.IsSuccess ? fits.Value : UomConverter.Convert(batch.Quantity, batch.Unit, goods.Lot.Unit), NeedsNote = Differs(goods.Lot, batch), Refusal = fits.IsSuccess ? null : fits.Errors[0].Description,
            });
        }
        return new Paginateable<List<FinanceReceivedBatchDto>>
        {
            Data = list, PageIndex = found.PageIndex, PageCount = found.PageCount, TotalRecordCount = found.TotalRecordCount, NumberOfPagesToShow = found.NumberOfPagesToShow, StartPageIndex = found.StartPageIndex, StopPageIndex = found.StopPageIndex,
        };
    }

    private sealed class Batch
    {
        public Guid Id { get; init; }
        public string Number { get; init; }
        public Guid MaterialId { get; init; }
        public string Material { get; init; }
        public string Grn { get; init; }
        public DateTime ReceivedAt { get; init; }
        public decimal Quantity { get; init; }
        public string Unit { get; init; }
        public Guid? InvoiceId { get; init; }
    }

    /// <summary>A batch does not say which company it belongs to. The company whose books heard of it does.</summary>
    private IQueryable<Batch> Heard(Guid companyId) => db.MaterialBatches.AsNoTracking().IgnoreQueryFilters().IgnoreAutoIncludes()
        .Where(item => item.DeletedAt == null && item.GrnId != null && item.TotalQuantity > 0
            && db.FinanceDailyFacts.Any(fact => fact.CompanyId == companyId && fact.SourceId == item.Id && (fact.Kind == FinanceDailyKind.MaterialReceived || fact.Kind == FinanceDailyKind.MaterialDecided)))
        .Select(item => new Batch
        {
            Id = item.Id, Number = item.BatchNumber ?? "", MaterialId = item.MaterialId, Material = item.Material.Name, Grn = item.Grn.GrnNumber ?? "", ReceivedAt = item.Grn.CreatedAt, Quantity = item.TotalQuantity, Unit = item.UoM.Symbol,
            InvoiceId = item.Checklist.ShipmentInvoiceId,
        });

    /// <summary>The received quantity in the unit of the books, or why these cannot be the same goods.</summary>
    private static Result<decimal> Fits(Row goods, Batch batch)
    {
        if (goods.Lot.ItemKey.StartsWith("material:") && goods.Lot.ItemKey != FinanceDailyKeys.Material(batch.MaterialId))
            return Error.Conflict("FinanceLedger.GroupGoodsItem", $"The batch is {batch.Material}, but {goods.Lot.ItemName} was bought.");
        if (UomConverter.Convert(batch.Quantity, batch.Unit, goods.Lot.Unit) is not { } quantity)
            return Error.Conflict("FinanceLedger.GroupGoodsUnit", $"The batch is counted in {batch.Unit}, which cannot be converted to {goods.Lot.Unit}.");
        quantity = Math.Round(quantity, 10);
        var left = goods.Bought - goods.Linked;
        return quantity <= left ? quantity : Error.Conflict("FinanceLedger.GroupGoodsQuantity", $"The batch holds {quantity:0.##########} {goods.Lot.Unit}, but only {left:0.##########} {goods.Lot.Unit} bought from the group is not linked yet.");
    }

    /// <summary>The seller may know the goods as a finished product, or the store may have typed the number in another way.</summary>
    private static bool Differs(FinanceLot lot, Batch batch) =>
        lot.ItemKey != FinanceDailyKeys.Material(batch.MaterialId) || !string.Equals(lot.Number.Trim(), batch.Number.Trim(), StringComparison.OrdinalIgnoreCase);

    // ---- Linking ----

    public Task<Result<Guid>> Link(Guid companyId, Guid lotId, LinkFinanceGroupGoodsRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanLinkFinanceGroupGoods, actor, companyId, async () =>
        {
            var note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();
            if (note?.Length > 500) return Error.Validation("FinanceLedger.Note", "Keep the note within 500 characters.");
            if (await Goods(companyId).FirstOrDefaultAsync(item => item.Lot.Id == lotId) is not { } goods) return NoLot;
            if (await Heard(companyId).FirstOrDefaultAsync(item => item.Id == request.BatchId) is not { } batch) return Error.Validation("FinanceLedger.GroupGoodsBatch", "Choose a batch the store of this company received.");
            if (await db.FinanceGroupGoodsLinks.AnyAsync(item => item.MaterialBatchId == batch.Id && item.UndoneAt == null)) return Error.Conflict("FinanceLedger.GroupGoodsLinked", $"Batch {batch.Number} is already linked.");
            var fits = Fits(goods, batch);
            if (fits.IsFailure) return fits.Error;
            if (note is null && Differs(goods.Lot, batch)) return Error.Validation("FinanceLedger.Note", "The number or the item differs from what was bought. Say how you know that these are the same goods.");
            var again = await StartAgain(companyId, batch, $"Batch {batch.Number} was linked to goods bought from the group", actor);
            if (again.Posted is not null) return again.Posted;
            var link = new FinanceGroupGoodsLink { Id = Guid.NewGuid(), CompanyId = companyId, LotId = lotId, MaterialBatchId = batch.Id, Quantity = fits.Value, Note = note, FromDate = await Since(lotId, goods.Linked + fits.Value) is var bought && again.From > bought ? again.From : bought, CreatedAt = DateTime.UtcNow, CreatedById = actor };
            db.FinanceGroupGoodsLinks.Add(link);
            await db.SaveChangesAsync();
            return link.Id;
        });

    /// <summary>The day the dealings had brought this much. The store may receive goods before the dealing is dated, and cannot use in the books what is not there yet.</summary>
    private async Task<DateOnly> Since(Guid lotId, decimal quantity)
    {
        var moves = await db.FinanceStockMoves.AsNoTracking().Where(move => move.LotId == lotId && (move.Entry.EventId != null && move.Entry.Event.Type == FinanceEventType.GroupGoodsBought
            || move.Entry.ReversesEntryId != null && move.Entry.ReversesEntry.EventId != null && move.Entry.ReversesEntry.Event.Type == FinanceEventType.GroupGoodsBought)).Select(move => new { move.Entry.Date, move.Quantity }).ToListAsync();
        // From this day on the goods are there on every later day too, also when another dealing was cancelled in between.
        var days = moves.GroupBy(move => move.Date).OrderBy(day => day.Key).Select(day => (day.Key, Quantity: day.Sum(move => move.Quantity))).ToList();
        var (held, since) = (0m, days[0].Key);
        foreach (var (day, change) in days)
        {
            if (held < quantity) since = day;
            held += change;
        }
        return since;
    }

    /// <summary>Takes a wrong link back. What it already posted must be reversed first, so the books never change behind a person's back.</summary>
    public Task<Result<Guid>> Undo(Guid companyId, Guid id, UndoFinanceGroupGoodsLinkRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanUndoFinanceGroupGoodsLink, actor, companyId, async () =>
        {
            var reason = request.Reason?.Trim();
            if (FinanceLedgerService.ReasonRefused(true, reason) is { } refused) return refused;
            var link = await db.FinanceGroupGoodsLinks.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (link is null) return NoLink;
            if (link.UndoneAt is not null) return Error.Conflict("FinanceLedger.GroupGoodsUndone", "This link is already undone.");
            var batch = await db.MaterialBatches.AsNoTracking().IgnoreQueryFilters().IgnoreAutoIncludes().Where(item => item.Id == link.MaterialBatchId)
                .Select(item => new Batch { Id = item.Id, Number = item.BatchNumber ?? "", InvoiceId = item.Checklist.ShipmentInvoiceId }).SingleAsync();
            var again = await StartAgain(companyId, batch, $"The link of batch {batch.Number} to goods bought from the group was undone", actor);
            if (again.Posted is not null) return again.Posted;
            (link.UndoneAt, link.UndoneFromDate, link.UndoneById, link.UndoReason) = (DateTime.UtcNow, again.From, actor, reason);
            await db.SaveChangesAsync();
            return link.Id;
        });

    /// <summary>
    /// Has ORYX read again what daily work said about a batch. Facts that still wait are set aside, because a fact never changes.
    /// Anything already in the books must be reversed first.
    /// </summary>
    /// <returns>The entry that stands in the way, or the day the last one was reversed.</returns>
    private async Task<(Error Posted, DateOnly? From)> StartAgain(Guid companyId, Batch batch, string why, Guid actor)
    {
        var used = await db.MaterialBatchEvents.AsNoTracking().IgnoreQueryFilters().IgnoreAutoIncludes().Where(item => item.BatchId == batch.Id).Select(item => item.Id).ToListAsync();
        var facts = await db.FinanceDailyFacts.Where(item => item.CompanyId == companyId && (OfBatch.Contains(item.Kind) && item.SourceId == batch.Id || item.Kind == FinanceDailyKind.MaterialUsed && used.Contains(item.SourceId)
            || item.Kind == FinanceDailyKind.SupplierInvoiced && item.SourceId == batch.InvoiceId
            || batch.InvoiceId != null && item.SubjectId == batch.InvoiceId && item.Kind == FinanceDailyKind.LandedCostPosted
            || item.Kind == FinanceDailyKind.LandedCostToppedUp && db.LandedCosts.IgnoreQueryFilters().Any(cost => cost.Id == item.SubjectId && cost.ShipmentInvoiceId == batch.InvoiceId))).ToListAsync();
        var keys = facts.SelectMany(item => item.Facts).ToList();
        var made = await db.FinanceEvents.Where(item => item.CompanyId == companyId && keys.Contains(item.SourceKey)).ToListAsync();
        var posted = made.Where(item => item.Status == FinanceEventStatus.Posted).Select(item => item.Id).ToList();
        var standing = await db.FinanceEntries.AsNoTracking().Where(item => item.EventId != null && posted.Contains(item.EventId.Value) && item.Status == FinanceEntryStatus.Posted
            && !db.FinanceEntries.Any(other => other.ReversesEntryId == item.Id && other.Status == FinanceEntryStatus.Posted)).OrderByDescending(item => item.Number).Select(item => new { item.Number, item.Event.Description, item.EventId }).ToListAsync();
        // A landed cost that was cancelled took back what it had put into the books.
        var withdrawn = made.Where(item => item.Status == FinanceEventStatus.Posted).Select(item => item.SourceKey + ":withdrawn").ToList();
        var gone = await db.FinanceEvents.AsNoTracking().Where(item => item.CompanyId == companyId && withdrawn.Contains(item.SourceKey) && item.Status == FinanceEventStatus.Posted).Select(item => item.SourceKey).ToListAsync();
        var cancelled = made.Where(item => gone.Contains(item.SourceKey + ":withdrawn")).Select(item => item.Id).ToHashSet();
        if (standing.FirstOrDefault(item => !cancelled.Contains(item.EventId!.Value)) is { } entry)
            return (Error.Conflict("FinanceLedger.GroupGoodsPosted", $"Entry {entry.Number} ({entry.Description}) already has this batch in the books. Reverse it first, then try again."), null);
        var from = await db.FinanceEntries.Where(item => item.Status == FinanceEntryStatus.Posted && item.ReversesEntryId != null && item.ReversesEntry.EventId != null && posted.Contains(item.ReversesEntry.EventId.Value)).MaxAsync(item => (DateOnly?)item.Date);
        var now = DateTime.UtcNow;
        foreach (var fact in facts)
        {
            var own = made.Where(item => fact.Facts.Contains(item.SourceKey)).ToList();
            // What a person closed or set aside stays as that person left it.
            if (fact.Status == FinanceDailyStatus.Settled || own.Any(item => item.Status == FinanceEventStatus.Dismissed || cancelled.Contains(item.Id))) continue;
            foreach (var waiting in own.Where(item => item.Status == FinanceEventStatus.Waiting))
                (waiting.Status, waiting.DismissedAt, waiting.DismissedById, waiting.DismissReason) = (FinanceEventStatus.Dismissed, now, actor, FinanceDailyReader.Short(why) is { Length: > 500 } text ? text[..500] : why);
            (fact.Status, fact.Reason, fact.Attempts, fact.NextAttemptAt, fact.Facts) = (FinanceDailyStatus.Waiting, null, 0, now, []);
        }
        return (null, from);
    }

    // ---- For the reader of daily work ----

    /// <summary>The batch in the books each of these received batches is linked to now.</summary>
    internal static async Task<Dictionary<Guid, FinanceLot>> Linked(ApplicationDbContext db, Guid companyId, IEnumerable<Guid> batches)
    {
        var ids = batches.ToList();
        return await db.FinanceGroupGoodsLinks.AsNoTracking().Where(item => item.CompanyId == companyId && ids.Contains(item.MaterialBatchId) && item.UndoneAt == null).Select(item => new { item.MaterialBatchId, item.Lot }).ToDictionaryAsync(item => item.MaterialBatchId, item => item.Lot);
    }

    /// <summary>
    /// For a fact that is read again after its batch was linked or a link was undone: what is added to its key, because the key of the
    /// first one is used up, and the day it counts from. Nothing for a batch nobody ever linked, so all other facts stay as they are.
    /// </summary>
    internal static async Task<(string Mark, DateOnly? From)> Again(ApplicationDbContext db, Guid companyId, IEnumerable<Guid> batches)
    {
        var ids = batches.ToList();
        var links = await db.FinanceGroupGoodsLinks.AsNoTracking().Where(item => item.CompanyId == companyId && ids.Contains(item.MaterialBatchId)).Select(item => new { item.FromDate, item.UndoneFromDate, Undone = item.UndoneAt != null }).ToListAsync();
        return links.Count == 0 ? ("", null) : ($"{AgainMark}{links.Sum(item => item.Undone ? 2 : 1)}", links.SelectMany(item => new[] { item.FromDate, item.UndoneFromDate }).Max());
    }

    internal const string AgainMark = ":again:";
}
