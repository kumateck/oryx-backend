using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>Saves stock moves with their entry and checks what must hold on every day. Every caller holds the company's lock.</summary>
internal static class FinanceStockLedger
{
    /// <summary>Saves the moves of a posted entry. Ask <see cref="Refused"/> first.</summary>
    public static async Task Save(ApplicationDbContext db, FinanceEntry entry, List<FinanceStockMove> moves)
    {
        if (moves.Count == 0) return;
        foreach (var move in moves) move.EntryId = entry.Id;
        db.FinanceStockMoves.AddRange(moves);
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Why moves do not fit, or null when they do. They must equal the stock lines of their entry. A fact may arrive late and be dated before
    /// others: it is accepted only when, on every day from its date, no batch holds less than nothing and no value is left without goods.
    /// </summary>
    public static async Task<Error> Refused(ApplicationDbContext db, FinanceCompany company, FinanceEntry entry, List<FinanceStockMove> moves)
    {
        var written = entry.Lines.Count > 0 ? entry.Lines : await db.FinanceEntryLines.AsNoTracking().Where(line => line.EntryId == entry.Id).ToListAsync();
        var accounts = written.Select(line => line.AccountId).Distinct().ToList();
        var stock = await db.FinanceAccounts.AsNoTracking().Where(item => accounts.Contains(item.Id) && item.Stock != null).ToDictionaryAsync(item => item.Id, item => item.Stock!.Value);
        var lines = written.Where(line => stock.ContainsKey(line.AccountId)).Select(line => (Place: stock[line.AccountId], Value: line.Credit - line.Debit));
        if (lines.Concat(moves.Where(move => FinanceStockCosting.Holds(move.Place)).Select(move => (move.Place, move.Value))).GroupBy(item => item.Place).Any(group => group.Sum(item => item.Value) != 0))
            return Error.Conflict("FinanceLedger.Stock", "The posting rule puts the cost on another stock account than the one that holds these goods.");
        var from = entry.Date;
        var places = moves.Where(move => FinanceStockCosting.Holds(move.Place)).Select(move => (move.LotId, move.Place)).ToHashSet();
        var touched = places.Select(item => item.LotId).Distinct().ToList();
        var days = await db.FinanceStockMoves.AsNoTracking().Where(move => touched.Contains(move.LotId))
            .GroupBy(move => new { move.LotId, move.Place, move.Entry.Date }).Select(group => new { group.Key.LotId, group.Key.Place, group.Key.Date, Quantity = group.Sum(move => move.Quantity), Cost = group.Sum(move => move.ActualCost) }).ToListAsync();
        // A batch this fact brings is not saved yet.
        var lots = (await db.FinanceLots.AsNoTracking().Where(item => touched.Contains(item.Id)).ToListAsync()).Concat(db.FinanceLots.Local.Where(item => touched.Contains(item.Id))).DistinctBy(item => item.Id).ToDictionary(item => item.Id);
        var now = moves.Where(move => places.Contains((move.LotId, move.Place))).ToList();
        foreach (var place in days.Concat(now.Select(move => new { move.LotId, move.Place, Date = from, move.Quantity, Cost = move.ActualCost })).Where(day => places.Contains((day.LotId, day.Place))).GroupBy(day => (day.LotId, day.Place)))
            if (Wrong(place.Select(day => (day.Date, day.Quantity, day.Cost)), from, place.Key.Place == FinanceAccountRole.WorkInProgress, lots[place.Key.LotId].Number) is { } wrong) return wrong;
        var items = lots.Values.Select(item => item.ItemKey).Distinct().ToList();
        var pools = await db.FinanceStockMoves.AsNoTracking().Where(move => move.CompanyId == company.Id && items.Contains(move.Lot.ItemKey)
                && (move.Place == FinanceAccountRole.RawStock || move.Place == FinanceAccountRole.FinishedStock))
            .GroupBy(move => new { move.Lot.ItemKey, move.Place, move.Entry.Date }).Select(group => new { group.Key.ItemKey, group.Key.Place, group.Key.Date, Quantity = group.Sum(move => move.Quantity), Cost = group.Sum(move => move.Value) }).ToListAsync();
        foreach (var pool in pools.Concat(now.Where(move => move.Place is FinanceAccountRole.RawStock or FinanceAccountRole.FinishedStock)
            .Select(move => new { lots[move.LotId].ItemKey, move.Place, Date = from, move.Quantity, Cost = move.Value })).GroupBy(day => (day.ItemKey, day.Place)))
            if (Wrong(pool.Select(day => (day.Date, day.Quantity, day.Cost)), from, false, lots.Values.First(item => item.ItemKey == pool.Key.ItemKey).ItemName) is { } wrong) return wrong;
        return null;
    }

    private static Error Wrong(IEnumerable<(DateOnly Date, decimal Quantity, decimal Cost)> days, DateOnly from, bool costOnly, string name)
    {
        decimal quantity = 0, cost = 0;
        foreach (var day in days.GroupBy(day => day.Date).OrderBy(group => group.Key).Select(group => (Date: group.Key, Quantity: group.Sum(day => day.Quantity), Cost: group.Sum(day => day.Cost))))
        {
            (quantity, cost) = (quantity + day.Quantity, cost + day.Cost);
            if (day.Date < from) continue;
            if (quantity < 0) return Error.Conflict("FinanceLedger.Stock", $"On {day.Date:d MMMM yyyy} there would be less than nothing of {name}. The goods must be there before they leave.");
            if (cost < 0 || !costOnly && quantity == 0 && cost != 0)
                return Error.Conflict("FinanceLedger.Stock", $"It is dated before a change in the cost of {name} that is already posted, so its cost would be wrong. Enter it again with a later date.");
        }
        return null;
    }

    /// <summary>Why an entry cannot be reversed, or null when it can: nothing may have happened to its batches since.</summary>
    public static async Task<Error> ReversalRefused(ApplicationDbContext db, Guid entryId, DateOnly date)
    {
        var lots = await db.FinanceStockMoves.Where(move => move.EntryId == entryId).Select(move => move.LotId).Distinct().ToListAsync();
        if (lots.Count == 0) return null;
        var number = await db.FinanceEntries.Where(item => item.Id == entryId).Select(item => item.Number).SingleAsync();
        var later = db.FinanceStockMoves.Where(move => lots.Contains(move.LotId) && move.Entry.Number > number);
        // An entry that was itself reversed left nothing behind.
        var blocking = await later.Where(move => move.Entry.ReversesEntryId == null && !db.FinanceEntries.Any(other => other.ReversesEntryId == move.EntryId && other.Status == FinanceEntryStatus.Posted))
            .OrderByDescending(move => move.Entry.Number).Select(move => new { move.Entry.Number, Batch = move.Lot.Number }).FirstOrDefaultAsync();
        if (blocking is not null) return Error.Conflict("FinanceLedger.StockMoved", $"{blocking.Batch} changed again in entry {blocking.Number}. Reverse that entry first.");
        return await later.MaxAsync(move => (DateOnly?)move.Entry.Date) is { } last && last > date
            ? Error.Validation("FinanceLedger.ReversalDate", $"A later entry on these batches was reversed on {last:d MMMM yyyy}. Date the reversal on that day or later.") : null;
    }

    /// <summary>A posted reversal gives every batch back what the entry changed.</summary>
    public static async Task<Error> Reverse(ApplicationDbContext db, FinanceCompany company, FinanceEntry reversal)
    {
        var original = await db.FinanceStockMoves.AsNoTracking().Where(move => move.EntryId == reversal.ReversesEntryId).OrderBy(move => move.Order).ToListAsync();
        if (original.Count == 0) return null;
        var moves = original.Select(move => new FinanceStockMove
        {
            Id = Guid.NewGuid(), CompanyId = move.CompanyId, Order = move.Order, LotId = move.LotId, Place = move.Place, Quantity = -move.Quantity, Value = -move.Value, ActualCost = -move.ActualCost,
            Part = move.Part, FromLotId = move.FromLotId, FromQuantity = -move.FromQuantity, FinishesBatch = move.FinishesBatch,
        }).ToList();
        if (await Refused(db, company, reversal, moves) is { } refused) return refused;
        await Save(db, reversal, moves);
        return null;
    }
}
