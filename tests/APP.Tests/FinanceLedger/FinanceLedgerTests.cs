using System.Reflection;
using API.Controllers;
using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SHARED;
using Xunit;
using static APP.Tests.FinanceLedger.FinanceLedgerFixture;

namespace APP.Tests.FinanceLedger;

public class FinanceLedgerTests
{
    private static readonly DateOnly Day = new(2026, 1, 15);
    private readonly FinanceLedgerFixture books = new(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private async Task Start() { await books.Start(); await books.Account("Bank", FinanceAccountType.Asset); await books.Account("Equity", FinanceAccountType.Equity); }

    private static void Refused<T>(Result<T> result, string code) { Assert.True(result.IsFailure); Assert.Equal(code, result.Errors[0].Code); }

    [Fact]
    public async Task Pharmaceutical_example_entered_by_hand_gives_the_exact_closing_balances()
    {
        await books.Start();
        var balances = await books.PharmaceuticalExample();
        Assert.Equal(PharmaceuticalClosing.OrderBy(pair => pair.Key), balances.OrderBy(pair => pair.Key));
        var result = new[] { "Revenue", "Exchange gain", "Cost of sales", "Quality loss", "Unabsorbed overhead" }.Sum(name => balances[name]);
        Assert.Equal(-4_371, result);
        // The first month alone, before the late cost: profit 4,400.
        var january = await books.Balances(books.Company, new(2026, 1, 31));
        Assert.Equal(-4_400, january["Revenue"] + january["Cost of sales"] + january["Quality loss"] + january["Unabsorbed overhead"]);
    }

    [Fact]
    public async Task Trading_company_in_cedis_needs_no_other_code()
    {
        await books.Start();
        var trader = await books.NewCompany("Practice Trading", books.Cedi);
        foreach (var (name, type) in new[] { ("T bank", FinanceAccountType.Asset), ("T goods", FinanceAccountType.Asset), ("T customer", FinanceAccountType.Asset),
                     ("T supplier", FinanceAccountType.Liability), ("T equity", FinanceAccountType.Equity), ("T revenue", FinanceAccountType.Income),
                     ("T cost", FinanceAccountType.Expense), ("T exchange", FinanceAccountType.Expense) }) await books.Account(name, type, trader);
        DateOnly later = new(2026, 2, 15);
        await books.Rate(12m, Day, trader); await books.Rate(12.5m, later, trader);
        var cedi = books.Cedi;
        await books.Post(trader, Day, books.Dr("T bank", 50_000, cedi), books.Cr("T equity", 50_000, cedi));
        await books.Post(trader, Day, books.Dr("T goods", 1_000), books.Cr("T supplier", 1_000));
        await books.Post(trader, Day, books.Dr("T customer", 12_000, cedi), books.Dr("T cost", 7_200, cedi), books.Cr("T revenue", 12_000, cedi), books.Cr("T goods", 7_200, cedi));
        await books.Post(trader, later, books.Dr("T supplier", 12_000, cedi), books.Dr("T exchange", 500, cedi), books.Cr("T bank", 1_000));
        await books.Post(trader, later, books.Dr("T bank", 12_000, cedi), books.Cr("T customer", 12_000, cedi));
        var balances = await books.Balances(trader, later);
        Assert.Equal((49_500m, 4_800m, -50_000m), (balances["T bank"], balances["T goods"], balances["T equity"]));
        Assert.Equal(-4_300m, balances["T revenue"] + balances["T cost"] + balances["T exchange"]);
    }

    [Fact]
    public async Task An_entry_must_balance_in_the_ledger_currency_and_have_a_usable_rate()
    {
        await Start();
        Refused(await books.Ledger(l => l.Create(books.Company, Request(Day, books.Dr("Bank", 100), books.Cr("Equity", 99.99m)), books.Maker)), "FinanceLedger.Balance");
        Refused(await books.Ledger(l => l.Create(books.Company, Request(Day, books.Dr("Bank", 1_200, books.Cedi), books.Cr("Equity", 100)), books.Maker)), "FinanceLedger.RateMissing");
        await books.Rate(12m, Day);
        await books.Post(Day.AddDays(7), books.Dr("Bank", 1_200, books.Cedi), books.Cr("Equity", 100));
        Refused(await books.Ledger(l => l.Create(books.Company, Request(Day.AddDays(8), books.Dr("Bank", 1_200, books.Cedi), books.Cr("Equity", 100)), books.Maker)), "FinanceLedger.RateMissing");
        Refused(await books.Ledger(l => l.Create(books.Company, Request(new(2027, 1, 1), books.Dr("Bank", 1), books.Cr("Equity", 1)), books.Maker)), "FinanceLedger.Period");
        Refused(await books.Ledger(l => l.Create(books.Company, Request(Day, books.Dr("Bank", 0.001m), books.Cr("Equity", 0.001m)), books.Maker)), "FinanceLedger.Amount");
        Refused(await books.Ledger(l => l.Create(books.Company, Request(Day, books.Dr("Bank", -5), books.Cr("Equity", -5)), books.Maker)), "FinanceLedger.Amount");
    }

    [Fact]
    public async Task A_rate_waiting_for_approval_is_not_used_and_its_author_cannot_approve_it()
    {
        await Start();
        var rate = Good(await books.Setup(s => s.CreateRate(books.Company, new() { BaseCurrencyId = books.Dollar, QuoteCurrencyId = books.Cedi, Rate = 12, Date = Day, Source = "Invented" }, books.Maker)));
        Refused(await books.Ledger(l => l.Create(books.Company, Request(Day, books.Dr("Bank", 12, books.Cedi), books.Cr("Equity", 1)), books.Maker)), "FinanceLedger.RateMissing");
        Refused(await books.Setup(s => s.DecideRate(books.Company, rate, FinanceDecision.Approved, null, books.Maker)), "FinanceLedger.OwnWork");
        // The same pair the other way round is still the same pair.
        Refused(await books.Setup(s => s.CreateRate(books.Company, new() { BaseCurrencyId = books.Cedi, QuoteCurrencyId = books.Dollar, Rate = 0.08m, Date = Day, Source = "Invented" }, books.Maker)), "FinanceLedger.RateDay");
    }

    [Fact]
    public async Task Nobody_posts_their_own_entry_and_a_decided_entry_stays_decided()
    {
        await Start();
        var request = Request(Day, books.Dr("Bank", 10), books.Cr("Equity", 10));
        var id = Good(await books.Ledger(l => l.Create(books.Company, request, books.Maker)));
        Assert.Equal(id, Good(await books.Ledger(l => l.Create(books.Company, request, books.Maker))));
        Refused(await books.Ledger(l => l.Approve(books.Company, id, books.Maker)), "FinanceLedger.OwnWork");
        Assert.Empty(await books.Balances(books.Company, Day));
        Good(await books.Ledger(l => l.Approve(books.Company, id, books.Checker)));
        Refused(await books.Ledger(l => l.Approve(books.Company, id, books.Checker)), "FinanceLedger.Decided");
        Refused(await books.Ledger(l => l.Reject(books.Company, id, new() { Reason = "Late" }, books.Checker)), "FinanceLedger.Decided");
    }

    [Fact]
    public async Task A_reversal_waits_for_approval_cancels_the_entry_and_happens_once()
    {
        await Start();
        var id = await books.Post(Day, books.Dr("Bank", 10), books.Cr("Equity", 10));
        Refused(await books.Ledger(l => l.Reverse(books.Company, id, new() { RequestId = Guid.NewGuid(), Date = Day.AddDays(-1), Reason = "Wrong" }, books.Maker)), "FinanceLedger.ReversalDate");
        var reversal = Good(await books.Ledger(l => l.Reverse(books.Company, id, new() { RequestId = Guid.NewGuid(), Date = Day, Reason = "Wrong" }, books.Maker)));
        Assert.Equal(10, (await books.Balances(books.Company, Day))["Bank"]);
        Refused(await books.Ledger(l => l.Reverse(books.Company, id, new() { RequestId = Guid.NewGuid(), Date = Day, Reason = "Wrong" }, books.Maker)), "FinanceLedger.Reversed");
        Good(await books.Ledger(l => l.Approve(books.Company, reversal, books.Checker)));
        Assert.Empty(await books.Balances(books.Company, Day));
        var entry = Good(await books.Ledger(l => l.Entry(books.Company, id, books.Maker)));
        Assert.Equal((FinanceEntryStatus.Posted, reversal), (entry.Status, entry.ReversedBy.Id));
        Refused(await books.Ledger(l => l.Reverse(books.Company, reversal, new() { RequestId = Guid.NewGuid(), Date = Day, Reason = "Again" }, books.Maker)), "FinanceLedger.Reversal");
    }

    [Fact]
    public async Task A_company_and_its_records_do_not_exist_for_people_outside_it()
    {
        await Start();
        var id = await books.Post(Day, books.Dr("Bank", 10), books.Cr("Equity", 10));
        var outsider = await books.Person(Keys);
        Assert.Empty(await books.Setup(s => s.Companies(outsider)));
        Refused(await books.Ledger(l => l.Entry(books.Company, id, outsider)), "FinanceLedger.Company");
        Refused(await books.Ledger(l => l.Entries(books.Company, null, 1, 20, null, outsider)), "FinanceLedger.Company");
        Refused(await books.Ledger(l => l.TrialBalance(books.Company, Day, outsider)), "FinanceLedger.Company");
        Refused(await books.Setup(s => s.Accounts(books.Company, outsider)), "FinanceLedger.Company");
        Refused(await books.Setup(s => s.Rates(books.Company, null, 1, 20, outsider)), "FinanceLedger.Company");
        Refused(await books.Setup(s => s.Members(books.Company, null, outsider)), "FinanceLedger.Company");
        Refused(await books.Ledger(l => l.Create(books.Company, Request(Day, books.Dr("Bank", 1), books.Cr("Equity", 1)), outsider)), "FinanceLedger.Company");
        // Someone allowed into one company cannot reach another company's entry or accounts through it.
        var second = await books.NewCompany("Second practice", books.Dollar);
        Refused(await books.Ledger(l => l.Entry(second, id, books.Maker)), "FinanceLedger.Entry");
        Refused(await books.Ledger(l => l.Reverse(second, id, new() { RequestId = Guid.NewGuid(), Date = Day, Reason = "Wrong" }, books.Maker)), "FinanceLedger.Entry");
        Refused(await books.Ledger(l => l.Create(second, Request(Day, books.Dr("Bank", 1), books.Cr("Equity", 1)), books.Maker)), "FinanceLedger.Account");
    }

    [Fact]
    public async Task Accounts_keep_one_role_each_and_close_only_when_empty()
    {
        await Start();
        Task<Result<Guid>> Role(string name, FinanceAccountRole? role, int version) =>
            books.Setup(s => s.SetAccountRole(books.Company, books.Accounts[name], new() { Role = role, Version = version }, books.Maker));
        Good(await Role("Bank", FinanceAccountRole.Bank, 0));
        Refused(await Role("Equity", FinanceAccountRole.Bank, 0), "FinanceLedger.Role");
        Refused(await Role("Bank", null, 0), "FinanceLedger.Changed");
        await books.Post(Day, books.Dr("Bank", 10), books.Cr("Equity", 10));
        Refused(await books.Setup(s => s.CloseAccount(books.Company, books.Accounts["Bank"], new() { Version = 1 }, books.Maker)), "FinanceLedger.AccountBalance");
        var spare = await books.Account("Spare", FinanceAccountType.Expense);
        Good(await books.Setup(s => s.CloseAccount(books.Company, spare, new() { Version = 0 }, books.Maker)));
        Refused(await books.Ledger(l => l.Create(books.Company, Request(Day, books.Dr("Spare", 1), books.Cr("Bank", 1)), books.Maker)), "FinanceLedger.AccountClosed");
    }

    [Fact]
    public async Task Official_books_are_refused_and_nobody_removes_their_own_access()
    {
        await Start();
        Refused(await books.Setup(s => s.CreateCompany(new() { LegalName = "Real", Kind = FinanceCompanyKind.Official, LedgerCurrencyId = books.Dollar, YearStart = new(2026, 1, 1) }, books.Maker)), "FinanceLedger.Kind");
        Refused(await books.Setup(s => s.SetMembers(books.Company, new() { UserIds = [books.Checker] }, books.Maker)), "FinanceLedger.Members");
    }

    /// <summary>Every write, with the one key it needs. Holding all the other ledger keys is not enough.</summary>
    [Fact]
    public async Task Every_write_needs_its_own_key()
    {
        await Start();
        var waiting = Good(await books.Ledger(l => l.Create(books.Company, Request(Day, books.Dr("Bank", 1), books.Cr("Equity", 1)), books.Maker)));
        var posted = await books.Post(Day, books.Dr("Bank", 1), books.Cr("Equity", 1));
        var rate = Good(await books.Setup(s => s.CreateRate(books.Company, new() { BaseCurrencyId = books.Dollar, QuoteCurrencyId = books.Cedi, Rate = 12, Date = Day, Source = "Invented" }, books.Maker)));
        var bank = books.Accounts["Bank"]; var company = books.Company;
        var writes = new Dictionary<string, Func<Guid, Task<Result>>>
        {
            [PermissionKeys.CanCreateFinanceCompany] = async who => await books.Setup(s => s.CreateCompany(new() { LegalName = "X", LedgerCurrencyId = books.Dollar, YearStart = new(2026, 1, 1) }, who)),
            [PermissionKeys.CanEditFinanceCompanySettings] = async who => await books.Begin(s => s.EditSettings(company, new() { LegalName = "X", RateMaxAgeDays = 7 }, who)),
            [PermissionKeys.CanAssignFinanceCompanyAccess] = async who => await books.Setup(s => s.SetMembers(company, new() { UserIds = [who] }, who)),
            [PermissionKeys.CanCreateFinanceAccount] = async who => await books.Setup(s => s.CreateAccount(company, new() { Number = "9", Name = "X" }, who)),
            [PermissionKeys.CanEditFinanceAccount] = async who => await books.Setup(s => s.RenameAccount(company, bank, new() { Name = "X" }, who)),
            [PermissionKeys.CanEditFinanceAccountRoles] = async who => await books.Setup(s => s.SetAccountRole(company, bank, new() { Role = FinanceAccountRole.Bank }, who)),
            [PermissionKeys.CanCloseFinanceAccount] = async who => await books.Setup(s => s.CloseAccount(company, bank, new(), who)),
            [PermissionKeys.CanCreateFinanceRate] = async who => await books.Setup(s => s.CreateRate(company, new() { BaseCurrencyId = books.Dollar, QuoteCurrencyId = books.Cedi, Rate = 12, Date = Day.AddDays(1), Source = "Invented" }, who)),
            [PermissionKeys.CanApproveFinanceRate] = async who => await books.Setup(s => s.DecideRate(company, rate, FinanceDecision.Approved, null, who)),
            [PermissionKeys.CanRejectFinanceRate] = async who => await books.Setup(s => s.DecideRate(company, rate, FinanceDecision.Rejected, new() { Reason = "X" }, who)),
            [PermissionKeys.CanCreateFinanceEntry] = async who => await books.Ledger(l => l.Create(company, Request(Day, books.Dr("Bank", 1), books.Cr("Equity", 1)), who)),
            [PermissionKeys.CanApproveFinanceEntry] = async who => await books.Ledger(l => l.Approve(company, waiting, who)),
            [PermissionKeys.CanRejectFinanceEntry] = async who => await books.Ledger(l => l.Reject(company, waiting, new() { Reason = "X" }, who)),
            [PermissionKeys.CanReverseFinanceEntry] = async who => await books.Ledger(l => l.Reverse(company, posted, new() { RequestId = Guid.NewGuid(), Date = Day, Reason = "X" }, who)),
        };
        // The keys for facts, rules and practice companies are covered in FinanceEventTests, those for closing in FinanceCloseTests, those for settings in FinanceSettingsTests, those for groups in FinanceGroupTests, those for loans and trade credit in FinanceFundingTests, those for rebates in FinanceRebateTests; taking a statement out writes nothing.
        Assert.Equal(Keys.Where(key => !key.StartsWith("CanView") && !key.StartsWith("CanExport") && !new[] { "Waiting", "Posting", "Sample", "Practice", "FinancePayment", "FinanceAllocation", "FinanceParty", "FinanceProduction", "FinanceCostCentre", "FinanceBudget", "FinanceForecast", "FinanceOverBudget", "FinanceClose", "FinancePeriod", "FinanceRevaluation", "FinanceYear", "FinanceSettings", "FinanceTax", "FinanceIncomeTax", "FinanceBank", "FinanceReceipt", "FinanceExpense", "FinanceStaffAdvance", "FinanceAdvanceReturn", "FinancePettyCash", "FinanceServiceBill", "FinancePrepaid", "FinanceProject", "FinanceTravel", "FinanceAsset", "FinanceDepreciation", "FinanceLease", "FinancePayroll", "FinanceStaffProvision", "FinanceGroup", "FinanceFacilit", "FinanceLoan", "FinanceTrade", "FinanceGuarantee", "FinanceBankFee", "FinanceMargin", "FinanceFunding", "FinanceCovenant", "FinanceRebate", "FinanceDaily", "MissingFinanceFact", "FinanceBatchHours", "FinanceCredit", "FinanceCollection", "FinancePromise", "FinanceReminder", "FinanceDispute", "FinanceExpectedLoss", "FinanceLossRates", "FinanceWriteOff" }.Any(key.Contains)).Order(), writes.Keys.Order());
        foreach (var (key, write) in writes)
        {
            var person = await books.Person(Keys.Where(other => other != key).ToArray());
            Good(await books.Setup(s => s.SetMembers(company, new() { UserIds = [books.Maker, books.Checker, person] }, books.Maker)));
            var refused = await write(person);
            Assert.True(refused.IsFailure, key);
            Assert.Equal((key, "FinanceLedger.Permission"), (key, refused.Errors[0].Code));
        }
        await using var db = books.Open();
        Assert.Equal((2, 1, 1), (await db.FinanceEntries.CountAsync(), await db.FinanceRates.CountAsync(), await db.FinanceCompanies.CountAsync()));
    }

    [Fact]
    public void Every_address_names_one_registered_key_and_sits_behind_the_switch()
    {
        Type[] controllers = [typeof(FinanceLedgerController), typeof(FinanceSettingsController), typeof(FinanceEventsController), typeof(FinanceStatementsController), typeof(FinanceOpenItemsController), typeof(FinanceStockController), typeof(FinanceCloseController), typeof(FinanceTaxController), typeof(FinancePaymentSetupController), typeof(FinanceBankAccountsController), typeof(FinancePaymentsController), typeof(FinanceBankController), typeof(FinanceExpensesController), typeof(FinancePettyCashController), typeof(FinanceServiceBillsController), typeof(FinanceProjectsController), typeof(FinanceExpenseSetupController), typeof(FinanceAssetsController), typeof(FinanceAssetRulesController), typeof(FinanceDepreciationController), typeof(FinanceLeasesController), typeof(FinancePayrollController), typeof(FinanceTraceController), typeof(FinanceCostCentresController), typeof(FinanceBudgetsController), typeof(FinanceFundingController), typeof(FinanceLoansController), typeof(FinanceTradeCreditsController), typeof(FinanceGuaranteesController), typeof(FinanceGroupsController), typeof(FinanceDealingsController), typeof(FinanceGroupGoodsController), typeof(FinanceRebatesController), typeof(FinanceDailyController), typeof(FinanceCreditController), typeof(FinanceCollectionsController), typeof(FinanceLossesController)];
        var actions = controllers.SelectMany(controller => controller.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .Where(method => method.GetCustomAttributes<HttpMethodAttribute>().Any()).ToList();
        Assert.All(actions, action => { Assert.Null(action.GetCustomAttribute<AllowAnonymousAttribute>()); Assert.Contains(action.GetCustomAttribute<AuthorizeAttribute>()!.Policy, Keys); });
        Assert.Equal(440, Keys.Length);
        // Approving above a limit is asked for inside the approval of an expense, and over a budget inside the budget check, so they have no address of their own.
        Assert.Equal(Keys.Where(key => key is not PermissionKeys.CanApproveFinanceExpenseException and not PermissionKeys.CanApproveFinanceOverBudget).Order(), actions.Select(action => action.GetCustomAttribute<AuthorizeAttribute>()!.Policy).Distinct().Order());
        Assert.All(controllers, controller => Assert.Equal(typeof(FinanceLedgerSwitchFilter), controller.GetCustomAttribute<ServiceFilterAttribute>()!.ServiceType));
        Assert.False(new FinanceLedgerOptions().Enabled);
    }

    [Theory]
    [InlineData(false, 404)]
    [InlineData(true, 200)]
    public async Task Switched_off_every_address_answers_not_found(bool enabled, int status)
    {
        var http = new DefaultHttpContext { RequestServices = new ServiceCollection().AddLogging().AddProblemDetails().BuildServiceProvider() };
        http.Response.Body = new MemoryStream();
        var action = new ActionContext(http, new RouteData(), new ActionDescriptor());
        var ran = false;
        await new FinanceLedgerSwitchFilter(Options.Create(new FinanceLedgerOptions { Enabled = enabled })).OnActionExecutionAsync(
            new ActionExecutingContext(action, [], new Dictionary<string, object>(), null!),
            () => { ran = true; return Task.FromResult(new ActionExecutedContext(action, [], null!)); });
        Assert.Equal((enabled, status), (ran, http.Response.StatusCode));
    }
}
