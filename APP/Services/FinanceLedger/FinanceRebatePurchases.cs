using DOMAIN.Entities.FinanceLedger;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>What counts for a rebate, and what the ledger holds for it. Both are read from posted entries, so a reversal needs no work here.</summary>
public sealed partial class FinanceRebates
{
    /// <summary>A received batch and what of it counts.</summary>
    internal sealed class Purchase
    {
        public Guid LotId { get; init; }
        public string Key { get; init; }
        public string Number { get; init; }
        public string Item { get; init; }
        public string Unit { get; init; }
        public DateOnly Date { get; init; }
        public string Reference { get; init; }
        public FinanceEntryLinkDto Entry { get; init; }
        public decimal Received { get; init; }
        public decimal Waiting { get; init; }
        public decimal Rejected { get; init; }
        /// <summary>Accepted by quality control, or received by a company that has none.</summary>
        public decimal Counted { get; init; }
        /// <summary>What all of it cost, in the currency of the agreement.</summary>
        public decimal Cost { get; init; }
        /// <summary>What the counted part cost.</summary>
        public decimal Value { get; init; }
        public string Problem { get; init; }
    }

    /// <summary>One posting of an agreement, by the source key that made it.</summary>
    private sealed record Fact(string Key, FinanceEventType Type, decimal Amount, FinanceEntryLinkDto Entry, DateOnly Date, DateOnly? ReversedOn) { public bool Live => ReversedOn is null; }

    private sealed class Standing
    {
        /// <summary>The live rebate of each batch, without differences.</summary>
        public Dictionary<Guid, (string Key, string Number, decimal Amount)> Recorded = [];
        public decimal RecordedTotal => Recorded.Values.Sum(item => item.Amount);
        public decimal ClaimedTotal;
        /// <summary>Recorded and not claimed: what the ledger account holds for the agreement, in its own currency.</summary>
        public decimal Open;
        public DateOnly? LastRecorded;
    }

    /// <summary>
    /// The batches received from the supplier in the period, once each. The day of the receipt decides whether it counts, and quality control
    /// may decide later. When a batch was received more than once, each receipt takes its share of what was accepted.
    /// </summary>
    private Task<List<Purchase>> Purchases(FinanceRebateAgreement agreement, DateOnly asOf) =>
        Purchases(agreement.CompanyId, agreement.PartyId, agreement.Items.Select(item => item.Key).ToList(), agreement.StartDate, agreement.LastDay, agreement.CurrencyId, asOf);

    private async Task<List<Purchase>> Purchases(Guid companyId, Guid partyId, List<string> items, DateOnly first, DateOnly last, Guid currency, DateOnly asOf)
    {
        var until = asOf < last ? asOf : last;
        var supplier = await db.FinanceParties.Where(item => item.Id == partyId && item.CompanyId == companyId).Select(item => item.Key).SingleAsync();
        var receipts = await db.FinanceEntries.AsNoTracking().Include(entry => entry.Event)
            .Where(entry => entry.CompanyId == companyId && entry.Status == FinanceEntryStatus.Posted && entry.Date >= first && entry.Date <= until && entry.EventId != null && entry.Event.Type == FinanceEventType.GoodsReceived && entry.Event.PartyKey == supplier
                && !db.FinanceEntries.Any(other => other.ReversesEntryId == entry.Id && other.Status == FinanceEntryStatus.Posted && other.Date <= asOf)).ToDictionaryAsync(entry => entry.Id);
        var entries = receipts.Keys.ToList();
        var goods = await db.FinanceStockMoves.AsNoTracking().Include(move => move.Lot)
            .Where(move => entries.Contains(move.EntryId) && move.Part == FinanceCostPart.Goods && (items.Count == 0 || items.Contains(move.Lot.ItemKey))).ToListAsync();
        var lots = goods.Select(move => move.LotId).Distinct().ToList();
        var known = await db.FinanceStockMoves.AsNoTracking().Where(move => lots.Contains(move.LotId) && move.Entry.Date <= asOf).Select(move => new
        {
            move.LotId, move.Place, move.Quantity, move.Part, Type = move.Entry.Event != null ? (FinanceEventType?)move.Entry.Event.Type : move.Entry.ReversesEntry != null && move.Entry.ReversesEntry.Event != null ? move.Entry.ReversesEntry.Event.Type : null,
        }).ToListAsync();
        var totals = known.GroupBy(move => move.LotId).ToDictionary(group => group.Key, group => (
            All: group.Where(move => move.Part == FinanceCostPart.Goods).Sum(move => move.Quantity),
            Accepted: group.Where(move => move.Place is FinanceAccountRole.RawStock or FinanceAccountRole.FinishedStock && move.Type is FinanceEventType.GoodsReceived or FinanceEventType.QualityDecided).Sum(move => move.Quantity),
            Waiting: group.Where(move => move.Place == FinanceAccountRole.QuarantineStock).Sum(move => move.Quantity),
            Rejected: group.Where(move => move.Place == FinanceAccountRole.SupplierClaims).Sum(move => move.Quantity)));
        var company = await db.FinanceCompanies.AsNoTracking().SingleAsync(item => item.Id == companyId);
        var rates = new Dictionary<DateOnly, Result<(FinanceRate Rate, bool Needed)>>();
        var purchases = new List<Purchase>();
        foreach (var group in goods.GroupBy(move => (move.EntryId, move.LotId)))
        {
            var (entry, lot) = (receipts[group.Key.EntryId], group.First().Lot);
            var received = group.Sum(move => move.Quantity);
            var (all, accepted, waiting, rejected) = totals[lot.Id];
            if (received <= 0 || all <= 0) continue;
            decimal Mine(decimal quantity) => FinanceStockCosting.Share(quantity, received, all);
            var counted = Mine(Math.Max(0, accepted));
            var cost = Cost(entry, lot, group.Sum(move => move.ActualCost));
            string problem = null;
            if (cost is null)
            {
                if (!rates.TryGetValue(entry.Date, out var rate)) rates[entry.Date] = rate = await ledger.RateOn(company, currency, entry.Date);
                if (rate.IsFailure) problem = rate.Error.Description;
                else cost = Out(group.Sum(move => move.ActualCost), currency, rate.Value.Rate);
            }
            purchases.Add(new()
            {
                LotId = lot.Id, Key = lot.Key, Number = lot.Number, Item = lot.ItemName, Unit = lot.Unit, Date = entry.Date, Reference = entry.Event.Reference, Problem = problem,
                Entry = new() { Id = entry.Id, Number = entry.Number, Status = entry.Status }, Received = received, Waiting = Mine(waiting), Rejected = Mine(rejected), Counted = counted, Cost = cost ?? 0,
                Value = Math.Round(FinanceStockCosting.Share(cost ?? 0, counted, received), company.LedgerDecimals, MidpointRounding.AwayFromZero),
            });
        }
        return purchases.OrderBy(item => item.Date).ThenBy(item => item.Entry.Number).ThenBy(item => item.Number, StringComparer.Ordinal).ThenBy(item => item.LotId).ToList();

        // The bill in its own currency where that is the one of the agreement, so no exchange rate comes between.
        decimal? Cost(FinanceEntry entry, FinanceLot lot, decimal inLedger)
        {
            if (entry.Event.Amounts.FirstOrDefault() is { } bill && bill.CurrencyId == currency)
            {
                var mine = entry.Event.Stock.Lots.Where(item => item.Key == lot.Key).ToList();
                return mine.Count > 0 && mine.All(item => item.Amount is not null) ? mine.Sum(item => item.Amount) : bill.Amount;
            }
            return currency == company.LedgerCurrencyId ? inLedger : null;
        }
    }

    /// <summary>From the ledger currency to another: the opposite of what a line does.</summary>
    private static decimal Out(decimal amount, Guid currency, FinanceRate rate) => rate.BaseCurrencyId == currency ? amount / rate.Rate : amount * rate.Rate;

    /// <summary>What purchases earn, and the part of each. The parts add up to the whole.</summary>
    private static Result<(decimal Counted, decimal Total, List<(Purchase Purchase, decimal Rebate)> Parts)> Work(FinanceRebateAgreement agreement, List<Purchase> purchases, decimal? expectedTotal, int decimals)
    {
        var (byValue, percentage) = (agreement.Measure == FinanceRebateMeasure.Value, agreement.Reward == FinanceRebateReward.Percentage);
        if ((byValue || percentage) && purchases.FirstOrDefault(item => item.Problem is not null) is { } unknown)
            return Error.Conflict("FinanceLedger.RebateValue", $"{unknown.Number} cannot be valued in the currency of the agreement. {unknown.Problem}");
        // One line for each batch, also when it came in two deliveries.
        var goods = purchases.Where(item => item.Counted > 0).GroupBy(item => item.LotId).Select(group => group.Count() == 1 ? group.First() : new Purchase
        {
            LotId = group.Key, Key = group.First().Key, Number = group.First().Number, Counted = group.Sum(item => item.Counted), Value = group.Sum(item => item.Value),
        }).ToList();
        var counted = goods.Sum(item => byValue ? item.Value : item.Counted);
        if (expectedTotal < counted) return Error.Validation("FinanceLedger.RebateExpected", $"Already {counted:#,##0.##########} counts, so the whole period cannot reach less.");
        var weights = goods.Select(item => percentage ? item.Value : item.Counted).ToList();
        var total = FinanceRebateTerms.Rebate(agreement, expectedTotal ?? counted, weights.Sum(), decimals);
        if (total > 0 && !percentage && purchases.All(item => item.Problem is null) && total >= goods.Sum(item => item.Value))
            return Error.Conflict("FinanceLedger.RebateValue", "This rebate is as much as the goods cost, or more. Check the amount for each unit.");
        var parts = weights.Sum() > 0 ? FinanceStockCosting.Split(total, weights, decimals) : new decimal[goods.Count];
        // Cheap or free goods cannot take an amount for each unit that is more than they cost, so then dearer batches carry more of it.
        if (!percentage && purchases.All(item => item.Problem is null) && goods.Select((item, index) => parts[index] > item.Value).Any(over => over)) parts = FinanceStockCosting.Split(total, goods.Select(item => item.Value).ToList(), decimals);
        return (counted, total, goods.Select((item, index) => (item, parts[index])).ToList());
    }

    // ---- What was posted for an agreement ----

    private static string Prefix(Guid agreementId) => $"rebate:{agreementId}:";
    private static string ClaimKey(FinanceRebateClaim claim) => $"{Prefix(claim.AgreementId)}claim:{claim.Id}";
    private static string CreditKey(Guid agreementId, Guid id) => $"{Prefix(agreementId)}credit:{id}";
    private static string ChangeKey(FinanceRebateChange change, bool more) => $"{Prefix(change.AgreementId)}change:{change.Id}:{(more ? "more" : "less")}";
    private static string ReducedKey(FinanceRebateChange change) => $"{Prefix(change.AgreementId)}reduced:{change.Id}";
    private static string ExtraKey(FinanceRebateChange change) => $"{Prefix(change.AgreementId)}extra:{change.ClaimId}:{change.Id}";

    /// <summary>The claim and what was added to it later, as documents a credit can settle.</summary>
    private static List<string> ClaimKeys(FinanceRebateClaim claim, List<Fact> facts) => facts.Where(fact => fact.Live && fact.Type == FinanceEventType.SupplierRebateClaimed
        && (fact.Key == ClaimKey(claim) || fact.Key.StartsWith($"{Prefix(claim.AgreementId)}extra:{claim.Id}:"))).Select(fact => fact.Key).ToList();

    private async Task<List<Fact>> Facts(Guid companyId, Guid agreementId)
    {
        var prefix = Prefix(agreementId);
        var rows = await db.FinanceEntries.AsNoTracking().Where(entry => entry.CompanyId == companyId && entry.Status == FinanceEntryStatus.Posted && entry.EventId != null && entry.Event.SourceKey.StartsWith(prefix)).OrderBy(entry => entry.Number)
            .Select(entry => new
            {
                entry.Id, entry.Number, entry.Status, entry.Date, entry.Event.SourceKey, entry.Event.Type, entry.Event.Amounts,
                ReversedOn = db.FinanceEntries.Where(other => other.ReversesEntryId == entry.Id && other.Status == FinanceEntryStatus.Posted).Select(other => (DateOnly?)other.Date).FirstOrDefault(),
            }).ToListAsync();
        return rows.Select(row => new Fact(row.SourceKey, row.Type, row.Amounts[0].Amount, new() { Id = row.Id, Number = row.Number, Status = row.Status }, row.Date, row.ReversedOn)).ToList();
    }

    /// <summary>Where an agreement stands after every posting so far. Something reversed in the ledger does not count any more.</summary>
    private async Task<Standing> State(FinanceRebateAgreement agreement)
    {
        var facts = (await Facts(agreement.CompanyId, agreement.Id)).Where(fact => fact.Live).ToList();
        var keys = facts.Select(fact => fact.Key).ToHashSet();
        var state = new Standing
        {
            ClaimedTotal = facts.Where(fact => fact.Key.StartsWith($"{Prefix(agreement.Id)}claim:")).Sum(fact => fact.Amount),
            Open = facts.Sum(fact => fact.Type switch { FinanceEventType.SupplierRebateRecorded or FinanceEventType.SupplierRebateReduced => fact.Amount, FinanceEventType.SupplierRebateClaimed => -fact.Amount, _ => 0 }),
            LastRecorded = facts.Where(fact => fact.Type == FinanceEventType.SupplierRebateRecorded).Max(fact => (DateOnly?)fact.Date),
        };
        foreach (var change in await db.FinanceRebateChanges.AsNoTracking().Where(item => item.AgreementId == agreement.Id && item.Kind == FinanceRebateChangeKind.Expected && item.Status == FinanceDecision.Approved).ToListAsync())
            foreach (var share in change.Shares.Where(share => share.Amount != 0 && keys.Contains(ChangeKey(change, share.Amount > 0))))
                state.Recorded[share.LotId] = (share.Key, share.Number, state.Recorded.GetValueOrDefault(share.LotId).Amount + share.Amount);
        return state;
    }

    /// <summary>What of a claim is open, read from its open items, so a credit matched by hand counts too.</summary>
    private async Task<decimal> ClaimOpen(Guid companyId, FinanceRebateClaim claim, List<Fact> facts)
    {
        var keys = ClaimKeys(claim, facts);
        return (await FinanceMatching.States(db, companyId, lines => lines.Where(line => keys.Contains(line.Entry.Event.SourceKey) && line.Account.Control == FinanceAccountRole.SupplierRebateClaims))).Sum(item => item.CurrencyOpen);
    }

    private async Task<decimal> LedgerBalance(FinanceRebateAgreement agreement, FinanceAccountRole role)
    {
        var prefix = Prefix(agreement.Id);
        return await Lines(agreement.CompanyId, role, DateOnly.MaxValue)
            .Where(line => (line.Entry.Event != null ? line.Entry.Event.SourceKey : line.Entry.ReversesEntry.Event.SourceKey).StartsWith(prefix)).SumAsync(line => line.Debit - line.Credit);
    }

    private IQueryable<FinanceEntryLine> Lines(Guid companyId, FinanceAccountRole role, DateOnly asOf) => db.FinanceEntryLines.AsNoTracking()
        .Where(line => line.Entry.CompanyId == companyId && line.Entry.Status == FinanceEntryStatus.Posted && line.Entry.Date <= asOf && (line.Account.Role == role || line.Account.Control == role));
}
