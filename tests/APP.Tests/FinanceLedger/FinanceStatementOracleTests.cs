using APP.Services.FinanceLedger;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;
using Xunit;
using static APP.Tests.FinanceLedger.FinanceLedgerFixture;
using Place = DOMAIN.Entities.FinanceLedger.FinanceStatementGroup;
using Type = DOMAIN.Entities.FinanceLedger.FinanceAccountType;

namespace APP.Tests.FinanceLedger;

/// <summary>
/// Works every statement out a second time, from the trial balance and the design alone, and compares row by row.
/// The company's year starts in April and it has two years, so nothing can pass by assuming a calendar year.
/// </summary>
public abstract class FinanceStatementOracleRules
{
    private static readonly DateOnly FirstYear = new(2026, 4, 1), SecondYear = new(2027, 4, 1), LastDay = new(2028, 3, 31);
    private static readonly DateOnly FirstEntry = new(2026, 4, 10), LastEntry = new(2027, 9, 30), Busy = new(2026, 11, 17);

    private protected FinanceLedgerFixture Books = null!;

    private sealed record Account(string Number, string Name, Type Type, Place? Place);
    /// <summary>One line of an entry in dollars: debit above zero, credit below.</summary>
    private sealed record Part(string Account, decimal Dollars, bool InCedis = false);
    private sealed record Posting(DateOnly Date, Guid Account, decimal Dollars);
    private sealed record Row(string What, Guid? Account, string? Number, decimal? Amount, decimal? Comparison);
    private sealed record Move(Guid Line, Guid Entry, int Number, DateOnly Date, string Reason, decimal Debit, decimal Credit, decimal Balance);

    /// <summary>Numbers are chosen so that sorting them as numbers, or by a language's rules, gives another order.</summary>
    private static readonly Account[] Chart =
    [
        new("1000", "Bank", Type.Asset, Place.CurrentAssets), new("900", "Customers", Type.Asset, Place.CurrentAssets), new("1600", "Machines", Type.Asset, Place.NonCurrentAssets),
        new("1-10", "Deposits", Type.Asset, null), new("1999", "Clearing", Type.Asset, null), new("1700", "Never used", Type.Asset, Place.NonCurrentAssets),
        new("2000", "Suppliers", Type.Liability, Place.CurrentLiabilities), new("250", "Tax owed", Type.Liability, Place.CurrentLiabilities),
        new("2500", "Loan", Type.Liability, Place.NonCurrentLiabilities), new("2900", "Unsorted debt", Type.Liability, null),
        new("3000", "Capital", Type.Equity, Place.Equity), new("30", "Older reserve", Type.Equity, null),
        new("4000", "Sales", Type.Income, Place.Revenue), new("40", "Export sales", Type.Income, Place.Revenue), new("4200", "Scrap sales", Type.Income, Place.OtherOperatingIncome),
        new("4300", "Dividends", Type.Income, Place.Investing), new("4400", "Interest received", Type.Income, Place.Financing), new("4500", "Tax credit", Type.Income, Place.IncomeTax),
        new("4900", "Unsorted income", Type.Income, null),
        new("5000", "Cost of goods", Type.Expense, Place.CostOfSales), new("5.1", "Lost goods", Type.Expense, Place.CostOfSales),
        new("6000", "Salaries", Type.Expense, Place.OperatingExpenses), new("60", "Rent", Type.Expense, Place.OperatingExpenses),
        new("6500", "Loan interest", Type.Expense, Place.Financing), new("6600", "Investment loss", Type.Expense, Place.Investing), new("6700", "Income tax", Type.Expense, Place.IncomeTax),
        new("a1", "Unsorted cost", Type.Expense, null), new("B2", "Unsorted loss", Type.Expense, null),
    ];

    private sealed class Story(Guid company)
    {
        // A fixed seed: every run tells the same story.
        public readonly Random Chance = new(20260401);
        public readonly Guid Company = company;
        public readonly Dictionary<string, Guid> Ids = [];
        public readonly Dictionary<Guid, Account> Accounts = [];
        public readonly Dictionary<DateOnly, decimal> Rates = [];
        public readonly Dictionary<Guid, (DateOnly Date, List<Part> Parts)> Prepared = [];
        public readonly List<Posting> Postings = [];
        public readonly Dictionary<DateOnly, Dictionary<Guid, decimal>> Trials = [];
        public Guid Elsewhere;
    }

    private async Task<T> Ask<T>(Func<FinanceStatements, Task<Result<T>>> question)
    {
        await using var db = Books.Open();
        return Good(await question(new FinanceStatements(db)));
    }

    private async Task PutInPlace(Guid company, Dictionary<string, Place?> places)
    {
        await using var db = Books.Open();
        foreach (var account in await db.FinanceAccounts.Where(item => item.CompanyId == company).ToListAsync()) account.Group = places[account.Name];
        await db.SaveChangesAsync();
    }

    // The story

    private async Task<Guid> Prepare(Story story, DateOnly date, params Part[] parts)
    {
        var lines = new List<CreateFinanceEntryLineRequest>();
        foreach (var part in parts)
        {
            var rate = 1m;
            if (part.InCedis && !story.Rates.TryGetValue(date, out rate))
            {
                story.Rates[date] = rate = 11m + story.Chance.Next(0, 400) / 100m;
                await Books.Rate(rate, date, story.Company);
            }
            lines.Add(new()
            {
                AccountId = story.Ids[part.Account], Side = part.Dollars > 0 ? FinanceSide.Debit : FinanceSide.Credit,
                Amount = Math.Abs(part.Dollars) * rate, CurrencyId = part.InCedis ? Books.Cedi : Books.Dollar,
            });
        }
        var id = Good(await Books.Ledger(ledger => ledger.Create(story.Company, Request(date, [.. lines]), Books.Maker)));
        story.Prepared[id] = (date, [.. parts]);
        return id;
    }

    private async Task Approve(Story story, Guid id)
    {
        Good(await Books.Ledger(ledger => ledger.Approve(story.Company, id, Books.Checker)));
        var (date, parts) = story.Prepared[id];
        story.Postings.AddRange(parts.Select(part => new Posting(date, story.Ids[part.Account], part.Dollars)));
    }

    private async Task<Guid> Enter(Story story, DateOnly date, params Part[] parts)
    {
        var id = await Prepare(story, date, parts);
        await Approve(story, id);
        return id;
    }

    private async Task Undo(Story story, Guid id, DateOnly date)
    {
        var reversal = Good(await Books.Ledger(ledger => ledger.Reverse(story.Company, id, new() { RequestId = Guid.NewGuid(), Date = date, Reason = "Entered wrongly" }, Books.Maker)));
        story.Prepared[reversal] = (date, story.Prepared[id].Parts.Select(part => part with { Dollars = -part.Dollars }).ToList());
        await Approve(story, reversal);
    }

    private static Part[] AnyParts(Random chance)
    {
        var usable = Chart.Where(item => item.Name is not ("Clearing" or "Never used")).ToArray();
        var (total, foreign) = (chance.Next(1_000, 900_000), chance.Next(4) == 0);
        IEnumerable<Part> Side(int count, int sign)
        {
            var left = total;
            for (var i = count; i > 0; i--)
            {
                var cents = i == 1 ? left : chance.Next(1, left - i + 1);
                left -= cents;
                yield return new(usable[chance.Next(usable.Length)].Name, sign * cents / 100m, foreign && chance.Next(2) == 0);
            }
        }
        return [.. Side(chance.Next(1, 4), 1), .. Side(chance.Next(1, 3), -1)];
    }

    private async Task<Story> Tell()
    {
        var story = new Story(Good(await Books.Setup(setup => setup.CreateCompany(new() { LegalName = "Practice April " + Guid.NewGuid().ToString("N")[..8], LedgerCurrencyId = Books.Dollar, YearStart = FirstYear }, Books.Maker))));
        Good(await Books.Setup(setup => setup.SetMembers(story.Company, new() { UserIds = [Books.Maker, Books.Checker] }, Books.Maker)));
        await using (var db = Books.Open())
        {
            db.FinancePeriods.AddRange(Enumerable.Range(0, 12).Select(month => new FinancePeriod
            {
                Id = Guid.NewGuid(), CompanyId = story.Company, Year = 2027, Number = month + 1,
                StartDate = SecondYear.AddMonths(month), EndDate = SecondYear.AddMonths(month + 1).AddDays(-1),
            }));
            await db.SaveChangesAsync();
        }
        foreach (var account in Chart)
        {
            var id = Good(await Books.Setup(setup => setup.CreateAccount(story.Company, new() { Number = account.Number, Name = account.Name, Type = account.Type }, Books.Maker)));
            story.Ids[account.Name] = id; story.Accounts[id] = account;
        }
        await PutInPlace(story.Company, Chart.ToDictionary(item => item.Name, item => item.Place));

        var chance = story.Chance;
        var undoable = new List<Guid>();
        await Enter(story, FirstEntry, new("Bank", 50_000), new("Capital", -50_000));
        for (var i = 0; i < 50; i++) undoable.Add(await Enter(story, FirstEntry.AddDays(chance.Next(LastEntry.DayNumber - FirstEntry.DayNumber + 1)), AnyParts(chance)));
        // Both sides of the financial year end and of the calendar year end.
        foreach (var (date, amount) in new[] { (new DateOnly(2026, 12, 31), 1_100m), (new DateOnly(2027, 1, 1), 1_200m), (SecondYear.AddDays(-1), 1_300m), (SecondYear, 1_400m) })
            await Enter(story, date, new("Customers", amount), new("Cost of goods", amount / 2), new("Sales", -amount), new("Suppliers", -amount / 2, true));
        // Several entries on one day, posted in another order than they were prepared, some naming one account more than once.
        var busy = new List<Guid>
        {
            await Prepare(story, Busy, new("Bank", 300), new("Sales", -300)),
            await Prepare(story, Busy, new("Bank", 40), new("Bank", 60, true), new("Suppliers", -100)),
            await Prepare(story, Busy, new("Rent", 25.55m), new("Bank", -25.55m)),
            await Prepare(story, Busy, new("Bank", 10), new("Bank", -10)),
            await Prepare(story, Busy, AnyParts(chance)),
        };
        foreach (var id in Enumerable.Reverse(busy)) await Approve(story, id);
        // An account that has movement and then nothing: the trial balance lists it at zero, a statement leaves it out.
        var clearing = await Enter(story, new(2026, 6, 5), new("Clearing", 777.77m), new("Bank", -777.77m));
        await Undo(story, clearing, new(2026, 8, 20));
        foreach (var id in undoable.Where((_, index) => index % 8 == 3)) await Undo(story, id, story.Prepared[id].Date.AddDays(chance.Next(0, 60)));

        // What must not count: a waiting entry, a rejected one, a waiting reversal, and another company's books.
        await Prepare(story, new(2026, 7, 7), new("Bank", 9_999_999), new("Sales", -9_999_999));
        var refused = await Prepare(story, new(2026, 7, 7), new("Salaries", 8_888_888), new("Bank", -8_888_888));
        Good(await Books.Ledger(ledger => ledger.Reject(story.Company, refused, new() { Reason = "Not ours" }, Books.Checker)));
        Good(await Books.Ledger(ledger => ledger.Reverse(story.Company, undoable[0], new() { RequestId = Guid.NewGuid(), Date = LastEntry, Reason = "Still waiting" }, Books.Maker)));
        var other = await Books.NewCompany("Elsewhere " + Guid.NewGuid().ToString("N")[..8], Books.Dollar);
        story.Elsewhere = await Books.Account("Elsewhere bank", Type.Asset, other); await Books.Account("Elsewhere sales", Type.Income, other);
        await Books.Post(other, Busy, Books.Dr("Elsewhere bank", 6_666_666), Books.Cr("Elsewhere sales", 6_666_666));
        return story;
    }

    // The second calculation

    /// <summary>The trial balance of a day, debit less credit, itself checked against what this test posted.</summary>
    private async Task<Dictionary<Guid, decimal>> Trial(Story story, DateOnly day)
    {
        if (story.Trials.TryGetValue(day, out var known)) return known;
        var trial = Good(await Books.Ledger(ledger => ledger.TrialBalance(story.Company, day, Books.Maker)));
        Assert.Equal(trial.TotalDebit, trial.TotalCredit);
        var balances = trial.Lines.ToDictionary(line => line.AccountId, line => line.Debit - line.Credit);
        Assert.All(balances.Keys, id => Assert.Contains(id, story.Accounts.Keys));
        foreach (var (id, account) in story.Accounts)
            Assert.Equal((day, account.Name, story.Postings.Where(item => item.Account == id && item.Date <= day).Sum(item => item.Dollars)), (day, account.Name, balances.GetValueOrDefault(id)));
        return story.Trials[day] = balances;
    }

    private static DateOnly YearStart(DateOnly day) => day >= SecondYear ? SecondYear : FirstYear;

    private static bool InProfit(Account account) => account.Type is Type.Income or Type.Expense;

    /// <summary>Builds the rows of one statement. Each result line is the plain sum of everything since the last fresh start.</summary>
    private sealed class Sheet(Story story, Func<Guid, decimal> now, Func<Guid, decimal>? before)
    {
        public readonly List<Row> Rows = [];
        public decimal Sum, SumBefore;

        public void Group(Func<Account, bool> belongs, params (string Label, decimal Now, decimal Before)[] extra)
        {
            var shown = story.Accounts.Where(pair => belongs(pair.Value)).OrderBy(pair => pair.Value.Number, StringComparer.Ordinal)
                .Select(pair => (pair.Value.Name, Id: (Guid?)pair.Key, Number: (string?)pair.Value.Number, Now: now(pair.Key), Before: before?.Invoke(pair.Key) ?? 0))
                .Concat(extra.Select(item => (Name: item.Label, Id: (Guid?)null, Number: (string?)null, item.Now, item.Before)))
                .Where(item => item.Now != 0 || item.Before != 0).ToList();
            if (shown.Count == 0) return;
            foreach (var item in shown) Rows.Add(new(item.Name, item.Id, item.Number, item.Now, before is null ? null : item.Before));
            var (total, totalBefore) = (shown.Sum(item => item.Now), shown.Sum(item => item.Before));
            Rows.Add(new("Total", null, null, total, before is null ? null : totalBefore));
            Sum += total; SumBefore += totalBefore;
        }

        public void Result(string label) => Rows.Add(new(label, null, null, Sum, before is null ? null : SumBefore));
    }

    private async Task<List<Row>> ExpectedProfit(Story story, DateOnly from, DateOnly to, DateOnly? compareFrom, DateOnly? compareTo)
    {
        async Task<Func<Guid, decimal>> Between(DateOnly begin, DateOnly finish)
        {
            var (start, end) = (await Trial(story, begin.AddDays(-1)), await Trial(story, finish));
            return id => start.GetValueOrDefault(id) - end.GetValueOrDefault(id);
        }
        var sheet = new Sheet(story, await Between(from, to), compareFrom is { } first && compareTo is { } last ? await Between(first, last) : null);
        void In(Place? place) => sheet.Group(account => InProfit(account) && account.Place == place);
        In(Place.Revenue); In(Place.CostOfSales); sheet.Result("Gross profit");
        In(Place.OtherOperatingIncome); In(Place.OperatingExpenses); In(null); sheet.Result("Operating profit");
        In(Place.Investing); sheet.Result("Profit before financing and income tax");
        In(Place.Financing); sheet.Result("Profit before income tax");
        In(Place.IncomeTax); sheet.Result("Profit for the period");
        return sheet.Rows;
    }

    private async Task<List<Row>> ExpectedPosition(Story story, DateOnly day, DateOnly? compared)
    {
        // Profit up to the day before the year is of earlier years; the rest is of this year.
        async Task<(decimal Year, decimal Earlier)> Profit(DateOnly date)
        {
            var start = YearStart(date).AddDays(-1);
            var (opening, closing) = (await Trial(story, date < start ? date : start), await Trial(story, date));
            decimal Of(Dictionary<Guid, decimal> trial) => -trial.Where(pair => InProfit(story.Accounts[pair.Key])).Sum(pair => pair.Value);
            return (Of(closing) - Of(opening), Of(opening));
        }
        var now = await Trial(story, day);
        var before = compared is { } other ? await Trial(story, other) : null;
        var profit = await Profit(day);
        var profitBefore = compared is { } earlier ? await Profit(earlier) : default;
        decimal Signed(Guid id, Dictionary<Guid, decimal> trial) => (story.Accounts[id].Type == Type.Asset ? 1 : -1) * trial.GetValueOrDefault(id);
        var sheet = new Sheet(story, id => Signed(id, now), before is null ? null : id => Signed(id, before));
        void In(Type type, Place? place) => sheet.Group(account => account.Type == type && account.Place == place);

        In(Type.Asset, Place.NonCurrentAssets); In(Type.Asset, Place.CurrentAssets); In(Type.Asset, null); sheet.Result("Total assets");
        (sheet.Sum, sheet.SumBefore) = (0, 0);
        sheet.Group(account => account.Type == Type.Equity, ("Profit for the year to date", profit.Year, profitBefore.Year),
            ("Profit of earlier years, not yet moved to retained earnings", profit.Earlier, profitBefore.Earlier));
        var equity = (sheet.Sum, sheet.SumBefore);
        (sheet.Sum, sheet.SumBefore) = (0, 0);
        In(Type.Liability, Place.NonCurrentLiabilities); In(Type.Liability, Place.CurrentLiabilities); In(Type.Liability, null); sheet.Result("Total liabilities");
        (sheet.Sum, sheet.SumBefore) = (sheet.Sum + equity.Sum, sheet.SumBefore + equity.SumBefore);
        sheet.Result("Total equity and liabilities");
        return sheet.Rows;
    }

    // The comparison of the two

    private static void Same<T>(string about, List<T> expected, List<T> actual)
    {
        if (!expected.SequenceEqual(actual)) Assert.Fail($"{about}\nExpected:\n{string.Join('\n', expected)}\n\nActual:\n{string.Join('\n', actual)}");
    }

    private void Check(Story story, string about, List<Row> expected, FinanceStatementDto statement)
    {
        Same(about, expected, statement.Rows.Where(row => row.Kind != FinanceStatementRowKind.Heading)
            .Select(row => new Row(row.Kind == FinanceStatementRowKind.Total || row.Label == "Total equity" ? "Total" : row.Label, row.AccountId, row.Number, row.Amount, row.Comparison)).ToList());
        Assert.Equal(Books.Dollar, statement.Currency.Id);

        // Every run of accounts starts under a heading and ends in its total. Only labels the design spells out are compared.
        for (var i = 0; i < statement.Rows.Count; i++)
        {
            var row = statement.Rows[i];
            if (row.Kind == FinanceStatementRowKind.Heading)
            {
                Assert.True(row.Amount is null && row.Comparison is null && row.AccountId is null, $"{about}: the heading {row.Label} has a figure.");
                Assert.True(i + 1 < statement.Rows.Count && statement.Rows[i + 1].Kind is FinanceStatementRowKind.Heading or FinanceStatementRowKind.Account, $"{about}: nothing under the heading {row.Label}.");
            }
            if (row.Kind != FinanceStatementRowKind.Account || i > 0 && statement.Rows[i - 1].Kind == FinanceStatementRowKind.Account) continue;
            Assert.True(i > 0 && statement.Rows[i - 1].Kind == FinanceStatementRowKind.Heading, $"{about}: {row.Label} has no heading.");
            if (row.AccountId is not { } id) continue;
            var account = story.Accounts[id];
            var heading = account switch
            {
                { Place: Place.Revenue } => "Revenue",
                { Place: null, Type: Type.Asset } => "Assets not placed yet",
                { Place: null, Type: Type.Liability } => "Liabilities not placed yet",
                { Place: null, Type: Type.Income or Type.Expense } => "Not placed yet",
                _ => null,
            };
            if (heading is not null) Assert.Equal((about, heading), (about, statement.Rows[i - 1].Label));
            if (account.Place == Place.Revenue) Assert.Equal((about, "Total revenue"), (about, statement.Rows.Skip(i).First(item => item.Kind != FinanceStatementRowKind.Account).Label));
            if (account.Type == Type.Equity) Assert.Equal((about, "Total equity"), (about, statement.Rows.Skip(i).First(item => item.Kind != FinanceStatementRowKind.Account).Label));
        }

        // Whether an equity account nobody placed counts is not settled by the design, so both answers pass.
        var unplaced = statement.Rows.Where(row => row.AccountId is not null).Select(row => story.Accounts[row.AccountId!.Value]).Where(account => account.Place is null).ToList();
        Assert.InRange(statement.UngroupedAccounts, unplaced.Count(account => account.Type != Type.Equity), unplaced.Count);
    }

    private static decimal Figure(FinanceStatementDto statement, string label) =>
        statement.Rows.SingleOrDefault(row => row.Label == label && row.Kind != FinanceStatementRowKind.Heading)?.Amount ?? 0;

    /// <summary>The comparison column is the statement of those dates, whatever the first column shows.</summary>
    private static void ComparisonIs(string about, FinanceStatementDto alone, FinanceStatementDto together)
    {
        static Dictionary<string, decimal?> Column(FinanceStatementDto statement, Func<FinanceStatementRowDto, decimal?> value) =>
            statement.Rows.Where(row => row.Kind != FinanceStatementRowKind.Heading).ToDictionary(row => row.AccountId?.ToString() ?? row.Label, value);
        Assert.All(alone.Rows, row => Assert.Null(row.Comparison));
        var (single, column) = (Column(alone, row => row.Amount), Column(together, row => row.Comparison));
        Assert.All(column.Values, value => Assert.NotNull(value));
        foreach (var key in single.Keys.Union(column.Keys)) Assert.Equal((about, key, single.GetValueOrDefault(key) ?? 0), (about, key, column.GetValueOrDefault(key) ?? 0));
    }

    protected async Task The_statements_equal_the_trial_balance_on_any_date()
    {
        var story = await Tell();
        Assert.Empty((await Trial(story, FirstEntry.AddDays(-1))).Values);
        var monthEnds = Enumerable.Range(0, 20).Select(month => FirstYear.AddMonths(month).AddDays(-1));
        // The last four: outside the financial years on both sides, the last day, and the day before the first entry.
        var days = story.Postings.Select(item => item.Date).Concat(monthEnds).Concat([new(2026, 3, 1), new(2028, 5, 1), LastDay, FirstEntry.AddDays(-1)]).Distinct().Order().ToList();

        var positions = new Dictionary<DateOnly, FinanceStatementDto>();
        foreach (var day in days)
        {
            var position = positions[day] = await Ask(s => s.BalanceSheet(story.Company, day, null, Books.Maker));
            Check(story, $"Balance sheet of {day:yyyy-MM-dd}", await ExpectedPosition(story, day, null), position);
            Assert.Equal((FinanceStatementKind.BalanceSheet, (DateOnly?)null, day, (DateOnly?)null, (DateOnly?)null), (position.Kind, position.From, position.To, position.CompareFrom, position.CompareTo));
            Assert.Equal((day, Figure(position, "Total assets")), (day, Figure(position, "Total equity") + Figure(position, "Total liabilities")));
            Assert.Equal((day, Figure(position, "Total assets")), (day, Figure(position, "Total equity and liabilities")));
            if (day < FirstYear) continue;

            var start = YearStart(day);
            var year = await Ask(s => s.ProfitAndLoss(story.Company, start, day, null, null, Books.Maker));
            Check(story, $"Profit and loss from {start:yyyy-MM-dd} to {day:yyyy-MM-dd}", await ExpectedProfit(story, start, day, null, null), year);
            Assert.Equal((FinanceStatementKind.ProfitAndLoss, (DateOnly?)start, day), (year.Kind, year.From, year.To));
            Assert.Equal((day, Figure(year, "Profit for the period")), (day, Figure(position, "Profit for the year to date")));
        }
        // The story reaches every part it should, otherwise the checks above prove less than they say.
        Assert.NotEqual(0, Figure(positions[LastDay], "Profit of earlier years, not yet moved to retained earnings"));
        Assert.Contains(positions.Values, item => item.Rows.Any(row => row.Label == "Clearing"));
        Assert.DoesNotContain(positions[LastDay].Rows, row => row.Label is "Clearing" or "Never used");

        for (var i = 0; i < days.Count; i += 3)
        {
            var (day, compared) = (days[i], days[(i * 7 + 5) % days.Count]);
            var about = $"Balance sheet of {day:yyyy-MM-dd} beside {compared:yyyy-MM-dd}";
            var both = await Ask(s => s.BalanceSheet(story.Company, day, compared, Books.Maker));
            Check(story, about, await ExpectedPosition(story, day, compared), both);
            Assert.Equal((day, (DateOnly?)compared), (both.To, both.CompareTo));
            ComparisonIs(about, positions[compared], both);
        }

        // Each month beside the month before it, then ranges of other shapes.
        var ranges = Enumerable.Range(0, 18).Select(month => FirstYear.AddMonths(month))
            .Select(first => (first, first.AddMonths(1).AddDays(-1), first.AddMonths(-1), first.AddDays(-1))).ToList();
        ranges.Add((Busy, Busy, FirstEntry, FirstEntry));
        ranges.Add((new(2026, 12, 15), new(2027, 5, 15), FirstYear, LastDay));
        ranges.Add((SecondYear, LastEntry, FirstYear, SecondYear.AddDays(-1)));
        ranges.Add((new(2026, 3, 1), FirstEntry.AddDays(-1), new(2026, 5, 3), new(2026, 9, 9)));
        foreach (var (from, to, compareFrom, compareTo) in ranges)
        {
            var about = $"Profit and loss from {from:yyyy-MM-dd} to {to:yyyy-MM-dd} beside {compareFrom:yyyy-MM-dd} to {compareTo:yyyy-MM-dd}";
            var both = await Ask(s => s.ProfitAndLoss(story.Company, from, to, compareFrom, compareTo, Books.Maker));
            Check(story, about, await ExpectedProfit(story, from, to, compareFrom, compareTo), both);
            Assert.Equal(((DateOnly?)from, to, (DateOnly?)compareFrom, (DateOnly?)compareTo), (both.From, both.To, both.CompareFrom, both.CompareTo));
            var alone = await Ask(s => s.ProfitAndLoss(story.Company, compareFrom, compareTo, null, null, Books.Maker));
            Check(story, about + ", alone", await ExpectedProfit(story, compareFrom, compareTo, null, null), alone);
            ComparisonIs(about, alone, both);
        }
    }

    protected async Task Movements_lead_from_the_opening_to_the_closing_balance_on_every_page()
    {
        const int small = 4, large = 100;
        var story = await Tell();
        List<FinanceEntryLine> posted;
        await using (var db = Books.Open())
            posted = await db.FinanceEntryLines.AsNoTracking().Include(line => line.Entry).Where(line => line.Entry.CompanyId == story.Company && line.Entry.Status == FinanceEntryStatus.Posted).ToListAsync();
        Assert.Equal(story.Postings.Count, posted.Count);
        posted = posted.OrderBy(line => line.Entry.Date).ThenBy(line => line.Entry.Number).ThenBy(line => line.Order).ToList();
        Assert.True(posted.Count(line => line.AccountId == story.Ids["Bank"] && line.Entry.Date == Busy) >= 6, "The busy day is not busy.");

        foreach (var (id, account) in story.Accounts)
            foreach (var (from, to) in new (DateOnly?, DateOnly)[] { (null, LastDay), (null, Busy), (Busy, Busy), (new(2026, 7, 1), new(2027, 5, 31)) })
            {
                var about = $"{account.Name} from {from:yyyy-MM-dd} to {to:yyyy-MM-dd}";
                var opening = from is { } first ? (await Trial(story, first.AddDays(-1))).GetValueOrDefault(id) : 0;
                var closing = (await Trial(story, to)).GetValueOrDefault(id);
                var running = opening;
                var expected = posted.Where(line => line.AccountId == id && line.Entry.Date <= to && (from is null || line.Entry.Date >= from))
                    .Select(line => new Move(line.Id, line.EntryId, line.Entry.Number!.Value, line.Entry.Date, line.Entry.Reason, line.Debit, line.Credit, running += line.Debit - line.Credit)).ToList();
                Assert.True(expected.Count <= large, "One large page no longer holds every line.");
                var figures = (about, opening, expected.Sum(line => line.Debit), expected.Sum(line => line.Credit), closing, expected.Count);

                async Task<List<Move>> Page(int page, int size)
                {
                    var answer = await Ask(s => s.Movements(story.Company, id, from, to, page, size, Books.Maker));
                    // The figures above the lines are those of the whole range on every page.
                    Assert.Equal(figures, (about, answer.Opening, answer.Debit, answer.Credit, answer.Closing, answer.TotalRecordCount));
                    Assert.Equal((about, answer.Closing), (about, answer.Opening + answer.Debit - answer.Credit));
                    Assert.Equal((id, account.Number, Books.Dollar), (answer.Account.Id, answer.Account.Number, answer.Currency.Id));
                    if (expected.Count > 0) Assert.Equal((about, page, (expected.Count + size - 1) / size), (about, answer.PageIndex, answer.PageCount));
                    return answer.Data.Select(line => new Move(line.Id, line.EntryId, line.EntryNumber, line.Date, line.Reason, line.Debit, line.Credit, line.Balance)).ToList();
                }

                var whole = await Page(1, large);
                Same(about, expected, whole);
                Assert.Equal((about, closing), (about, whole.Count == 0 ? opening : whole[^1].Balance));
                var joined = new List<Move>();
                for (var page = 1; page <= (expected.Count + small - 1) / small; page++)
                {
                    var lines = await Page(page, small);
                    Assert.Equal((about, page, Math.Min(small, expected.Count - joined.Count)), (about, page, lines.Count));
                    joined.AddRange(lines);
                }
                Same(about + ", page by page", whole, joined);
            }

        await using var other = Books.Open();
        Assert.True((await new FinanceStatements(other).Movements(story.Company, story.Elsewhere, null, LastDay, 1, 20, Books.Maker)).IsFailure, "It showed another company's account.");
    }

    // The worked examples of the plan

    private static List<(string, decimal?, decimal?)> Figures(FinanceStatementDto statement) => statement.Rows
        .Where(row => row.Kind is FinanceStatementRowKind.Account or FinanceStatementRowKind.Calculated || row.Label is "Total revenue" or "Total equity" && row.Kind != FinanceStatementRowKind.Heading)
        .Select(row => (row.Label, row.Amount, row.Comparison)).ToList();

    /// <summary>FIN-PLAN-01 section 5.2: February beside January, then both months together.</summary>
    protected async Task The_pharmaceutical_example_gives_the_published_statements()
    {
        await Books.PharmaceuticalExample();
        await PutInPlace(Books.Company, new()
        {
            ["Bank"] = Place.CurrentAssets, ["Customer"] = Place.CurrentAssets, ["Quarantine"] = Place.CurrentAssets, ["Raw stock"] = Place.CurrentAssets, ["WIP"] = Place.CurrentAssets,
            ["Finished stock"] = Place.CurrentAssets, ["Claim"] = Place.CurrentAssets, ["Labour pool"] = Place.CurrentAssets, ["Overhead pool"] = Place.CurrentAssets,
            ["Goods received not invoiced"] = Place.CurrentLiabilities, ["Supplier"] = Place.CurrentLiabilities, ["Clearing agent"] = Place.CurrentLiabilities, ["Other creditors"] = Place.CurrentLiabilities,
            ["Equity"] = Place.Equity, ["Revenue"] = Place.Revenue, ["Exchange gain"] = Place.OtherOperatingIncome,
            ["Cost of sales"] = Place.CostOfSales, ["Quality loss"] = Place.CostOfSales, ["Unabsorbed overhead"] = Place.CostOfSales,
        });
        DateOnly start = new(2026, 1, 1), january = new(2026, 1, 31), february = new(2026, 2, 28);
        var both = await Ask(s => s.ProfitAndLoss(Books.Company, start, february, null, null, Books.Maker));
        Same("Both months", new()
        {
            ("Revenue", 9_000, null), ("Total revenue", 9_000, null), ("Cost of sales", -4_260, null), ("Quality loss", -355, null), ("Unabsorbed overhead", -50, null), ("Gross profit", 4_335, null),
            ("Exchange gain", 36, null), ("Operating profit", 4_371, null), ("Profit before financing and income tax", 4_371, null), ("Profit before income tax", 4_371, null), ("Profit for the period", 4_371, null),
        }, Figures(both));
        Assert.Equal(0, both.UngroupedAccounts);

        // The first month alone made 4,400; the second took back 65 of late cost and gained 36 on exchange.
        Same("February beside January", new()
        {
            ("Revenue", 0, 9_000), ("Total revenue", 0, 9_000), ("Cost of sales", -60, -4_200), ("Quality loss", -5, -350), ("Unabsorbed overhead", 0, -50), ("Gross profit", -65, 4_400),
            ("Exchange gain", 36, 0), ("Operating profit", -29, 4_400), ("Profit before financing and income tax", -29, 4_400), ("Profit before income tax", -29, 4_400), ("Profit for the period", -29, 4_400),
        }, Figures(await Ask(s => s.ProfitAndLoss(Books.Company, new(2026, 2, 1), february, start, january, Books.Maker))));

        Same("Balance sheet of February beside January", new()
        {
            ("Bank", 14_336, 19_200), ("Customer", 4_000, 9_000), ("Raw stock", 5_040, 4_950), ("Finished stock", 1_775, 1_750), ("Claim", 0, 1_000), ("Total assets", 25_151, 35_900),
            ("Equity", 20_000, 20_000), ("Profit for the year to date", 4_371, 4_400), ("Total equity", 24_371, 24_400),
            ("Supplier", 0, 10_000), ("Clearing agent", 0, 900), ("Other creditors", 780, 600), ("Total liabilities", 780, 11_500), ("Total equity and liabilities", 25_151, 35_900),
        }, Figures(await Ask(s => s.BalanceSheet(Books.Company, february, january, Books.Maker))));
    }

    /// <summary>FIN-PLAN-03 section 10, example 2: a trading company with its books in cedis.</summary>
    protected async Task The_trading_example_gives_the_published_statements()
    {
        var trader = await Books.NewCompany("Practice Trading " + Guid.NewGuid().ToString("N")[..8], Books.Cedi);
        var places = new Dictionary<string, Place?>();
        foreach (var (name, type, place) in new[]
                 {
                     ("Till", Type.Asset, Place.CurrentAssets), ("Goods", Type.Asset, Place.CurrentAssets), ("Buyers", Type.Asset, Place.CurrentAssets), ("Sellers", Type.Liability, Place.CurrentLiabilities),
                     ("Owners", Type.Equity, Place.Equity), ("Sold", Type.Income, Place.Revenue), ("Exchange", Type.Income, Place.OtherOperatingIncome), ("Cost", Type.Expense, Place.CostOfSales),
                 }) { await Books.Account(name, type, trader); places[name] = place; }
        await PutInPlace(trader, places);
        DateOnly first = new(2026, 1, 15), later = new(2026, 2, 15), end = new(2026, 2, 28);
        await Books.Rate(12m, first, trader); await Books.Rate(12.5m, later, trader);
        var cedi = Books.Cedi;
        await Books.Post(trader, first, Books.Dr("Till", 50_000, cedi), Books.Cr("Owners", 50_000, cedi));
        await Books.Post(trader, first, Books.Dr("Goods", 1_000), Books.Cr("Sellers", 1_000));
        await Books.Post(trader, first, Books.Dr("Buyers", 12_000, cedi), Books.Dr("Cost", 7_200, cedi), Books.Cr("Sold", 12_000, cedi), Books.Cr("Goods", 7_200, cedi));
        await Books.Post(trader, later, Books.Dr("Sellers", 12_000, cedi), Books.Dr("Exchange", 500, cedi), Books.Cr("Till", 1_000));
        await Books.Post(trader, later, Books.Dr("Till", 12_000, cedi), Books.Cr("Buyers", 12_000, cedi));

        var profit = await Ask(s => s.ProfitAndLoss(trader, new(2026, 1, 1), end, null, null, Books.Maker));
        Same("Profit and loss", new()
        {
            ("Sold", 12_000, null), ("Total revenue", 12_000, null), ("Cost", -7_200, null), ("Gross profit", 4_800, null), ("Exchange", -500, null), ("Operating profit", 4_300, null),
            ("Profit before financing and income tax", 4_300, null), ("Profit before income tax", 4_300, null), ("Profit for the period", 4_300, null),
        }, Figures(profit));
        Assert.Equal(cedi, profit.Currency.Id);
        Same("Balance sheet", new()
        {
            ("Till", 49_500, null), ("Goods", 4_800, null), ("Total assets", 54_300, null), ("Owners", 50_000, null), ("Profit for the year to date", 4_300, null), ("Total equity", 54_300, null),
            ("Total liabilities", 0, null), ("Total equity and liabilities", 54_300, null),
        }, Figures(await Ask(s => s.BalanceSheet(trader, end, null, Books.Maker))));
    }
}

public class FinanceStatementOracleTests : FinanceStatementOracleRules, IAsyncLifetime
{
    private readonly DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
    public Task InitializeAsync() { Books = new(options); return Books.Start(); }
    public Task DisposeAsync() => Task.CompletedTask;

    [Fact] public Task Any_date() => The_statements_equal_the_trial_balance_on_any_date();
    [Fact] public Task Account_movements() => Movements_lead_from_the_opening_to_the_closing_balance_on_every_page();
    [Fact] public Task Pharmaceutical_example() => The_pharmaceutical_example_gives_the_published_statements();
    [Fact] public Task Trading_example() => The_trading_example_gives_the_published_statements();
}

/// <summary>The same rules on real PostgreSQL.</summary>
public class FinanceStatementOraclePostgresTests(FinanceLedgerDatabase database) : FinanceStatementOracleRules, IClassFixture<FinanceLedgerDatabase>
{
    private async Task Run(Func<Task> rule) { Books = new(database.Options); await Books.Start(); await rule(); }

    [FinanceLedgerPostgresFact] public Task Any_date() => Run(The_statements_equal_the_trial_balance_on_any_date);
    [FinanceLedgerPostgresFact] public Task Account_movements() => Run(Movements_lead_from_the_opening_to_the_closing_balance_on_every_page);
    [FinanceLedgerPostgresFact] public Task Pharmaceutical_example() => Run(The_pharmaceutical_example_gives_the_published_statements);
    [FinanceLedgerPostgresFact] public Task Trading_example() => Run(The_trading_example_gives_the_published_statements);
}
