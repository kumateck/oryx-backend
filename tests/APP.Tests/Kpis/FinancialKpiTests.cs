using APP.Services.FinanceLedger;
using APP.Services.Kpis;
using APP.Tests.FinanceLedger;
using DOMAIN.Entities.FinanceLedger;
using DOMAIN.Entities.Reports.Kpis;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SHARED;
using Xunit;
using static APP.Tests.FinanceLedger.FinanceLedgerFixture;

namespace APP.Tests.Kpis;

public abstract class FinancialKpiRules
{
    private protected FinanceLedgerFixture Books;
    private static readonly KpiQuery Quarter = new() { Year = 2026, Month = 3, Months = 3 };

    private static FinanceEvents Facts(ApplicationDbContext db) => new(db, new FinanceLedgerService(db), Options.Create(new FinanceLedgerOptions { Enabled = true }), NullLogger<FinanceEvents>.Instance);

    private async Task<Result<KpiReportDto>> Ask(Guid company, KpiQuery query, Guid? person = null)
    {
        await using var db = Books.Open();
        return await new FinancialKpis(db, new FinanceOpenItems(db, Facts(db))).Get(company, query, person ?? Books.Maker);
    }

    private static Dictionary<string, KpiDto> ByCode(KpiReportDto report) => report.Groups.SelectMany(group => group.Kpis).ToDictionary(item => item.Code);

    /// <summary>A quarter worked out by hand: sales 900, cost of sales 400, expenses 150 with 50 depreciation, interest 20.</summary>
    protected async Task Every_ratio_equals_the_one_worked_out_by_hand()
    {
        foreach (var (name, type) in new[] { ("Bank", FinanceAccountType.Asset), ("Stock", FinanceAccountType.Asset), ("Debtors", FinanceAccountType.Asset), ("Plant", FinanceAccountType.Asset), ("Creditors", FinanceAccountType.Liability),
            ("Loan", FinanceAccountType.Liability), ("Capital", FinanceAccountType.Equity), ("Sales", FinanceAccountType.Income), ("Cost", FinanceAccountType.Expense), ("Running", FinanceAccountType.Expense), ("Wear", FinanceAccountType.Expense), ("Interest", FinanceAccountType.Expense) })
            await Books.Account(name, type);
        var (january, february) = (new DateOnly(2026, 1, 10), new DateOnly(2026, 2, 10));
        await Books.Post(january, Books.Dr("Bank", 1000), Books.Cr("Capital", 1000));
        await Books.Post(january, Books.Dr("Stock", 600), Books.Cr("Creditors", 600));
        await Books.Post(february, Books.Dr("Bank", 500), Books.Cr("Loan", 500));
        await Books.Post(february, Books.Dr("Debtors", 900), Books.Cr("Sales", 900));
        await Books.Post(february, Books.Dr("Cost", 400), Books.Cr("Stock", 400));
        await Books.Post(february, Books.Dr("Running", 100), Books.Cr("Bank", 100));
        await Books.Post(february, Books.Dr("Wear", 50), Books.Cr("Plant", 50));
        await Books.Post(february, Books.Dr("Interest", 20), Books.Cr("Bank", 20));
        await using (var db = Books.Open())
        {
            // The uses are given afterwards, so that these plain entries need no names of customers.
            void Set(string name, FinanceStatementGroup group, Action<FinanceAccount> more = null) { var account = db.FinanceAccounts.Single(item => item.Id == Books.Accounts[name]); account.Group = group; more?.Invoke(account); }
            Set("Bank", FinanceStatementGroup.CurrentAssets, item => item.Role = FinanceAccountRole.Bank);
            Set("Stock", FinanceStatementGroup.CurrentAssets, item => item.Stock = FinanceAccountRole.FinishedStock);
            Set("Debtors", FinanceStatementGroup.CurrentAssets, item => item.Control = FinanceAccountRole.Customers);
            Set("Plant", FinanceStatementGroup.NonCurrentAssets);
            Set("Creditors", FinanceStatementGroup.CurrentLiabilities, item => item.Control = FinanceAccountRole.Suppliers);
            Set("Loan", FinanceStatementGroup.NonCurrentLiabilities, item => item.Funding = FinanceAccountRole.LoansAfterYear);
            Set("Capital", FinanceStatementGroup.Equity);
            Set("Sales", FinanceStatementGroup.Revenue);
            Set("Cost", FinanceStatementGroup.CostOfSales);
            Set("Running", FinanceStatementGroup.OperatingExpenses);
            Set("Wear", FinanceStatementGroup.OperatingExpenses, item => item.Role = FinanceAccountRole.DepreciationExpense);
            Set("Interest", FinanceStatementGroup.Financing);
            await db.SaveChangesAsync();
        }

        var report = Good(await Ask(Books.Company, Quarter));
        var kpis = ByCode(report);
        foreach (var (code, value) in new (string, decimal)[]
        {
            ("Revenue", 900), ("GrossMargin", 55.6m), ("OperatingMargin", 38.9m), ("EbitdaMargin", 44.4m), ("NetMargin", 36.7m), ("OperatingCostRatio", 16.7m), ("ReturnOnAssets", 110.2m), ("ReturnOnEquity", 201.3m),
            ("CurrentRatio", 4.13m), ("QuickRatio", 3.8m), ("CashRatio", 2.3m), ("WorkingCapital", 1880), ("DaysSales", 45), ("DaysInventory", 22.5m), ("DaysPayables", 67.5m), ("CashCycle", 0), ("AssetTurnover", 3m),
            ("DebtToEquity", 0.38m), ("NetDebtToEbitda", -0.54m), ("InterestCover", 17.5m),
        }) Assert.True(kpis[code].Value == value, $"{code} is {kpis[code].Value}, not {value}");
        Assert.Equal((500m, 900m), (kpis["GrossMargin"].Top, kpis["GrossMargin"].Bottom));
        // Nothing was sold before, so there is no growth and no earlier margin. Neither is shown as zero.
        Assert.Null(kpis["RevenueGrowth"].Value); Assert.NotNull(kpis["RevenueGrowth"].Missing);
        Assert.Null(kpis["GrossMargin"].Previous);
        Assert.Null(kpis["QualityLosses"].Value);
        Assert.Contains(report.Warnings, item => item.Contains("not closed"));
        Assert.DoesNotContain(report.Warnings, item => item.Contains("no place"));
    }

    protected async Task The_sample_story_agrees_with_its_statements()
    {
        var first = new DateOnly(2026, 1, 1);
        var company = Good(await Books.Setup(setup => setup.CreateCompany(new() { LegalName = "Practice " + Guid.NewGuid().ToString("N")[..8], LedgerCurrencyId = Books.Dollar, YearStart = first, CountryPack = "ghana", IndustryPack = "pharmaceutical" }, Books.Maker)));
        await using var db = Books.Open();
        var facts = Facts(db);
        Good(await new FinancePractice(db, facts).LoadSample(company, new() { OtherCurrencyId = Books.Cedi }, Books.Maker));
        for (var i = 0; i < 200 && await facts.PostNext(DateTime.UtcNow.AddSeconds(5)); i++) { }

        var report = Good(await Ask(company, Quarter));
        var kpis = ByCode(report);
        var end = new DateOnly(2026, 3, 31);
        await using var fresh = Books.Open();
        var profit = Good(await new FinanceStatements(fresh).ProfitAndLoss(company, first, end, null, null, Books.Maker)).Rows;
        var sheet = Good(await new FinanceStatements(fresh).BalanceSheet(company, end, null, Books.Maker)).Rows;
        decimal Row(List<FinanceStatementRowDto> rows, string label) => rows.Single(item => item.Label == label).Amount!.Value;
        Assert.NotEqual(0, kpis["Revenue"].Value);
        Assert.Equal(Row(profit, "Total revenue"), kpis["Revenue"].Value);
        Assert.Equal(Row(profit, "Gross profit"), kpis["GrossMargin"].Top);
        Assert.Equal(Row(profit, "Operating profit"), kpis["OperatingMargin"].Top);
        Assert.Equal(Row(profit, "Profit for the period"), kpis["NetMargin"].Top);
        Assert.Equal(Row(sheet, "Total current assets"), kpis["CurrentRatio"].Top);
        Assert.Equal(Row(sheet, "Total equity"), kpis["DebtToEquity"].Bottom);
        Assert.Contains(report.Warnings, item => item.Contains("practice company"));
    }

    protected async Task Only_a_member_sees_a_company_and_wrong_periods_are_refused()
    {
        Assert.Equal(FinanceLedgerWork.NoCompany.Code, (await Ask(Books.Company, Quarter, Guid.NewGuid())).Error.Code);
        foreach (var wrong in new KpiQuery[] { new() { Year = 2026, Month = 13 }, new() { Year = 2026, Month = 1, Months = 5 }, new() { Year = 2099, Month = 1 }, new() { Year = 2026, Month = 1, Comparison = (KpiComparison)9 } })
            Assert.True((await Ask(Books.Company, wrong)).IsFailure);
        // A company without entries has no figures, and says why.
        Assert.All(ByCode(Good(await Ask(Books.Company, Quarter))).Values, item => { Assert.Null(item.Value); Assert.NotNull(item.Missing); });
    }
}

public class FinancialKpiTests : FinancialKpiRules, IAsyncLifetime
{
    public Task InitializeAsync() { Books = new(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options); return Books.Start(); }
    public Task DisposeAsync() => Task.CompletedTask;

    [Fact] public Task By_hand() => Every_ratio_equals_the_one_worked_out_by_hand();
    [Fact] public Task Sample() => The_sample_story_agrees_with_its_statements();
    [Fact] public Task Refusals() => Only_a_member_sees_a_company_and_wrong_periods_are_refused();

    [Fact]
    public void Periods_are_whole_months_and_compare_with_as_many_months()
    {
        var (now, then) = KpiPeriod.Read(new() { Year = 2026, Month = 3, Months = 3 }).Value;
        Assert.Equal((new DateOnly(2026, 1, 1), new DateOnly(2026, 3, 31), new DateOnly(2025, 10, 1), new DateOnly(2025, 12, 31)), (now.From, now.To, then.From, then.To));
        (_, then) = KpiPeriod.Read(new() { Year = 2026, Month = 3, Months = 3, Comparison = KpiComparison.YearBefore }).Value;
        Assert.Equal((new DateOnly(2025, 1, 1), new DateOnly(2025, 3, 31)), (then.From, then.To));
        Assert.Equal(2.5m, KpiFigure.Median([4, 1, 2, 3])); Assert.Equal(2m, KpiFigure.Median([3, 1, 2])); Assert.Null(KpiFigure.Median([]));
        Assert.Null(KpiFigure.Share(0, 0).Value);
    }
}

public class FinancialKpiPostgresTests(FinanceLedgerDatabase database) : FinancialKpiRules, IClassFixture<FinanceLedgerDatabase>
{
    private async Task Run(Func<Task> rule) { Books = new(database.Options); await Books.Start(); await rule(); }

    [FinanceLedgerPostgresFact] public Task Sample() => Run(The_sample_story_agrees_with_its_statements);
    [FinanceLedgerPostgresFact] public Task Refusals() => Run(Only_a_member_sees_a_company_and_wrong_periods_are_refused);
}
