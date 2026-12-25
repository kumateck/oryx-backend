using System.Data;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>
/// What each batch or product earned between two days: the sales the entries recorded, less what those goods really cost.
/// Beside it stand the ledger accounts, which the batches and the entries without a batch must add up to.
/// </summary>
public sealed class FinanceBatchProfit(ApplicationDbContext db)
{
    private const FinanceAccountRole Sold = FinanceAccountRole.CostOfSales, Lost = FinanceAccountRole.QualityLoss;

    internal sealed record Goods(FinanceLot Lot, decimal Quantity, decimal Cost) { public decimal Sales { get; init; } }

    /// <summary>
    /// Gives each batch on an invoice its part of the amount. The invoice may say it. If not, batches of one item share it by quantity,
    /// and different items by what they cost, and <paramref name="shared"/> says that ORYX did so.
    /// </summary>
    internal static List<Goods> Share(decimal sales, List<Goods> goods, FinanceEventStock fact, int decimals, out bool shared)
    {
        goods = goods.OrderBy(item => item.Lot.Number, StringComparer.Ordinal).ThenBy(item => item.Lot.Id).ToList();
        shared = false;
        if (goods.Count == 0) return goods;
        var said = fact is { Lots.Count: > 0 } && fact.Lots.All(lot => lot.Amount is not null) ? fact.Lots.GroupBy(lot => lot.Key).ToDictionary(group => group.Key, group => group.Sum(lot => lot.Amount!.Value)) : [];
        var weights = goods.Select(item => said.GetValueOrDefault(item.Lot.Key)).ToList();
        if (weights.Sum() <= 0)
        {
            shared = goods.Count > 1;
            weights = goods.Select(item => Math.Abs(goods.DistinctBy(other => other.Lot.ItemKey).Count() == 1 ? item.Quantity : item.Cost)).ToList();
            if (weights.Sum() == 0) weights = goods.Select(_ => 1m).ToList();
        }
        var parts = FinanceStockCosting.Split(sales, weights, decimals);
        return goods.Select((item, index) => item with { Sales = parts[index] }).ToList();
    }

    /// <summary>
    /// The accounts of a use: the one that has it now, and any that sales or losses were posted on before the use moved to another account.
    /// </summary>
    internal static async Task<List<Guid>> Accounts(ApplicationDbContext db, Guid companyId, FinanceAccountRole role)
    {
        var type = role == FinanceAccountRole.Revenue ? FinanceAccountType.Income : FinanceAccountType.Expense;
        FinanceEventType[] facts = role switch
        {
            FinanceAccountRole.Revenue or Sold => [FinanceEventType.GoodsDelivered, FinanceEventType.GroupGoodsSold], Lost => [FinanceEventType.FinishedGoodsRejected, FinanceEventType.StockWrittenOff], _ => [],
        };
        return await db.FinanceAccounts.Where(account => account.CompanyId == companyId && (account.Role == role
                // Goods sold to a company of the group are sales of this company too.
                || role == FinanceAccountRole.Revenue && account.Role == FinanceAccountRole.GroupIncome
                || account.Role == null && account.Type == type && db.FinanceEntryLines.Any(line => line.AccountId == account.Id && line.Entry.EventId != null && facts.Contains(line.Entry.Event.Type))))
            .Select(account => account.Id).ToListAsync();
    }

    internal sealed class Figures
    {
        public FinanceLot Lot;
        public decimal Quantity, Sales, Cost, Books, Lost, LostInBooks;
    }

    /// <summary>The goods of one batch in one delivery, or in its reversal.</summary>
    internal sealed record Part(Guid EntryId, Goods Goods);

    internal sealed record Period(FinanceCompany Company, List<Figures> Batches, List<Part> Parts, List<Guid> RevenueAccounts, int SharedInvoices);

    /// <summary>Every batch that was sold or lost, or got a late cost for goods sold or lost, in these days.</summary>
    internal async Task<Period> Work(Guid companyId, DateOnly from, DateOnly to)
    {
        var company = await db.FinanceCompanies.AsNoTracking().Include(item => item.LedgerCurrency).SingleAsync(item => item.Id == companyId);
        var moves = db.FinanceStockMoves.AsNoTracking().Where(move => move.CompanyId == companyId && move.Entry.Date >= from && move.Entry.Date <= to);
        var costs = await moves.Where(move => move.Place == Sold || move.Place == Lost).GroupBy(move => new { move.LotId, move.Place })
            .Select(group => new { group.Key.LotId, group.Key.Place, Quantity = group.Sum(move => move.Quantity), Books = group.Sum(move => move.Value), Actual = group.Sum(move => move.ActualCost) }).ToListAsync();
        var sold = await moves.Where(move => move.Place == Sold && move.Quantity != 0).GroupBy(move => new { move.EntryId, move.LotId })
            .Select(group => new { group.Key.EntryId, group.Key.LotId, Quantity = group.Sum(move => move.Quantity), Cost = group.Sum(move => move.ActualCost) }).ToListAsync();
        var lots = await db.FinanceLots.AsNoTracking().Where(lot => lot.CompanyId == companyId && db.FinanceStockMoves.Any(move => move.LotId == lot.Id && (move.Place == Sold || move.Place == Lost) && move.Entry.Date >= from && move.Entry.Date <= to)).ToDictionaryAsync(lot => lot.Id);
        var accounts = await Accounts(db, companyId, FinanceAccountRole.Revenue);
        var sales = moves.Where(move => move.Place == Sold && move.Quantity != 0).Select(move => move.EntryId);
        var revenue = await db.FinanceEntryLines.Where(line => accounts.Contains(line.AccountId) && sales.Contains(line.EntryId)).GroupBy(line => line.EntryId)
            .Select(group => new { group.Key, Amount = group.Sum(line => line.Credit - line.Debit) }).ToDictionaryAsync(item => item.Key, item => item.Amount);
        var entries = sold.GroupBy(item => item.EntryId).ToList();
        var several = entries.Where(group => group.Count() > 1).Select(group => group.Key).ToList();
        var facts = await db.FinanceEntries.AsNoTracking().Where(entry => several.Contains(entry.Id))
            .Select(entry => new { entry.Id, Stock = entry.Event != null ? entry.Event.Stock : entry.ReversesEntry.Event.Stock }).ToDictionaryAsync(item => item.Id, item => item.Stock);
        var batches = lots.ToDictionary(item => item.Key, item => new Figures { Lot = item.Value });
        foreach (var cost in costs)
        {
            var batch = batches[cost.LotId];
            if (cost.Place == Sold) (batch.Quantity, batch.Cost, batch.Books) = (cost.Quantity, cost.Actual, cost.Books); else (batch.Lost, batch.LostInBooks) = (cost.Actual, cost.Books);
        }
        var parts = new List<Part>();
        var sharedInvoices = 0;
        foreach (var entry in entries)
        {
            var goods = Share(revenue.GetValueOrDefault(entry.Key), entry.Select(item => new Goods(lots[item.LotId], item.Quantity, item.Cost)).ToList(), facts.GetValueOrDefault(entry.Key), company.LedgerDecimals, out var shared);
            foreach (var part in goods)
            {
                batches[part.Lot.Id].Sales += part.Sales;
                parts.Add(new(entry.Key, part));
            }
            if (shared) sharedInvoices++;
        }
        return new(company, [.. batches.Values], parts, accounts, sharedInvoices);
    }

    private static T Amounts<T>(T into, IReadOnlyCollection<Figures> batches) where T : FinanceProfitAmountsDto
    {
        (into.Sales, into.Cost, into.CostInBooks, into.Lost) = (batches.Sum(item => item.Sales), batches.Sum(item => item.Cost), batches.Sum(item => item.Books), batches.Sum(item => item.Lost));
        into.Profit = into.Sales - into.Cost;
        into.Margin = into.Sales == 0 ? null : Math.Round(into.Profit * 100 / into.Sales, 1, MidpointRounding.AwayFromZero);
        return into;
    }

    private static Error Wrong(DateOnly from, DateOnly to) => from > to ? Error.Validation("FinanceLedger.Dates", "The first day must not be after the last day.") : null;

    /// <summary>The total of all batches, and the proof that it equals the ledger.</summary>
    public async Task<Result<FinanceProfitDto>> Total(Guid companyId, DateOnly from, DateOnly to, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        if (Wrong(from, to) is { } wrong) return wrong;
        await using var moment = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead) : null;
        var period = await Work(companyId, from, to);
        var checks = await Checks(companyId, from, to, period);
        var currency = period.Company.LedgerCurrency;
        return new FinanceProfitDto
        {
            From = from, To = to, Currency = new() { Id = currency.Id, Name = currency.Name, Symbol = currency.Symbol }, Total = Amounts(new FinanceProfitAmountsDto(), period.Batches),
            Checks = checks, Agrees = checks.All(item => item.Batches + item.WithoutBatch == item.Ledger),
        };
    }

    /// <summary>What the batches and the entries without a batch add up to, beside each ledger account.</summary>
    internal async Task<List<FinanceProfitCheckDto>> Checks(Guid companyId, DateOnly from, DateOnly to, Period period)
    {
        var checks = new List<FinanceProfitCheckDto>();
        foreach (var role in new[] { FinanceAccountRole.Revenue, Sold, Lost, FinanceAccountRole.UnabsorbedOverhead })
        {
            var accounts = role == FinanceAccountRole.Revenue ? period.RevenueAccounts : await Accounts(db, companyId, role);
            if (accounts.Count == 0) continue;
            var lines = db.FinanceEntryLines.Where(line => accounts.Contains(line.AccountId) && line.Entry.Status == FinanceEntryStatus.Posted && line.Entry.Date >= from && line.Entry.Date <= to);
            // An entry is "without a batch" when no batch in it was sold, lost or given a cost for this account.
            var without = role == FinanceAccountRole.Revenue
                ? lines.Where(line => !db.FinanceStockMoves.Any(move => move.EntryId == line.EntryId && move.Place == Sold && move.Quantity != 0))
                : lines.Where(line => !db.FinanceStockMoves.Any(move => move.EntryId == line.EntryId && move.Place == role));
            var sign = role == FinanceAccountRole.Revenue ? -1 : 1;
            checks.Add(new()
            {
                Role = role, Ledger = sign * await lines.SumAsync(line => line.Debit - line.Credit), WithoutBatch = sign * await without.SumAsync(line => line.Debit - line.Credit),
                Batches = role switch { FinanceAccountRole.Revenue => period.Batches.Sum(item => item.Sales), Sold => period.Batches.Sum(item => item.Books), Lost => period.Batches.Sum(item => item.LostInBooks), _ => 0 },
            });
        }
        return checks;
    }

    /// <summary>The batches or products behind that total, largest sales first.</summary>
    public async Task<Result<Paginateable<List<FinanceProfitRowDto>>>> Rows(Guid companyId, DateOnly from, DateOnly to, FinanceProfitBy by, string searchQuery, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        if (Wrong(from, to) is { } wrong) return wrong;
        await using var moment = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead) : null;
        var batches = (await Work(companyId, from, to)).Batches.AsEnumerable();
        if (searchQuery?.Trim() is { Length: > 0 } search)
            batches = batches.Where(item => item.Lot.ItemName.Contains(search, StringComparison.OrdinalIgnoreCase) || by == FinanceProfitBy.Batch && item.Lot.Number.Contains(search, StringComparison.OrdinalIgnoreCase));
        var rows = by == FinanceProfitBy.Batch
            ? batches.Select(item => Amounts(new FinanceProfitRowDto { BatchId = item.Lot.Id, Batch = item.Lot.Number, Item = item.Lot.ItemName, Unit = item.Lot.Unit, Quantity = item.Quantity }, [item]))
            : batches.GroupBy(item => item.Lot.ItemKey).Select(group => Amounts(new FinanceProfitRowDto { Item = group.First().Lot.ItemName, Unit = group.First().Lot.Unit, Quantity = group.Sum(item => item.Quantity) }, [.. group]));
        return FinanceLedgerPages.Of(rows.OrderByDescending(item => item.Sales).ThenBy(item => item.Item, StringComparer.OrdinalIgnoreCase).ThenBy(item => item.Batch, StringComparer.Ordinal).ToList(), page, pageSize);
    }
}
