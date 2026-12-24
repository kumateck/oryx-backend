using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using static DOMAIN.Entities.FinanceLedger.FinanceGroupLine;
using Kind = DOMAIN.Entities.FinanceLedger.FinanceGroupAdjustmentKind;
using Role = DOMAIN.Entities.FinanceLedger.FinanceAccountRole;

namespace APP.Services.FinanceLedger;

/// <summary>
/// Works out the combined figures of a group for some days. Inside, debits are above zero and credits below, so the figures of
/// each company and the lines of each adjustment add up to zero, and the combined statements balance by themselves. It reads
/// posted entries and changes nothing. How each figure is made is in docs/finance-ledger.md under "Group companies".
/// </summary>
internal sealed class FinanceGroupCombining(ApplicationDbContext db, FinanceLedgerService ledger, FinanceGroup combined, DateOnly from, DateOnly to)
{
    /// <summary>A group account or a line of the group itself.</summary>
    public readonly record struct Place(Guid? Account, FinanceGroupLine? Line)
    {
        public static implicit operator Place(FinanceGroupLine line) => new(null, line);
    }

    public sealed record Detail(Guid AccountId, string Number, string Name, decimal Ledger, decimal Amount, DateOnly? From, DateOnly To);

    public sealed class Column
    {
        public FinanceCompany Company;
        public decimal Share;
        public decimal? ClosingRate;
        public readonly Dictionary<Place, decimal> Amounts = [];
        public readonly Dictionary<Place, List<Detail>> Details = [];
    }

    /// <summary>One adjustment. A line that would be zero is left out.</summary>
    public sealed class Adjustment(Kind kind, string label, Guid? company, Guid? other)
    {
        public readonly Kind Kind = kind;
        public readonly string Label = label;
        public readonly Guid? Company = company, Other = other;
        public readonly Dictionary<Place, decimal> Lines = [];
        public Adjustment Add(Place place, decimal amount) { if (amount != 0) Lines[place] = Lines.GetValueOrDefault(place) + amount; return this; }
        /// <summary>Puts what is missing to zero on one line, so rounding can never unbalance the statements.</summary>
        public Adjustment Rest(Place place) => Add(place, -Lines.Values.Sum());
    }

    private sealed record Day(Guid AccountId, DateOnly Date, bool Moved, decimal Amount);

    /// <summary>What is known of one company: its books by day, and when it was in the group with which share.</summary>
    private sealed class Books
    {
        public FinanceCompany Company;
        public List<FinanceOwnershipChange> Changes;
        public Dictionary<Guid, FinanceAccount> Accounts;
        public List<Day> Days;
        public DateOnly Start;
        public DateOnly? End;
        public bool Foreign;
        public decimal ShareOn(DateOnly day) => FinanceGroupAccess.ShareOn(Changes, day) / 100;
        public bool In(DateOnly day) => ShareOn(day) > 0;
    }

    public readonly List<Column> Columns = [];
    public readonly List<Adjustment> Adjustments = [];
    public readonly List<FinanceGroupProblemDto> Problems = [];
    public Dictionary<Guid, FinanceGroupAccount> Accounts;
    private readonly Dictionary<Guid, Books> companies = [];
    private Dictionary<Guid, Guid> matches;
    private List<FinanceGroupRate> rates;
    private Dictionary<Guid, string> currencies;
    private readonly HashSet<(FinanceGroupRateKind, Guid, DateOnly)> missing = [];
    private readonly HashSet<Guid> unmatched = [];
    private DateOnly Before => from.AddDays(-1);
    private Books Parent => companies[combined.ParentCompanyId];

    private static bool IsResult(FinanceAccountType type) => type is FinanceAccountType.Income or FinanceAccountType.Expense;

    /// <summary>True for the lines of the profit and loss.</summary>
    public bool InProfit(Place place) => place.Account is { } id ? IsResult(Accounts[id].Type) : place.Line is ExchangeBetweenCompanies or BargainPurchase;

    /// <summary>A result of these days goes on its own line, one of earlier days to the results of earlier periods.</summary>
    private Place When(DateOnly day, Place place) => day >= from ? place : EarlierResults;

    public async Task Work()
    {
        await Load();
        await Sales();
        foreach (var books in companies.Values.OrderByDescending(item => item.Company.Id == combined.ParentCompanyId).ThenBy(item => item.Company.LegalName, StringComparer.Ordinal)) Combine(books);
        foreach (var books in companies.Values.Where(item => item != Parent).OrderBy(item => item.Company.LegalName, StringComparer.Ordinal)) Owned(books);
        await Dealings();
        await Balances();
        await ProfitInStock();
        await Entries();
        await Check();
        Adjustments.RemoveAll(item => item.Lines.Values.All(amount => amount == 0));
    }

    // ---- Reading ----

    private async Task Load()
    {
        Accounts = await db.FinanceGroupAccounts.AsNoTracking().Where(item => item.GroupId == combined.Id).ToDictionaryAsync(item => item.Id);
        matches = await db.FinanceGroupAccountMatches.AsNoTracking().Where(item => item.GroupId == combined.Id).ToDictionaryAsync(item => item.AccountId, item => item.GroupAccountId);
        rates = await db.FinanceGroupRates.AsNoTracking().Where(item => item.GroupId == combined.Id && item.Status == FinanceDecision.Approved).ToListAsync();
        currencies = await db.Currencies.AsNoTracking().ToDictionaryAsync(item => item.Id, item => item.Name);
        var changes = await db.FinanceOwnershipChanges.AsNoTracking().Where(item => item.GroupId == combined.Id && item.Status == FinanceDecision.Approved && item.Date <= to).OrderBy(item => item.Date).ToListAsync();
        foreach (var own in changes.GroupBy(item => item.CompanyId))
        {
            var id = own.Key;
            var company = await db.FinanceCompanies.AsNoTracking().Include(item => item.LedgerCurrency).SingleAsync(item => item.Id == id);
            companies[id] = new()
            {
                Company = company, Changes = own.ToList(), Start = own.First().Date, End = own.FirstOrDefault(item => item.Share == 0)?.Date, Foreign = company.LedgerCurrencyId != combined.CurrencyId,
                Accounts = await db.FinanceAccounts.AsNoTracking().Where(item => item.CompanyId == id).ToDictionaryAsync(item => item.Id),
                Days = (await FinanceCloseChecks.Posted(db, id, to).GroupBy(line => new { line.AccountId, line.Entry.Date, Moved = line.Entry.Kind == FinanceEntryKind.YearTransfer })
                    .Select(rows => new { rows.Key.AccountId, rows.Key.Date, rows.Key.Moved, Amount = rows.Sum(line => line.Debit - line.Credit) }).ToListAsync()).Select(item => new Day(item.AccountId, item.Date, item.Moved, item.Amount)).ToList(),
            };
        }
    }

    /// <summary>What the parent's books show as the result of selling a share.</summary>
    private async Task Sales()
    {
        var sales = await (from change in db.FinanceOwnershipChanges.AsNoTracking()
                           join line in db.FinanceEntryLines.AsNoTracking() on change.EntryId equals line.EntryId
                           where change.GroupId == combined.Id && change.Status == FinanceDecision.Approved && change.Date <= to && (line.Account.Type == FinanceAccountType.Income || line.Account.Type == FinanceAccountType.Expense)
                           select new { change.Id, change.Date, line.AccountId, Amount = line.Debit - line.Credit }).ToListAsync();
        foreach (var sale in sales.GroupBy(item => item.Id)) recorded[sale.Key] = sale.Select(item => (To(item.AccountId), Round(Average(Parent, item.Date, item.Amount)))).ToList();
    }

    /// <summary>The group account an account belongs to. One that is not matched is noted, and then there are no figures.</summary>
    private Place To(Guid account)
    {
        if (matches.TryGetValue(account, out var target)) return new(target, null);
        unmatched.Add(account);
        return default;
    }

    // ---- Rates ----

    private readonly Dictionary<(Guid Company, Guid Account, DateOnly Day), (decimal Reached, decimal Given)> shared = [];

    /// <summary>
    /// Rounds one part of an account that several pairs of companies take apart. All parts together are the rounded account, as it
    /// stands in the column of the company, so no cent of it stays behind.
    /// </summary>
    private decimal Part(Guid company, Guid account, DateOnly day, decimal amount)
    {
        var (reached, given) = shared.GetValueOrDefault((company, account, day));
        reached += amount;
        var upTo = Round(reached);
        shared[(company, account, day)] = (reached, upTo);
        return upTo - given;
    }

    private decimal Round(decimal amount) => Math.Round(amount, combined.Decimals, MidpointRounding.AwayFromZero);

    /// <summary>Units of a currency for one unit of the group's, or null when nobody approved that rate.</summary>
    private decimal? Rate(FinanceGroupRateKind kind, Guid currency, DateOnly date)
    {
        if (currency == combined.CurrencyId) return 1;
        if (kind == FinanceGroupRateKind.MonthAverage) date = new(date.Year, date.Month, 1);
        var rate = rates.FirstOrDefault(item => item.Kind == kind && item.Date == date && (item.BaseCurrencyId == currency || item.QuoteCurrencyId == currency));
        if (rate is not null) return rate.BaseCurrencyId == currency ? 1 / rate.Rate : rate.Rate;
        missing.Add((kind, currency, date));
        return null;
    }

    /// <summary>Not rounded, so that a sum is rounded once.</summary>
    private decimal Turn(FinanceGroupRateKind kind, Guid currency, DateOnly date, decimal amount)
    {
        if (amount == 0 || currency == combined.CurrencyId) return amount;
        if (Rate(kind, currency, date) is null) return 0;
        var month = kind == FinanceGroupRateKind.MonthAverage ? new DateOnly(date.Year, date.Month, 1) : date;
        var rate = rates.First(item => item.Kind == kind && item.Date == month && (item.BaseCurrencyId == currency || item.QuoteCurrencyId == currency));
        return rate.BaseCurrencyId == currency ? amount * rate.Rate : amount / rate.Rate;
    }

    private decimal OnDay(Books books, DateOnly day, decimal amount) => Turn(FinanceGroupRateKind.Day, books.Company.LedgerCurrencyId, day, amount);
    private decimal Average(Books books, DateOnly day, decimal amount) => Turn(FinanceGroupRateKind.MonthAverage, books.Company.LedgerCurrencyId, day, amount);

    // ---- One company ----

    /// <summary>Adds up the flows of some days month by month, each at the average of its month.</summary>
    private decimal Flows(Books books, IEnumerable<Day> days) => !books.Foreign ? days.Sum(day => day.Amount) : days.GroupBy(day => (day.Date.Year, day.Date.Month)).Sum(month => Average(books, month.First().Date, month.Sum(day => day.Amount)));

    private void Combine(Books books)
    {
        var (first, live) = (books.Start, books.In(to));
        // Sold before these days: only what the parent's own books say is left.
        if (!live && books.End <= from) return;
        var last = live ? to : books.End!.Value.AddDays(-1);
        var column = new Column { Company = books.Company, Share = books.ShareOn(last) * 100, ClosingRate = books.Foreign && live ? Rate(FinanceGroupRateKind.Day, books.Company.LedgerCurrencyId, to) : null };
        Columns.Add(column);
        var opening = first > from ? first : from;
        void Put(FinanceAccount account, decimal own, decimal amount, DateOnly? since)
        {
            var place = To(account.Id);
            if (own == 0 && amount == 0 || place == default) return;
            column.Amounts[place] = column.Amounts.GetValueOrDefault(place) + amount;
            if (!column.Details.TryGetValue(place, out var details)) column.Details[place] = details = [];
            details.Add(new(account.Id, account.Number, account.Name, own, amount, since, last));
        }
        foreach (var days in books.Days.GroupBy(day => day.AccountId))
        {
            var account = books.Accounts[days.Key];
            if (IsResult(account.Type))
            {
                var now = days.Where(day => !day.Moved && day.Date >= opening && day.Date <= last).ToList();
                Put(account, now.Sum(day => day.Amount), Round(Flows(books, now)), opening);
                if (!live) continue;
                // Results from before the company joined were part of what the group bought, at the rate of that day.
                var earlier = OnDay(books, first, days.Where(day => day.Date < first).Sum(day => day.Amount)) + Flows(books, days.Where(day => !day.Moved && day.Date >= first && day.Date < from));
                column.Amounts[EarlierResults] = column.Amounts.GetValueOrDefault(EarlierResults) + Round(earlier);
            }
            else if (!live) continue;
            else if (account.Type == FinanceAccountType.Equity)
                Put(account, days.Where(day => !day.Moved || day.Date < first).Sum(day => day.Amount), Round(OnDay(books, first, days.Where(day => day.Date < first).Sum(day => day.Amount)) + Flows(books, days.Where(day => !day.Moved && day.Date >= first))), null);
            else Put(account, days.Sum(day => day.Amount), Round(OnDay(books, to, days.Sum(day => day.Amount))), null);
        }
        // What the rates leave over is the exchange difference of the company, which is equity. For a company that was sold, its result left the group with it.
        column.Amounts[live ? TranslationReserve : EarlierResults] = column.Amounts.GetValueOrDefault(live ? TranslationReserve : EarlierResults) - column.Amounts.Values.Sum();
    }

    /// <summary>Assets less debts at the start of a day, in the group's currency at the rate of that day. At the end of the last day, ask for that day itself.</summary>
    private decimal NetAssets(Books books, DateOnly day, bool closing = false) => OnDay(books, day, books.Days
        .Where(item => (closing ? item.Date <= day : item.Date < day) && books.Accounts[item.AccountId].Type is (FinanceAccountType.Asset or FinanceAccountType.Liability)).Sum(item => item.Amount));

    // ---- What the group owns of a company ----

    private void Owned(Books books)
    {
        var (id, currency) = (books.Company.Id, books.Company.LedgerCurrencyId);
        var live = books.In(to);
        if (!live && books.End < from) return;
        var investments = Parent.Accounts.Values.Where(item => item.Internal == Role.GroupInvestments).OrderByDescending(item => item.Role == Role.GroupInvestments).ThenBy(item => item.Number, StringComparer.Ordinal).FirstOrDefault();
        var changes = books.Changes;
        var first = changes[0];
        var end = live ? to : books.End!.Value;
        // The cost stands in the parent's books at the closing rate. The group measures it at the rate of the day it was paid.
        Adjustment Cost(Adjustment item, decimal cost, DateOnly day)
        {
            if (cost == 0 || investments is null) return item.Add(OwnershipChanges, -Round(OnDay(Parent, day, cost)));
            var (now, then) = (Round(OnDay(Parent, to, cost)), Round(OnDay(Parent, day, cost)));
            return item.Add(To(investments.Id), -now).Add(TranslationReserve, now - then);
        }

        var bought = NetAssets(books, first.Date);
        var paid = OnDay(Parent, first.Date, first.Cost);
        var goodwill = Round(paid) - Round(first.Share / 100 * bought);
        var purchase = new Adjustment(Kind.Purchase, "Purchase of the company", id, null);
        if (live)
        {
            foreach (var days in books.Days.Where(day => day.Date < first.Date).GroupBy(day => day.AccountId))
                if (books.Accounts[days.Key].Type is not (FinanceAccountType.Asset or FinanceAccountType.Liability))
                    purchase.Add(IsResult(books.Accounts[days.Key].Type) ? EarlierResults : To(days.Key), -Round(OnDay(books, first.Date, days.Sum(day => day.Amount))));
            Cost(purchase, first.Cost, first.Date).Add(OutsideOwners, -(Round(bought) - Round(first.Share / 100 * bought)));
            purchase.Add(goodwill >= 0 ? Goodwill : When(first.Date, BargainPurchase), goodwill).Rest(TranslationReserve);
            Adjustments.Add(purchase);
        }

        // Later changes. The outside owners are measured by their part of the net assets, so no result comes from buying or selling a part.
        for (var i = 1; i < changes.Count; i++)
        {
            var (change, before) = (changes[i], changes[i - 1].Share);
            if (change.Share == 0 || !live) continue;
            var item = new Adjustment(Kind.ShareChange, change.Share == before ? "Capital paid in by the parent" : change.Share > before ? "Bought a larger share" : "Sold a part of the share", id, null);
            if (change.Share == before)
            {
                // Taken out of the equity account the company put the capital on that day.
                var capital = books.Days.Where(day => day.Date == change.Date && !day.Moved && day.Amount < 0 && books.Accounts[day.AccountId].Type == FinanceAccountType.Equity).MinBy(day => day.Amount);
                Cost(item, change.Cost, change.Date).Rest(capital is null ? OwnershipChanges : To(capital.AccountId));
            }
            else
            {
                item.Add(OutsideOwners, Round((change.Share - before) / 100 * NetAssets(books, change.Date)));
                Cost(item, change.Cost, change.Date);
                // The result the parent recorded on the sale is no result of the group while it keeps control.
                if (change.Share < before) foreach (var (place, amount) in Recorded(change)) item.Add(When(change.Date, place), -amount);
                item.Rest(OwnershipChanges);
            }
            Adjustments.Add(item);
        }

        // Goodwill belongs to the company that was bought, so it follows that company's currency.
        decimal Now(DateOnly day) => goodwill <= 0 || !books.Foreign ? Math.Max(0, goodwill) : Rate(FinanceGroupRateKind.Day, currency, first.Date) is { } then ? Round(OnDay(books, day, goodwill * then)) : 0;
        if (live && goodwill > 0 && books.Foreign) Adjustments.Add(new Adjustment(Kind.GoodwillTranslation, "Goodwill at the closing rate", id, null).Add(Goodwill, Now(to) - goodwill).Rest(TranslationReserve));

        // The outside owners take their part of everything that happened since, by the share of the time.
        var outside = new Adjustment(live ? Kind.OutsideOwners : Kind.Sale, live ? "Part of the outside owners" : "Sale of the company", id, null);
        decimal reserve = 0, result = 0;
        for (var i = 0; i < changes.Count && changes[i].Share > 0; i++)
        {
            var (start, next) = (changes[i].Date, i + 1 < changes.Count ? changes[i + 1].Date : (DateOnly?)null);
            var part = 1 - changes[i].Share / 100;
            decimal flows = 0;
            foreach (var days in books.Days.Where(day => !day.Moved && day.Date >= start && (next == null || day.Date < next) && books.Accounts[day.AccountId].Type is not (FinanceAccountType.Asset or FinanceAccountType.Liability)).GroupBy(day => day.AccountId))
                foreach (var now in new[] { true, false })
                {
                    var amount = Flows(books, days.Where(day => day.Date >= from == now));
                    flows += amount;
                    if (IsResult(books.Accounts[days.Key].Type))
                    {
                        if (now) result -= part * amount;
                        else if (live) outside.Add(EarlierResults, -Round(part * amount));
                    }
                    else if (live) outside.Add(To(days.Key), -Round(part * amount));
                }
            // Assets less debts equal what is left on the other accounts, with the opposite sign.
            var difference = (next is { } day ? NetAssets(books, day) : NetAssets(books, end, closing: true)) - NetAssets(books, start) + flows;
            reserve += difference * (1 - part);
            if (live) outside.Add(TranslationReserve, Round(part * difference));
        }
        outside.Add(OutsideShareOfProfit, Round(result));
        if (live) { Adjustments.Add(outside.Rest(OutsideOwners)); return; }

        // The group gives up its part of the net assets and the goodwill, not what the parent once paid. The parent's own result is corrected by the difference.
        var share = changes[^2].Share / 100;
        var given = Round(share * NetAssets(books, end)) + Now(end);
        var cost = -Round(Average(Parent, end, changes[^1].Cost));
        var corrected = given - cost - Round(reserve) - (Now(end) - Math.Max(0, goodwill));
        var gains = Recorded(changes[^1]);
        outside.Add(When(end, gains.Count > 0 ? gains[0].Place : EarlierResults), corrected);
        Adjustments.Add(outside.Rest(EarlierResults));
    }

    private readonly Dictionary<Guid, List<(Place Place, decimal Amount)>> recorded = [];

    /// <summary>The result the parent's books show on the sale of a share.</summary>
    private List<(Place Place, decimal Amount)> Recorded(FinanceOwnershipChange change) => recorded.GetValueOrDefault(change.Id, []);

    // ---- Dealings between the companies ----

    private async Task Dealings()
    {
        var rows = await (from posting in db.FinanceDealingPostings.AsNoTracking()
                          join line in db.FinanceEntryLines.AsNoTracking() on posting.EntryId equals line.EntryId
                          where posting.Dealing.GroupId == combined.Id && line.Entry.Date <= to && line.Entry.Status == FinanceEntryStatus.Posted && line.Account.Internal == null
                              && (posting.Dealing.Kind == FinanceDealingKind.Goods || posting.Dealing.Kind == FinanceDealingKind.Services || posting.Dealing.Kind == FinanceDealingKind.Interest || posting.Dealing.Kind == FinanceDealingKind.Dividend)
                          select new { posting.DealingId, posting.Dealing.Kind, posting.Dealing.ClaimCompanyId, posting.Dealing.DebtCompanyId, posting.CompanyId, line.Entry.Date, line.AccountId, line.Account.Type, Amount = line.Debit - line.Credit }).ToListAsync();
        foreach (var pair in rows.GroupBy(item => (item.ClaimCompanyId, item.DebtCompanyId)).OrderBy(item => item.Key))
        {
            if (!companies.TryGetValue(pair.Key.ClaimCompanyId, out var claim) || !companies.TryGetValue(pair.Key.DebtCompanyId, out var debt)) continue;
            var trade = new Adjustment(Kind.Dealings, "Sales, services and interest between two companies", claim.Company.Id, debt.Company.Id);
            var dividends = new Adjustment(Kind.Dividends, "Dividends inside the group", claim.Company.Id, debt.Company.Id);
            decimal sales = 0;
            foreach (var item in pair.OrderBy(item => item.Date).ThenBy(item => item.DealingId).ThenBy(item => item.AccountId))
            {
                var books = item.CompanyId == claim.Company.Id ? claim : debt;
                // A cancellation is dated after the company was sold only when both sides are outside the group.
                if (books.End <= item.Date) continue;
                var amount = Average(books, item.Date, item.Amount);
                if (item.Kind == FinanceDealingKind.Dividend)
                {
                    if (books == claim) dividends.Add(When(item.Date, To(item.AccountId)), item.Date >= from ? -Part(books.Company.Id, item.AccountId, from, amount) : -Round(amount));
                    else dividends.Add(debt.In(to) ? To(item.AccountId) : EarlierResults, -Round(amount));
                }
                // Both sides of an earlier dealing are in the results of earlier periods, where they cancel by themselves.
                else if (item.Date < from) continue;
                else if (item.Kind == FinanceDealingKind.Goods)
                {
                    if (books == claim && item.Type == FinanceAccountType.Income) { var part = Part(books.Company.Id, item.AccountId, from, amount); trade.Add(To(item.AccountId), -part); sales += part; }
                }
                else if (IsResult(item.Type)) trade.Add(To(item.AccountId), -Part(books.Company.Id, item.AccountId, from, amount));
            }
            if (sales != 0 && pair.FirstOrDefault(item => item.Kind == FinanceDealingKind.Goods && item.CompanyId == claim.Company.Id && item.Type == FinanceAccountType.Expense) is { } sold) trade.Add(To(sold.AccountId), sales);
            Adjustments.Add(trade.Rest(ExchangeBetweenCompanies));
            Adjustments.Add(dividends.Rest(TranslationReserve));
        }
    }

    // ---- What they owe each other ----

    private async Task Balances()
    {
        var now = await Apart(to, true);
        var then = from > companies.Values.Min(item => item.Start) ? await Apart(Before, false) : [];
        foreach (var pair in now.Keys.Union(then.Keys).OrderBy(item => item))
        {
            var item = now.GetValueOrDefault(pair) ?? new Adjustment(Kind.Balances, "What two companies owe each other", pair.Item1, pair.Item2);
            // Both sides are the same in their own currency. What the rates leave is a result: of these days, or of earlier ones.
            var before = -(then.GetValueOrDefault(pair)?.Lines.Values.Sum() ?? 0);
            item.Add(EarlierResults, before).Rest(ExchangeBetweenCompanies);
            Adjustments.Add(item);
        }
    }

    /// <summary>The balances to take out on a day, by pair of companies.</summary>
    private async Task<Dictionary<(Guid, Guid), Adjustment>> Apart(DateOnly day, bool closing)
    {
        var result = new Dictionary<(Guid, Guid), Adjustment>();
        var lines = await FinanceDealings.Lines(db, combined.Id, day);
        if (closing)
            foreach (var pair in lines.GroupBy(line => line.IsClaim ? (line.Company, line.Other, line.Currency) : (line.Other, line.Company, line.Currency)))
                if (pair.Sum(line => line.InCurrency) != 0)
                    Problem(FinanceGroupProblemCode.AgreementDiffers, FinanceGroupProblemEffect.StopsPublishing, pair.Key.Item1, pair.Key.Item2, $"What they owe each other in {currencies[pair.Key.Currency]} differs by {FinanceCloseChecks.Money(Math.Abs(pair.Sum(line => line.InCurrency)))} between their books.");
        foreach (var line in lines.OrderBy(line => line.Company).ThenBy(line => line.Account).ThenBy(line => line.Other).ThenBy(line => line.Currency))
        {
            if (!companies.TryGetValue(line.Company, out var books) || !companies.TryGetValue(line.Other, out var other) || !books.In(day) || !other.In(day)) continue;
            var pair = line.IsClaim ? (line.Company, line.Other) : (line.Other, line.Company);
            if (!result.TryGetValue(pair, out var item)) result[pair] = item = new(Kind.Balances, "What two companies owe each other", pair.Item1, pair.Item2);
            item.Add(To(line.Account), -Part(line.Company, line.Account, day, OnDay(books, day, line.Ledger)));
            if (line.Currency == books.Company.LedgerCurrencyId || !await Revalued(books, day)) continue;
            // The month close brought the balance to the closing rate on an account beside it. That part goes too.
            var rate = await ledger.RateOn(books.Company, line.Currency, day);
            var role = line.IsClaim ? Role.ReceivablesRevaluation : Role.PayablesRevaluation;
            if (rate.IsFailure || books.Accounts.Values.FirstOrDefault(account => account.Role == role) is not { } beside) continue;
            var value = Math.Sign(line.InCurrency) * FinanceLedgerService.InLedger(Math.Abs(line.InCurrency), line.Currency, rate.Value.Rate, books.Company.LedgerDecimals);
            item.Add(To(beside.Id), -Round(OnDay(books, day, value - line.Ledger)));
        }
        return result;
    }

    private readonly Dictionary<(Guid, DateOnly), bool> revalued = [];

    private async Task<bool> Revalued(Books books, DateOnly day)
    {
        if (revalued.TryGetValue((books.Company.Id, day), out var known)) return known;
        var id = books.Company.Id;
        return revalued[(id, day)] = await db.FinanceEntries.AnyAsync(item => item.CompanyId == id && item.Status == FinanceEntryStatus.Posted && item.Date == day && item.Event.Type == FinanceEventType.BalancesRevalued
            && !db.FinanceEntries.Any(other => other.ReversesEntryId == item.Id && other.Status == FinanceEntryStatus.Posted));
    }

    // ---- Profit left in stock ----

    private async Task ProfitInStock()
    {
        HashSet<Guid> Inside(DateOnly day) => companies.Values.Where(item => item.In(day)).Select(item => item.Company.Id).ToHashSet();
        var now = await new FinanceGroupStock(db).On(combined.Id, to, Inside(to));
        var then = await new FinanceGroupStock(db).On(combined.Id, Before, Inside(Before));
        var entries = now.Concat(then).Select(item => item.SellerEntry).Distinct().ToList();
        var costs = (await db.FinanceEntryLines.AsNoTracking().Where(line => entries.Contains(line.EntryId) && line.Account.Type == FinanceAccountType.Expense).Select(line => new { line.EntryId, line.AccountId }).ToListAsync())
            .DistinctBy(line => line.EntryId).ToDictionary(line => line.EntryId, line => line.AccountId);
        decimal Worth(FinanceGroupStock.Left item) => Round(Average(companies[item.Seller], item.Date, item.Amount));
        foreach (var pair in now.Concat(then).Select(item => (item.Seller, item.Holder)).Distinct().OrderBy(item => item))
        {
            var item = new Adjustment(Kind.ProfitInStock, "Profit on goods still in the group", pair.Seller, pair.Holder);
            decimal change = 0, before = 0;
            foreach (var row in now.Where(row => (row.Seller, row.Holder) == pair))
            {
                var stock = companies[row.Holder].Accounts.Values.Where(account => account.Stock == row.Place).OrderByDescending(account => account.Role == row.Place).ThenBy(account => account.Number, StringComparer.Ordinal).First();
                item.Add(To(stock.Id), -Worth(row)).Add(To(costs[row.SellerEntry]), Worth(row));
                change += Worth(row);
            }
            foreach (var row in then.Where(row => (row.Seller, row.Holder) == pair))
            {
                item.Add(To(costs[row.SellerEntry]), -Worth(row)).Add(EarlierResults, Worth(row));
                (change, before) = (change - Worth(row), before + Worth(row));
            }
            Adjustments.Add(Shared(item, companies[pair.Seller], change, before));
        }
    }

    /// <summary>The outside owners of a company take their part of an adjustment that changes its result. Debits are above zero.</summary>
    private Adjustment Shared(Adjustment item, Books books, decimal result, decimal earlier)
    {
        var live = books.In(to);
        var part = 1 - (live ? books.ShareOn(to) : books.End is { } end ? books.ShareOn(end.AddDays(-1)) : 1);
        if (part == 0) return item;
        var (now, then) = (Round(part * result), Round(part * earlier));
        item.Add(OutsideShareOfProfit, -now);
        return live ? item.Add(EarlierResults, -then).Add(OutsideOwners, now + then) : item.Add(EarlierResults, now);
    }

    // ---- The group's own book ----

    private async Task Entries()
    {
        foreach (var entry in await db.FinanceGroupEntries.AsNoTracking().Where(item => item.GroupId == combined.Id && item.Status == FinanceDecision.Approved && item.Date <= to).OrderBy(item => item.Number).ToListAsync())
        {
            if (entry.CompanyId is { } id && (!companies.TryGetValue(id, out var of) || !of.In(to))) continue;
            var item = new Adjustment(Kind.GroupEntry, $"Group entry {entry.Number}: {entry.Reason}", entry.CompanyId, null);
            decimal result = 0, earlier = 0;
            foreach (var line in entry.Lines)
            {
                var place = new Place(line.GroupAccountId, line.Line);
                var amount = line.Debit - line.Credit;
                if (InProfit(place)) { if (entry.Date >= from) result += amount; else earlier += amount; place = When(entry.Date, place); }
                else if (place.Line == EarlierResults || place.Account is { } account && Accounts[account].Type == FinanceAccountType.Equity) earlier += amount;
                item.Add(place, amount);
            }
            Adjustments.Add(entry.CompanyId is { } company ? Shared(item, companies[company], result, earlier) : item);
        }
    }

    // ---- What stands in the way ----

    private void Problem(FinanceGroupProblemCode code, FinanceGroupProblemEffect effect, Guid? company, Guid? other, string detail) => Problems.Add(new() { Code = code, Effect = effect, CompanyId = company, OtherCompanyId = other, Detail = detail });

    private async Task Check()
    {
        const FinanceGroupProblemEffect Figures = FinanceGroupProblemEffect.StopsFigures, Publishing = FinanceGroupProblemEffect.StopsPublishing, Attention = FinanceGroupProblemEffect.Attention;
        foreach (var books in companies.Values.OrderBy(item => item.Company.LegalName, StringComparer.Ordinal))
        {
            var id = books.Company.Id;
            var alone = books.Accounts.Values.Where(item => unmatched.Contains(item.Id)).Select(item => $"{item.Number} {item.Name}").Order(StringComparer.Ordinal).ToList();
            if (alone.Count > 0) Problem(FinanceGroupProblemCode.AccountWithoutMatch, Figures, id, null, $"Choose a group account for: {string.Join(", ", alone.Take(5))}{(alone.Count > 5 ? $" and {alone.Count - 5} more" : "")}.");
            if (!books.In(to)) continue;
            if (!await db.FinancePeriods.AnyAsync(item => item.CompanyId == id && item.StartDate <= to && item.EndDate >= to)) Problem(FinanceGroupProblemCode.BooksEndEarlier, Publishing, id, null, $"The books do not reach {to:d MMMM yyyy}. Open the next financial year there first.");
            var entries = await db.FinanceEntries.CountAsync(item => item.CompanyId == id && item.Status == FinanceEntryStatus.AwaitingApproval && item.Date <= to);
            if (entries > 0) Problem(FinanceGroupProblemCode.EntriesWaiting, Attention, id, null, $"{FinanceCloseChecks.Count(entries, "entry waits", "entries wait")} for approval and {(entries == 1 ? "is" : "are")} not in these figures.");
            var facts = await db.FinanceEvents.CountAsync(item => item.CompanyId == id && item.Status == FinanceEventStatus.Waiting && item.Date <= to);
            if (facts > 0) Problem(FinanceGroupProblemCode.FactsWaiting, Attention, id, null, $"{FinanceCloseChecks.Count(facts, "fact is", "facts are")} not posted yet and not in these figures.");
        }
        foreach (var currency in missing.GroupBy(item => (item.Item1, item.Item2)))
        {
            var days = currency.Select(item => item.Item3).Distinct().Order().Select(day => currency.Key.Item1 == FinanceGroupRateKind.Day ? $"{day:d MMMM yyyy}" : $"{day:MMMM yyyy}").ToList();
            Problem(FinanceGroupProblemCode.RateMissing, Figures, null, null, $"No approved group rate for {currencies[currency.Key.Item2]}, {(currency.Key.Item1 == FinanceGroupRateKind.Day ? "on" : "the average of")}: {string.Join(", ", days.Take(6))}{(days.Count > 6 ? $" and {days.Count - 6} more" : "")}.");
        }
        var answers = await db.FinanceGroupInflations.AsNoTracking().Where(item => item.GroupId == combined.Id && item.Year >= from.Year && item.Year <= to.Year).ToListAsync();
        foreach (var currency in Columns.Where(item => item.Company.LedgerCurrencyId != combined.CurrencyId).Select(item => item.Company.LedgerCurrencyId).Distinct())
            for (var year = from.Year; year <= to.Year; year++)
            {
                var answer = answers.FirstOrDefault(item => item.CurrencyId == currency && item.Year == year);
                if (answer is null) Problem(FinanceGroupProblemCode.InflationNotDecided, Publishing, null, null, $"Nobody said yet whether {currencies[currency]} had very high inflation in {year}.");
                else if (answer.VeryHigh) Problem(FinanceGroupProblemCode.VeryHighInflation, Figures, null, null, $"{currencies[currency]} had very high inflation in {year}. ORYX cannot translate such books yet (IAS 29).");
            }
        var cost = companies.Values.Where(item => item != Parent).SelectMany(item => item.Changes).Sum(item => item.Cost);
        var stands = Parent.Days.Where(day => Parent.Accounts[day.AccountId].Internal == Role.GroupInvestments).Sum(day => day.Amount);
        if (cost != stands) Problem(FinanceGroupProblemCode.InvestmentDiffers, Publishing, combined.ParentCompanyId, null, $"The shares in group companies stand at {FinanceCloseChecks.Money(stands)} in the books, but the recorded purchases cost {FinanceCloseChecks.Money(cost)}.");
        foreach (var pair in (await db.FinanceDealings.AsNoTracking().Where(item => item.GroupId == combined.Id && item.Date <= to
                && (item.Status == FinanceDealingStatus.AwaitingApproval || item.Status == FinanceDealingStatus.Sent || item.Status == FinanceDealingStatus.Disputed)).Select(item => new { item.ClaimCompanyId, item.DebtCompanyId, item.Number }).ToListAsync())
            .GroupBy(item => (item.ClaimCompanyId, item.DebtCompanyId)))
            Problem(FinanceGroupProblemCode.DealingWaiting, Publishing, pair.Key.ClaimCompanyId, pair.Key.DebtCompanyId,
                $"Not accepted by both companies yet: {string.Join(", ", pair.OrderBy(item => item.Number).Take(5).Select(item => FinanceDealings.Reference(item.Number)))}{(pair.Count() > 5 ? $" and {pair.Count() - 5} more" : "")}.");
    }
}
