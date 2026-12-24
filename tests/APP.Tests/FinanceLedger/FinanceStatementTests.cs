using System.Reflection;
using API.Controllers;
using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SHARED;
using Xunit;
using static APP.Tests.FinanceLedger.FinanceLedgerFixture;

namespace APP.Tests.FinanceLedger;

public class FinanceStatementGroupTests
{
    [Fact]
    public void Every_place_belongs_to_a_type_and_every_newest_pack_places_its_accounts()
    {
        Assert.Equal(Enum.GetValues<FinanceAccountType>(), FinanceStatementGroups.Of.Keys.Order());
        Assert.Equal(Enum.GetValues<FinanceStatementGroup>(), FinanceStatementGroups.Of.Values.SelectMany(groups => groups).Distinct().Order());
        Assert.False(FinanceStatementGroups.Fits(FinanceAccountType.Expense, FinanceStatementGroup.Revenue));
        foreach (var pack in FinancePacks.LatestOfEach)
            Assert.All(pack.Accounts, item => Assert.True(item.Group is { } group && FinanceStatementGroups.Fits(item.Type, group), $"{pack.Key} {item.Number}"));
    }

    [Theory]
    [InlineData(nameof(FinanceStatementsController.GetFinanceProfitAndLoss), PermissionKeys.CanViewFinanceStatements)]
    [InlineData(nameof(FinanceStatementsController.GetFinanceBalanceSheet), PermissionKeys.CanViewFinanceStatements)]
    [InlineData(nameof(FinanceStatementsController.ExportFinanceStatement), PermissionKeys.CanExportFinanceStatements)]
    [InlineData(nameof(FinanceStatementsController.GetFinanceAccountMovements), PermissionKeys.CanViewFinanceEntries)]
    public void Each_address_asks_for_its_own_key(string action, string key)
    {
        var method = typeof(FinanceStatementsController).GetMethod(action)!;
        Assert.Equal(key, method.GetCustomAttribute<AuthorizeAttribute>()!.Policy);
        Assert.Null(method.GetCustomAttribute<AllowAnonymousAttribute>());
    }
}

public abstract class FinanceStatementRules
{
    private protected FinanceLedgerFixture Books;
    private static readonly DateOnly First = new(2026, 1, 1), January = new(2026, 1, 31), February = new(2026, 2, 1), End = new(2026, 2, 28);

    private static void Refused<T>(Result<T> result, string code) { Assert.True(result.IsFailure, "It was accepted."); Assert.Equal(code, result.Errors[0].Code); }

    private async Task<T> Ask<T>(Func<FinanceStatements, Task<T>> work) { await using var db = Books.Open(); return await work(new(db)); }

    private async Task<Guid> Sample()
    {
        var id = Good(await Books.Setup(s => s.CreateCompany(new() { LegalName = "Practice " + Guid.NewGuid().ToString("N")[..8], LedgerCurrencyId = Books.Dollar, YearStart = First, CountryPack = "ghana", IndustryPack = "pharmaceutical" }, Books.Maker)));
        await using var db = Books.Open();
        var facts = new FinanceEvents(db, new FinanceLedgerService(db), Options.Create(new FinanceLedgerOptions { Enabled = true }), NullLogger<FinanceEvents>.Instance);
        Good(await new FinancePractice(db, facts).LoadSample(id, new() { OtherCurrencyId = Books.Cedi }, Books.Maker));
        for (var i = 0; i < 200 && await facts.PostNext(DateTime.UtcNow.AddSeconds(5)); i++) { }
        return id;
    }

    private static List<(FinanceStatementRowKind, string, decimal?, decimal?)> Rows(FinanceStatementDto statement) => statement.Rows.Select(row => (row.Kind, row.Label, row.Amount, row.Comparison)).ToList();

    private static decimal? Amount(FinanceStatementDto statement, string label) => statement.Rows.Single(row => row.Label == label && row.Kind != FinanceStatementRowKind.Heading).Amount;

    private const FinanceStatementRowKind Heading = FinanceStatementRowKind.Heading, Account = FinanceStatementRowKind.Account, Total = FinanceStatementRowKind.Total, Result = FinanceStatementRowKind.Calculated;

    protected async Task The_sample_pharmaceutical_story_gives_the_exact_statements()
    {
        var id = await Sample();
        var profit = Good(await Ask(s => s.ProfitAndLoss(id, First, End, null, null, Books.Maker)));
        Assert.Equal(
        [
            (Heading, "Revenue", null, null), (Account, "Sales", 9_000, null), (Total, "Total revenue", 9_000, null),
            (Heading, "Cost of sales", null, null), (Account, "Cost of sales", -4_260, null), (Account, "Rejected and lost goods", -355, null), (Account, "Overhead not shared to batches", -50, null),
            (Total, "Total cost of sales", -4_665, null), (Result, "Gross profit", 4_335, null),
            (Heading, "Other operating income", null, null), (Account, "Exchange gains and losses", 36, null), (Total, "Total other operating income", 36, null),
            (Result, "Operating profit", 4_371, null), (Result, "Profit before financing and income tax", 4_371, null), (Result, "Profit before income tax", 4_371, null), (Result, "Profit for the period", 4_371, null),
        ], Rows(profit));
        Assert.Equal((FinanceStatementKind.ProfitAndLoss, First, End, 0, "$"), (profit.Kind, profit.From!.Value, profit.To, profit.UngroupedAccounts, profit.Currency.Symbol));
        Assert.Equal(["4000", "5000", "5100", "5200", "4100"], profit.Rows.Where(row => row.AccountId is not null).Select(row => row.Number));

        var sheet = Good(await Ask(s => s.BalanceSheet(id, End, null, Books.Maker)));
        Assert.Equal(
        [
            (Heading, "Current assets", null, null), (Account, "Bank", 14_336, null), (Account, "Customers", 4_000, null), (Account, "Raw and packaging materials", 5_040, null), (Account, "Finished goods", 1_775, null),
            (Total, "Total current assets", 25_151, null), (Result, "Total assets", 25_151, null),
            (Heading, "Equity", null, null), (Account, "Owners' capital", 20_000, null), (Account, "Profit for the year to date", 4_371, null), (Total, "Total equity", 24_371, null),
            (Heading, "Current liabilities", null, null), (Account, "Other creditors", 780, null), (Total, "Total current liabilities", 780, null),
            (Result, "Total liabilities", 780, null), (Result, "Total equity and liabilities", 25_151, null),
        ], Rows(sheet));
        Assert.Equal((FinanceStatementKind.BalanceSheet, (DateOnly?)null, End, 0), (sheet.Kind, sheet.From, sheet.To, sheet.UngroupedAccounts));
        var yearRow = sheet.Rows.Single(row => row.Label == "Profit for the year to date");
        Assert.Null(yearRow.AccountId); Assert.Null(yearRow.Number);
    }

    protected async Task A_comparison_stands_beside_every_figure()
    {
        var id = await Sample();
        // February against January: an account that moved in only one of them still has its row, with zero on the other side.
        var profit = Good(await Ask(s => s.ProfitAndLoss(id, February, End, First, January, Books.Maker)));
        Assert.Equal((First, January), (profit.CompareFrom!.Value, profit.CompareTo!.Value));
        Assert.Contains((Account, "Sales", 0, 9_000), Rows(profit));
        Assert.Contains((Account, "Cost of sales", -60, -4_200), Rows(profit));
        Assert.Contains((Account, "Exchange gains and losses", 36, 0), Rows(profit));
        Assert.Contains((Result, "Profit for the period", -29, 4_400), Rows(profit));
        Assert.All(profit.Rows, row => Assert.Equal(row.Kind == Heading, row.Comparison is null));

        var sheet = Good(await Ask(s => s.BalanceSheet(id, End, January, Books.Maker)));
        Assert.Null(sheet.CompareFrom); Assert.Equal(January, sheet.CompareTo);
        Assert.Contains((Account, "Profit for the year to date", 4_371, 4_400), Rows(sheet));
        // Suppliers were paid in February, so the account shows only because of the comparison.
        Assert.Contains((Account, "Suppliers", 0, 10_000), Rows(sheet));
        var (assets, funded) = (sheet.Rows.Single(row => row.Label == "Total assets"), sheet.Rows.Single(row => row.Label == "Total equity and liabilities"));
        Assert.Equal((assets.Amount, assets.Comparison), (funded.Amount, funded.Comparison));
    }

    protected async Task Dates_that_make_no_sense_are_refused()
    {
        var id = Books.Company;
        const string code = "FinanceLedger.StatementDates";
        Refused(await Ask(s => s.ProfitAndLoss(id, End, First, null, null, Books.Maker)), code);
        Refused(await Ask(s => s.ProfitAndLoss(id, First, End, First, null, Books.Maker)), code);
        Refused(await Ask(s => s.ProfitAndLoss(id, First, End, null, First, Books.Maker)), code);
        Refused(await Ask(s => s.ProfitAndLoss(id, First, End, January, First, Books.Maker)), code);
        Refused(await Ask(s => s.Export(id, FinanceStatementKind.ProfitAndLoss, null, End, null, null, Books.Maker)), code);
        Refused(await Ask(s => s.Export(id, (FinanceStatementKind)9, null, End, null, null, Books.Maker)), "FinanceLedger.StatementKind");
        Refused(await Ask(s => s.Movements(id, Guid.NewGuid(), End, First, 1, 20, Books.Maker)), code);
        // An empty company still has its result lines, all at zero.
        var profit = Good(await Ask(s => s.ProfitAndLoss(id, First, First, First, First, Books.Maker)));
        Assert.Equal(5, profit.Rows.Count);
        Assert.All(profit.Rows, row => Assert.Equal((Result, 0m, 0m), (row.Kind, row.Amount, row.Comparison)));
        Assert.Equal(["Total assets", "Total liabilities", "Total equity and liabilities"], Good(await Ask(s => s.BalanceSheet(id, First, null, Books.Maker))).Rows.Select(row => row.Label));
    }

    protected async Task Accounts_without_a_place_are_shown_apart_and_nothing_drops_out()
    {
        await Books.Account("Bank", FinanceAccountType.Asset); await Books.Account("Lender", FinanceAccountType.Liability); await Books.Account("Capital", FinanceAccountType.Equity);
        await Books.Account("Fees", FinanceAccountType.Income); await Books.Account("Rent", FinanceAccountType.Expense);
        await Books.Post(First, Books.Dr("Bank", 100), Books.Cr("Capital", 40), Books.Cr("Lender", 60));
        await Books.Post(First, Books.Dr("Bank", 30), Books.Cr("Fees", 30)); await Books.Post(First, Books.Dr("Rent", 12), Books.Cr("Bank", 12));
        // An older equity account has no stored place, and the wrong place of another cannot hide it.
        await using (var db = Books.Open())
        {
            (await db.FinanceAccounts.SingleAsync(item => item.Id == Books.Accounts["Capital"])).Group = null;
            (await db.FinanceAccounts.SingleAsync(item => item.Id == Books.Accounts["Lender"])).Group = FinanceStatementGroup.Revenue;
            await db.SaveChangesAsync();
        }
        var profit = Good(await Ask(s => s.ProfitAndLoss(Books.Company, First, End, null, null, Books.Maker)));
        Assert.Equal(
        [
            (Result, "Gross profit", 0, null), (Heading, "Not placed yet", null, null), (Account, "Fees", 30, null), (Account, "Rent", -12, null), (Total, "Total not placed yet", 18, null),
            (Result, "Operating profit", 18, null), (Result, "Profit before financing and income tax", 18, null), (Result, "Profit before income tax", 18, null), (Result, "Profit for the period", 18, null),
        ], Rows(profit));
        Assert.Equal(2, profit.UngroupedAccounts);
        var sheet = Good(await Ask(s => s.BalanceSheet(Books.Company, End, null, Books.Maker)));
        Assert.Equal(2, sheet.UngroupedAccounts);
        Assert.Equal((118m, 58m, 60m, 60m, 118m), (Amount(sheet, "Total assets not placed yet"), Amount(sheet, "Total equity"), Amount(sheet, "Total liabilities not placed yet"), Amount(sheet, "Total liabilities"), Amount(sheet, "Total equity and liabilities")));
    }

    protected async Task Movements_run_from_the_opening_balance_over_every_page()
    {
        await Books.Account("Bank", FinanceAccountType.Asset); await Books.Account("Capital", FinanceAccountType.Equity);
        await Books.Post(February, Books.Dr("Bank", 5), Books.Cr("Capital", 5));
        await Books.Post(First, Books.Dr("Bank", 100), Books.Cr("Capital", 100));
        await Books.Post(January, Books.Dr("Bank", 7), Books.Cr("Bank", 3), Books.Cr("Capital", 4));
        await Books.Post(End, Books.Dr("Capital", 20), Books.Cr("Bank", 20));
        Good(await Books.Ledger(l => l.Create(Books.Company, Request(January, Books.Dr("Bank", 999), Books.Cr("Capital", 999)), Books.Maker)));
        var bank = Books.Accounts["Bank"];
        Task<Result<FinanceAccountMovementsDto>> Read(DateOnly? from, DateOnly to, int page, int size) => Ask(s => s.Movements(Books.Company, bank, from, to, page, size, Books.Maker));

        var all = Good(await Read(null, End, 1, 20));
        Assert.Equal((0m, 112m, 23m, 89m, 5, 1), (all.Opening, all.Debit, all.Credit, all.Closing, all.TotalRecordCount, all.PageCount));
        Assert.Equal([(First, 2, 100m), (January, 3, 107m), (January, 3, 104m), (February, 1, 109m), (End, 4, 89m)], all.Data.Select(line => (line.Date, line.EntryNumber, line.Balance)));

        var paged = new List<FinanceAccountMovementDto>();
        for (var page = 1; page <= 3; page++)
        {
            var part = Good(await Read(January, End, page, 2));
            Assert.Equal((100m, 12m, 23m, 89m, page, 2, 4), (part.Opening, part.Debit, part.Credit, part.Closing, part.PageIndex, part.PageCount, part.TotalRecordCount));
            paged.AddRange(part.Data);
        }
        Assert.Equal(all.Data.Skip(1).Select(line => (line.Id, line.Balance)), paged.Select(line => (line.Id, line.Balance)));
        Assert.Empty(Good(await Read(null, End, int.MaxValue, 100)).Data);
        Assert.Single(Good(await Read(null, End, 0, 0)).Data);
        Assert.Equal((bank, "$"), (all.Account.Id, all.Currency.Symbol));
    }

    protected async Task Movements_name_the_fact_behind_an_entry()
    {
        var id = await Sample();
        var bank = Good(await Books.Setup(s => s.Accounts(id, Books.Maker))).Single(item => item.Role == FinanceAccountRole.Bank);
        var shown = Good(await Ask(s => s.Movements(id, bank.Id, null, End, 1, 100, Books.Maker)));
        Assert.Equal((14_336m, 14_336m), (shown.Closing, shown.Data[^1].Balance));
        Assert.Contains(shown.Data, line => line is { SourceType: FinanceEventType.CreditorPaid, SourceReference: "SAMPLE-16", Credit: 864 });
        Assert.Equal(FinanceStatementGroup.CurrentAssets, shown.Account.Group);
    }

    protected async Task An_export_says_what_it_is_and_who_took_it()
    {
        var id = await Sample();
        var before = DateTime.UtcNow;
        var profit = Good(await Ask(s => s.Export(id, FinanceStatementKind.ProfitAndLoss, February, End, First, January, Books.Maker)));
        Assert.Equal(("Preview, not official books", "Ledger Person"), (profit.Notice, profit.ExportedBy));
        Assert.Null(profit.TrialBalance);
        Assert.StartsWith("Practice ", profit.Company);
        Assert.InRange(profit.ExportedAt, before, DateTime.UtcNow);
        Assert.Equal(Rows(Good(await Ask(s => s.ProfitAndLoss(id, February, End, First, January, Books.Maker)))), Rows(profit.Statement));
        var sheet = Good(await Ask(s => s.Export(id, FinanceStatementKind.BalanceSheet, null, End, null, January, Books.Maker))).Statement;
        Assert.Equal(Rows(Good(await Ask(s => s.BalanceSheet(id, End, January, Books.Maker)))), Rows(sheet));
        var balance = Good(await Ask(s => s.Export(id, FinanceStatementKind.TrialBalance, null, End, null, null, Books.Maker)));
        Assert.Null(balance.Statement);
        Assert.Equal((End, balance.TrialBalance.TotalCredit), (balance.TrialBalance.AsOf, balance.TrialBalance.TotalDebit));
        Assert.NotEmpty(balance.TrialBalance.Lines);
    }

    protected async Task People_outside_the_company_see_no_statement()
    {
        var bank = await Books.Account("Bank", FinanceAccountType.Asset); var outsider = await Books.Person(Keys);
        const string code = "FinanceLedger.Company";
        Refused(await Ask(s => s.ProfitAndLoss(Books.Company, End, First, null, null, outsider)), code);
        Refused(await Ask(s => s.BalanceSheet(Books.Company, End, null, outsider)), code);
        foreach (var kind in Enum.GetValues<FinanceStatementKind>()) Refused(await Ask(s => s.Export(Books.Company, kind, First, End, null, null, outsider)), code);
        Refused(await Ask(s => s.Movements(Books.Company, bank, null, End, 1, 20, outsider)), code);
        // An account is reached only through its own company.
        var other = await Books.NewCompany("Other " + Guid.NewGuid().ToString("N")[..8], Books.Dollar);
        Refused(await Ask(s => s.Movements(other, bank, null, End, 1, 20, Books.Maker)), "FinanceLedger.Account");
    }

    protected async Task A_place_must_fit_the_type_and_changes_with_the_account()
    {
        const string code = "FinanceLedger.StatementGroup";
        var number = 0;
        Task<Result<Guid>> Create(FinanceAccountType type, FinanceStatementGroup? group) =>
            Books.Setup(s => s.CreateAccount(Books.Company, new() { Number = $"G{++number}", Name = "Account", Type = type, Group = group }, Books.Maker));
        async Task<FinanceAccountDto> Read(Guid id) => Good(await Books.Setup(s => s.Accounts(Books.Company, Books.Maker))).Single(item => item.Id == id);
        Task<Result<Guid>> Edit(Guid id, FinanceStatementGroup? group, int version) => Books.Setup(s => s.RenameAccount(Books.Company, id, new() { Name = "Renamed", Group = group, Version = version }, Books.Maker));

        foreach (var type in Enum.GetValues<FinanceAccountType>())
            foreach (var group in Enum.GetValues<FinanceStatementGroup>())
                if (FinanceStatementGroups.Fits(type, group)) Good(await Create(type, group)); else Refused(await Create(type, group), code);
        Refused(await Create(FinanceAccountType.Asset, (FinanceStatementGroup)99), code);
        Assert.Equal(FinanceStatementGroup.Equity, (await Read(Good(await Create(FinanceAccountType.Equity, null)))).Group);
        var id = Good(await Create(FinanceAccountType.Income, null));
        Assert.Null((await Read(id)).Group);

        Refused(await Edit(id, FinanceStatementGroup.CostOfSales, 0), code);
        Good(await Edit(id, FinanceStatementGroup.Investing, 0));
        Good(await Edit(id, null, 1));
        Assert.Equal((FinanceStatementGroup.Investing, 2), ((await Read(id)).Group!.Value, (await Read(id)).Version));
        Good(await Edit(id, FinanceStatementGroup.Financing, 2));
        Assert.Equal(FinanceStatementGroup.Financing, (await Read(id)).Group);
    }

    protected async Task A_pack_places_only_accounts_nobody_placed()
    {
        var id = Books.Company;
        async Task<Guid> Own(string number, string name, FinanceAccountType type, FinanceStatementGroup? group = null) =>
            Good(await Books.Setup(s => s.CreateAccount(id, new() { Number = number, Name = name, Type = type, Group = group }, Books.Maker)));
        var bank = await Own("1000", "Our bank", FinanceAccountType.Asset); var stock = await Own("1230", "Our stock", FinanceAccountType.Asset, FinanceStatementGroup.NonCurrentAssets);
        var strange = await Own("4000", "Our own use", FinanceAccountType.Expense); var closed = await Own("1100", "Closed", FinanceAccountType.Asset);
        var old = await Own("8000", "Old sales", FinanceAccountType.Income);
        foreach (var item in new[] { closed, old }) Good(await Books.Setup(s => s.CloseAccount(id, item, new() { Version = 0 }, Books.Maker)));
        async Task<FinanceCheckDto> Check() => Good(await Books.Begin(s => s.Readiness(id, First, Books.Maker))).Checks.Single(item => item.Code == FinanceCheckCode.StatementGroups);
        Assert.Equal((FinanceCheckState.Attention, "Choose a place in the statements for: 1000 Our bank, 1100 Closed, 4000 Our own use, 8000 Old sales."), ((await Check()).State, (await Check()).Detail));

        var pack = FinancePacks.Latest("trading");
        var shown = Good(await Books.Begin(s => s.PackChange(id, "trading", Books.Maker)));
        Assert.Equal(["1000", "1100"], shown.Grouped.Select(item => item.Number));
        var placed = shown.Grouped[0];
        Assert.Equal(("1000", "Our bank", FinanceStatementGroup.CurrentAssets), (placed.Number, placed.Name, placed.Group!.Value));
        Assert.Null(Good(await Books.Setup(s => s.Accounts(id, Books.Maker))).Single(item => item.Id == bank).Group);

        Assert.Equal(2, Good(await Books.Begin(s => s.ApplyPack(id, new() { Key = "trading", PackVersion = pack.Version }, Books.Maker))).Grouped.Count);
        var accounts = Good(await Books.Setup(s => s.Accounts(id, Books.Maker))).ToDictionary(item => item.Id);
        Assert.Equal((FinanceStatementGroup.CurrentAssets, "Our bank", 1), (accounts[bank].Group!.Value, accounts[bank].Name, accounts[bank].Version));
        Assert.Equal((FinanceStatementGroup.NonCurrentAssets, 0), (accounts[stock].Group!.Value, accounts[stock].Version));
        Assert.Equal(new[] { strange, old }.Order(), accounts.Values.Where(item => item.Group is null).Select(item => item.Id).Order());
        Assert.Empty(Good(await Books.Begin(s => s.PackChange(id, "trading", Books.Maker))).Grouped);

        Good(await Books.Setup(s => s.RenameAccount(id, strange, new() { Name = "Our own use", Group = FinanceStatementGroup.OperatingExpenses }, Books.Maker)));
        Refused(await Books.Setup(s => s.RenameAccount(id, old, new() { Name = "Another name", Group = FinanceStatementGroup.Revenue, Version = 1 }, Books.Maker)), "FinanceLedger.AccountClosed");
        Good(await Books.Setup(s => s.RenameAccount(id, old, new() { Name = "Old sales", Group = FinanceStatementGroup.Revenue, Version = 1 }, Books.Maker)));
        Assert.True(Good(await Books.Setup(s => s.Accounts(id, Books.Maker))).Single(item => item.Id == old) is { IsClosed: true, Group: FinanceStatementGroup.Revenue });
        Assert.Equal(FinanceCheckState.Ready, (await Check()).State);
        for (var i = 1; i <= 7; i++) await Own($"9{i}", "New", FinanceAccountType.Expense);
        Assert.EndsWith("95 New and 2 more.", (await Check()).Detail);
    }
}

public class FinanceStatementTests : FinanceStatementRules, IAsyncLifetime
{
    public Task InitializeAsync()
    {
        Books = new(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        return Books.Start();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact] public Task Sample_statements() => The_sample_pharmaceutical_story_gives_the_exact_statements();
    [Fact] public Task Comparison() => A_comparison_stands_beside_every_figure();
    [Fact] public Task Dates() => Dates_that_make_no_sense_are_refused();
    [Fact] public Task Without_a_place() => Accounts_without_a_place_are_shown_apart_and_nothing_drops_out();
    [Fact] public Task Movements() => Movements_run_from_the_opening_balance_over_every_page();
    [Fact] public Task Sources() => Movements_name_the_fact_behind_an_entry();
    [Fact] public Task Export() => An_export_says_what_it_is_and_who_took_it();
    [Fact] public Task Outsiders() => People_outside_the_company_see_no_statement();
    [Fact] public Task Places() => A_place_must_fit_the_type_and_changes_with_the_account();
    [Fact] public Task Pack_places() => A_pack_places_only_accounts_nobody_placed();
}

/// <summary>The same rules on real PostgreSQL, with the tables and triggers made by the migrations.</summary>
public class FinanceStatementPostgresTests(FinanceLedgerDatabase database) : FinanceStatementRules, IClassFixture<FinanceLedgerDatabase>
{
    private async Task Run(Func<Task> rule) { Books = new(database.Options); await Books.Start(); await rule(); }

    [FinanceLedgerPostgresFact] public Task Sample_statements() => Run(The_sample_pharmaceutical_story_gives_the_exact_statements);
    [FinanceLedgerPostgresFact] public Task Comparison() => Run(A_comparison_stands_beside_every_figure);
    [FinanceLedgerPostgresFact] public Task Dates() => Run(Dates_that_make_no_sense_are_refused);
    [FinanceLedgerPostgresFact] public Task Without_a_place() => Run(Accounts_without_a_place_are_shown_apart_and_nothing_drops_out);
    [FinanceLedgerPostgresFact] public Task Movements() => Run(Movements_run_from_the_opening_balance_over_every_page);
    [FinanceLedgerPostgresFact] public Task Sources() => Run(Movements_name_the_fact_behind_an_entry);
    [FinanceLedgerPostgresFact] public Task Export() => Run(An_export_says_what_it_is_and_who_took_it);
    [FinanceLedgerPostgresFact] public Task Outsiders() => Run(People_outside_the_company_see_no_statement);
    [FinanceLedgerPostgresFact] public Task Places() => Run(A_place_must_fit_the_type_and_changes_with_the_account);
    [FinanceLedgerPostgresFact] public Task Pack_places() => Run(A_pack_places_only_accounts_nobody_placed);
}
