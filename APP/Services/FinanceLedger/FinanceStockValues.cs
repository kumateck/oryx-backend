using System.Data;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>What stock is worth, batch by batch, and what each batch cost. It reads the moves behind the posted entries.</summary>
public sealed class FinanceStockValues(ApplicationDbContext db)
{
    private static readonly FinanceAccountRole[] Places = [FinanceAccountRole.QuarantineStock, FinanceAccountRole.RawStock, FinanceAccountRole.WorkInProgress, FinanceAccountRole.FinishedStock];

    private sealed class Row
    {
        public Guid LotId { get; init; }
        public FinanceAccountRole Place { get; init; }
        public decimal Quantity { get; init; }
        public decimal Value { get; init; }
        public decimal ActualCost { get; init; }
    }

    /// <summary>What each batch holds in each place at the end of a day. A batch that left is not in it.</summary>
    private IQueryable<Row> Holding(Guid companyId, DateOnly asOf) => db.FinanceStockMoves.AsNoTracking()
        .Where(move => move.CompanyId == companyId && Places.Contains(move.Place) && move.Entry.Date <= asOf).GroupBy(move => new { move.LotId, move.Place })
        .Where(group => group.Sum(move => move.Quantity) != 0 || group.Sum(move => move.ActualCost) != 0 || group.Key.Place == FinanceAccountRole.WorkInProgress && group.Sum(move => move.Value) != 0)
        .Select(group => new Row { LotId = group.Key.LotId, Place = group.Key.Place, Quantity = group.Sum(move => move.Quantity), Value = group.Sum(move => move.Value), ActualCost = group.Sum(move => move.ActualCost) });

    public async Task<Result<FinanceStockValueDto>> Value(Guid companyId, DateOnly asOf, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        // One moment for all figures, so an entry posted meanwhile cannot look like a difference.
        await using var moment = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead) : null;
        var company = await db.FinanceCompanies.AsNoTracking().Include(item => item.LedgerCurrency).SingleAsync(item => item.Id == companyId);
        var values = await db.FinanceStockMoves.Where(move => move.CompanyId == companyId && Places.Contains(move.Place) && move.Entry.Date <= asOf)
            .GroupBy(move => move.Place).Select(group => new { Place = group.Key, Value = group.Sum(move => move.Value), ActualCost = group.Sum(move => move.ActualCost) }).ToListAsync();
        var batches = await Holding(companyId, asOf).GroupBy(row => row.Place).Select(group => new { Place = group.Key, Count = group.Count() }).ToListAsync();
        var lines = db.FinanceEntryLines.Where(line => line.Entry.CompanyId == companyId && line.Entry.Status == FinanceEntryStatus.Posted && line.Entry.Date <= asOf && line.Account.Stock != null);
        var ledger = await lines.GroupBy(line => line.Account.Stock).Select(group => new { Place = group.Key, Balance = group.Sum(line => line.Debit - line.Credit) }).ToListAsync();
        var without = await lines.Where(line => !db.FinanceStockMoves.Any(move => move.EntryId == line.EntryId))
            .GroupBy(line => line.Account.Stock).Select(group => new { Place = group.Key, Balance = group.Sum(line => line.Debit - line.Credit) }).ToListAsync();
        var used = await db.FinanceAccounts.Where(item => item.CompanyId == companyId && item.Stock != null).Select(item => item.Stock).Distinct().ToListAsync();
        var places = Places.Where(place => used.Contains(place)).Select(place => new FinanceStockPlaceDto
        {
            Place = place, Batches = batches.FirstOrDefault(item => item.Place == place)?.Count ?? 0, Value = values.FirstOrDefault(item => item.Place == place)?.Value ?? 0,
            ActualCost = values.FirstOrDefault(item => item.Place == place)?.ActualCost ?? 0, WithoutBatch = without.FirstOrDefault(item => item.Place == place)?.Balance ?? 0,
            Ledger = ledger.FirstOrDefault(item => item.Place == place)?.Balance ?? 0,
        }).ToList();
        return new FinanceStockValueDto
        {
            AsOf = asOf, Method = company.StockCostMethod, Places = places, Agrees = places.All(item => item.Value + item.WithoutBatch == item.Ledger),
            Currency = new() { Id = company.LedgerCurrency.Id, Name = company.LedgerCurrency.Name, Symbol = company.LedgerCurrency.Symbol },
            Total = new()
            {
                Batches = places.Sum(item => item.Batches), Value = places.Sum(item => item.Value), ActualCost = places.Sum(item => item.ActualCost),
                WithoutBatch = places.Sum(item => item.WithoutBatch), Ledger = places.Sum(item => item.Ledger),
            },
        };
    }

    public async Task<Result<Paginateable<List<FinanceStockBatchDto>>>> Batches(Guid companyId, DateOnly asOf, FinanceAccountRole? place, string searchQuery, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        await using var moment = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead) : null;
        var method = await db.FinanceCompanies.Where(item => item.Id == companyId).Select(item => new { item.StockCostMethod, item.LedgerDecimals }).SingleAsync();
        var search = searchQuery?.Trim().ToLower();
        var rows = from row in Holding(companyId, asOf)
                   join lot in db.FinanceLots on row.LotId equals lot.Id
                   where (place == null || row.Place == place) && (string.IsNullOrEmpty(search) || lot.Number.ToLower().Contains(search) || lot.ItemName.ToLower().Contains(search))
                   orderby lot.ItemName, lot.ItemKey, row.Place, lot.Number, lot.Id
                   select new { lot.Id, lot.Number, lot.ItemKey, lot.ItemName, lot.Unit, row.Place, row.Quantity, row.Value, row.ActualCost };
        var found = await FinanceLedgerPages.Of(rows, page, pageSize);
        var value = method.StockCostMethod == FinanceStockCostMethod.WeightedAverage
            ? await Averages(companyId, asOf, found.Data.Select(item => item.ItemKey).Distinct().ToList(), method.LedgerDecimals) : [];
        return new Paginateable<List<FinanceStockBatchDto>>
        {
            Data = found.Data.Select(item => new FinanceStockBatchDto
            {
                Id = item.Id, Number = item.Number, Item = item.ItemName, Unit = item.Unit, Place = item.Place, Quantity = item.Quantity, ActualCost = item.ActualCost,
                Value = value.TryGetValue((item.Id, item.Place), out var share) ? share : item.Value,
            }).ToList(),
            PageIndex = found.PageIndex, PageCount = found.PageCount, TotalRecordCount = found.TotalRecordCount, NumberOfPagesToShow = found.NumberOfPagesToShow,
            StartPageIndex = found.StartPageIndex, StopPageIndex = found.StopPageIndex,
        };
    }

    /// <summary>What the books show for each batch in materials and finished goods, or null when each batch keeps its own cost.</summary>
    internal async Task<Dictionary<(Guid Lot, FinanceAccountRole Place), decimal>> InBooks(Guid companyId, DateOnly asOf, List<string> items)
    {
        var company = await db.FinanceCompanies.Where(item => item.Id == companyId).Select(item => new { item.StockCostMethod, item.LedgerDecimals }).SingleAsync();
        return company.StockCostMethod == FinanceStockCostMethod.WeightedAverage ? await Averages(companyId, asOf, items, company.LedgerDecimals) : null;
    }

    /// <summary>With an average cost the books value an item, not a batch. Each batch shows its part, and the parts add up to the item.</summary>
    private async Task<Dictionary<(Guid Lot, FinanceAccountRole Place), decimal>> Averages(Guid companyId, DateOnly asOf, List<string> items, int decimals)
    {
        var rows = await db.FinanceStockMoves.Where(move => move.CompanyId == companyId && items.Contains(move.Lot.ItemKey) && move.Entry.Date <= asOf
                && (move.Place == FinanceAccountRole.RawStock || move.Place == FinanceAccountRole.FinishedStock))
            .GroupBy(move => new { move.Lot.ItemKey, move.LotId, move.Lot.Number, move.Place })
            .Select(group => new { group.Key.ItemKey, group.Key.LotId, group.Key.Number, group.Key.Place, Quantity = group.Sum(move => move.Quantity), Value = group.Sum(move => move.Value) }).ToListAsync();
        var shares = new Dictionary<(Guid, FinanceAccountRole), decimal>();
        foreach (var item in rows.GroupBy(row => (row.ItemKey, row.Place)))
        {
            var held = item.Where(row => row.Quantity > 0).OrderBy(row => row.Number, StringComparer.Ordinal).ThenBy(row => row.LotId).ToList();
            var parts = FinanceStockCosting.Split(item.Sum(row => row.Value), held.Select(row => row.Quantity).ToList(), decimals);
            for (var i = 0; i < held.Count; i++) shares[(held[i].LotId, item.Key.Place)] = parts[i];
        }
        return shares;
    }

    private static readonly Error NoBatch = Error.NotFound("FinanceLedger.Batch", "The batch was not found.");

    /// <summary>The actual cost of one batch today: from what, and where that cost is now.</summary>
    public async Task<Result<FinanceBatchCostDto>> Batch(Guid companyId, Guid id, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        await using var moment = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead) : null;
        var lot = await db.FinanceLots.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
        if (lot is null) return NoBatch;
        var currency = await db.FinanceCompanies.Where(item => item.Id == companyId).Select(item => new FinanceOptionDto { Id = item.LedgerCurrency.Id, Name = item.LedgerCurrency.Name, Symbol = item.LedgerCurrency.Symbol }).SingleAsync();
        var moves = db.FinanceStockMoves.AsNoTracking().Where(move => move.LotId == id);
        var places = await moves.GroupBy(move => move.Place).Select(group => new FinanceBatchPlaceDto { Place = group.Key, Quantity = group.Sum(move => move.Quantity), Cost = group.Sum(move => move.ActualCost) }).ToListAsync();
        var parts = await moves.Where(move => move.Part != null).GroupBy(move => move.Part).Select(group => new FinanceCostPartDto { Part = group.Key!.Value, Cost = group.Sum(move => move.ActualCost) }).ToListAsync();
        var produced = await moves.AnyAsync(move => move.Place == FinanceAccountRole.WorkInProgress);
        // The part of a late bill or a rebate that went straight to the batches the material was used in.
        foreach (var part in new[] { FinanceCostPart.LateCost, FinanceCostPart.SupplierRebate })
        {
            var passedOn = await db.FinanceStockMoves.Where(move => move.FromLotId == id && move.Part == part).SumAsync(move => move.ActualCost);
            if (passedOn == 0) continue;
            var late = parts.FirstOrDefault(item => item.Part == part);
            if (late is null) parts.Add(new() { Part = part, Cost = passedOn }); else late.Cost += passedOn;
        }
        var usedIn = await Links(db.FinanceStockMoves.Where(move => move.FromLotId == id), move => move.Lot);
        return new FinanceBatchCostDto
        {
            Id = lot.Id, Number = lot.Number, Item = lot.ItemName, Unit = lot.Unit, Currency = currency, Produced = produced,
            InProgress = produced && await moves.Where(move => move.FinishesBatch).SumAsync(move => move.Value < 0 ? 1 : -1) <= 0,
            // What production used is no longer in any place of its own, but it was received.
            Quantity = places.Sum(item => item.Quantity) + usedIn.Sum(item => item.Quantity),
            Cost = parts.Sum(item => item.Cost), Parts = parts.OrderBy(item => item.Part).ToList(),
            Places = places.Where(item => item.Quantity != 0 || item.Cost != 0).OrderBy(item => item.Place).ToList(),
            MadeFrom = await Links(moves.Where(move => move.FromLotId != null), move => move.FromLot), UsedIn = usedIn,
        };
    }

    private static async Task<List<FinanceBatchLinkDto>> Links(IQueryable<FinanceStockMove> moves, System.Linq.Expressions.Expression<Func<FinanceStockMove, FinanceLot>> other) =>
        (await moves.GroupBy(other).Select(group => new FinanceBatchLinkDto
        {
            Id = group.Key.Id, Number = group.Key.Number, Item = group.Key.ItemName, Unit = group.Key.Unit, Quantity = group.Sum(move => move.FromQuantity), Cost = group.Sum(move => move.ActualCost),
        }).ToListAsync()).Where(item => item.Quantity != 0 || item.Cost != 0).OrderBy(item => item.Number, StringComparer.Ordinal).ToList();

    /// <summary>Every step of one batch, newest first.</summary>
    public async Task<Result<Paginateable<List<FinanceStockMoveDto>>>> History(Guid companyId, Guid id, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        if (!await db.FinanceLots.AnyAsync(item => item.Id == id && item.CompanyId == companyId)) return NoBatch;
        return await FinanceLedgerPages.Of(Rows(db.FinanceStockMoves.Where(move => move.LotId == id), true), page, pageSize);
    }

    internal static IQueryable<FinanceStockMoveDto> Rows(IQueryable<FinanceStockMove> moves, bool newestFirst = false) =>
        (newestFirst ? moves.AsNoTracking().OrderByDescending(move => move.Entry.Date).ThenByDescending(move => move.Entry.Number).ThenBy(move => move.Order) : moves.AsNoTracking().OrderBy(move => move.Order))
        .Select(move => new FinanceStockMoveDto
        {
            Id = move.Id, Date = move.Entry.Date, Entry = new FinanceEntryLinkDto { Id = move.EntryId, Number = move.Entry.Number, Status = move.Entry.Status },
            Source = move.Entry.Event == null ? null : move.Entry.Event.Type, Reference = move.Entry.Event == null ? null : move.Entry.Event.Reference,
            BatchId = move.LotId, Batch = move.Lot.Number, Item = move.Lot.ItemName, Unit = move.Lot.Unit, Place = move.Place, Quantity = move.Quantity, Value = move.Value, ActualCost = move.ActualCost,
            Part = move.Part, From = move.FromLot == null ? null : move.FromLot.Number,
        });
}
