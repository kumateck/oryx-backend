using System.Data;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>
/// Follows goods and money through the posted entries: from an invoice back to the supplier's bill, from a batch on to its
/// customers, and what a recall would reach. It only reads, and works out nothing the entries do not say.
/// </summary>
public sealed class FinanceTrace(ApplicationDbContext db, FinanceStockValues stock)
{
    private const FinanceAccountRole Sold = FinanceAccountRole.CostOfSales, InProgress = FinanceAccountRole.WorkInProgress;
    private static readonly Error NoStart = Error.NotFound("FinanceLedger.Trace", "It was not found, or it is not about goods that ORYX keeps by batch.");
    private static readonly Error NoBatch = Error.NotFound("FinanceLedger.Batch", "The batch was not found.");
    /// <summary>These move cost inside the company. They are not what a batch was bought for.</summary>
    private static readonly FinanceEventType?[] Inside = [FinanceEventType.BatchCharged, FinanceEventType.MaterialReturned, FinanceEventType.BatchCompleted, FinanceEventType.OverheadNotShared];

    private sealed class Move
    {
        public Guid EntryId { get; init; }
        /// <summary>The entry itself, or the one it reverses, so that the two cancel out.</summary>
        public Guid Root { get; init; }
        public FinanceEventType? Source { get; init; }
        public Guid LotId { get; init; }
        public FinanceAccountRole Place { get; init; }
        public decimal Quantity { get; init; }
        public decimal Value { get; init; }
        public decimal ActualCost { get; init; }
        public FinanceCostPart? Part { get; init; }
        public Guid? FromLotId { get; init; }
        public decimal FromQuantity { get; init; }
        public bool FinishesBatch { get; init; }
    }

    private static IQueryable<Move> Read(IQueryable<FinanceStockMove> moves) => moves.AsNoTracking().OrderBy(move => move.Entry.Number).ThenBy(move => move.Order).Select(move => new Move
    {
        EntryId = move.EntryId, Root = move.Entry.ReversesEntryId ?? move.EntryId, Source = move.Entry.Event != null ? move.Entry.Event.Type : move.Entry.ReversesEntry.Event.Type,
        LotId = move.LotId, Place = move.Place, Quantity = move.Quantity, Value = move.Value, ActualCost = move.ActualCost, Part = move.Part, FromLotId = move.FromLotId,
        FromQuantity = move.FromQuantity, FinishesBatch = move.FinishesBatch,
    });

    private IQueryable<FinanceStockMove> Moves(Guid companyId, DateOnly asOf) => db.FinanceStockMoves.Where(move => move.CompanyId == companyId && move.Entry.Date <= asOf);

    private Task<FinanceOptionDto> Currency(Guid companyId) => db.FinanceCompanies.Where(item => item.Id == companyId)
        .Select(item => new FinanceOptionDto { Id = item.LedgerCurrency.Id, Name = item.LedgerCurrency.Name, Symbol = item.LedgerCurrency.Symbol }).SingleAsync();

    private Task<int> Decimals(Guid companyId) => db.FinanceCompanies.Where(item => item.Id == companyId).Select(item => item.LedgerDecimals).SingleAsync();

    // ---- Where to start ----

    /// <summary>Finds an invoice or a batch to start from.</summary>
    public async Task<Result<Paginateable<List<FinanceTraceStartDto>>>> Starts(Guid companyId, FinanceTraceKind kind, string searchQuery, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var search = searchQuery?.Trim().ToLower();
        if (kind == FinanceTraceKind.Batch)
            return await FinanceLedgerPages.Of(db.FinanceLots.AsNoTracking().Where(lot => lot.CompanyId == companyId && (string.IsNullOrEmpty(search) || lot.Number.ToLower().Contains(search) || lot.ItemName.ToLower().Contains(search)))
                .OrderByDescending(lot => lot.CreatedAt).ThenBy(lot => lot.Number).ThenBy(lot => lot.Id)
                .Select(lot => new FinanceTraceStartDto { Id = lot.Id, Kind = FinanceTraceKind.Batch, Number = lot.Number, Name = lot.ItemName }), page, pageSize);
        if (kind != FinanceTraceKind.Sale) return Error.Validation("FinanceLedger.Trace", "Choose invoices or batches.");
        var sales = db.FinanceEntries.AsNoTracking().Where(entry => entry.CompanyId == companyId && entry.Status == FinanceEntryStatus.Posted && entry.EventId != null
            && db.FinanceStockMoves.Any(move => move.EntryId == entry.Id && move.Place == Sold && move.Quantity != 0));
        if (!string.IsNullOrEmpty(search))
            sales = sales.Where(entry => entry.Event.Reference.ToLower().Contains(search) || entry.Lines.Any(line => line.Party.Name.ToLower().Contains(search) || line.Document.ToLower().Contains(search)));
        return await FinanceLedgerPages.Of(sales.OrderByDescending(entry => entry.Date).ThenByDescending(entry => entry.Number).Select(entry => new FinanceTraceStartDto
        {
            Id = entry.Id, Kind = FinanceTraceKind.Sale, Number = entry.Event.Reference ?? entry.Event.Description, Date = entry.Date,
            Name = entry.Lines.Where(line => line.Account.Control == FinanceAccountRole.Customers).OrderBy(line => line.Order).Select(line => line.Party.Name).FirstOrDefault()
                ?? db.FinanceDealingPostings.Where(posting => posting.EntryId == entry.Id).Select(posting => posting.Dealing.DebtCompany.LegalName).FirstOrDefault(),
            Amount = entry.Lines.Where(line => line.Account.Control == FinanceAccountRole.Customers || line.Account.Internal == FinanceAccountRole.OwedByGroup).Sum(line => line.Debit - line.Credit),
        }), page, pageSize);
    }

    // ---- The trace ----

    /// <param name="id">A batch, or a posted entry about goods: an invoice, a receipt, a supplier's bill or any other.</param>
    public async Task<Result<FinanceTraceDto>> Of(Guid companyId, Guid id, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        await using var moment = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead) : null;
        var always = DateOnly.MaxValue;
        var trace = new FinanceTraceDto { Id = id, Kind = FinanceTraceKind.Batch, Currency = await Currency(companyId) };
        List<Guid> start;
        Guid? sale = null;
        if (await db.FinanceLots.AsNoTracking().FirstOrDefaultAsync(lot => lot.Id == id && lot.CompanyId == companyId) is { } batch) (start, trace.Number, trace.Name) = ([id], batch.Number, batch.ItemName);
        else
        {
            var root = await db.FinanceEntries.Where(entry => entry.Id == id && entry.CompanyId == companyId && entry.Status == FinanceEntryStatus.Posted).Select(entry => (Guid?)(entry.ReversesEntryId ?? entry.Id)).FirstOrDefaultAsync();
            if (root is null) return NoStart;
            var entry = await db.FinanceEntries.AsNoTracking().Include(item => item.Event).SingleAsync(item => item.Id == root);
            var touched = await db.FinanceStockMoves.Where(move => move.EntryId == root).Select(move => new { move.LotId, move.FromLotId, IsSale = move.Place == Sold && move.Quantity != 0 }).ToListAsync();
            if (touched.Any(move => move.IsSale)) sale = root;
            start = touched.Where(move => sale is null || move.IsSale).Select(move => move.LotId).Concat(sale is null ? touched.Where(move => move.FromLotId != null).Select(move => move.FromLotId!.Value) : []).Distinct().ToList();
            if (start.Count == 0 && entry.Event is { Type: FinanceEventType.SupplierInvoiced, Stock: { } named })
            {
                var keys = named.Lots.Select(lot => lot.Key).ToList();
                start = await db.FinanceLots.Where(lot => lot.CompanyId == companyId && keys.Contains(lot.Key)).Select(lot => lot.Id).ToListAsync();
            }
            if (start.Count == 0) return NoStart;
            (trace.Kind, trace.Number, trace.Name) = (sale is null ? FinanceTraceKind.Document : FinanceTraceKind.Sale, entry.Event?.Reference ?? entry.Number.ToString(), entry.Reason);
        }

        var onward = sale is null ? await Reach(companyId, start, true, always) : [.. start];
        var all = new HashSet<Guid>(onward);
        all.UnionWith(await Reach(companyId, start, false, always));
        var lots = await db.FinanceLots.AsNoTracking().Where(lot => all.Contains(lot.Id)).ToDictionaryAsync(lot => lot.Id);
        var moves = await Read(Moves(companyId, always).Where(move => all.Contains(move.LotId) || move.FromLotId != null && all.Contains(move.FromLotId.Value))).ToListAsync();
        var produced = moves.Where(move => move.Place == InProgress && all.Contains(move.LotId)).Select(move => move.LotId).ToHashSet();

        trace.Sales = await Sales(companyId, onward, lots, always, sale);
        var batches = lots.Values.OrderBy(lot => lot.Number, StringComparer.Ordinal).ThenBy(lot => lot.Id).ToLookup(lot => produced.Contains(lot.Id), lot => Batch(lot, moves, lots));
        (trace.Batches, trace.Materials) = (batches[true].ToList(), batches[false].ToList());
        trace.Bills = await Bills(companyId, lots.Values.Where(lot => !produced.Contains(lot.Id)).ToDictionary(lot => lot.Id), moves, always);

        // Other sales of the same batches belong to other invoices, so an invoice does not show them.
        var sales = moves.Where(move => move.Place == Sold && move.Quantity != 0).Select(move => move.Root).ToHashSet();
        var shown = trace.Sales.Select(item => item.Entry.Id).Append(sale ?? Guid.Empty).ToHashSet();
        var ids = moves.Where(move => all.Contains(move.LotId) && (sale is null ? onward.Contains(move.LotId) || !sales.Contains(move.Root) : !sales.Contains(move.Root) || shown.Contains(move.Root))).Select(move => move.EntryId)
            .Concat(trace.Bills.Select(item => item.Entry.Id)).Concat(trace.Sales.Cast<FinanceTraceDocumentDto>().Concat(trace.Bills).SelectMany(item => item.Settled).SelectMany(item => item.Entries).Select(item => item.Id)).ToHashSet();
        trace.Entries = await db.FinanceEntries.AsNoTracking().Where(entry => ids.Contains(entry.Id)).OrderBy(entry => entry.Date).ThenBy(entry => entry.Number).Select(entry => new FinanceTraceEntryDto
        {
            Entry = new FinanceEntryLinkDto { Id = entry.Id, Number = entry.Number, Status = entry.Status }, Date = entry.Date, Source = entry.Event == null ? null : entry.Event.Type,
            Reference = entry.Event == null ? null : entry.Event.Reference, Description = entry.Reason, Total = entry.Lines.Sum(line => line.Debit),
        }).ToListAsync();
        return trace;
    }

    /// <summary>The batches made from these, and from those again; or, going back, the batches these were made from.</summary>
    private async Task<HashSet<Guid>> Reach(Guid companyId, List<Guid> start, bool onward, DateOnly asOf)
    {
        var known = start.ToHashSet();
        for (var edge = start; edge.Count > 0;)
        {
            var links = Moves(companyId, asOf).Where(move => move.FromLotId != null && edge.Contains(onward ? move.FromLotId.Value : move.LotId))
                .GroupBy(move => new { move.LotId, FromLotId = move.FromLotId.Value }).Where(group => group.Sum(move => move.FromQuantity) != 0);
            edge = (await links.Select(group => onward ? group.Key.LotId : group.Key.FromLotId).Distinct().ToListAsync()).Where(known.Add).ToList();
        }
        return known;
    }

    private static FinanceTraceBatchDto Batch(FinanceLot lot, List<Move> moves, Dictionary<Guid, FinanceLot> lots)
    {
        var own = moves.Where(move => move.LotId == lot.Id).ToList();
        var used = moves.Where(move => move.FromLotId == lot.Id).ToList();
        return new()
        {
            Id = lot.Id, Number = lot.Number, Item = lot.ItemName, Unit = lot.Unit, Quantity = own.Sum(move => move.Quantity) + used.Sum(move => move.FromQuantity),
            // The part of a late bill that went straight to the batches the material was used in is also its cost.
            Cost = own.Where(move => move.Part != null).Sum(move => move.ActualCost) + used.Where(move => move.Part == FinanceCostPart.LateCost).Sum(move => move.ActualCost),
            InProgress = own.Any(move => move.Place == InProgress) && own.Where(move => move.FinishesBatch).Sum(move => move.Value < 0 ? 1 : -1) <= 0,
            UsedIn = used.Where(move => lots.ContainsKey(move.LotId)).GroupBy(move => move.LotId).Select(group => new FinanceBatchLinkDto
            {
                Id = group.Key, Number = lots[group.Key].Number, Item = lots[group.Key].ItemName, Unit = lot.Unit, Quantity = group.Sum(move => move.FromQuantity), Cost = group.Sum(move => move.ActualCost),
            }).Where(link => link.Quantity != 0).OrderBy(link => link.Number, StringComparer.Ordinal).ToList(),
        };
    }

    // ---- Sales ----

    /// <summary>The invoices that hold these batches. What was sold and taken back again is not in it.</summary>
    /// <param name="only">One invoice, or empty for all of them.</param>
    private async Task<List<FinanceTraceSaleDto>> Sales(Guid companyId, HashSet<Guid> batches, Dictionary<Guid, FinanceLot> lots, DateOnly asOf, Guid? only)
    {
        var decimals = await Decimals(companyId);
        var sold = await Read(Moves(companyId, asOf).Where(move => move.Place == Sold && batches.Contains(move.LotId))).ToListAsync();
        var cost = new Dictionary<(Guid Root, Guid Lot), decimal>();
        foreach (var lot in sold.GroupBy(move => move.LotId))
        {
            var sales = lot.Where(move => move.Quantity != 0).GroupBy(move => move.Root).Select(group => (Root: group.Key, Quantity: group.Sum(move => move.Quantity), Cost: group.Sum(move => move.ActualCost))).Where(item => item.Quantity != 0).ToList();
            if (sales.Count == 0) continue;
            // What came after the sale, such as a freight bill, is on no invoice, so every unit sold carries the same of it.
            var later = Shares(lot.Sum(move => move.ActualCost) - sales.Sum(item => item.Cost), sales.Select(item => item.Quantity).ToList(), decimals);
            for (var i = 0; i < sales.Count; i++) cost[(sales[i].Root, lot.Key)] = sales[i].Cost + later[i];
        }
        var roots = cost.Keys.Select(item => item.Root).Where(root => only is null || root == only).Distinct().ToList();
        if (roots.Count == 0) return [];
        // The other batches on the same invoices, so that each batch gets its own part of the amount.
        var goods = (await Read(Moves(companyId, asOf).Where(move => move.Place == Sold && move.Quantity != 0 && (roots.Contains(move.EntryId) || move.Entry.ReversesEntryId != null && roots.Contains(move.Entry.ReversesEntryId.Value)))).ToListAsync()).ToLookup(move => move.Root);
        var revenue = await Revenue(companyId, roots, asOf);
        var facts = await db.FinanceEntries.AsNoTracking().Where(entry => roots.Contains(entry.Id)).Select(entry => new { entry.Id, entry.Event.Stock }).ToDictionaryAsync(item => item.Id, item => item.Stock);
        var names = await Named(goods.SelectMany(group => group).Select(move => move.LotId).ToList());
        var documents = await Documents(roots, [FinanceAccountRole.Customers], 1, asOf);
        var inside = await WithinGroup(roots, asOf);
        return roots.Select(root =>
        {
            var parts = FinanceBatchProfit.Share(revenue.GetValueOrDefault(root), goods[root].GroupBy(move => move.LotId)
                .Select(group => new FinanceBatchProfit.Goods(names[group.Key], group.Sum(move => move.Quantity), group.Sum(move => move.ActualCost))).Where(item => item.Quantity != 0).ToList(), facts[root], decimals, out var shared);
            var here = parts.Where(part => batches.Contains(part.Lot.Id)).Select(part => new FinanceTraceGoodsDto
            {
                BatchId = part.Lot.Id, Batch = part.Lot.Number, Item = part.Lot.ItemName, Unit = part.Lot.Unit, Quantity = part.Quantity, Sales = part.Sales, Cost = cost[(root, part.Lot.Id)],
            }).ToList();
            var sale = Fill(new FinanceTraceSaleDto(), documents[root]);
            if (inside.TryGetValue(root, out var partner)) partner(sale);
            (sale.Goods, sale.Shared, sale.Sales, sale.Cost) = (here, shared, here.Sum(item => item.Sales), here.Sum(item => item.Cost));
            return sale;
        }).OrderBy(item => item.Date).ThenBy(item => item.Entry.Number).ToList();
    }

    /// <summary>A share by quantity that also works when goods came back.</summary>
    private static decimal[] Shares(decimal total, List<decimal> weights, int decimals) =>
        weights.Sum() != 0 ? FinanceStockCosting.Split(total, weights, decimals) : weights.Select((_, index) => index == 0 ? total : 0).ToArray();

    private async Task<Dictionary<Guid, FinanceLot>> Named(List<Guid> ids) => await db.FinanceLots.AsNoTracking().Where(lot => ids.Contains(lot.Id)).ToDictionaryAsync(lot => lot.Id);

    /// <summary>What each sale brought, less what its reversal took back.</summary>
    private async Task<Dictionary<Guid, decimal>> Revenue(Guid companyId, List<Guid> roots, DateOnly asOf)
    {
        var accounts = await FinanceBatchProfit.Accounts(db, companyId, FinanceAccountRole.Revenue);
        return await db.FinanceEntryLines.Where(line => accounts.Contains(line.AccountId) && line.Entry.Status == FinanceEntryStatus.Posted && line.Entry.Date <= asOf
                && (roots.Contains(line.EntryId) || line.Entry.ReversesEntryId != null && roots.Contains(line.Entry.ReversesEntryId.Value)))
            .GroupBy(line => line.Entry.ReversesEntryId ?? line.EntryId).Select(group => new { group.Key, Amount = group.Sum(line => line.Credit - line.Debit) }).ToDictionaryAsync(item => item.Key, item => item.Amount);
    }

    /// <summary>
    /// For goods sold to or bought from a company of the group, what an invoice shows for others: the name, the shared reference and
    /// what is still owed. The books of the other company are not opened.
    /// </summary>
    private async Task<Dictionary<Guid, Action<FinanceTraceDocumentDto>>> WithinGroup(List<Guid> entries, DateOnly asOf)
    {
        var rows = await db.FinanceDealingPostings.AsNoTracking().Where(item => entries.Contains(item.EntryId)).Select(item => new
        {
            item.EntryId, item.Dealing.Number, item.Dealing.DueDate, Claims = item.CompanyId == item.Dealing.ClaimCompanyId, Name = item.CompanyId == item.Dealing.ClaimCompanyId ? item.Dealing.DebtCompany.LegalName : item.Dealing.ClaimCompany.LegalName,
            item.Dealing.ClaimLedger, item.Dealing.DebtLedger, Parts = db.FinanceDealingParts.Where(part => part.SettlesId == item.DealingId && part.Dealing.Date <= asOf
                && (part.Dealing.Status == FinanceDealingStatus.Accepted || part.Dealing.Status == FinanceDealingStatus.Cancelled && part.Dealing.CancelDate > asOf)).Select(part => new { part.ClaimLedger, part.DebtLedger }).ToList(),
        }).ToListAsync();
        return rows.ToDictionary(item => item.EntryId, item => (Action<FinanceTraceDocumentDto>)(document =>
        {
            var amount = item.Claims ? item.ClaimLedger : item.DebtLedger;
            (document.Party, document.Document, document.DueDate, document.Amount) = (item.Name, FinanceDealings.Reference(item.Number), item.DueDate, amount);
            document.Owed = amount - item.Parts.Sum(part => item.Claims ? part.ClaimLedger : part.DebtLedger);
        }));
    }

    // ---- Bills and what was paid ----

    /// <summary>What the bought batches cost: receipts, freight and duty by their stock moves, and the supplier's bill by the batches it names.</summary>
    private async Task<List<FinanceTraceBillDto>> Bills(Guid companyId, Dictionary<Guid, FinanceLot> bought, List<Move> moves, DateOnly asOf)
    {
        FinanceLot Of(Move move) => bought.GetValueOrDefault(move.LotId) ?? (move.FromLotId is { } from ? bought.GetValueOrDefault(from) : null);
        var found = moves.Where(move => move.Part is FinanceCostPart.Goods or FinanceCostPart.PurchaseCost or FinanceCostPart.LateCost && !Inside.Contains(move.Source) && Of(move) is not null)
            .GroupBy(move => move.Root).Select(group => (Root: group.Key, Amount: (decimal?)group.Sum(move => move.ActualCost), Batches: group.Select(move => Of(move).Number).Distinct().Order(StringComparer.Ordinal).ToList()))
            .Where(item => item.Amount != 0).ToList();
        var keys = bought.Values.ToDictionary(lot => lot.Key, lot => lot.Number);
        var bills = await SupplierBills(companyId, [.. keys.Keys]);
        var facts = bills.Select(item => item.Id).ToList();
        var entries = await db.FinanceEntries.AsNoTracking().Where(entry => entry.EventId != null && facts.Contains(entry.EventId.Value) && entry.Status == FinanceEntryStatus.Posted && entry.Date <= asOf
                && !db.FinanceEntries.Any(other => other.ReversesEntryId == entry.Id && other.Status == FinanceEntryStatus.Posted && other.Date <= asOf)).Select(entry => new { entry.Id, entry.EventId }).ToListAsync();
        var documents = await Documents([.. found.Select(item => item.Root), .. entries.Select(item => item.Id)], [FinanceAccountRole.Suppliers, FinanceAccountRole.OtherCreditors], -1, asOf);
        var decimals = await Decimals(companyId);
        var inside = await WithinGroup(found.Select(item => item.Root).ToList(), asOf);
        foreach (var entry in entries)
        {
            var named = bills.Single(item => item.Id == entry.EventId).Stock.Lots;
            var whole = documents[entry.Id].Amount;
            decimal? part = named.All(lot => keys.ContainsKey(lot.Key)) ? whole : null;
            if (part is null && named.All(lot => lot.Amount is not null) && named.Sum(lot => lot.Amount) > 0)
                part = FinanceStockCosting.Split(whole, named.Select(lot => lot.Amount!.Value).ToList(), decimals).Where((_, index) => keys.ContainsKey(named[index].Key)).Sum();
            found.Add((entry.Id, part, named.Where(lot => keys.ContainsKey(lot.Key)).Select(lot => keys[lot.Key]).Distinct().Order(StringComparer.Ordinal).ToList()));
        }
        return found.Select(item =>
        {
            var bill = Fill(new FinanceTraceBillDto(), documents[item.Root]);
            if (inside.TryGetValue(item.Root, out var partner)) partner(bill);
            (bill.ForTheseGoods, bill.Batches) = (item.Amount, item.Batches);
            return bill;
        }).OrderBy(item => item.Date).ThenBy(item => item.Entry.Number).ToList();
    }

    private sealed record Bill(Guid Id, FinanceEventStock Stock);

    /// <summary>The supplier bills that name one of these batches.</summary>
    private async Task<List<Bill>> SupplierBills(Guid companyId, string[] keys)
    {
        const int type = (int)FinanceEventType.SupplierInvoiced, posted = (int)FinanceEventStatus.Posted;
        if (keys.Length == 0) return [];
        var facts = db.Database.IsRelational()
            ? db.FinanceEvents.FromSqlInterpolated($"""
                SELECT * FROM "FinanceEvents" WHERE "CompanyId" = {companyId} AND "Type" = {type} AND "Status" = {posted} AND "Stock" IS NOT NULL
                AND EXISTS (SELECT 1 FROM jsonb_array_elements("Stock" -> 'lots') lot WHERE lot ->> 'key' = ANY ({keys}))
                """)
            : db.FinanceEvents.Where(item => item.CompanyId == companyId && item.Type == FinanceEventType.SupplierInvoiced && item.Status == FinanceEventStatus.Posted && item.Stock != null);
        return (await facts.AsNoTracking().Select(item => new { item.Id, item.Stock }).ToListAsync()).Where(item => item.Stock.Lots.Any(lot => keys.Contains(lot.Key))).Select(item => new Bill(item.Id, item.Stock)).ToList();
    }

    /// <summary>What each document says, what is still open of it, and what settled the rest.</summary>
    private async Task<Dictionary<Guid, FinanceTraceDocumentDto>> Documents(List<Guid> ids, FinanceAccountRole?[] uses, int sign, DateOnly asOf)
    {
        var entries = await db.FinanceEntries.AsNoTracking().Where(entry => ids.Contains(entry.Id)).Select(entry => new
        {
            entry.Id, entry.Number, entry.Status, entry.Date, Source = entry.Event == null ? null : (FinanceEventType?)entry.Event.Type, Reference = entry.Event == null ? null : entry.Event.Reference,
            Party = entry.Event == null ? null : entry.Event.PartyName, Total = entry.Lines.Sum(line => line.Debit),
        }).ToListAsync();
        var lines = (await db.FinanceEntryLines.AsNoTracking().Where(line => ids.Contains(line.EntryId) && uses.Contains(line.Account.Control)).OrderBy(line => line.Order)
            .Select(line => new { line.Id, line.EntryId, line.PartyId, Party = line.Party == null ? null : line.Party.Name, line.Document, line.DueDate, Amount = line.Debit - line.Credit }).ToListAsync()).ToLookup(line => line.EntryId);
        var own = lines.SelectMany(group => group).Select(line => line.Id).ToHashSet();
        var matches = await db.FinanceMatches.AsNoTracking().Where(match => match.Date <= asOf && match.Lines.Any(line => own.Contains(line.EntryLineId))).OrderBy(match => match.Date).ThenBy(match => match.CreatedAt).Select(match => new
        {
            match.Id, match.Date, match.UndoesMatchId, Lines = match.Lines.Select(line => new { line.EntryLineId, line.Amount, line.EntryLine.EntryId, line.EntryLine.Entry.Number, line.EntryLine.Entry.Status }).ToList(),
        }).ToListAsync();
        var undone = matches.Where(match => match.UndoesMatchId != null).Select(match => match.UndoesMatchId!.Value).ToHashSet();
        return entries.ToDictionary(entry => entry.Id, entry =>
        {
            var held = lines[entry.Id].ToList();
            var here = held.Select(line => line.Id).ToHashSet();
            var taken = matches.Select(match => (Match: match, Amount: match.Lines.Where(line => here.Contains(line.EntryLineId)).Sum(line => line.Amount))).Where(item => item.Amount != 0).ToList();
            return new FinanceTraceDocumentDto
            {
                Entry = new() { Id = entry.Id, Number = entry.Number, Status = entry.Status }, Date = entry.Date, Source = entry.Source, Document = held.FirstOrDefault()?.Document ?? entry.Reference,
                PartyId = held.FirstOrDefault()?.PartyId, Party = held.FirstOrDefault()?.Party ?? entry.Party, DueDate = held.FirstOrDefault()?.DueDate,
                Amount = held.Count == 0 ? entry.Total : sign * held.Sum(line => line.Amount), Owed = held.Count == 0 ? null : sign * (held.Sum(line => line.Amount) - taken.Sum(item => item.Amount)),
                Settled = taken.Where(item => item.Match.UndoesMatchId is null && !undone.Contains(item.Match.Id)).Select(item => new FinanceTraceSettlementDto
                {
                    Date = item.Match.Date, Amount = sign * item.Amount,
                    // A match can also hold other documents of the same name. Only the side that pays is shown.
                    Entries = item.Match.Lines.Where(line => !here.Contains(line.EntryLineId) && line.Amount > 0 != item.Amount > 0).Select(line => new FinanceEntryLinkDto { Id = line.EntryId, Number = line.Number, Status = line.Status }).DistinctBy(link => link.Id).ToList(),
                }).ToList(),
            };
        });
    }

    private static T Fill<T>(T into, FinanceTraceDocumentDto from) where T : FinanceTraceDocumentDto
    {
        (into.Entry, into.Date, into.Source, into.Document, into.PartyId, into.Party) = (from.Entry, from.Date, from.Source, from.Document, from.PartyId, from.Party);
        (into.DueDate, into.Amount, into.Owed, into.Settled) = (from.DueDate, from.Amount, from.Owed, from.Settled);
        return into;
    }

    // ---- Recall ----

    /// <summary>What a recall of a batch reaches on a day. A recalled material reaches every batch made from it, whole.</summary>
    public async Task<Result<FinanceRecallDto>> Recall(Guid companyId, Guid id, DateOnly asOf, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        await using var moment = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead) : null;
        var recalled = await db.FinanceLots.AsNoTracking().FirstOrDefaultAsync(lot => lot.Id == id && lot.CompanyId == companyId);
        if (recalled is null) return NoBatch;
        var reached = await Reach(companyId, [id], true, asOf);
        var lots = await db.FinanceLots.AsNoTracking().Where(lot => reached.Contains(lot.Id)).ToDictionaryAsync(lot => lot.Id);
        var held = (await Moves(companyId, asOf).Where(move => reached.Contains(move.LotId)).GroupBy(move => new { move.LotId, move.Place })
            .Select(group => new { group.Key.LotId, group.Key.Place, Quantity = group.Sum(move => move.Quantity), Value = group.Sum(move => move.Value), ActualCost = group.Sum(move => move.ActualCost) }).ToListAsync()).ToLookup(item => item.LotId);
        var shares = await stock.InBooks(companyId, asOf, lots.Values.Select(lot => lot.ItemKey).Distinct().ToList());
        var batches = lots.Values.OrderBy(lot => lot.Id != id).ThenBy(lot => lot.Number, StringComparer.Ordinal).ThenBy(lot => lot.Id).Select(lot => new FinanceRecallBatchDto
        {
            Id = lot.Id, Number = lot.Number, Item = lot.ItemName, Unit = lot.Unit, Produced = held[lot.Id].Any(item => item.Place == InProgress),
            Places = held[lot.Id].OrderBy(item => item.Place)
                .Select(item => new FinanceRecallPlaceDto
                {
                    Place = item.Place, Quantity = item.Quantity, ActualCost = item.ActualCost,
                    // With an average cost, goods that left took other values than this batch brought in. What is left of it shows its part of the average.
                    Value = shares is null || item.Place is not (FinanceAccountRole.RawStock or FinanceAccountRole.FinishedStock) ? item.Value : shares.GetValueOrDefault((lot.Id, item.Place)),
                }).Where(item => item.Quantity != 0 || item.Value != 0 || item.ActualCost != 0).ToList(),
        }).ToList();
        var sales = await Sales(companyId, reached, lots, asOf, null);
        var places = batches.SelectMany(batch => batch.Places).ToList();
        return new FinanceRecallDto
        {
            Id = id, Number = recalled.Number, Item = recalled.ItemName, AsOf = asOf, Currency = await Currency(companyId), Batches = batches,
            InStock = places.Where(item => item.Place != InProgress && FinanceStockCosting.Holds(item.Place)).Sum(item => item.Value), InProduction = places.Where(item => item.Place == InProgress).Sum(item => item.Value),
            Sold = sales.Sum(sale => sale.Sales), Owed = sales.Sum(sale => sale.Owed ?? 0),
            Customers = sales.GroupBy(sale => (sale.PartyId, Name: sale.Party ?? "Not named")).OrderByDescending(group => group.Sum(sale => sale.Sales)).ThenBy(group => group.Key.Name, StringComparer.OrdinalIgnoreCase)
                .Select(group => new FinanceRecallCustomerDto { PartyId = group.Key.PartyId, Name = group.Key.Name, Sales = group.Sum(sale => sale.Sales), Owed = group.Sum(sale => sale.Owed ?? 0), Invoices = [.. group] }).ToList(),
        };
    }
}
