using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SHARED;
using Xunit;
using static APP.Tests.FinanceLedger.FinanceLedgerFixture;
using Role = DOMAIN.Entities.FinanceLedger.FinanceAccountRole;

namespace APP.Tests.FinanceLedger;

public class FinanceAssetMathTests
{
    private static FinanceAssetTerms Terms(FinanceDepreciationMethod method, decimal cost, int? months = null, decimal? rate = null, decimal? units = null, decimal residual = 0) =>
        new() { FromMonth = new(2026, 4, 1), Method = method, Base = cost, Months = months, YearRate = rate, Units = units, Residual = residual };

    /// <summary>Example G of FIN-R10: 95,000 over ten years is 791.67 a month and 7,125.00 for nine months.</summary>
    [Fact]
    public void Equal_parts_never_drift_and_end_exactly()
    {
        var terms = Terms(FinanceDepreciationMethod.StraightLine, 95_000, 120);
        Assert.Equal((791.67m, 7_125m, 95_000m, 95_000m), (FinanceDepreciation.Total(terms, 1, 0, 2), FinanceDepreciation.Total(terms, 9, 0, 2), FinanceDepreciation.Total(terms, 120, 0, 2), FinanceDepreciation.Total(terms, 500, 0, 2)));
        terms = Terms(FinanceDepreciationMethod.StraightLine, 1_000, 3, residual: 100);
        Assert.Equal((300m, 900m), (FinanceDepreciation.Total(terms, 1, 0, 2), FinanceDepreciation.Total(terms, 3, 0, 2)));
    }

    [Fact]
    public void Other_methods_follow_the_value_left_or_what_was_made()
    {
        var falling = Terms(FinanceDepreciationMethod.ReducingBalance, 10_000, rate: 0.25m);
        Assert.Equal((208.33m, 2_500m, 4_375m), (FinanceDepreciation.Total(falling, 1, 0, 2), FinanceDepreciation.Total(falling, 12, 0, 2), FinanceDepreciation.Total(falling, 24, 0, 2)));
        falling.Months = 24;
        Assert.Equal(10_000, FinanceDepreciation.Total(falling, 24, 0, 2));
        var made = Terms(FinanceDepreciationMethod.Units, 10_000, units: 1_000_000, residual: 1_000);
        Assert.Equal((900m, 9_000m), (FinanceDepreciation.Total(made, 0, 100_000, 2), FinanceDepreciation.Total(made, 0, 2_000_000, 2)));
        Assert.Equal(0, FinanceDepreciation.Total(Terms(FinanceDepreciationMethod.None, 10_000), 50, 0, 2));
    }

    /// <summary>TF11, example D of FIN-R08, to the cent.</summary>
    [Fact]
    public void Three_yearly_payments_give_the_schedule_of_the_example()
    {
        var from = new DateOnly(2026, 1, 1);
        List<FinanceLeasePayment> payments = [.. Enumerable.Range(2026, 3).Select(year => new FinanceLeasePayment { Date = new(year, 12, 31), Amount = 10_000 })];
        var terms = new FinanceLeaseTerms { FromDate = from, YearRate = 0.10m, Payments = payments, Opening = FinanceLeaseMath.Present(from, 0.10m, payments) };
        Assert.Equal([(24_868.52m, 2_486.85m, 17_355.37m), (17_355.37m, 1_735.54m, 9_090.91m), (9_090.91m, 909.09m, 0m)], FinanceLeaseMath.Schedule(terms).Select(row => (row.Opening, row.Interest, row.Closing)));
    }

    /// <summary>The same numbers a calculator gives, for a year in twelve parts.</summary>
    [Theory]
    [InlineData(0.01)] [InlineData(0.10)] [InlineData(0.25)] [InlineData(0.36)] [InlineData(1)]
    public void Twelve_months_of_growth_make_exactly_one_year(double rate)
    {
        var month = FinanceLeaseMath.Growth((decimal)rate, 1);
        Assert.Equal(Math.Pow(1 + rate, 1 / 12d), (double)month, 12);
        Assert.Equal(1 + (decimal)rate, Enumerable.Range(0, 12).Aggregate(1m, (total, _) => total * month), 18);
        Assert.Equal(Math.Pow(1 + rate, 30.5 / 12), (double)FinanceLeaseMath.Growth((decimal)rate, 30.5m), 10);
    }
}

public abstract class FinanceAssetCases : FinanceEventRules
{
    private protected static DateOnly Day(int month, int day) => new(2026, month, day);
    private protected static DateOnly Last(int month) => new DateOnly(2026, month, 1).AddMonths(1).AddDays(-1);
    private protected static readonly FinanceAssetPlan TenYears = new() { Method = FinanceDepreciationMethod.StraightLine, Months = 120 };

    private protected async Task<T> Do<T>(Func<ApplicationDbContext, FinanceLedgerService, FinanceEvents, Task<T>> work) { await using var db = Books.Open(); return await work(db, new(db), Facts(db)); }
    private protected Task<T> Assets<T>(Func<FinanceAssets, Task<T>> work) => Do((db, _, _) => work(new(db)));
    private protected Task<T> Changes<T>(Func<FinanceAssetChanges, Task<T>> work) => Do((db, ledger, facts) => work(new(db, ledger, facts, Amount)));
    private protected Task<T> Rules<T>(Func<FinanceAssetRules, Task<T>> work) => Do((db, _, _) => work(new(db)));
    private protected Task<T> Runs<T>(Func<FinanceAssetRuns, Task<T>> work) => Do((db, ledger, facts) => work(new(db, ledger, facts)));
    private protected Task<T> Leases<T>(Func<FinanceLeases, Task<T>> work) => Do((db, ledger, facts) => work(new(db, ledger, facts)));
    private protected Task<T> Tax<T>(Func<FinanceAssetTax, Task<T>> work) => Do((db, _, _) => work(new(db)));
    private protected Task<T> Counts<T>(Func<FinanceAssetCounts, Task<T>> work) => Do((db, _, _) => work(new(db)));
    private protected Task<T> Reports<T>(Func<FinanceAssetReports, Task<T>> work) => Do((db, ledger, _) => work(new(db, ledger)));

    /// <summary>Stands for the area that keeps the smallest amount of an asset.</summary>
    private protected sealed class Smallest : IFinanceAssetAmount
    {
        public (DateOnly From, decimal Amount)? Set { get; set; }
        public Task<decimal?> On(Guid companyId, DateOnly day) => Task.FromResult(Set is { } set && set.From <= day ? set.Amount : (decimal?)null);
    }
    private protected readonly Smallest Amount = new();

    private protected static AskFinanceAssetRulesRequest NewRules(DateOnly from, Guid? basedOn, FinanceAssetRuleValues values) => new() { FromDate = from, BasedOn = basedOn, Values = values, Reason = "Test" };
    private protected async Task<Guid> Class(Guid id, string name = "Machines", FinanceAssetKind kind = FinanceAssetKind.Tangible, bool factory = false, string tax = null, FinanceDepreciationMethod method = FinanceDepreciationMethod.StraightLine)
    {
        var made = Good(await Assets(a => a.CreateClass(id, new() { Name = name, Kind = kind, Rules = NewRules(new(2020, 1, 1), null, new() { Method = method, LifeMonths = 120, YearRate = method == FinanceDepreciationMethod.ReducingBalance ? 0.25m : null, Factory = factory, TaxClass = tax }) }, Books.Maker)));
        Good(await Decide(id, false, (await SetOf(id, made)).Waiting.Id));
        return made;
    }
    private protected Task<Result<Guid>> Decide(Guid id, bool leases, Guid rule, DateOnly? today = null, Guid? actor = null) => Rules(r => r.Decide(id, leases, rule, FinanceDecision.Approved, null, today ?? Day(1, 1), actor ?? Books.Checker));
    private protected async Task<FinanceAssetRuleSetDto> SetOf(Guid id, Guid type) => Good(await Assets(a => a.Classes(id, Books.Maker))).Single(item => item.Id == type).Rules;

    private protected CreateFinanceAssetRequest Machine(Guid type, DateOnly date, decimal price, FinanceAssetPlan plan = null, string name = "Tablet press") => new()
    {
        RequestId = Guid.NewGuid(), Name = name, ClassId = type, Date = date, Reason = "Test", Details = new() { CurrencyId = Books.Dollar, Costs = [new() { Kind = FinanceAssetCostKind.Price, Amount = price }], Paid = true, ReadyOn = date, Plan = plan ?? TenYears },
    };

    private protected Task<Result<Guid>> TryBuy(Guid id, CreateFinanceAssetRequest request) => Changes(c => c.Create(id, request, Books.Maker));
    private protected async Task<Guid> Buy(Guid id, CreateFinanceAssetRequest request)
    {
        var change = Good(await TryBuy(id, request));
        Good(await Changes(c => c.Approve(id, change, Books.Checker)));
        await using var db = Books.Open();
        return await db.FinanceAssetChanges.Where(item => item.Id == change).Select(item => item.AssetId).SingleAsync();
    }

    private protected Task<Result<Guid>> Ask(Guid id, Guid asset, FinanceAssetChangeKind kind, DateOnly date, FinanceAssetChangeDetails details = null) => Changes(c => c.Ask(id, asset, kind, new() { RequestId = Guid.NewGuid(), Date = date, Reason = "Test", Details = details }, Books.Maker));
    private protected async Task<Guid> Change(Guid id, Guid asset, FinanceAssetChangeKind kind, DateOnly date, FinanceAssetChangeDetails details = null)
    {
        var change = Good(await Ask(id, asset, kind, date, details));
        Good(await Changes(c => c.Approve(id, change, Books.Checker)));
        return change;
    }

    private protected async Task<Guid> Run(Guid id, FinanceAssetRunKind kind, int month, params FinanceAssetRunUnits[] units)
    {
        var run = Good(await Runs(r => r.Prepare(id, kind, new() { RequestId = Guid.NewGuid(), Month = Day(month, 1), Units = [.. units] }, Books.Maker)));
        return Good(await Runs(r => r.Approve(id, kind, run, Books.Checker)));
    }
    private protected async Task Depreciate(Guid id, int from, int to) { for (var month = from; month <= to; month++) await Run(id, FinanceAssetRunKind.Depreciation, month); }

    private protected async Task<Result<Guid>> Undo(Guid id, Guid entry, DateOnly date)
    {
        var reversal = await Books.Ledger(l => l.Reverse(id, entry, new() { RequestId = Guid.NewGuid(), Date = date, Reason = "Test" }, Books.Maker));
        return reversal.IsFailure ? reversal : await Books.Ledger(l => l.Approve(id, reversal.Value, Books.Checker));
    }
    private protected async Task<Guid> EntryOf(Guid change) { await using var db = Books.Open(); return (await db.FinanceAssetChanges.Where(item => item.Id == change).Select(item => item.EntryId).SingleOrDefaultAsync() ?? await db.FinanceAssetRuns.Where(item => item.Id == change).Select(item => item.EntryId).SingleOrDefaultAsync() ?? await db.FinanceLeaseChanges.Where(item => item.Id == change).Select(item => item.EntryId).SingleOrDefaultAsync())!.Value; }
    private protected async Task<FinanceAssetDto> Read(Guid id, Guid asset) => Good(await Assets(a => a.Asset(id, asset, Books.Maker)));
    private protected async Task<Dictionary<string, decimal>> Now(Guid id, DateOnly? asOf = null) => await Books.Balances(id, asOf ?? End);

    /// <summary>On every day something was posted, the register, account by account, equals the ledger with nothing outside it.</summary>
    private protected async Task Agrees(Guid id, decimal outside = 0)
    {
        await using var db = Books.Open();
        foreach (var day in await db.FinanceEntries.Where(item => item.CompanyId == id && item.Status == FinanceEntryStatus.Posted).Select(item => item.Date).Distinct().ToListAsync())
        {
            var proof = Good(await Reports(r => r.Proof(id, day, Books.Maker)));
            Assert.True(proof.Agrees, $"{day}: {string.Join(", ", proof.Accounts.Where(row => row.Register + row.Outside != row.Ledger).Select(row => $"{row.Role} {row.Register} {row.Outside} {row.Ledger}"))}");
            if (outside == 0) Assert.All(proof.Accounts, row => Assert.Equal((row.Role, 0m), (row.Role, row.Outside)));
        }
        if (outside != 0) Assert.Equal(outside, Good(await Reports(r => r.Proof(id, End, Books.Maker))).Accounts.Sum(row => Math.Abs(row.Outside)));
    }

    protected async Task A_bought_machine_costs_what_the_standard_allows_and_is_charged_month_by_month()
    {
        var id = await Company("pharmaceutical", Books.Dollar);
        var type = await Class(id, factory: true, tax: "2");
        var request = Machine(type, Day(4, 1), 80_000);
        request.Details.Costs.AddRange([new() { Kind = FinanceAssetCostKind.Delivery, Amount = 5_000 }, new() { Kind = FinanceAssetCostKind.Installation, Amount = 6_000 }, new() { Kind = FinanceAssetCostKind.Testing, Amount = 4_000 }, new() { Kind = FinanceAssetCostKind.Training, Amount = 2_000 }]);
        await Books.Rate(12m, Day(4, 1), id);
        await using (var db = Books.Open()) { (await db.FinanceCompanies.SingleAsync(item => item.Id == id)).TaxCurrencyId = Books.Cedi; await db.SaveChangesAsync(); }
        var change = Good(await TryBuy(id, request));
        Assert.Equal(change, Good(await TryBuy(id, request)));
        Refused(await Changes(c => c.Approve(id, change, Books.Maker)), "FinanceLedger.OwnWork");
        Assert.Empty(await Now(id));
        Good(await Changes(c => c.Approve(id, change, Books.Checker)));
        Refused(await Changes(c => c.Approve(id, change, Books.Checker)), "FinanceLedger.Decided");
        var balances = await Now(id);
        Assert.Equal((95_000m, 2_000m, -97_000m), (balances["Property, plant and equipment at cost"], balances["Gains and losses on assets"], balances["Bank"]));

        // Months go in order, once each, and a second person approves.
        Refused(await Runs(r => r.Prepare(id, FinanceAssetRunKind.Depreciation, new() { RequestId = Guid.NewGuid(), Month = Day(5, 1) }, Books.Maker)), "FinanceLedger.AssetRun");
        var april = Good(await Runs(r => r.Prepare(id, FinanceAssetRunKind.Depreciation, new() { RequestId = Guid.NewGuid(), Month = Day(4, 9) }, Books.Maker)));
        Refused(await Runs(r => r.Approve(id, FinanceAssetRunKind.Depreciation, april, Books.Maker)), "FinanceLedger.OwnWork");
        Refused(await Runs(r => r.Approve(id, FinanceAssetRunKind.LeaseInterest, april, Books.Checker)), "FinanceLedger.AssetRun");
        Good(await Runs(r => r.Approve(id, FinanceAssetRunKind.Depreciation, april, Books.Checker)));
        Refused(await Runs(r => r.Prepare(id, FinanceAssetRunKind.Depreciation, new() { RequestId = Guid.NewGuid(), Month = Day(4, 1) }, Books.Maker)), "FinanceLedger.AssetRun");
        Assert.Equal((791.67m, -791.67m), ((await Now(id))["Overhead to be shared to batches"], (await Now(id))["Accumulated depreciation"]));
        await Depreciate(id, 5, 12);
        Assert.Equal((-7_125m, 7_125m), ((await Now(id))["Accumulated depreciation"], (await Now(id))["Overhead to be shared to batches"]));
        Assert.Null(Good(await Runs(r => r.Runs(id, FinanceAssetRunKind.Depreciation, Books.Maker))).Next);
        var asset = Good(await Assets(a => a.List(id, Day(4, 30), null, null, null, "press", 1, 20, Books.Maker))).Data.Single();
        Assert.Equal((95_000m, 791.67m, "FA-0001"), (asset.Cost, asset.Depreciation, asset.Number));
        var schedule = Good(await Assets(a => a.Schedule(id, asset.Id, Books.Maker)));
        Assert.Equal((120, 9, 0m, 95_000m), (schedule.Rows.Count, schedule.Rows.Count(row => row.Posted), schedule.Rows[^1].Value, schedule.Rows.Sum(row => row.Charge)));
        // The plan shown before each month is what the ledger then held.
        foreach (var row in schedule.Rows.Where(row => row.Posted)) Assert.Equal(row.Value, (await Now(id, Last(row.Month.Month)))["Property, plant and equipment at cost"] + (await Now(id, Last(row.Month.Month)))["Accumulated depreciation"]);
        await Agrees(id);

        // The tax book stands beside it: 95,000 dollars at 12 in class 2, and nothing of it is in the ledger.
        var book = Good(await Tax(t => t.Book(id, 2026, Books.Maker)));
        Assert.Equal((1_140_000m, 342_000m, 798_000m), (Assert.Single(book.Lines).Added, book.Allowance, book.Closing));
        var movement = Good(await Reports(r => r.Movement(id, Day(1, 1), End, Books.Maker))).Total;
        Assert.Equal((0m, 95_000m, 7_125m, 87_875m), (movement.ValueOpening, movement.Added, movement.Charged, movement.ValueClosing));
    }

    protected async Task Rules_of_a_class_count_from_a_day_and_change_nothing_that_exists()
    {
        var id = await Company("trading", Books.Dollar); var year = new FinanceAssetPlan { Method = FinanceDepreciationMethod.StraightLine, Months = 12 };
        FinanceAssetRuleValues Values(bool next, int life = 12) => new() { Method = FinanceDepreciationMethod.StraightLine, LifeMonths = life, FromNextMonth = next };
        Refused(await Assets(a => a.CreateClass(id, new() { Name = "Tools", Rules = NewRules(Day(1, 1), null, Values(true, 0)) }, Books.Maker)), "FinanceLedger.AssetLife");
        var tools = Good(await Assets(a => a.CreateClass(id, new() { Name = "Tools", Rules = NewRules(Day(1, 1), null, Values(true)) }, Books.Maker)));
        // Until another person approves the rules, the class cannot be used.
        Refused(await TryBuy(id, Machine(tools, Day(1, 1), 1_200, year)), "FinanceLedger.AssetRules");
        var first = (await SetOf(id, tools)).Waiting.Id;
        Refused(await Decide(id, false, first, actor: Books.Maker), "FinanceLedger.OwnWork");
        Refused(await Decide(id, true, first), "FinanceLedger.Rules");
        Good(await Decide(id, false, first));
        Refused(await Decide(id, false, first), "FinanceLedger.Decided");
        Refused(await TryBuy(id, Machine(tools, new(2025, 12, 31), 1_200, year)), "FinanceLedger.AssetRules");
        await Buy(id, Machine(tools, Day(1, 1), 1_200, year)); await Depreciate(id, 2, 2);
        Assert.Equal(-100, (await Now(id))["Accumulated depreciation"]);

        Task<Result<Guid>> Again(DateOnly from, Guid? basedOn, DateOnly today) => Rules(r => r.Ask(id, tools, NewRules(from, basedOn, Values(false, 24)), today, Books.Maker));
        Refused(await Again(Day(3, 1), null, Day(2, 28)), "FinanceLedger.Changed");
        Refused(await Again(Day(2, 1), first, Day(2, 28)), "FinanceLedger.Date");
        var second = Good(await Again(Day(3, 1), first, Day(2, 28)));
        Refused(await Again(Day(3, 1), first, Day(2, 28)), "FinanceLedger.Rules");
        // It waited past its day, so it counts from the day it is approved.
        Good(await Decide(id, false, second, Day(3, 5)));
        await Buy(id, Machine(tools, Day(3, 4), 120, year)); await Buy(id, Machine(tools, Day(3, 5), 240, year));
        await Depreciate(id, 3, 3);
        Assert.Equal(-220, (await Now(id))["Accumulated depreciation"]);
        await Depreciate(id, 4, 4);
        Assert.Equal(-350, (await Now(id))["Accumulated depreciation"]);
        var history = Good(await Rules(r => r.History(id, tools, 1, 20, Books.Maker))).Data;
        Assert.Equal([(second, Day(3, 5), 24, (int?)12), (first, Day(1, 1), 12, null)], history.Select(item => (item.Id, item.FromDate, item.Values.LifeMonths!.Value, item.Before?.LifeMonths)));
        await Agrees(id);
    }

    protected async Task A_purchase_below_the_amount_of_the_company_is_no_asset()
    {
        var id = await Company("trading", Books.Dollar); var type = await Class(id);
        Amount.Set = (Day(2, 1), 500);
        await Buy(id, Machine(type, Day(1, 31), 10)); await Buy(id, Machine(type, Day(2, 1), 500));
        Refused(await TryBuy(id, Machine(type, Day(2, 1), 499.99m)), "FinanceLedger.AssetSmallest");
        // The training beside it does not count, because it never becomes part of the asset.
        var trained = Machine(type, Day(2, 1), 499); trained.Details.Costs.Add(new() { Kind = FinanceAssetCostKind.Training, Amount = 100 });
        Refused(await TryBuy(id, trained), "FinanceLedger.AssetSmallest");
        var old = Machine(type, Day(2, 1), 100); (old.TakeOn, old.Details.ReadyOn, old.Details.Paid) = (true, new(2025, 6, 1), false);
        await Buy(id, old);
        await Agrees(id);
    }

    protected async Task The_company_decides_which_leases_stay_off_the_balance_sheet()
    {
        var id = await Company("pharmaceutical", Books.Dollar);
        async Task<Guid?> Newest() => Good(await Rules(r => r.Leases(id, Day(1, 1), Books.Maker))).Rules.InUse?.Id;
        async Task Set(int months, decimal? value)
        {
            var basedOn = await Newest();
            Good(await Decide(id, true, Good(await Rules(r => r.Ask(id, null, NewRules(Day(1, 1), basedOn, new() { ShortMonths = months, LowValue = value }), Day(1, 1), Books.Maker)))));
        }
        Assert.Equal((12, null), (Good(await Rules(r => r.Leases(id, Day(1, 1), Books.Maker))).Usual is var usual ? usual.ShortMonths : null, usual.LowValue));
        Refused(await Rules(r => r.Ask(id, null, NewRules(Day(1, 1), null, new() { ShortMonths = 13 }), Day(1, 1), Books.Maker)), "FinanceLedger.ShortLease");
        Refused(await Rules(r => r.Ask(id, null, NewRules(Day(1, 1), null, new() { ShortMonths = 12, LowValue = 0 }), Day(1, 1), Books.Maker)), "FinanceLedger.LowValue");
        await Set(6, 5_000);
        var request = await Contract(id, Day(7, 1), 0, Books.Dollar, (Day(1, 31), 300));
        request.Exemption = FinanceLeaseExemption.ShortTerm;
        Refused(await Leases(l => l.Create(id, request, Books.Maker)), "FinanceLedger.LeaseExemption");
        request.EndsOn = Day(6, 30); await Lease(id, request);
        (request.RequestId, request.Exemption) = (Guid.NewGuid(), FinanceLeaseExemption.LowValue);
        Refused(await Leases(l => l.Create(id, request, Books.Maker)), "FinanceLedger.LeaseNewValue");
        request.NewValue = 5_000.01m; Refused(await Leases(l => l.Create(id, request, Books.Maker)), "FinanceLedger.LeaseExemption");
        request.NewValue = 5_000; await Lease(id, request);
        await Set(0, null);
        (request.RequestId, request.Exemption) = (Guid.NewGuid(), FinanceLeaseExemption.ShortTerm);
        Refused(await Leases(l => l.Create(id, request, Books.Maker)), "FinanceLedger.LeaseExemption");
        Assert.Equal(2, Good(await Rules(r => r.History(id, null, 1, 20, Books.Maker))).TotalRecordCount);
    }

    protected async Task Parts_and_other_methods_share_the_cost_without_a_cent_lost()
    {
        var id = await Company("trading", Books.Dollar);
        var type = await Class(id);
        var request = Machine(type, Day(1, 10), 100);
        request.Parts = [new() { Name = "Motor", Amount = 33.33m, Plan = new() { Method = FinanceDepreciationMethod.StraightLine, Months = 7 } }, new() { Name = "Mould", Amount = 33.33m, Plan = new() { Method = FinanceDepreciationMethod.Units, Units = 3 } }];
        var asset = await Buy(id, request);
        var whole = await Read(id, asset);
        Assert.Equal((33.34m, 2), (whole.Cost, whole.Parts.Count));
        var mould = whole.Parts.Single(part => part.Name == "Mould").Id;
        var preview = Good(await Runs(r => r.Preview(id, FinanceAssetRunKind.Depreciation, new() { Month = Day(1, 1) }, Books.Maker)));
        Assert.Equal(mould, Assert.Single(preview.NeedUnits).Id); Assert.Single(preview.Problems);
        await Run(id, FinanceAssetRunKind.Depreciation, 1, new FinanceAssetRunUnits { AssetId = mould, Units = 1 });
        await Run(id, FinanceAssetRunKind.Depreciation, 2, new FinanceAssetRunUnits { AssetId = mould, Units = 0 });
        await Run(id, FinanceAssetRunKind.Depreciation, 3, new FinanceAssetRunUnits { AssetId = mould, Units = 5 });
        await Depreciate(id, 4, 8);
        whole = await Read(id, asset);
        Assert.Equal((0m, 0m), (whole.Parts[0].Value, whole.Parts[1].Value));
        // Taking the asset out takes its parts too.
        await Change(id, asset, FinanceAssetChangeKind.Dispose, Day(9, 5));
        Assert.All((await Read(id, asset)).Parts, part => Assert.Equal((FinanceAssetStatus.Disposed, 0m), (part.Status, part.Cost)));
        Assert.DoesNotContain("Property, plant and equipment at cost", (await Now(id)).Keys);
        await Agrees(id);
        // A machine that made nothing still finishes the month, without an entry.
        var only = Machine(type, Day(9, 5), 90, new() { Method = FinanceDepreciationMethod.Units, Units = 10 }, "Punch");
        var punch = await Buy(id, only);
        await Run(id, FinanceAssetRunKind.Depreciation, 9, new FinanceAssetRunUnits { AssetId = punch, Units = 0 });
        await Run(id, FinanceAssetRunKind.Depreciation, 10, new FinanceAssetRunUnits { AssetId = punch, Units = 1 });
        Assert.Equal(81, (await Read(id, punch)).Value);
        await Agrees(id);
    }

    protected async Task Value_changes_split_between_profit_and_the_reserve_and_a_sale_closes_everything()
    {
        var id = await Company("trading", Books.Dollar);
        var asset = await Buy(id, Machine(await Class(id), Day(1, 1), 12_000));
        Refused(await Ask(id, asset, FinanceAssetChangeKind.Revalue, Day(3, 1), new() { Value = 20_000 }), "FinanceLedger.AssetMonths");
        await Depreciate(id, 1, 2);
        // 11,800 left. Up to 14,160: the reserve takes the rise.
        await Change(id, asset, FinanceAssetChangeKind.Revalue, Day(3, 1), new() { Value = 14_160 });
        var now = await Now(id);
        Assert.Equal((14_160m, -2_360m, false), (now["Property, plant and equipment at cost"], now["Revaluation reserve"], now.ContainsKey("Accumulated depreciation")));
        await Depreciate(id, 3, 3);
        Assert.Equal(-120, (await Now(id))["Accumulated depreciation"]);
        // Down by 3,040: the reserve gives 2,360 and the rest is a loss.
        await Change(id, asset, FinanceAssetChangeKind.Impair, Day(4, 1), new() { Value = 11_000 });
        now = await Now(id);
        Assert.Equal((680m, false), (now["Gains and losses on assets"], now.ContainsKey("Revaluation reserve")));
        await Depreciate(id, 4, 4);
        var worth = (await Read(id, asset)).Value;
        // Without the write-down it would be 14,160 - 240 = 13,920 after April, and no more can come back.
        Refused(await Ask(id, asset, FinanceAssetChangeKind.Restore, Day(5, 1), new() { Value = 13_920.01m }), "FinanceLedger.AssetValue");
        await Change(id, asset, FinanceAssetChangeKind.Restore, Day(5, 1), new() { Value = 13_920 });
        now = await Now(id);
        Assert.False(now.ContainsKey("Gains and losses on assets")); Assert.Equal(-(13_920 - worth - 680), now["Revaluation reserve"]);
        await Depreciate(id, 5, 5);
        Refused(await Ask(id, asset, FinanceAssetChangeKind.Dispose, Day(5, 20), new() { Proceeds = 5_000, CurrencyId = Books.Dollar, Paid = true }), "FinanceLedger.AssetDate");
        // Half is sold, then the rest is scrapped.
        var half = (await Read(id, asset)).Cost / 2;
        await Change(id, asset, FinanceAssetChangeKind.Dispose, Day(6, 10), new() { CostPart = half, Proceeds = 8_000, CurrencyId = Books.Dollar, Paid = true });
        Assert.Equal(half, (await Read(id, asset)).Cost);
        await Agrees(id);
        await Depreciate(id, 6, 6);
        var sale = await Change(id, asset, FinanceAssetChangeKind.Dispose, Day(7, 1));
        now = await Now(id);
        Assert.Equal(FinanceAssetStatus.Disposed, (await Read(id, asset)).Status);
        Assert.DoesNotContain(now.Keys, name => name is "Property, plant and equipment at cost" or "Accumulated depreciation" or "Revaluation reserve");
        await Agrees(id);

        // Reversing the last change puts it all back, and an earlier one cannot be reversed over a later one.
        Refused(await Undo(id, await EntryOf(await First(id)), Day(7, 2)), "FinanceLedger.AssetMoved");
        Good(await Undo(id, await EntryOf(sale), Day(7, 2)));
        var back = await Read(id, asset);
        Assert.Equal((FinanceAssetStatus.InUse, half), (back.Status, back.Cost)); Assert.NotNull(back.Terms);
        await Agrees(id);
        await Depreciate(id, 7, 7);
        Assert.True((await Read(id, asset)).Value < back.Value);
    }
    private async Task<Guid> First(Guid id) { await using var db = Books.Open(); return await db.FinanceAssetChanges.Where(item => item.CompanyId == id && item.Kind == FinanceAssetChangeKind.Buy).Select(item => item.Id).FirstAsync(); }

    protected async Task Reversed_months_and_purchases_can_be_done_again()
    {
        var id = await Company("trading", Books.Dollar);
        var type = await Class(id);
        var asset = await Buy(id, Machine(type, Day(1, 1), 1_200));
        await Depreciate(id, 1, 2);
        await using var db = Books.Open();
        var runs = await db.FinanceAssetRuns.Where(item => item.CompanyId == id).OrderBy(item => item.Month).Select(item => item.EntryId!.Value).ToListAsync();
        Refused(await Undo(id, runs[0], Last(1)), "FinanceLedger.AssetMoved");
        Good(await Undo(id, runs[1], Last(2)));
        Assert.Equal(-10, (await Now(id))["Accumulated depreciation"]);
        await Depreciate(id, 2, 3);
        Assert.Equal(-30, (await Now(id))["Accumulated depreciation"]);
        await Agrees(id);
        // An asset bought in March for an earlier month is caught up in the next month.
        await Change(id, asset, FinanceAssetChangeKind.AddCost, Day(4, 2), new() { CurrencyId = Books.Dollar, Costs = [new() { Amount = 117 }], Paid = true });
        var late = Machine(type, Day(4, 2), 120, name: "Late"); late.Details.ReadyOn = Day(4, 2);
        var wrong = await Buy(id, late);
        await Depreciate(id, 4, 4);
        Assert.Equal((1_170m + 117 - 11m, 119m), ((await Read(id, asset)).Value, (await Read(id, wrong)).Value));
        await Agrees(id);
    }

    protected async Task Older_assets_come_in_with_what_is_left_and_projects_keep_their_entry()
    {
        var id = await Company("trading", Books.Dollar);
        var type = await Class(id); var software = await Class(id, "Software", FinanceAssetKind.Intangible);
        CreateFinanceAssetRequest Old(Guid of, decimal cost, decimal depreciated, int months, string name)
        {
            var request = Machine(of, Day(1, 1), cost, new() { Method = FinanceDepreciationMethod.StraightLine, Months = months }, name);
            (request.TakeOn, request.Details.Depreciated, request.Details.ReadyOn) = (true, depreciated, new(2020, 5, 3));
            return request;
        }
        var oven = await Buy(id, Old(type, 10_000, 4_000, 60, "Oven")); var program = await Buy(id, Old(software, 1_000, 400, 12, "Program"));
        await Buy(id, Old(type, 500, 500, 1, "Old desk"));
        var now = await Now(id);
        Assert.Equal((10_500m, -4_500m, 600m, -6_600m), (now["Property, plant and equipment at cost"], now["Accumulated depreciation"], now["Intangible assets"], now["Owners' capital"]));
        await Depreciate(id, 1, 1);
        Assert.Equal((5_900m, 550m), ((await Read(id, oven)).Value, (await Read(id, program)).Value));
        await Agrees(id);

        // A machine built in a project: its cost is already in the ledger by hand, and the asset takes that entry over.
        var accounts = Good(await Books.Setup(s => s.Accounts(id, Books.Maker))).ToDictionary(item => item.Name, item => item.Id);
        async Task<Guid> ByHand(decimal amount) => await Books.Post(id, Day(2, 1), new CreateFinanceEntryLineRequest { AccountId = accounts["Property, plant and equipment at cost"], Side = FinanceSide.Debit, Amount = amount, CurrencyId = Books.Dollar }, new CreateFinanceEntryLineRequest { AccountId = accounts["Bank"], Side = FinanceSide.Credit, Amount = amount, CurrencyId = Books.Dollar });
        var built = await ByHand(3_000);
        await Agrees(id, 3_000);
        var request = Machine(type, Day(2, 1), 2_999, name: "Mixer"); (request.Details.EntryId, request.Details.Paid, request.Details.ReadyOn) = (built, false, null);
        Refused(await Changes(async c => await c.Approve(id, (await TryBuy(id, request)).Value, Books.Checker)), "FinanceLedger.AssetRule");
        await using (var db = Books.Open()) Good(await Changes(async c => await c.Reject(id, await db.FinanceAssetChanges.Where(item => item.CompanyId == id && item.Status == FinanceAssetChangeStatus.AwaitingApproval).Select(item => item.Id).SingleAsync(), new() { Reason = "Wrong amount" }, Books.Maker)));
        (request.RequestId, request.Details.Costs[0].Amount) = (Guid.NewGuid(), 3_000);
        var mixer = await Buy(id, request);
        await Agrees(id);
        Assert.Equal(FinanceAssetStatus.UnderConstruction, (await Read(id, mixer)).Status);
        Assert.Equal(3_000, Good(await Reports(r => r.Movement(id, Day(1, 1), End, Books.Maker))).Total.UnderConstruction);
        await Change(id, mixer, FinanceAssetChangeKind.PutInUse, Day(3, 15), new() { ReadyOn = Day(3, 10) });
        await Depreciate(id, 2, 3);
        Assert.Equal(2_975, (await Read(id, mixer)).Value);
        await Change(id, mixer, FinanceAssetChangeKind.ChangeTerms, Day(4, 1), new() { Plan = new() { Method = FinanceDepreciationMethod.StraightLine, Months = 10, Residual = 975 } });
        await Change(id, mixer, FinanceAssetChangeKind.Move, Day(4, 1), new() { Location = "Hall 2", Custodian = "Line leader" });
        await Depreciate(id, 4, 4);
        var moved = await Read(id, mixer);
        Assert.Equal((2_775m, "Hall 2", "Line leader"), (moved.Value, moved.Location, moved.Custodian));
        Assert.Equal(1_000, (await Read(id, oven)).Terms.Base - 5_000);
        await Agrees(id);
    }

    protected async Task A_count_needs_every_asset_and_someone_who_did_not_count()
    {
        var id = await Company("trading", Books.Dollar); var type = await Class(id);
        var first = Machine(type, Day(1, 1), 100, name: "Desk"); first.Details.Location = "Office";
        var (desk, chair) = (await Buy(id, first), await Buy(id, Machine(type, Day(1, 1), 50, name: "Chair")));
        var count = Good(await Counts(c => c.Start(id, new() { Name = "Year count", Date = Day(1, 31) }, Books.Maker)));
        Refused(await Counts(c => c.Start(id, new() { Name = "Nowhere", Date = Day(1, 31), Location = "Roof" }, Books.Maker)), "FinanceLedger.AssetCount");
        Good(await Counts(c => c.Write(id, count, new() { AssetId = desk, Found = FinanceAssetFound.Found, Location = "Store", Condition = FinanceAssetCondition.Good }, Books.Maker)));
        Refused(await Counts(c => c.Approve(id, count, Books.Checker)), "FinanceLedger.AssetCount");
        Refused(await Counts(c => c.Write(id, count, new() { AssetId = chair, Found = FinanceAssetFound.Missing }, Books.Maker)), "FinanceLedger.Note");
        Good(await Counts(c => c.Write(id, count, new() { AssetId = chair, Found = FinanceAssetFound.Missing, Note = "Asked everyone" }, Books.Maker)));
        Refused(await Counts(c => c.Approve(id, count, Books.Maker)), "FinanceLedger.OwnWork");
        Good(await Counts(c => c.Approve(id, count, Books.Checker)));
        var detail = Good(await Counts(c => c.Count(id, count, Books.Maker)));
        Assert.Equal((2, 1, 1, true), (detail.Counted, detail.Missing, detail.Elsewhere, detail.CountedByMe));
        Assert.Equal(("Store", 50m), ((await Read(id, desk)).Location, (await Read(id, chair)).Value));
        Refused(await Counts(c => c.Write(id, count, new() { AssetId = desk, Found = FinanceAssetFound.Found, Condition = FinanceAssetCondition.Good }, Books.Maker)), "FinanceLedger.Decided");
    }

    /// <summary>Example F of FIN-R10.</summary>
    protected async Task The_tax_book_gives_the_allowance_of_the_example_and_keeps_an_approved_year()
    {
        var id = await Company("trading", Books.Cedi);
        await using (var db = Books.Open()) { (await db.FinanceCompanies.SingleAsync(item => item.Id == id)).TaxCurrencyId = Books.Cedi; await db.SaveChangesAsync(); }
        var type = await Class(id, tax: "2");
        var opening = Good(await Tax(t => t.AddOpening(id, new() { TaxClass = "2", Date = Day(1, 1), Amount = 200_000, Description = "Pool from before" }, Books.Maker)));
        Refused(await Tax(t => t.AddOpening(id, new() { TaxClass = "2", Date = Day(1, 1), Amount = 1, Description = "Twice" }, Books.Maker)), "FinanceLedger.TaxOpening");
        var old = Machine(type, Day(1, 1), 60_000, name: "Old"); (old.TakeOn, old.Details.CurrencyId) = (true, Books.Cedi);
        var gone = await Buy(id, old);
        var bought = Machine(type, Day(1, 5), 1_140_000); bought.Details.CurrencyId = Books.Cedi;
        await Buy(id, bought);
        await Change(id, gone, FinanceAssetChangeKind.Dispose, Day(1, 20), new() { Proceeds = 40_000, CurrencyId = Books.Cedi, Paid = true });
        var line = Assert.Single(Good(await Tax(t => t.Book(id, 2026, Books.Maker))).Lines);
        Assert.Equal((200_000m, 1_140_000m, 40_000m, 390_000m, 910_000m), (line.Opening, line.Added, line.Sold, line.Allowance, line.Closing));
        var year = Good(await Tax(t => t.Prepare(id, 2026, Books.Maker)));
        Refused(await Tax(t => t.Decide(id, year, FinanceDecision.Approved, null, Books.Maker)), "FinanceLedger.OwnWork");
        Good(await Tax(t => t.Decide(id, year, FinanceDecision.Approved, null, Books.Checker)));
        Refused(await Tax(t => t.RemoveOpening(id, opening, Books.Maker)), "FinanceLedger.TaxOpening");
        Assert.Equal((910_000m, 273_000m), (Good(await Tax(t => t.Book(id, 2027, Books.Maker))).Lines[0].Opening, Good(await Tax(t => t.Book(id, 2027, Books.Maker))).Allowance));
    }

    private protected async Task<Guid> Lease(Guid id, CreateFinanceLeaseRequest request)
    {
        var lease = Good(await Leases(l => l.Create(id, request, Books.Maker)));
        Refused(await Leases(l => l.Approve(id, lease, Books.Maker)), "FinanceLedger.OwnWork");
        return Good(await Leases(l => l.Approve(id, lease, Books.Checker)));
    }
    private protected async Task<CreateFinanceLeaseRequest> Contract(Guid id, DateOnly to, decimal rate, Guid currency, params (DateOnly Date, decimal Amount)[] payments) => new()
    {
        RequestId = Guid.NewGuid(), Name = "Warehouse", Lessor = "Harbour Estates", ClassId = await LeaseClass(id), CurrencyId = currency, StartsOn = Day(1, 1), EndsOn = to, YearRate = rate, Payments = [.. payments.Select(item => new FinanceLeasePayment { Date = item.Date, Amount = item.Amount })],
    };
    private async Task<Guid> LeaseClass(Guid id) { await using var db = Books.Open(); return await db.FinanceAssetClasses.Where(item => item.CompanyId == id && item.Kind == FinanceAssetKind.RightOfUse).Select(item => (Guid?)item.Id).FirstOrDefaultAsync() ?? await Class(id, "Leased buildings", FinanceAssetKind.RightOfUse); }
    private protected Task<Result<Guid>> AskLease(Guid id, Guid lease, FinanceLeaseChangeKind kind, FinanceLeaseChangeRequest request) { (request.RequestId, request.Reason) = (Guid.NewGuid(), "Test"); return Leases(l => l.Ask(id, lease, kind, request, Books.Maker)); }
    private protected async Task<Guid> ChangeLease(Guid id, Guid lease, FinanceLeaseChangeKind kind, FinanceLeaseChangeRequest request) => Good(await Leases(async l => await l.ApproveChange(id, Good(await AskLease(id, lease, kind, request)), Books.Checker)));
    private protected Task<Guid> Pay(Guid id, Guid lease, DateOnly date, decimal amount) => ChangeLease(id, lease, FinanceLeaseChangeKind.Payment, new() { Date = date, Amount = amount });
    private protected async Task<FinanceLeaseDto> ReadLease(Guid id, Guid lease) => Good(await Leases(l => l.Lease(id, lease, Books.Maker)));

    /// <summary>TF11 through the books: the first year of example D, month by month.</summary>
    protected async Task The_lease_example_is_posted_to_the_cent()
    {
        var id = await Company("trading", Books.Dollar);
        var lease = await Lease(id, await Contract(id, new(2028, 12, 31), 0.10m, Books.Dollar, (new(2026, 12, 31), 10_000), (new(2027, 12, 31), 10_000), (new(2028, 12, 31), 10_000)));
        Assert.Equal((24_868.52m, -24_868.52m), ((await Now(id))["Right-of-use assets"], (await Now(id))["Lease liabilities"]));
        for (var month = 1; month <= 11; month++) await Run(id, FinanceAssetRunKind.LeaseInterest, month);
        await Pay(id, lease, End, 10_000);
        Refused(await AskLease(id, lease, FinanceLeaseChangeKind.Payment, new() { Date = End, Amount = 20_000 }), "FinanceLedger.Amount");
        await Run(id, FinanceAssetRunKind.LeaseInterest, 12);
        await Depreciate(id, 1, 12);
        var now = await Now(id);
        Assert.Equal((-17_355.37m, 2_486.85m, 8_289.51m, 16_579.01m), (now["Lease liabilities"], now["Interest on leases"], now["Depreciation and amortisation"], now["Right-of-use assets"]));
        var read = await ReadLease(id, lease);
        Assert.Equal((read.Schedule[0].Closing, 17_355.37m), (read.Amount, read.Value));
        await Agrees(id);
        var shown = Good(await Reports(r => r.Disclosure(id, Day(1, 1), End, Books.Maker)));
        Assert.Equal((8_289.51m, 2_486.85m, 10_000m, 17_355.37m, 9_090.91m, 8_264.46m), (shown.Depreciation, shown.Interest, shown.CashPaid, shown.Liability, shown.DueLater, shown.DueWithinAYear));
        Assert.Equal([10_000m, 10_000m, 0m, 0m], shown.Maturity.Select(band => band.Amount));
        // The month can be reversed and done again, and the end is the same.
        await using var db = Books.Open();
        var last = await db.FinanceAssetRuns.Where(item => item.CompanyId == id && item.Kind == FinanceAssetRunKind.LeaseInterest).OrderByDescending(item => item.Month).Select(item => item.EntryId!.Value).FirstAsync();
        Good(await Undo(id, last, End)); await Run(id, FinanceAssetRunKind.LeaseInterest, 12);
        Assert.Equal(-17_355.37m, (await Now(id))["Lease liabilities"]);
        await Agrees(id);
    }

    protected async Task A_lease_in_another_currency_follows_its_schedule_through_every_change()
    {
        var id = await Company("trading", Books.Dollar);
        decimal[] rates = [12m, 12.5m, 11.7m, 12.9m, 13m, 13.3m, 12.2m];
        await Books.Rate(rates[0], Day(1, 1), id);
        for (var month = 1; month <= 6; month++) await Books.Rate(rates[month], Last(month), id);
        var request = await Contract(id, new(2027, 12, 31), 0.28m, Books.Cedi, [.. Enumerable.Range(0, 24).Select(month => (Day(1, 1).AddMonths(month + 1).AddDays(-1), 6_000m))]);
        (request.StartCosts, request.Incentive) = (1_200, 600);
        var lease = await Lease(id, request);
        var schedule = (await ReadLease(id, lease)).Schedule;
        Assert.Equal((24, 0m), (schedule.Count, schedule[^1].Closing));
        for (var month = 1; month <= 2; month++)
        {
            await Pay(id, lease, Last(month), 6_000);
            await Run(id, FinanceAssetRunKind.LeaseInterest, month);
            var read = await ReadLease(id, lease);
            // The debt equals the plan in cedis, and its value is that at the rate of the day.
            Assert.Equal((schedule[month - 1].Closing, Math.Round(schedule[month - 1].Closing / rates[month], 2)), (read.Amount, read.Value));
        }
        // March is paid late. The month is charged as if nothing came, and April takes the interest of the extra days only.
        await Run(id, FinanceAssetRunKind.LeaseInterest, 3);
        var before = (await ReadLease(id, lease)).Amount;
        Assert.True(before > schedule[1].Closing);
        await Pay(id, lease, Day(4, 5), 6_000); await Pay(id, lease, Last(4), 6_000);
        await Run(id, FinanceAssetRunKind.LeaseInterest, 4);
        var late = (await ReadLease(id, lease)).Amount;
        Assert.InRange(late, schedule[3].Closing + 1, schedule[3].Closing + 40);
        await Agrees(id);

        // From May a quarter goes back and the rent changes.
        Refused(await AskLease(id, lease, FinanceLeaseChangeKind.Terms, new() { Date = Day(5, 1), GivenBack = 0.25m, Payments = [new() { Date = new(2027, 6, 30), Amount = 50_000 }], EndsOn = new(2027, 6, 30) }), "FinanceLedger.AssetMonths");
        await Depreciate(id, 1, 4);
        var asset = (await ReadLease(id, lease)).AssetValue; var value = (await ReadLease(id, lease)).Value;
        var terms = await ChangeLease(id, lease, FinanceLeaseChangeKind.Terms, new() { Date = Day(5, 1), GivenBack = 0.25m, YearRate = 0.30m, Payments = [new() { Date = new(2027, 6, 30), Amount = 90_000 }], EndsOn = new(2027, 6, 30) });
        var changed = await ReadLease(id, lease);
        Assert.Equal(FinanceLeaseMath.Rounded(FinanceLeaseMath.Present(Day(5, 1), 0.30m, [new() { Date = new(2027, 6, 30), Amount = 90_000 }])), changed.Amount);
        Assert.Equal(Math.Round(value * 0.25m, 2) - Math.Round(asset * 0.25m, 2), -(await Now(id))["Gains and losses on assets"], 1);
        await Agrees(id);
        // Taken back and done again, the books are the same.
        var whole = await Now(id);
        Good(await Undo(id, await EntryOf(terms), Day(5, 1)));
        Assert.Equal((late, 24), ((await ReadLease(id, lease)).Amount, (await ReadLease(id, lease)).Payments.Count));
        await Agrees(id);
        await ChangeLease(id, lease, FinanceLeaseChangeKind.Terms, new() { Date = Day(5, 1), GivenBack = 0.25m, YearRate = 0.30m, Payments = [new() { Date = new(2027, 6, 30), Amount = 90_000 }], EndsOn = new(2027, 6, 30) });
        Assert.Equal(whole.OrderBy(item => item.Key), (await Now(id)).OrderBy(item => item.Key));

        for (var month = 5; month <= 6; month++) { await Run(id, FinanceAssetRunKind.LeaseInterest, month); await Depreciate(id, month, month); }
        await Agrees(id);
        await ChangeLease(id, lease, FinanceLeaseChangeKind.End, new() { Date = Day(7, 1), Amount = 1_220 });
        var now = await Now(id);
        Assert.DoesNotContain(now.Keys, name => name is "Lease liabilities" or "Right-of-use assets");
        var ended = await ReadLease(id, lease);
        Assert.Equal((FinanceLeaseStatus.Ended, 0m, 0m, 0m), (ended.Status, ended.Amount, ended.Value, ended.AssetValue));
        Assert.Null(Good(await Runs(r => r.Runs(id, FinanceAssetRunKind.LeaseInterest, Books.Maker))).Next);
        await Agrees(id);
    }

    protected async Task Short_and_low_value_leases_are_rent_and_nothing_else()
    {
        var id = await Company("pharmaceutical", Books.Dollar);
        var request = await Contract(id, Day(12, 31), 0, Books.Dollar, (Day(1, 31), 300), (Day(7, 31), 300));
        request.Exemption = FinanceLeaseExemption.ShortTerm;
        request.PurchaseOption = true;
        Refused(await Leases(l => l.Create(id, request, Books.Maker)), "FinanceLedger.LeaseExemption");
        (request.PurchaseOption, request.EndsOn) = (false, new(2027, 1, 1));
        Refused(await Leases(l => l.Create(id, request, Books.Maker)), "FinanceLedger.LeaseExemption");
        request.EndsOn = Day(12, 31);
        var office = await Lease(id, request);
        (request.RequestId, request.Exemption, request.Factory, request.Name) = (Guid.NewGuid(), FinanceLeaseExemption.LowValue, true, "Printer");
        var printer = await Lease(id, request);
        Assert.Empty(await Now(id));
        await Pay(id, office, Day(1, 31), 300); await Pay(id, printer, Day(1, 31), 40);
        var now = await Now(id);
        Assert.Equal((300m, 40m, -340m), (now["Rent of short and low-value leases"], now["Overhead to be shared to batches"], now["Bank"]));
        Refused(await AskLease(id, office, FinanceLeaseChangeKind.Terms, new() { Date = Day(3, 1), Payments = [new() { Date = Day(6, 1), Amount = 1 }] }), "FinanceLedger.LeaseExemption");
        await ChangeLease(id, office, FinanceLeaseChangeKind.End, new() { Date = Day(3, 1) });
        Assert.Equal(FinanceLeaseStatus.Ended, (await ReadLease(id, office)).Status);
        var shown = Good(await Reports(r => r.Disclosure(id, Day(1, 1), End, Books.Maker)));
        Assert.Equal((300m, 40m, 340m, 0m), (shown.ShortTermRent, shown.LowValueRent, shown.CashPaid, shown.Liability));
        await Agrees(id);
    }

    protected async Task The_accounts_behind_the_register_keep_their_use_and_readiness_shows_late_months()
    {
        var id = await Company("trading", Books.Dollar);
        async Task<FinanceCheckState> Check(DateOnly today) => Good(await Books.Begin(s => s.Readiness(id, today, Books.Maker))).Checks.Single(item => item.Code == FinanceCheckCode.AssetMonths).State;
        Assert.Equal(FinanceCheckState.Ready, await Check(Day(5, 1)));
        await Buy(id, Machine(await Class(id), Day(3, 1), 120));
        Assert.Equal((FinanceCheckState.Ready, FinanceCheckState.Attention), (await Check(Day(3, 31)), await Check(Day(4, 1))));
        var cost = Good(await Books.Setup(s => s.Accounts(id, Books.Maker))).Single(item => item.Role == Role.AssetCost);
        Refused(await Books.Setup(s => s.SetAccountRole(id, cost.Id, new() { Role = null, Version = cost.Version }, Books.Maker)), "FinanceLedger.Role");
        // The facts of assets never post on their own, because nothing would explain them.
        await Fact(f => f.Record(new() { CompanyId = id, Type = FinanceEventType.AssetAcquired, SourceKey = "X", EffectKey = "X", Reference = "X", Description = "X", Date = Day(3, 1), CreatedById = Books.Maker, Amounts = [new() { Name = "asset", Amount = 1, CurrencyId = Books.Dollar }, new() { Name = "paid", Amount = 1, CurrencyId = Books.Dollar }] }));
        await PostAll();
        Assert.Contains("from their own pages", (await Read(id, "X")).WaitReason);
    }

    /// <summary>For each task: refused without its key, let through with that key alone, and closed to people outside the company.</summary>
    protected async Task Every_asset_and_lease_step_needs_its_own_key_and_membership()
    {
        var id = await Company("trading", Books.Dollar); var none = Guid.NewGuid();
        FinanceAssetChangeRequest change = new() { RequestId = none, Date = Day(1, 1), Reason = "X" }; FinanceLeaseChangeRequest lease = new() { RequestId = none, Date = Day(1, 1), Reason = "X" }; FinanceDecisionRequest why = new() { Reason = "X" }; FinanceAssetRunRequest run = new() { RequestId = none, Month = Day(1, 1) };
        var steps = new Dictionary<string, Func<Guid, Task<Result<Guid>>>>
        {
            [PermissionKeys.CanCreateFinanceAsset] = who => Changes(c => c.Create(id, new(), who)), [PermissionKeys.CanTakeOnFinanceAsset] = who => Changes(c => c.Create(id, new() { TakeOn = true }, who)),
            [PermissionKeys.CanEditFinanceAssetDetails] = who => Assets(a => a.Edit(id, none, new(), who)), [PermissionKeys.CanApproveFinanceAssetChange] = who => Changes(c => c.Approve(id, none, who)), [PermissionKeys.CanRejectFinanceAssetChange] = who => Changes(c => c.Reject(id, none, why, who)),
            [PermissionKeys.CanCreateFinanceAssetClass] = who => Assets(a => a.CreateClass(id, new(), who)), [PermissionKeys.CanEditFinanceAssetClass] = who => Assets(a => a.EditClass(id, none, new(), who)),
            [PermissionKeys.CanChangeFinanceAssetClassRules] = who => Rules(r => r.Ask(id, none, new(), Day(1, 1), who)), [PermissionKeys.CanChangeFinanceLeaseRules] = who => Rules(r => r.Ask(id, null, new(), Day(1, 1), who)),
            [PermissionKeys.CanApproveFinanceAssetClassRules] = who => Decide(id, false, none, actor: who), [PermissionKeys.CanApproveFinanceLeaseRules] = who => Decide(id, true, none, actor: who),
            [PermissionKeys.CanRejectFinanceAssetClassRules] = who => Rules(r => r.Decide(id, false, none, FinanceDecision.Rejected, why, Day(1, 1), who)), [PermissionKeys.CanRejectFinanceLeaseRules] = who => Rules(r => r.Decide(id, true, none, FinanceDecision.Rejected, why, Day(1, 1), who)),
            [PermissionKeys.CanPrepareFinanceDepreciation] = who => Runs(r => r.Prepare(id, FinanceAssetRunKind.Depreciation, run, who)), [PermissionKeys.CanApproveFinanceDepreciation] = who => Runs(r => r.Approve(id, FinanceAssetRunKind.Depreciation, none, who)), [PermissionKeys.CanRejectFinanceDepreciation] = who => Runs(r => r.Reject(id, FinanceAssetRunKind.Depreciation, none, why, who)),
            [PermissionKeys.CanPrepareFinanceLeaseInterest] = who => Runs(r => r.Prepare(id, FinanceAssetRunKind.LeaseInterest, run, who)), [PermissionKeys.CanApproveFinanceLeaseInterest] = who => Runs(r => r.Approve(id, FinanceAssetRunKind.LeaseInterest, none, who)), [PermissionKeys.CanRejectFinanceLeaseInterest] = who => Runs(r => r.Reject(id, FinanceAssetRunKind.LeaseInterest, none, why, who)),
            [PermissionKeys.CanAddFinanceAssetTaxOpening] = who => Tax(t => t.AddOpening(id, new(), who)), [PermissionKeys.CanRemoveFinanceAssetTaxOpening] = who => Tax(t => t.RemoveOpening(id, none, who)), [PermissionKeys.CanPrepareFinanceAssetTaxYear] = who => Tax(t => t.Prepare(id, 2026, who)),
            [PermissionKeys.CanApproveFinanceAssetTaxYear] = who => Tax(t => t.Decide(id, none, FinanceDecision.Approved, null, who)), [PermissionKeys.CanRejectFinanceAssetTaxYear] = who => Tax(t => t.Decide(id, none, FinanceDecision.Rejected, why, who)),
            [PermissionKeys.CanStartFinanceAssetCount] = who => Counts(c => c.Start(id, new(), who)), [PermissionKeys.CanCountFinanceAssets] = who => Counts(c => c.Write(id, none, new(), who)), [PermissionKeys.CanApproveFinanceAssetCount] = who => Counts(c => c.Approve(id, none, who)),
            [PermissionKeys.CanCreateFinanceLease] = who => Leases(l => l.Create(id, new(), who)), [PermissionKeys.CanApproveFinanceLease] = who => Leases(l => l.Approve(id, none, who)), [PermissionKeys.CanRejectFinanceLease] = who => Leases(l => l.Reject(id, none, why, who)),
            [PermissionKeys.CanRecordFinanceLeasePayment] = who => Leases(l => l.Ask(id, none, FinanceLeaseChangeKind.Payment, lease, who)), [PermissionKeys.CanChangeFinanceLease] = who => Leases(l => l.Ask(id, none, FinanceLeaseChangeKind.Terms, lease, who)), [PermissionKeys.CanEndFinanceLease] = who => Leases(l => l.Ask(id, none, FinanceLeaseChangeKind.End, lease, who)),
            [PermissionKeys.CanApproveFinanceLeaseChange] = who => Leases(l => l.ApproveChange(id, none, who)), [PermissionKeys.CanRejectFinanceLeaseChange] = who => Leases(l => l.RejectChange(id, none, why, who)),
        };
        foreach (var kind in Enum.GetValues<FinanceAssetChangeKind>().Where(kind => kind > FinanceAssetChangeKind.TakeOn)) steps[FinanceAssetChanges.Key(kind)] = who => Changes(c => c.Ask(id, none, kind, change, who));
        Assert.Equal(Keys.Where(key => !key.StartsWith("CanView") && new[] { "FinanceAsset", "FinanceDepreciation", "FinanceLease" }.Any(key.Contains)).Order(), steps.Keys.Order());
        var outsider = await Books.Person(Keys);
        foreach (var (key, step) in steps)
        {
            var (without, only) = (await Books.Person(Keys.Where(other => other != key).ToArray()), await Books.Person(key));
            Good(await Books.Setup(s => s.SetMembers(id, new() { UserIds = [Books.Maker, Books.Checker, without, only] }, Books.Maker)));
            Assert.Equal((key, "FinanceLedger.Permission"), (key, (await step(without)).Errors[0].Code));
            Assert.Equal((key, "FinanceLedger.Company"), (key, (await step(outsider)).Errors[0].Code));
            Assert.NotEqual((key, "FinanceLedger.Permission"), (key, (await step(only)).Errors[0].Code));
        }
        Refused(await Assets(a => a.List(id, null, null, null, null, null, 1, 20, outsider)), "FinanceLedger.Company"); Refused(await Leases(l => l.List(id, null, null, 1, 20, outsider)), "FinanceLedger.Company");
        Refused(await Rules(r => r.Leases(id, Day(1, 1), outsider)), "FinanceLedger.Company"); Refused(await Rules(r => r.History(id, null, 1, 20, outsider)), "FinanceLedger.Company");
        Refused(await Reports(r => r.Proof(id, End, outsider)), "FinanceLedger.Company"); Refused(await Tax(t => t.Book(id, 2026, outsider)), "FinanceLedger.Company");
        Refused(await Runs(r => r.Runs(id, FinanceAssetRunKind.Depreciation, outsider)), "FinanceLedger.Company"); Refused(await Counts(c => c.List(id, 1, 20, outsider)), "FinanceLedger.Company");
        // Another company cannot be reached with an address of this one.
        var asset = await Buy(id, Machine(await Class(id), Day(1, 1), 100)); var second = await Company("trading", Books.Dollar);
        Refused(await Assets(a => a.Asset(second, asset, Books.Maker)), "FinanceLedger.Asset"); Refused(await Ask(second, asset, FinanceAssetChangeKind.Dispose, Day(1, 2)), "FinanceLedger.Asset");
    }
}

public class FinanceAssetTests : FinanceAssetCases, IAsyncLifetime
{
    private readonly DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
    public Task InitializeAsync() { Books = new(options); return Books.Start(); }
    public Task DisposeAsync() => Task.CompletedTask;

    [Fact] public Task Bought() => A_bought_machine_costs_what_the_standard_allows_and_is_charged_month_by_month();
    [Fact] public Task Parts() => Parts_and_other_methods_share_the_cost_without_a_cent_lost();
    [Fact] public Task Values() => Value_changes_split_between_profit_and_the_reserve_and_a_sale_closes_everything();
    [Fact] public Task Reversals() => Reversed_months_and_purchases_can_be_done_again();
    [Fact] public Task Older_assets() => Older_assets_come_in_with_what_is_left_and_projects_keep_their_entry();
    [Fact] public Task Counted() => A_count_needs_every_asset_and_someone_who_did_not_count();
    [Fact] public Task Tax_book() => The_tax_book_gives_the_allowance_of_the_example_and_keeps_an_approved_year();
    [Fact] public Task Lease_example() => The_lease_example_is_posted_to_the_cent();
    [Fact] public Task Class_rules() => Rules_of_a_class_count_from_a_day_and_change_nothing_that_exists();
    [Fact] public Task Smallest_asset() => A_purchase_below_the_amount_of_the_company_is_no_asset();
    [Fact] public Task Lease_limits() => The_company_decides_which_leases_stay_off_the_balance_sheet();
    [Fact] public Task Lease_changes() => A_lease_in_another_currency_follows_its_schedule_through_every_change();
    [Fact] public Task Rent() => Short_and_low_value_leases_are_rent_and_nothing_else();
    [Fact] public Task Accounts() => The_accounts_behind_the_register_keep_their_use_and_readiness_shows_late_months();
    [Fact] public Task Keys_and_membership() => Every_asset_and_lease_step_needs_its_own_key_and_membership();
}

/// <summary>The same rules on real PostgreSQL, and those only a real database can show.</summary>
public class FinanceAssetPostgresTests(FinanceLedgerDatabase database) : FinanceAssetCases, IClassFixture<FinanceLedgerDatabase>
{
    private async Task Run(Func<Task> rule) { Books = new(database.Options); await Books.Start(); await rule(); }

    [FinanceLedgerPostgresFact] public Task Bought() => Run(A_bought_machine_costs_what_the_standard_allows_and_is_charged_month_by_month);
    [FinanceLedgerPostgresFact] public Task Parts() => Run(Parts_and_other_methods_share_the_cost_without_a_cent_lost);
    [FinanceLedgerPostgresFact] public Task Values() => Run(Value_changes_split_between_profit_and_the_reserve_and_a_sale_closes_everything);
    [FinanceLedgerPostgresFact] public Task Reversals() => Run(Reversed_months_and_purchases_can_be_done_again);
    [FinanceLedgerPostgresFact] public Task Older_assets() => Run(Older_assets_come_in_with_what_is_left_and_projects_keep_their_entry);
    [FinanceLedgerPostgresFact] public Task Counted() => Run(A_count_needs_every_asset_and_someone_who_did_not_count);
    [FinanceLedgerPostgresFact] public Task Tax_book() => Run(The_tax_book_gives_the_allowance_of_the_example_and_keeps_an_approved_year);
    [FinanceLedgerPostgresFact] public Task Lease_example() => Run(The_lease_example_is_posted_to_the_cent);
    [FinanceLedgerPostgresFact] public Task Class_rules() => Run(Rules_of_a_class_count_from_a_day_and_change_nothing_that_exists);
    [FinanceLedgerPostgresFact] public Task Smallest_asset() => Run(A_purchase_below_the_amount_of_the_company_is_no_asset);
    [FinanceLedgerPostgresFact] public Task Lease_limits() => Run(The_company_decides_which_leases_stay_off_the_balance_sheet);
    [FinanceLedgerPostgresFact] public Task Lease_changes() => Run(A_lease_in_another_currency_follows_its_schedule_through_every_change);
    [FinanceLedgerPostgresFact] public Task Rent() => Run(Short_and_low_value_leases_are_rent_and_nothing_else);
    [FinanceLedgerPostgresFact] public Task Accounts() => Run(The_accounts_behind_the_register_keep_their_use_and_readiness_shows_late_months);
    [FinanceLedgerPostgresFact] public Task Keys_and_membership() => Run(Every_asset_and_lease_step_needs_its_own_key_and_membership);

    [FinanceLedgerPostgresFact]
    public Task Ten_people_at_once_charge_a_month_once() => Run(async () =>
    {
        var id = await Company("trading", Books.Dollar); await Buy(id, Machine(await Class(id), Day(1, 1), 1_200));
        var made = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => Runs(r => r.Prepare(id, FinanceAssetRunKind.Depreciation, new() { RequestId = Guid.NewGuid(), Month = Day(1, 1) }, Books.Maker))));
        var run = Assert.Single(made, item => item.IsSuccess).Value;
        var approved = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => Runs(r => r.Approve(id, FinanceAssetRunKind.Depreciation, run, Books.Checker))));
        Assert.Single(approved, item => item.IsSuccess);
        Assert.Equal(-10, (await Now(id))["Accumulated depreciation"]);
        // Even straight in the database a second live run of the month is refused.
        await using var db = database.Open();
        Assert.Equal("23505", (await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync($"""
            INSERT INTO "FinanceAssetRuns" ("Id", "CompanyId", "RequestId", "Kind", "Month", "Lines", "Status", "CreatedAt", "CreatedById") VALUES (gen_random_uuid(), '{id}', gen_random_uuid(), 0, '2026-01-01', '[]', 0, now(), '{Books.Maker}')
            """))).SqlState);
        // One sale out of ten goes through as well.
        var asset = Good(await Assets(a => a.List(id, null, null, null, null, null, 1, 20, Books.Maker))).Data[0].Id;
        Assert.Single(await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => Ask(id, asset, FinanceAssetChangeKind.Dispose, Day(2, 1)))), item => item.IsSuccess);
        await Agrees(id);
    });

    [FinanceLedgerPostgresFact]
    public Task Direct_sql_cannot_part_the_register_from_the_ledger() => Run(async () =>
    {
        var id = await Company("trading", Books.Dollar); var type = await Class(id); var asset = await Buy(id, Machine(type, Day(1, 1), 1_200)); await Depreciate(id, 1, 1);
        var lease = await Lease(id, await Contract(id, new(2027, 12, 31), 0.1m, Books.Dollar, (new(2027, 12, 31), 1_000)));
        var waiting = Good(await Ask(id, asset, FinanceAssetChangeKind.Dispose, Day(2, 1)));
        await using var db = database.Open();
        async Task Stopped(string sql)
        {
            await using var transaction = await db.Database.BeginTransactionAsync();
            // Rules that look at the whole entry are read at the end of the transaction.
            var error = await Assert.ThrowsAsync<PostgresException>(async () => { await db.Database.ExecuteSqlRawAsync(sql); await db.Database.ExecuteSqlRawAsync("SET CONSTRAINTS ALL IMMEDIATE"); });
            Assert.True(error.SqlState == "FL001", $"{sql}: {error.SqlState} {error.MessageText}");
        }
        foreach (var table in new[] { "FinanceAssetMoves", "FinanceLeaseMoves", "FinanceAssetTerms", "FinanceLeaseTerms" }) await Stopped($"""UPDATE "{table}" SET "CompanyId" = "CompanyId" WHERE "CompanyId" = '{id}'""");
        foreach (var table in new[] { "FinanceAssets", "FinanceAssetMoves", "FinanceAssetChanges", "FinanceAssetRuns", "FinanceLeases", "FinanceLeaseMoves", "FinanceAssetTerms", "FinanceLeaseTerms" }) await Stopped($"""DELETE FROM "{table}" WHERE "CompanyId" = '{id}'""");
        await Stopped("""TRUNCATE "FinanceAssetMoves" """);
        await Stopped($"""UPDATE "FinanceAssetChanges" SET "Status" = 1, "DecidedById" = "CreatedById" WHERE "Id" = '{waiting}'""");
        await Stopped($"""UPDATE "FinanceAssetChanges" SET "Details" = jsonb_build_object('proceeds', 5) WHERE "Id" = '{waiting}'""");
        await Stopped($"""UPDATE "FinanceAssetRules" SET "Values" = jsonb_build_object('lifeMonths', 5) WHERE "CompanyId" = '{id}'""");
        await Stopped($"""UPDATE "FinanceAssetRules" SET "FromDate" = '2019-01-01' WHERE "CompanyId" = '{id}'""");
        await Stopped($"""DELETE FROM "FinanceAssetRules" WHERE "CompanyId" = '{id}'""");
        await Stopped($"""UPDATE "FinanceAssetRuns" SET "Status" = 3 WHERE "CompanyId" = '{id}'""");
        await Stopped($"""UPDATE "FinanceLeases" SET "StartCosts" = 5 WHERE "Id" = '{lease}'""");
        await Stopped($"""UPDATE "FinanceAssets" SET "Kind" = 1 WHERE "Id" = '{asset}'""");
        await Stopped($"""UPDATE "FinanceAccounts" SET "Role" = NULL WHERE "CompanyId" = '{id}' AND "Role" = 55""");
        var entry = await db.FinanceAssetMoves.Where(item => item.AssetId == asset).Select(item => item.EntryId).FirstAsync();
        var other = await db.FinanceLeaseMoves.Where(item => item.LeaseId == lease).Select(item => item.EntryId).FirstAsync();
        await Stopped($"""INSERT INTO "FinanceAssetMoves" ("Id", "CompanyId", "EntryId", "AssetId", "Kind", "Cost", "Depreciation", "Reserve", "Result", "Proceeds", "Units") VALUES (gen_random_uuid(), '{id}', '{other}', '{asset}', 0, 5, 0, 0, 0, 0, 0)""");
        await Stopped($"""INSERT INTO "FinanceLeaseMoves" ("Id", "CompanyId", "EntryId", "LeaseId", "Amount", "Value", "PaidAmount", "Interest", "Exchange", "Paid", "Rent", "Result") VALUES (gen_random_uuid(), '{id}', '{entry}', '{lease}', 5, 5, 0, 0, 0, 0, 0, 0)""");
        var second = await Company("trading", Books.Dollar);
        await Stopped($"""SELECT set_config('oryx.finance_reset', '{second}', true); DELETE FROM "FinanceAssetMoves" WHERE "CompanyId" = '{id}'""");
    });

    [FinanceLedgerPostgresFact]
    public Task A_reset_empties_the_register_too_and_everything_can_be_done_again() => Run(async () =>
    {
        var id = await Company("trading", Books.Dollar); var type = await Class(id, tax: "2");
        async Task Story()
        {
            var request = Machine(type, Day(1, 1), 1_200); request.Parts = [new() { Name = "Motor", Amount = 200, Plan = TenYears }];
            var asset = await Buy(id, request); await Depreciate(id, 1, 1);
            var contract = await Contract(id, new(2027, 12, 31), 0.1m, Books.Dollar, (new(2027, 12, 31), 1_000));
            var lease = await Lease(id, contract); await Run(id, FinanceAssetRunKind.LeaseInterest, 1); await Pay(id, lease, Day(2, 5), 100);
            contract.RequestId = Guid.NewGuid();
            Good(await Leases(async l => await l.Reject(id, (await l.Create(id, contract, Books.Maker)).Value, new() { Reason = "Twice" }, Books.Checker)));
            var count = Good(await Counts(c => c.Start(id, new() { Name = "Count", Date = Day(1, 31) }, Books.Maker)));
            Good(await Counts(c => c.Write(id, count, new() { AssetId = asset, Found = FinanceAssetFound.Missing, Note = "Gone" }, Books.Maker)));
        }
        await Story();
        var before = await Now(id);
        Good(await Practice(p => p.Reset(id, Books.Maker)));
        Assert.Empty(await Now(id));
        await using (var db = database.Open()) Assert.Equal((0, 0, 0, 1), (await db.FinanceAssets.CountAsync(item => item.CompanyId == id), await db.FinanceLeases.CountAsync(item => item.CompanyId == id), await db.FinanceAssetTaxItems.CountAsync(item => item.CompanyId == id), await db.FinanceAssetClasses.CountAsync(item => item.CompanyId == id && item.Kind == FinanceAssetKind.Tangible)));
        await Story();
        Assert.Equal(before.OrderBy(item => item.Key), (await Now(id)).OrderBy(item => item.Key));
    });
}
