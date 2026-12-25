using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;

namespace APP.Services.FinanceLedger;

/// <summary>
/// The profit one group company made on goods another still holds. It follows each batch: through quality control, into the
/// batches it was made into, and on to a third company. No average margin is needed. See docs/finance-ledger.md.
/// </summary>
internal sealed class FinanceGroupStock(ApplicationDbContext db)
{
    /// <param name="Date">The day of the sale, whose month gives the average rate.</param>
    /// <param name="Amount">In the seller's ledger currency.</param>
    public sealed record Left(Guid DealingId, Guid Seller, Guid SellerEntry, DateOnly Date, Guid Holder, FinanceAccountRole Place, decimal Amount);

    private sealed record Sale(FinanceDealing Dealing, FinanceDealingLot Lot, Guid BuyerLot);
    private readonly record struct Spot(Guid Company, FinanceAccountRole Place);

    private readonly Dictionary<Guid, Dictionary<FinanceAccountRole, (decimal Quantity, decimal Cost)>> held = [];
    private readonly Dictionary<Guid, Guid> owner = [];
    private readonly Dictionary<Guid, List<(Guid Batch, decimal Quantity)>> used = [];
    private readonly Dictionary<Guid, Dictionary<Spot, decimal>> known = [];
    private ILookup<Guid, Sale> sold;

    /// <param name="inside">The companies that belong to the group on the day. What another holds has left the group.</param>
    public async Task<List<Left>> On(Guid groupId, DateOnly day, HashSet<Guid> inside)
    {
        var dealings = await db.FinanceDealings.AsNoTracking().Where(item => item.GroupId == groupId && item.Kind == FinanceDealingKind.Goods && item.Date <= day
            && (item.Status == FinanceDealingStatus.Accepted || item.Status == FinanceDealingStatus.Cancelled && item.CancelDate > day)).ToListAsync();
        dealings.RemoveAll(item => !inside.Contains(item.ClaimCompanyId) || !inside.Contains(item.DebtCompanyId));
        if (dealings.Count == 0) return [];
        var keys = dealings.SelectMany(item => item.Lots).Select(lot => lot.BuyerKey).Distinct().ToList();
        var bought = await db.FinanceLots.AsNoTracking().Where(lot => keys.Contains(lot.Key)).ToDictionaryAsync(lot => (lot.CompanyId, lot.Key), lot => lot.Id);
        var sales = dealings.SelectMany(item => item.Lots.Select(lot => new Sale(item, lot, bought[(item.DebtCompanyId, lot.BuyerKey)]))).ToList();
        sold = sales.ToLookup(item => item.Lot.LotId);
        await Load(sales.Select(item => item.BuyerLot).ToHashSet(), day);

        var ids = dealings.Select(item => item.Id).ToList();
        var entries = await db.FinanceDealingPostings.AsNoTracking().Where(item => ids.Contains(item.DealingId) && item.Entry.ReversesEntryId == null).ToListAsync();
        var sellers = sales.Select(item => item.Lot.LotId).Distinct().ToList();
        var costs = await db.FinanceStockMoves.AsNoTracking().Where(move => sellers.Contains(move.LotId) && move.Place == FinanceAccountRole.CostOfSales && move.Entry.Date <= day)
            .Select(move => new { move.LotId, move.EntryId, move.Quantity, move.Value }).ToListAsync();
        var decimals = await db.FinanceCompanies.AsNoTracking().Where(item => inside.Contains(item.Id)).ToDictionaryAsync(item => item.Id, item => item.LedgerDecimals);
        var left = new List<Left>();
        foreach (var group in sales.GroupBy(item => item.Dealing))
        {
            var dealing = group.Key;
            var entry = entries.Single(item => item.DealingId == dealing.Id && item.CompanyId == dealing.ClaimCompanyId).EntryId;
            var places = decimals[dealing.ClaimCompanyId];
            var lots = group.ToList();
            var prices = FinanceStockCosting.Split(dealing.ClaimLedger, lots.Select(item => item.Lot.Amount).ToList(), places);
            for (var i = 0; i < lots.Count; i++)
            {
                var rows = costs.Where(move => move.LotId == lots[i].Lot.LotId).ToList();
                var quantity = rows.Where(move => move.Quantity != 0).Sum(move => move.Quantity);
                // Cost that arrived after the sale follows the goods, so each sale of the batch takes its part by quantity.
                var late = rows.Where(move => move.Quantity == 0).Sum(move => move.Value);
                var cost = rows.Where(move => move.EntryId == entry && move.Quantity != 0).Sum(move => move.Value) + (quantity == 0 ? 0 : FinanceStockCosting.Share(late, lots[i].Lot.Quantity, quantity));
                foreach (var (spot, part) in Where(lots[i].BuyerLot))
                    if (Math.Round((prices[i] - cost) * part, places, MidpointRounding.AwayFromZero) is var amount && amount != 0)
                        left.Add(new(dealing.Id, dealing.ClaimCompanyId, entry, dealing.Date, spot.Company, spot.Place, amount));
            }
        }
        return left;
    }

    /// <summary>Reads what happened to these batches, then to every batch made from them, until nothing new turns up.</summary>
    private async Task Load(HashSet<Guid> next, DateOnly day)
    {
        while (next.Count > 0)
        {
            var ids = next.ToList();
            foreach (var lot in await db.FinanceLots.AsNoTracking().Where(item => ids.Contains(item.Id)).Select(item => new { item.Id, item.CompanyId }).ToListAsync()) owner[lot.Id] = lot.CompanyId;
            var own = await db.FinanceStockMoves.AsNoTracking().Where(move => ids.Contains(move.LotId) && move.Entry.Date <= day).GroupBy(move => new { move.LotId, move.Place })
                .Select(group => new { group.Key.LotId, group.Key.Place, Quantity = group.Sum(move => move.Quantity), Cost = group.Sum(move => move.ActualCost) }).ToListAsync();
            foreach (var id in ids) held[id] = own.Where(item => item.LotId == id).ToDictionary(item => item.Place, item => (item.Quantity, item.Cost));
            var uses = await db.FinanceStockMoves.AsNoTracking().Where(move => move.FromLotId != null && ids.Contains(move.FromLotId.Value) && move.Entry.Date <= day).GroupBy(move => new { move.FromLotId, move.LotId })
                .Select(group => new { From = group.Key.FromLotId!.Value, group.Key.LotId, Quantity = group.Sum(move => move.FromQuantity) }).Where(item => item.Quantity > 0).ToListAsync();
            foreach (var group in uses.GroupBy(item => item.From)) used[group.Key] = group.Select(item => (item.LotId, item.Quantity)).ToList();
            next = uses.Select(item => item.LotId).Concat(ids.SelectMany(id => sold[id]).Select(item => item.BuyerLot)).Where(id => !held.ContainsKey(id)).ToHashSet();
        }
    }

    /// <summary>The parts of a batch that are still in the group, by company and place. They add up to one at most.</summary>
    private Dictionary<Spot, decimal> Where(Guid lot)
    {
        if (known.TryGetValue(lot, out var answer)) return answer;
        known[lot] = answer = [];
        var (company, places) = (owner[lot], held[lot]);
        // A batch in production has cost but no quantity yet. What is still in progress has not left.
        var cost = places.Values.Sum(item => item.Cost);
        var open = places.GetValueOrDefault(FinanceAccountRole.WorkInProgress).Cost;
        var made = places.Sum(item => item.Value.Quantity) + used.GetValueOrDefault(lot, []).Sum(item => item.Quantity);
        var progress = open <= 0 || cost <= 0 ? 0 : made <= 0 ? 1 : Math.Min(1, open / cost);
        if (progress > 0) Add(new(company, FinanceAccountRole.WorkInProgress), progress);
        if (made <= 0) return answer;
        foreach (var (place, there) in places)
            if (place != FinanceAccountRole.WorkInProgress && FinanceStockCosting.Holds(place) && there.Quantity > 0) Add(new(company, place), (1 - progress) * there.Quantity / made);
        foreach (var (batch, quantity) in used.GetValueOrDefault(lot, []))
            foreach (var (spot, part) in Where(batch)) Add(spot, (1 - progress) * quantity / made * part);
        foreach (var sale in sold[lot])
            foreach (var (spot, part) in Where(sale.BuyerLot)) Add(spot, (1 - progress) * sale.Lot.Quantity / made * part);
        return answer;

        void Add(Spot spot, decimal part) => answer[spot] = answer.GetValueOrDefault(spot) + part;
    }
}
