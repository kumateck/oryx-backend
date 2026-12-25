using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>An amount ORYX worked out itself, with its value in the ledger already known. Below zero it goes on the other side of the rule.</summary>
internal sealed class FinanceCostedAmount : FinanceEventAmount
{
    public decimal Ledger { get; init; }
    public Guid? RateId { get; init; }
}

/// <summary>The cost of the same goods in the books and as this very batch had it.</summary>
internal readonly record struct FinanceCost(decimal Books, decimal Actual)
{
    public static FinanceCost operator +(FinanceCost left, FinanceCost right) => new(left.Books + right.Books, left.Actual + right.Actual);
    public static FinanceCost operator -(FinanceCost left, FinanceCost right) => new(left.Books - right.Books, left.Actual - right.Actual);
    public static FinanceCost operator -(FinanceCost cost) => new(-cost.Books, -cost.Actual);
    public bool IsZero => Books == 0 && Actual == 0;
}

/// <summary>What a fact about goods is worth: the amounts for its posting rule, and what happened to each batch.</summary>
internal sealed record FinanceCosted(List<FinanceEventAmount> Amounts, List<FinanceStockMove> Moves);

/// <summary>
/// Works out what goods cost, for one fact at a time, from the moves posted before it. The caller holds the company's lock.
/// A cost that arrives late follows the goods to where they are now: still in stock, in a batch, finished, sold or lost.
/// </summary>
internal sealed class FinanceStockCosting(ApplicationDbContext db, FinanceCompany company)
{
    private const FinanceAccountRole Quarantine = FinanceAccountRole.QuarantineStock, Materials = FinanceAccountRole.RawStock, InProgress = FinanceAccountRole.WorkInProgress,
        Finished = FinanceAccountRole.FinishedStock, Sold = FinanceAccountRole.CostOfSales, Lost = FinanceAccountRole.QualityLoss, Claimed = FinanceAccountRole.SupplierClaims;

    private const FinanceCostPart Rebate = FinanceCostPart.SupplierRebate;

    private sealed class Held { public decimal Quantity; public FinanceCost Cost; }
    private sealed class Refusal(string reason) : Exception(reason);

    private readonly List<FinanceStockMove> moves = [];
    private readonly Dictionary<Guid, FinanceLot> lots = [];
    private readonly Dictionary<(Guid Lot, FinanceAccountRole Place), Held> held = [];
    /// <summary>All batches of one item in one place share a cost when the company uses the average.</summary>
    private readonly Dictionary<(string Item, FinanceAccountRole Place), Held> pools = [];
    private decimal Smallest => 1m / (decimal)Math.Pow(10, company.LedgerDecimals);
    private bool Averages => company.StockCostMethod == FinanceStockCostMethod.WeightedAverage;

    /// <summary>The uses whose accounts hold stock.</summary>
    public static bool Holds(FinanceAccountRole? role) => role is Quarantine or Materials or InProgress or Finished;

    /// <param name="total">The one amount the fact gives, in the ledger currency at the approved rate, when it gives one.</param>
    public async Task<Result<FinanceCosted>> Cost(FinanceEvent fact, FinancePostingRule rule, FinanceCostedAmount total)
    {
        try
        {
            var stock = fact.Stock;
            foreach (var lot in stock.Lots.Append(stock.Batch).Where(item => item is not null))
                if (string.IsNullOrWhiteSpace(lot.Key) || lot.Quantity < 0 || lot.Amount < 0 || decimal.Round(lot.Quantity, 10) != lot.Quantity) throw new Refusal("A batch in this fact has no key, or a quantity ORYX cannot use.");
            var amounts = fact.Type switch
            {
                FinanceEventType.GoodsReceived or FinanceEventType.GroupGoodsBought => await Received(stock, rule, Needed(total)),
                FinanceEventType.QualityDecided => await Decided(stock, rule),
                FinanceEventType.PurchaseCostAdded => await CostAdded(stock, rule, Needed(total), FinanceCostPart.PurchaseCost),
                FinanceEventType.LateCostAdded => await CostAdded(stock, rule, Needed(total), FinanceCostPart.LateCost),
                FinanceEventType.SupplierRebateRecorded => await CostAdded(stock, rule, Less(Needed(total)), Rebate),
                FinanceEventType.PurchaseCostWithdrawn => await CostWithdrawn(stock, rule, Needed(total)),
                FinanceEventType.StockFound => await Found(stock, rule),
                FinanceEventType.BatchCharged => await Charged(fact, rule),
                FinanceEventType.MaterialReturned => await Returned(stock, rule),
                FinanceEventType.BatchCompleted => await Completed(stock, rule),
                FinanceEventType.FinishedGoodsRejected => await Out(stock, rule, "value", Lost, true),
                FinanceEventType.StockWrittenOff => await WrittenOff(stock, rule),
                FinanceEventType.GoodsDelivered or FinanceEventType.GroupGoodsSold => [.. total is null ? [] : new FinanceEventAmount[] { total }, .. await Out(stock, rule, "cost", Sold, false)],
                FinanceEventType.OverheadNotShared => await NotShared(fact, rule),
                _ => throw new Refusal($"ORYX does not work out the cost of {FinanceEventTypes.Words(fact.Type)}."),
            };
            for (var i = 0; i < moves.Count; i++) moves[i].Order = i + 1;
            return new FinanceCosted(amounts.Where(item => item.Amount != 0).ToList(), moves);
        }
        catch (Refusal refusal) { return Error.Conflict("FinanceLedger.Stock", refusal.Message); }
    }

    private static FinanceCostedAmount Needed(FinanceCostedAmount total) => total ?? throw new Refusal("This fact does not say what the goods or the cost are worth.");

    /// <summary>More rebate is less cost.</summary>
    private static FinanceCostedAmount Less(FinanceCostedAmount rebate) => new() { Name = rebate.Name, CurrencyId = rebate.CurrencyId, RateId = rebate.RateId, Amount = -rebate.Amount, Ledger = -rebate.Ledger };

    private FinanceCostedAmount Amount(string name, decimal value) => new() { Name = name, CurrencyId = company.LedgerCurrencyId, Amount = value, Ledger = value };

    // ---- What each kind of fact does ----

    private async Task<List<FinanceEventAmount>> Received(FinanceEventStock stock, FinancePostingRule rule, FinanceCostedAmount total)
    {
        var place = Role(rule, FinanceSide.Debit, total.Name);
        var given = Some(stock);
        if (given.Count > 1 && given.Any(item => item.Amount is null)) throw new Refusal("The receipt has several batches, but not what each one cost.");
        if (given.Any(item => item.Amount is not null) && given.Sum(item => item.Amount ?? 0) != total.Amount) throw new Refusal("The cost of the batches does not add up to the amount of the receipt.");
        var parts = Split(total.Ledger, given.Select(item => item.Amount ?? 1).ToList());
        for (var i = 0; i < given.Count; i++)
        {
            var lot = await Lot(given[i], create: true);
            if (parts[i] <= 0) throw new Refusal($"There is no cost for {lot.Number} yet.");
            Add(lot, place, given[i].Quantity, new(parts[i], parts[i]), FinanceCostPart.Goods);
        }
        return [total];
    }

    private async Task<List<FinanceEventAmount>> Decided(FinanceEventStock stock, FinancePostingRule rule)
    {
        var amounts = new List<FinanceEventAmount>();
        foreach (var item in Some(stock))
        {
            var name = item.Rejected ? "rejected" : "accepted";
            var lot = await Lot(item);
            var cost = Take(lot, Role(rule, FinanceSide.Credit, name), item.Quantity, true);
            Add(lot, Role(rule, FinanceSide.Debit, name), item.Quantity, cost);
            amounts.Add(Amount(name, cost.Books));
        }
        return Merge(amounts);
    }

    private async Task<List<FinanceEventAmount>> CostAdded(FinanceEventStock stock, FinancePostingRule rule, FinanceCostedAmount total, FinanceCostPart part)
    {
        if (stock.Lots.Count == 0) throw new Refusal("This cost names no batch.");
        var given = new List<(FinanceLot Lot, decimal Weight)>();
        var stated = stock.Lots.All(item => item.Amount is not null);
        foreach (var item in stock.Lots)
        {
            var lot = await Lot(item);
            // Without a share for each batch, dearer goods carry more of the cost.
            given.Add((lot, stated ? item.Amount!.Value : await db.FinanceStockMoves.Where(move => move.LotId == lot.Id && move.Part == FinanceCostPart.Goods).SumAsync(move => move.ActualCost)));
        }
        if (given.Sum(item => item.Weight) <= 0) throw new Refusal("ORYX cannot share this cost, because the batches it names have no cost of their own.");
        var parts = Split(total.Ledger, given.Select(item => item.Weight).ToList());
        for (var i = 0; i < given.Count; i++) await Spread(given[i].Lot, new(parts[i], parts[i]), part, null);
        var amounts = ByPlace(rule, part == Rebate);
        // The bill stays one amount in its own currency; each place shows its part of it.
        var shares = Split(total.Amount, amounts.Select(item => item.Amount).ToList(), 4);
        return amounts.Select((item, index) => (FinanceEventAmount)new FinanceCostedAmount
        {
            Name = item.Name, CurrencyId = total.CurrencyId, RateId = total.RateId, Ledger = item.Amount, Amount = total.Amount < 0 ? Math.Min(shares[index], -0.0001m) : Math.Max(shares[index], 0.0001m),
        }).ToList();
    }

    /// <summary>A purchase cost entered by mistake leaves the goods it was given to, wherever they are now, and the bill with it.</summary>
    private Task<List<FinanceEventAmount>> CostWithdrawn(FinanceEventStock stock, FinancePostingRule rule, FinanceCostedAmount total) =>
        CostAdded(stock, rule, new() { Name = total.Name, CurrencyId = total.CurrencyId, RateId = total.RateId, Amount = -total.Amount, Ledger = -total.Ledger }, FinanceCostPart.PurchaseCost);

    /// <summary>Goods that turn out to be there after all come back at what the batch costs, or cost when it was last there.</summary>
    private async Task<List<FinanceEventAmount>> Found(FinanceEventStock stock, FinancePostingRule rule)
    {
        var amounts = new List<FinanceEventAmount>();
        foreach (var item in Some(stock))
        {
            var lot = await Lot(item);
            var places = new[] { Quarantine, Materials, Finished }.Where(place => item.Place == place || item.Place is null && held.GetValueOrDefault((lot.Id, place))?.Quantity > 0).ToList();
            if (places.Count != 1) throw new Refusal($"The fact must say where the goods of {lot.Number} were found.");
            var place = places[0];
            var there = held.GetValueOrDefault((lot.Id, place));
            var basis = there is { Quantity: > 0 } ? there : await LastHeld(lot, place) ?? throw new Refusal($"{lot.Number} never had a cost {FinanceEventTypes.Words(place)}, so ORYX cannot value what was found.");
            var value = Round(Share(basis.Cost.Actual, item.Quantity, basis.Quantity));
            if (value <= 0) throw new Refusal($"These goods of {lot.Number} are worth nothing in the books.");
            Add(lot, place, item.Quantity, new(value, value));
            Add(lot, Lost, -item.Quantity, new(-value, -value));
            amounts.Add(Amount(rule.Lines.FirstOrDefault(line => line.Side == FinanceSide.Debit && line.Role == place)?.Amount ?? throw NoPlace(place), value));
        }
        return Merge(amounts);
    }

    /// <summary>What all that ever came into a place cost, for a batch of which nothing is left there.</summary>
    private async Task<Held> LastHeld(FinanceLot lot, FinanceAccountRole place)
    {
        var came = await db.FinanceStockMoves.Where(move => move.LotId == lot.Id && move.Place == place && (move.Quantity > 0 || move.Quantity == 0 && move.Value > 0))
            .Select(move => new { move.Quantity, move.Value, move.ActualCost }).ToListAsync();
        return came.Sum(move => move.Quantity) <= 0 ? null : new() { Quantity = came.Sum(move => move.Quantity), Cost = new(came.Sum(move => move.Value), came.Sum(move => move.ActualCost)) };
    }

    private async Task<List<FinanceEventAmount>> Charged(FinanceEvent fact, FinancePostingRule rule)
    {
        var stock = fact.Stock;
        var batch = await Batch(stock, create: true);
        if (await IsFinished(batch)) throw new Refusal($"{batch.Number} is already completed, so nothing more can be charged to it.");
        if (stock.Lots.Count + stock.Hours.Count == 0) throw new Refusal("This fact charges nothing to the batch.");
        decimal material = 0;
        foreach (var item in stock.Lots.Count == 0 ? [] : Some(stock))
        {
            var lot = await Lot(item);
            var cost = Take(lot, Role(rule, FinanceSide.Credit, "material"), item.Quantity, false);
            Add(batch, InProgress, 0, cost, FinanceCostPart.Material, lot, item.Quantity);
            material += cost.Books;
        }
        var amounts = new List<FinanceEventAmount> { Amount("material", material) };
        foreach (var hours in stock.Hours)
        {
            if (hours.Hours <= 0) throw new Refusal("The hours of a work centre must be above zero.");
            var centre = hours.WorkCentre?.Trim().ToLower();
            var rate = await db.FinanceProductionRates.AsNoTracking()
                .Where(item => item.CompanyId == company.Id && item.Kind == hours.Kind && item.WorkCentre.ToLower() == centre && item.Status == FinanceDecision.Approved && item.FromDate <= fact.Date)
                .OrderByDescending(item => item.FromDate).FirstOrDefaultAsync()
                ?? throw new Refusal($"There is no approved {hours.Kind.ToString().ToLower()} rate for {hours.WorkCentre?.Trim()} on {fact.Date:d MMMM yyyy}.");
            var value = Round(Share(rate.MonthlyCost, hours.Hours, rate.NormalHours));
            Add(batch, InProgress, 0, new(value, value), hours.Kind == FinanceProductionCost.Labour ? FinanceCostPart.Labour : FinanceCostPart.Overhead);
            amounts.Add(Amount(hours.Kind == FinanceProductionCost.Labour ? "labour" : "overhead", value));
        }
        return Merge(amounts);
    }

    private async Task<List<FinanceEventAmount>> Returned(FinanceEventStock stock, FinancePostingRule rule)
    {
        var batch = await Batch(stock);
        if (await IsFinished(batch)) throw new Refusal($"{batch.Number} is already completed, so no material can come back from it.");
        var to = Role(rule, FinanceSide.Debit, "material");
        decimal total = 0;
        foreach (var item in Some(stock))
        {
            var lot = await Lot(item);
            var used = await db.FinanceStockMoves.Where(move => move.LotId == batch.Id && move.FromLotId == lot.Id).GroupBy(move => move.Part)
                .Select(group => new { Part = group.Key, Quantity = group.Sum(move => move.FromQuantity), Books = group.Sum(move => move.Value), Actual = group.Sum(move => move.ActualCost) }).ToListAsync();
            // Another line of this fact may already have given some back.
            var given = moves.Where(move => move.LotId == batch.Id && move.FromLotId == lot.Id).ToList();
            var quantity = used.Sum(part => part.Quantity) + given.Sum(move => move.FromQuantity);
            if (item.Quantity > quantity) throw new Refusal($"{batch.Number} used {quantity:0.##########} {lot.Unit} of {lot.Number}, so {item.Quantity:0.##########} cannot come back.");
            var cost = new FinanceCost();
            foreach (var part in used.OrderBy(part => part.Part))
            {
                var left = given.Where(move => move.Part == part.Part).Aggregate(new FinanceCost(part.Books, part.Actual), (sum, move) => sum + new FinanceCost(move.Value, move.ActualCost));
                var back = item.Quantity == quantity ? left : new(Round(Share(left.Books, item.Quantity, quantity)), Round(Share(left.Actual, item.Quantity, quantity)));
                Add(batch, InProgress, 0, -back, part.Part, lot, part.Part == FinanceCostPart.Material ? -item.Quantity : 0);
                cost += back;
                // A late bill keeps its own line on the material, so its whole cost can still be read there.
                Add(lot, to, part.Part == FinanceCostPart.Material ? item.Quantity : 0, back, part.Part is FinanceCostPart.LateCost or Rebate ? part.Part : null);
            }
            if (held[(batch.Id, InProgress)].Cost.Books < 0) throw new Refusal($"The cost of this material has already left {batch.Number} with its output.");
            total += cost.Books;
        }
        return [Amount("material", total)];
    }

    /// <summary>
    /// Moves the cost of a batch to its output. An earlier output was valued by an estimate; the last one settles it, so each
    /// unit of the batch ends with the same cost and what was sold or lost meanwhile gets its share of the difference.
    /// </summary>
    private async Task<List<FinanceEventAmount>> Completed(FinanceEventStock stock, FinancePostingRule rule)
    {
        var batch = await Batch(stock);
        var quantity = stock.Batch.Quantity;
        if (quantity <= 0) throw new Refusal("The output of the batch must be above zero.");
        if (await IsFinished(batch)) throw new Refusal($"{batch.Number} is already completed.");
        var open = held.GetValueOrDefault((batch.Id, InProgress))?.Cost ?? default;
        if (open.Books <= 0) throw new Refusal($"Nothing is charged to {batch.Number} yet, so its output has no cost.");
        var earlier = await Whereabouts(batch);
        var before = earlier.Sum(item => item.Quantity);
        var place = Role(rule, FinanceSide.Debit, "value");
        FinanceCost now;
        if (stock.MoreToCome)
        {
            var remaining = stock.ExpectedQuantity - before ?? throw new Refusal("Say how much the whole batch should give, because more output will follow.");
            now = quantity >= remaining ? open : new(Round(Share(open.Books, quantity, remaining)), Round(Share(open.Actual, quantity, remaining)));
            Add(batch, InProgress, 0, -now);
        }
        else
        {
            var charged = await db.FinanceStockMoves.Where(move => move.LotId == batch.Id && move.Place == InProgress && move.Part == null)
                .GroupBy(move => move.LotId).Select(group => new { Books = -group.Sum(move => move.Value), Actual = -group.Sum(move => move.ActualCost) }).FirstOrDefaultAsync();
            var taken = new FinanceCost(charged?.Books ?? 0, charged?.Actual ?? 0);
            var whole = open + taken;
            var settled = before == 0 ? default : new FinanceCost(Round(Share(whole.Books, before, before + quantity)), Round(Share(whole.Actual, before, before + quantity))) - taken;
            now = open - settled;
            Add(batch, InProgress, 0, -open, finishes: true);
            await Settle(batch, earlier, settled.Books, taken.Actual + settled.Actual);
        }
        Add(batch, place, quantity, now);
        return ByPlace(rule);
    }

    /// <summary>
    /// Brings what came out before to its final cost. The outputs may have had different estimates, so goods that were sold or lost
    /// meanwhile can be further from it than goods in stock: each place goes to its own share, not up or down by the same.
    /// </summary>
    private async Task Settle(FinanceLot batch, List<(FinanceAccountRole Place, FinanceLot Batch, decimal Quantity)> goods, decimal difference, decimal final)
    {
        var weights = goods.Select(item => item.Quantity).ToList();
        decimal[] shares = Split(final, weights), averaged = Split(difference, weights);
        for (var i = 0; i < goods.Count; i++)
        {
            var user = goods[i].Batch?.Id;
            var has = user is null ? held[(batch.Id, goods[i].Place)].Cost.Actual : await db.FinanceStockMoves.Where(move => move.LotId == user && move.FromLotId == batch.Id).SumAsync(move => move.ActualCost);
            var actual = shares[i] - has;
            var cost = new FinanceCost(Averages ? averaged[i] : actual, actual);
            if (user is not null) await Spread(goods[i].Batch, cost, FinanceCostPart.LateCost, batch);
            else if (!cost.IsZero) Add(batch, goods[i].Place, 0, cost);
        }
    }

    private async Task<List<FinanceEventAmount>> Out(FinanceEventStock stock, FinancePostingRule rule, string name, FinanceAccountRole to, bool alone)
    {
        var from = Role(rule, FinanceSide.Credit, name);
        decimal total = 0;
        foreach (var item in Some(stock))
        {
            var lot = await Lot(item);
            var cost = Take(lot, from, item.Quantity, alone);
            Add(lot, to, item.Quantity, cost);
            total += cost.Books;
        }
        return [Amount(name, total)];
    }

    private async Task<List<FinanceEventAmount>> WrittenOff(FinanceEventStock stock, FinancePostingRule rule)
    {
        var amounts = new List<FinanceEventAmount>();
        foreach (var item in Some(stock))
        {
            var lot = await Lot(item);
            var places = new[] { Quarantine, Materials, Finished }.Where(place => (item.Place is null || item.Place == place) && held.GetValueOrDefault((lot.Id, place))?.Quantity > 0).ToList();
            if (places.Count > 1) throw new Refusal($"{lot.Number} is in more than one place. The fact must say where the lost goods were.");
            var from = places.Count == 1 ? places[0] : throw new Refusal($"{lot.Number} is not in stock{(item.Place is null ? "" : $" as {FinanceEventTypes.Words(item.Place)}")}.");
            var cost = Take(lot, from, item.Quantity, true);
            Add(lot, Lost, item.Quantity, cost);
            amounts.Add(Amount(rule.Lines.FirstOrDefault(line => line.Side == FinanceSide.Credit && line.Role == from)?.Amount ?? throw NoPlace(from), cost.Books));
        }
        return Merge(amounts);
    }

    /// <summary>
    /// What labour and overhead cost beyond what batches took is an expense of the month. When batches took more than was
    /// spent, the excess goes back to the batches of the month, because stock is never worth more than it cost.
    /// </summary>
    private async Task<List<FinanceEventAmount>> NotShared(FinanceEvent fact, FinancePostingRule rule)
    {
        decimal labour = await Pool(FinanceAccountRole.LabourPool, fact.Date), overhead = await Pool(FinanceAccountRole.OverheadPool, fact.Date), net = labour + overhead;
        if (labour == 0 && overhead == 0) throw new Refusal("Batches took all labour and overhead, so there is nothing to post.");
        if (net >= 0) return [Amount("labour", labour), Amount("value", overhead)];
        var month = new DateOnly(fact.Date.Year, fact.Date.Month, 1);
        var charged = await db.FinanceStockMoves.Where(move => move.CompanyId == company.Id && (move.Part == FinanceCostPart.Labour || move.Part == FinanceCostPart.Overhead) && move.Place == InProgress
                && move.Entry.Date >= month && move.Entry.Date <= fact.Date).GroupBy(move => new { move.Lot.Key, move.LotId }).Select(group => new { group.Key.Key, Cost = group.Sum(move => move.Value) })
            .Where(group => group.Cost > 0).OrderBy(group => group.Key).ToListAsync();
        if (charged.Count == 0) throw new Refusal("More labour and overhead was shared than spent, but no batch of this month took any.");
        var parts = Split(net, charged.Select(item => item.Cost).ToList());
        for (var i = 0; i < charged.Count; i++) await Spread(await Lot(new() { Key = charged[i].Key }), new(parts[i], parts[i]), FinanceCostPart.Overhead, null);
        return [Amount("labour", labour), Amount("value", overhead - net), .. ByPlace(rule)];
    }

    private Task<decimal> Pool(FinanceAccountRole role, DateOnly date) => db.FinanceEntryLines
        .Where(line => line.Entry.CompanyId == company.Id && line.Entry.Status == FinanceEntryStatus.Posted && line.Entry.Date <= date && line.Account.Role == role).SumAsync(line => line.Debit - line.Credit);

    // ---- Following goods and sharing cost ----

    /// <summary>Gives a cost to the goods of a batch wherever they are now. Goods that went back on a supplier claim carry none of it.</summary>
    private async Task Spread(FinanceLot lot, FinanceCost cost, FinanceCostPart part, FinanceLot from)
    {
        if (cost.IsZero) return;
        if (held.ContainsKey((lot.Id, InProgress)) && !await IsFinished(lot))
        {
            Add(lot, InProgress, 0, cost, part, from);
            if (part == Rebate) await ShareWithOutput(lot, cost);
            return;
        }
        var goods = await Whereabouts(lot);
        // A rebate is only for goods that were accepted. What still waits for quality control may go back at its full price.
        if (part == Rebate && goods.Any(item => item.Place != Quarantine)) goods.RemoveAll(item => item.Place == Quarantine);
        if (goods.Count == 0) { Add(lot, Lost, 0, cost, part, from); return; }
        var weights = goods.Select(item => item.Quantity).ToList();
        decimal[] books = Split(cost.Books, weights), actual = Split(cost.Actual, weights);
        for (var i = 0; i < goods.Count; i++)
            if (goods[i].Batch is { } batch) await Spread(batch, new(books[i], actual[i]), part == Rebate ? Rebate : FinanceCostPart.LateCost, lot);
            else if (!new FinanceCost(books[i], actual[i]).IsZero) Put(lot, goods[i].Place, new(books[i], actual[i]), part, from);
    }

    /// <summary>
    /// A batch with some output already keeps only the part of a rebate that belongs to what is still in production, so its cost cannot
    /// fall below nothing. The output takes the rest, as if the batch had cost less from the start.
    /// </summary>
    private async Task ShareWithOutput(FinanceLot batch, FinanceCost cost)
    {
        var saved = await db.FinanceStockMoves.Where(move => move.LotId == batch.Id && move.Place == InProgress && move.Part == null)
            .GroupBy(move => move.LotId).Select(group => new { Books = group.Sum(move => move.Value), Actual = group.Sum(move => move.ActualCost) }).FirstOrDefaultAsync();
        var now = moves.Where(move => move.LotId == batch.Id && move.Place == InProgress && move.Part is null).ToList();
        var taken = new FinanceCost(-(saved?.Books ?? 0) - now.Sum(move => move.Value), -(saved?.Actual ?? 0) - now.Sum(move => move.ActualCost));
        var goods = await Whereabouts(batch);
        if (taken.IsZero || goods.Count == 0) return;
        var whole = held[(batch.Id, InProgress)].Cost - cost + taken;
        var passed = new FinanceCost(Part(cost.Books, taken.Books, whole.Books), Part(cost.Actual, taken.Actual, whole.Actual));
        if (passed.IsZero) return;
        Add(batch, InProgress, 0, -passed);
        var weights = goods.Select(item => item.Quantity).ToList();
        decimal[] books = Split(passed.Books, weights), actual = Split(passed.Actual, weights);
        for (var i = 0; i < goods.Count; i++)
            if (goods[i].Batch is { } user) await Spread(user, new(books[i], actual[i]), Rebate, batch);
            else if (!new FinanceCost(books[i], actual[i]).IsZero) Put(batch, goods[i].Place, new(books[i], actual[i]), null, null);

        decimal Part(decimal total, decimal part, decimal all) => all <= 0 ? 0 : Round(Share(total, part, all));
    }

    /// <summary>
    /// Changes the cost of goods in a place. With an average cost, cheaper stock of the same item can leave less value there than a rebate
    /// takes off. What does not fit lowers the cost of sales, because the dear goods have left at that average.
    /// </summary>
    private void Put(FinanceLot lot, FinanceAccountRole place, FinanceCost cost, FinanceCostPart? part, FinanceLot from)
    {
        if (cost.Books < 0 && Averages && place is Materials or Finished && pools.TryGetValue((lot.ItemKey, place), out var pool) && pool.Cost.Books + cost.Books < Smallest)
        {
            var fits = -Math.Min(-cost.Books, Math.Max(0, pool.Cost.Books - Smallest));
            Add(lot, place, 0, new(fits, cost.Actual), part, from);
            Add(lot, Sold, 0, new(cost.Books - fits, 0), part, from);
            return;
        }
        Add(lot, place, 0, cost, part, from);
    }

    private async Task<List<(FinanceAccountRole Place, FinanceLot Batch, decimal Quantity)>> Whereabouts(FinanceLot lot)
    {
        var goods = new[] { Quarantine, Materials, Finished, Sold, Lost }.Select(place => (Place: place, Batch: (FinanceLot)null, Quantity: held.GetValueOrDefault((lot.Id, place))?.Quantity ?? 0)).ToList();
        var used = await db.FinanceStockMoves.Where(move => move.FromLotId == lot.Id && move.Part == FinanceCostPart.Material)
            .GroupBy(move => move.Lot.Key).Select(group => new { group.Key, Quantity = group.Sum(move => move.FromQuantity) }).OrderBy(group => group.Key).ToListAsync();
        foreach (var batch in used) goods.Add((InProgress, await Lot(new() { Key = batch.Key }), batch.Quantity));
        return goods.Where(item => item.Quantity > 0).ToList();
    }

    /// <summary>A reversed completion opens the batch again, so the two cancel out.</summary>
    private async Task<bool> IsFinished(FinanceLot batch) =>
        await db.FinanceStockMoves.Where(move => move.LotId == batch.Id && move.FinishesBatch).SumAsync(move => move.Value < 0 ? 1 : -1) > 0;

    /// <summary>Takes goods out of a place at their cost. The last of them take the rest, so no value stays behind without goods.</summary>
    /// <param name="alone">This cost is all the entry has, so it is at least the smallest amount the ledger can hold.</param>
    private FinanceCost Take(FinanceLot lot, FinanceAccountRole place, decimal quantity, bool alone)
    {
        var there = held.GetValueOrDefault((lot.Id, place));
        if (there is null || there.Quantity < quantity)
            throw new Refusal($"{lot.Number} has {there?.Quantity ?? 0:0.##########} {lot.Unit} as {FinanceEventTypes.Words(place)}, and this needs {quantity:0.##########}.");
        var shared = Averages && place != Quarantine ? pools[(lot.ItemKey, place)] : there;
        var cost = new FinanceCost(Part(shared, shared.Cost.Books), Part(there, there.Cost.Actual));
        if (alone && cost.Books <= 0) throw new Refusal($"These goods of {lot.Number} are worth nothing in the books.");
        Add(lot, place, -quantity, -cost);
        return cost;

        decimal Part(Held from, decimal value)
        {
            if (from.Quantity == quantity) return value;
            var part = Round(Share(value, quantity, from.Quantity));
            return alone && part == 0 ? Math.Min(Smallest, value) : part;
        }
    }

    private void Add(FinanceLot lot, FinanceAccountRole place, decimal quantity, FinanceCost cost, FinanceCostPart? part = null, FinanceLot from = null, decimal fromQuantity = 0, bool finishes = false)
    {
        moves.Add(new FinanceStockMove
        {
            Id = Guid.NewGuid(), CompanyId = company.Id, LotId = lot.Id, Place = place, Quantity = quantity, Value = cost.Books, ActualCost = cost.Actual, Part = part,
            FromLotId = from?.Id, FromQuantity = fromQuantity, FinishesBatch = finishes,
        });
        if (!held.TryGetValue((lot.Id, place), out var there)) held[(lot.Id, place)] = there = new();
        (there.Quantity, there.Cost) = (there.Quantity + quantity, there.Cost + cost);
        if (pools.TryGetValue((lot.ItemKey, place), out var pool)) (pool.Quantity, pool.Cost) = (pool.Quantity + quantity, pool.Cost + cost);
    }

    /// <summary>Finds a batch and what is held of it. A new one is added when the fact says enough about it.</summary>
    private async Task<FinanceLot> Lot(FinanceEventLot given, bool create = false)
    {
        if (lots.Values.FirstOrDefault(item => item.Key == given.Key) is { } known) return known;
        var lot = await db.FinanceLots.AsNoTracking().FirstOrDefaultAsync(item => item.CompanyId == company.Id && item.Key == given.Key);
        if (lot is null)
        {
            if (!create) throw new Refusal($"Batch {given.Number ?? given.Key} is not in the ledger yet.");
            string number = given.Number?.Trim(), item = given.ItemKey?.Trim(), unit = given.Unit?.Trim();
            if (string.IsNullOrEmpty(number) || string.IsNullOrEmpty(item) || string.IsNullOrEmpty(unit)) throw new Refusal("A new batch needs its number, its item and its unit.");
            var other = await db.FinanceLots.Where(row => row.CompanyId == company.Id && row.ItemKey == item && row.Unit != unit).Select(row => row.Unit).FirstOrDefaultAsync();
            if (other is not null) throw new Refusal($"{given.ItemName ?? item} is kept in {other}, but this batch is in {unit}.");
            lot = new() { Id = Guid.NewGuid(), CompanyId = company.Id, Key = given.Key, Number = number, ItemKey = item, ItemName = given.ItemName?.Trim() ?? item, Unit = unit, CreatedAt = DateTime.UtcNow };
            db.FinanceLots.Add(lot);
        }
        lots[lot.Id] = lot;
        foreach (var there in await db.FinanceStockMoves.Where(move => move.LotId == lot.Id).GroupBy(move => move.Place)
            .Select(group => new { Place = group.Key, Quantity = group.Sum(move => move.Quantity), Books = group.Sum(move => move.Value), Actual = group.Sum(move => move.ActualCost) }).ToListAsync())
            held[(lot.Id, there.Place)] = new() { Quantity = there.Quantity, Cost = new(there.Books, there.Actual) };
        if (!Averages) return lot;
        foreach (var place in new[] { Materials, Finished })
            if (!pools.ContainsKey((lot.ItemKey, place)))
            {
                var all = await db.FinanceStockMoves.Where(move => move.CompanyId == company.Id && move.Lot.ItemKey == lot.ItemKey && move.Place == place).GroupBy(move => move.Place)
                    .Select(group => new { Quantity = group.Sum(move => move.Quantity), Books = group.Sum(move => move.Value), Actual = group.Sum(move => move.ActualCost) }).FirstOrDefaultAsync();
                pools[(lot.ItemKey, place)] = new() { Quantity = all?.Quantity ?? 0, Cost = new(all?.Books ?? 0, all?.Actual ?? 0) };
            }
        return lot;
    }

    private async Task<FinanceLot> Batch(FinanceEventStock stock, bool create = false) =>
        stock.Batch is null ? throw new Refusal("This fact does not say which production batch it is for.") : await Lot(stock.Batch, create);

    private static List<FinanceEventLot> Some(FinanceEventStock stock) =>
        stock.Lots.Count == 0 || stock.Lots.Any(item => item.Quantity <= 0) ? throw new Refusal("Each batch in this fact needs a quantity above zero.") : stock.Lots;

    // ---- The posting rule decides which account, and so which place ----

    private static FinanceAccountRole Role(FinancePostingRule rule, FinanceSide side, string amount) => rule.Lines.FirstOrDefault(line => line.Side == side && line.Amount == amount)?.Role
        ?? throw new Refusal($"The posting rule for {FinanceEventTypes.Words(rule.Type)} does not say what to do with the amount \"{FinanceEventTypes.Words(amount)}\".");

    /// <summary>The cost each place gained, under the amount name the rule has for that place.</summary>
    /// <param name="inProgressToo">Batches in progress gain or lose cost here themselves, and do not only pass it on to their output.</param>
    private List<FinanceEventAmount> ByPlace(FinancePostingRule rule, bool inProgressToo = false) => Merge(moves.Where(move => inProgressToo || !(move.Part is null && move.Place == InProgress)).GroupBy(move => move.Place)
        .Where(group => group.Sum(move => move.Value) != 0)
        .Select(group => (FinanceEventAmount)Amount(rule.Lines.FirstOrDefault(line => line.Side == FinanceSide.Debit && line.Role == group.Key)?.Amount ?? throw NoPlace(group.Key), group.Sum(move => move.Value))).ToList());

    private static Refusal NoPlace(FinanceAccountRole place) => new($"The posting rule does not say where cost goes for goods that are now {(place == Sold ? "sold" : place == Lost ? "lost" : FinanceEventTypes.Words(place))}. Apply the newest industry pack, or prepare the next version of the rule.");

    private List<FinanceEventAmount> Merge(List<FinanceEventAmount> amounts) => amounts.GroupBy(item => item.Name).Select(group => (FinanceEventAmount)Amount(group.Key, group.Sum(item => item.Amount))).ToList();

    // ---- Arithmetic ----

    private decimal Round(decimal value) => Math.Round(value, company.LedgerDecimals, MidpointRounding.AwayFromZero);

    /// <summary>Multiplying first is exact; only very large figures must divide first to fit.</summary>
    internal static decimal Share(decimal total, decimal part, decimal whole) =>
        part == whole ? total : Math.Abs(total) < 10_000_000_000_000m && part < 10_000_000_000_000m ? total * part / whole : total * (part / whole);

    private decimal[] Split(decimal total, IReadOnlyList<decimal> weights) => Split(total, weights, company.LedgerDecimals);

    /// <summary>Shares a total by weight. The parts always add up to it, to the last cent.</summary>
    internal static decimal[] Split(decimal total, IReadOnlyList<decimal> weights, int decimals)
    {
        var whole = weights.Sum();
        var parts = new decimal[weights.Count];
        decimal reached = 0, given = 0;
        for (var i = 0; i < parts.Length; i++)
        {
            reached += weights[i];
            var upTo = reached == whole ? total : Math.Round(Share(total, reached, whole), decimals, MidpointRounding.AwayFromZero);
            (parts[i], given) = (upTo - given, upTo);
        }
        return parts;
    }
}
