using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using SHARED;
using Xunit;
using static APP.Tests.FinanceLedger.FinanceLedgerFixture;

namespace APP.Tests.FinanceLedger;

/// <summary>Budgets, moves, forecasts, the comparison with the ledger and the check before money is spent. The amounts follow examples K and BU1 to BU15 of FIN-R13. All of it is invented.</summary>
public abstract class FinanceBudgetRules : FinanceCostCentreRules
{
    private protected const int Year = 2026;
    private protected static readonly DateOnly June = new(2026, 6, 10);
    private Guid consumables;

    /// <summary>Closes every month of 2026 without the checks of the close page.</summary>
    private protected abstract Task CloseYear(Guid company);

    private protected async Task<T> Budgets<T>(Func<FinanceBudgets, Task<T>> work) { await using var db = Books.Open(); return await work(new(db)); }
    private protected async Task<T> Figures<T>(Func<FinanceBudgetFigures, Task<T>> work) { await using var db = Books.Open(); return await work(new(db)); }
    private protected static FinanceBudgetControl Control(ApplicationDbContext db, bool enabled = true) => new(db, new FinanceLedgerService(db), Options.Create(new FinanceLedgerOptions { Enabled = enabled }));
    private protected async Task<T> Control<T>(Func<FinanceBudgetControl, Task<T>> work) { await using var db = Books.Open(); return await work(Control(db)); }
    private protected async Task<T> Settings<T>(Func<FinanceSettings, Task<T>> work) { await using var db = Books.Open(); return await work(new(db, [new FinanceBudgetSettings()])); }

    private protected static List<decimal> Even(decimal year) => [.. Enumerable.Repeat(year / 12, 12)];
    private protected static CreateFinanceBudgetRequest New(int year = Year, string reason = null, FinanceBudgetStart start = FinanceBudgetStart.Empty) => new() { RequestId = Guid.NewGuid(), Year = year, Name = "Yearly plan", Reason = reason, Start = start };
    private protected async Task<FinanceBudgetDto> See(Guid id, Guid? who = null) => Good(await Budgets(b => b.Budget(Books.Company, id, who ?? Books.Maker)));

    private protected async Task Line(Guid budget, Guid account, Guid? centre, List<decimal> months, bool forecast = false)
    {
        var version = (await See(budget)).Version;
        Good(await Budgets(b => b.SetLine(Books.Company, budget, forecast, new() { AccountId = account, CostCentreId = centre, Months = months, Version = version }, Books.Maker)));
    }

    private protected async Task<Guid> Submitted(CreateFinanceBudgetRequest request, params (Guid Account, Guid? Centre, List<decimal> Months)[] lines)
    {
        var id = Good(await Budgets(b => b.Create(Books.Company, request, Books.Maker)));
        foreach (var (account, centre, months) in lines) await Line(id, account, centre, months);
        var version = (await See(id)).Version;
        return Good(await Budgets(b => b.Submit(Books.Company, id, false, new() { Version = version }, Books.Maker)));
    }

    private protected Task<Result<Guid>> Approve(Guid id, FinanceBudgetTask task = FinanceBudgetTask.Budget, Guid? who = null) => Budgets(b => b.Approve(Books.Company, id, task, who ?? Books.Checker));
    private protected async Task<Guid> Approved(params (Guid Account, Guid? Centre, List<decimal> Months)[] lines) => Good(await Approve(await Submitted(New(), lines)));

    private protected static FinanceBudgetAsk Wants(string key, decimal? amount, Guid? account, Guid? centre = null, Guid? currency = null, DateOnly? date = null, Guid? department = null) =>
        new() { SourceKey = key, Amount = amount, AccountId = account, CostCentreId = centre, DepartmentId = department, CurrencyId = currency, Date = date ?? June, Reference = key, Description = "Consumables" };
    private protected FinanceBudgetStep Step(string key, FinanceBudgetAsk[] lines, FinanceCommitmentStage stage = FinanceCommitmentStage.Requested, FinanceBudgetRelease[] replaces = null, string reason = null, Guid? over = null, Guid? who = null) =>
        new() { StepKey = key, Stage = stage, Lines = [.. lines], Replaces = [.. replaces ?? []], Reason = reason, RequestedById = who ?? Books.Maker, ApprovedOverById = over };
    private protected async Task<FinanceBudgetAnswer> Hold(FinanceBudgetStep step) => Good(await Control(c => c.Hold(Books.Company, step)));

    /// <summary>What is free to June, asked with a request of one cent.</summary>
    private protected async Task<decimal> Free(Guid centre) => Good(await Control(c => c.Check(Books.Company, Step("look", [Wants("look", 0.01m, consumables, centre, Books.Dollar)])))).Lines[0].Available;

    /// <summary>Example K: 120,000 for the year, 41,000 spent, 12,000 ordered and 3,000 requested.</summary>
    private protected async Task<Guid> ExampleK()
    {
        await Books.Account("Bank", FinanceAccountType.Asset); consumables = await Books.Account("Consumables", FinanceAccountType.Expense);
        var quality = await Centre("QC");
        await Approved((consumables, quality, Even(120_000)));
        await Books.Post(new(2026, 3, 5), On(quality, Books.Dr("Consumables", 41_000)), Books.Cr("Bank", 41_000));
        Assert.True((await Hold(Step("order-1", [Wants("order:1", 12_000, consumables, quality, Books.Dollar)], FinanceCommitmentStage.Ordered))).Held);
        Assert.True((await Hold(Step("request-1", [Wants("request:1", 3_000, consumables, quality, Books.Dollar)]))).Held);
        return quality;
    }

    private protected async Task Rule(FinanceBudgetAction action, FinanceBudgetBasis basis = FinanceBudgetBasis.YearToDate, decimal tolerance = 0, Guid? account = null, DateOnly? from = null)
    {
        var id = Good(await Control(c => c.SetRule(Books.Company, new() { Action = action, Basis = basis, TolerancePercent = tolerance, AccountId = account, FromDate = from ?? new(2026, 1, 1), Reason = "Decided by the board" }, Books.Maker)));
        Good(await Control(c => c.DecideRule(Books.Company, id, FinanceDecision.Approved, null, Books.Checker)));
    }

    protected async Task Example_K_keeps_the_same_money_free_at_every_step()
    {
        var quality = await ExampleK();
        Assert.Equal(4_000, await Free(quality));
        // The request becomes an order of 3,200: its hold is given back in the same step.
        var order = Step("order-2", [Wants("order:2", 3_200, consumables, quality, Books.Dollar)], FinanceCommitmentStage.Ordered, [new("request:1")]);
        Assert.Equal(4_000 + 3_000, (await Hold(order)).Lines[0].Available);
        Assert.Equal(3_800, await Free(quality));
        // The same action again holds nothing more.
        Assert.True((await Hold(order)).Held); Assert.Equal(3_800, await Free(quality));
        // 5,000 of the old order arrives, and its bill is 5,150.
        Assert.True(Good(await Control(c => c.Release(Books.Company, "receipt-1", [new("order:1", 5_000)], Books.Maker))));
        Assert.False(Good(await Control(c => c.Release(Books.Company, "receipt-1", [new("order:1", 5_000)], Books.Maker))));
        await Books.Post(June, On(quality, Books.Dr("Consumables", 5_000)), Books.Cr("Bank", 5_000));
        Assert.Equal(3_800, await Free(quality));
        await Books.Post(June, On(quality, Books.Dr("Consumables", 150)), Books.Cr("Bank", 150));
        Assert.Equal(3_650, await Free(quality));
        var shown = Good(await Figures(f => f.Compare(Books.Company, Year, 1, 6, quality, false, Books.Maker)));
        var row = shown.Rows.Single(item => item.AccountId == consumables);
        Assert.Equal((60_000m, 46_150m, 10_200m, 13_850m, 120_000m), (row.Budget, row.Actual, row.Committed, row.Difference, row.YearBudget));
        Assert.Equal(["QC QC team"], shown.CostCentres);
        // Cancelling gives back only what is still open.
        Assert.True(Good(await Control(c => c.Release(Books.Company, "cancel-1", [new("order:1")], Books.Maker))));
        Assert.Equal(10_650, await Free(quality));
        var held = Good(await Control(c => c.Commitments(Books.Company, null, 1, 20, Books.Maker)));
        Assert.Equal([("order:2", 3_200m)], held.Data.Select(item => (item.SourceKey, item.Open)));
    }

    protected async Task Going_over_warns_and_holds_only_with_a_reason()
    {
        var quality = await ExampleK();
        var ask = Wants("request:2", 6_500, consumables, quality, Books.Dollar);
        var answer = await Hold(Step("request-2", [ask])); var line = answer.Lines[0];
        Assert.Equal((FinanceBudgetOutcome.Warning, false, 2_500m, 64_000m), (answer.Outcome, answer.Held, line.Over, line.AvailableYear));
        Assert.Contains("2,500.00 over the budget to 30 June 2026", line.Message); Assert.Equal(4_000, await Free(quality));
        Assert.True((await Hold(Step("request-2", [ask], reason: "The new method needs them"))).Held);
        Assert.Equal(-2_500, await Free(quality));
    }

    protected async Task A_stop_needs_another_person_with_the_key_and_a_reason()
    {
        var quality = await ExampleK(); await Rule(FinanceBudgetAction.Stop, tolerance: 1);
        var viewer = await Books.Person(PermissionKeys.CanViewFinanceBudgets);
        Good(await Books.Setup(s => s.SetMembers(Books.Company, new() { UserIds = [Books.Maker, Books.Checker, viewer] }, Books.Maker)));
        FinanceBudgetStep Try(Guid? over, string reason = "Safety stock") => Step("request-3", [Wants("request:3", 6_500, consumables, quality, Books.Dollar)], reason: reason, over: over);
        foreach (var over in new Guid?[] { null, Books.Maker, viewer, Guid.NewGuid() })
            Assert.Equal((FinanceBudgetOutcome.Stopped, false), ((await Hold(Try(over))).Outcome, (await Hold(Try(over))).Held));
        Assert.False((await Hold(Try(Books.Checker, null))).Held);
        Assert.True((await Hold(Try(Books.Checker))).Held);
        await using var db = Books.Open();
        Assert.Equal(Books.Checker, (await db.FinanceCommitments.SingleAsync(item => item.CompanyId == Books.Company && item.SourceKey == "request:3")).ApprovedOverById);
    }

    protected async Task A_rule_counts_from_its_day_once_another_person_approves_it()
    {
        var quality = await ExampleK();
        SetFinanceBudgetRuleRequest Asked(FinanceBudgetAction action = FinanceBudgetAction.Stop, string reason = "Trusted now", decimal tolerance = 0) => new() { Action = action, FromDate = new(2026, 6, 1), Reason = reason, TolerancePercent = tolerance };
        async Task<FinanceBudgetOutcome> On(DateOnly day) => Good(await Control(c => c.Check(Books.Company, Step("look", [Wants("look", 90_000, consumables, quality, Books.Dollar, day)])))).Outcome;
        Refused(await Control(c => c.SetRule(Books.Company, Asked(reason: " "), Books.Maker)), "FinanceLedger.Reason");
        Refused(await Control(c => c.SetRule(Books.Company, Asked(tolerance: 101), Books.Maker)), "FinanceLedger.BudgetRule");
        var rule = Good(await Control(c => c.SetRule(Books.Company, Asked(), Books.Maker)));
        Assert.Equal(FinanceBudgetOutcome.Warning, await On(June));
        Refused(await Control(c => c.SetRule(Books.Company, Asked(), Books.Checker)), "FinanceLedger.BudgetRuleWaits");
        Refused(await Control(c => c.DecideRule(Books.Company, rule, FinanceDecision.Approved, null, Books.Maker)), "FinanceLedger.OwnWork");
        Good(await Control(c => c.DecideRule(Books.Company, rule, FinanceDecision.Approved, null, Books.Checker)));
        Refused(await Control(c => c.DecideRule(Books.Company, rule, FinanceDecision.Approved, null, Books.Checker)), "FinanceLedger.Decided");
        Assert.Equal((FinanceBudgetOutcome.Warning, FinanceBudgetOutcome.Stopped), (await On(new(2026, 5, 31)), await On(June)));
        var refused = Good(await Control(c => c.SetRule(Books.Company, Asked(FinanceBudgetAction.Nothing), Books.Maker)));
        Good(await Control(c => c.DecideRule(Books.Company, refused, FinanceDecision.Rejected, new() { Reason = "Not now" }, Books.Maker)));
        Assert.Equal(FinanceBudgetOutcome.Stopped, await On(June));
        // The rule of an account goes before the one of the company.
        await Rule(FinanceBudgetAction.Nothing, account: consumables); Assert.Equal(FinanceBudgetOutcome.NotChecked, await On(June));
        Assert.Equal(3, Good(await Control(c => c.Rules(Books.Company, Books.Maker))).Count);
    }

    protected async Task The_months_compared_and_the_tolerance_are_the_choice_of_the_company()
    {
        var quality = await ExampleK();
        async Task<decimal> Now() => await Free(quality);
        await Rule(FinanceBudgetAction.Warn, FinanceBudgetBasis.Month); Assert.Equal(10_000 - 15_000, await Now());
        await Rule(FinanceBudgetAction.Warn, FinanceBudgetBasis.Quarter); Assert.Equal(30_000 - 15_000, await Now());
        await Rule(FinanceBudgetAction.Warn, FinanceBudgetBasis.FullYear, 10); Assert.Equal(64_000, await Now());
        async Task<FinanceBudgetOutcome> Ask(decimal amount) => Good(await Control(c => c.Check(Books.Company, Step("look", [Wants("look", amount, consumables, quality, Books.Dollar)])))).Outcome;
        Assert.Equal((FinanceBudgetOutcome.Within, FinanceBudgetOutcome.Warning), (await Ask(76_000), await Ask(76_000.01m)));
    }

    protected async Task What_cannot_be_checked_is_said_and_listed()
    {
        var quality = await ExampleK(); var empty = await Books.Account("Fuel", FinanceAccountType.Expense); var other = await Centre("LAB");
        async Task<string> Why(FinanceBudgetAsk ask) { var line = Good(await Control(c => c.Check(Books.Company, Step("look", [ask])))).Lines[0]; Assert.Equal(FinanceBudgetOutcome.CannotCheck, line.Outcome); return line.Message; }
        Assert.Contains("no cost account", await Why(Wants("a", 5, null, quality, Books.Dollar)));
        Assert.Contains("no price", await Why(Wants("a", null, consumables, quality, Books.Dollar)));
        Assert.Contains("by cost centre, and none is known", await Why(Wants("a", 5, consumables, null, Books.Dollar)));
        Assert.Contains("no line for this cost centre", await Why(Wants("a", 5, consumables, other, Books.Dollar)));
        Assert.Contains("no line for this account", await Why(Wants("a", 5, empty, quality, Books.Dollar)));
        Assert.Contains("before the books begin", await Why(Wants("a", 5, consumables, quality, Books.Dollar, new(2025, 5, 1))));
        Assert.Contains("Cannot check", await Why(Wants("a", 5, consumables, quality, Books.Cedi)));
        // It never stops the work, and it is on the list until it is released.
        Assert.True((await Hold(Step("store", [Wants("store:1", null, consumables, null)]))).Held);
        var listed = Good(await Control(c => c.Commitments(Books.Company, FinanceBudgetOutcome.CannotCheck, 1, 20, Books.Maker)));
        Assert.Equal(["store:1"], listed.Data.Select(item => item.SourceKey));
        Good(await Control(c => c.Release(Books.Company, "store-done", [new("store:1")], Books.Maker)));
        Assert.Empty(Good(await Control(c => c.Commitments(Books.Company, FinanceBudgetOutcome.CannotCheck, 1, 20, Books.Maker))).Data);
        await using var db = Books.Open();
        Assert.Equal(FinanceBudgetOutcome.NotChecked, Good(await Control(db, enabled: false).Hold(Books.Company, Step("off", [Wants("off", 5, consumables)]))).Outcome);
    }

    protected async Task One_order_for_two_departments_uses_the_budget_of_each()
    {
        await Books.Account("Bank", FinanceAccountType.Asset); consumables = await Books.Account("Consumables", FinanceAccountType.Expense);
        Guid first = Guid.NewGuid(), second = Guid.NewGuid();
        await using (var db = Books.Open())
        {
            foreach (var id in new[] { first, second }) db.Departments.Add(new Department { Id = id, Name = "Department " + id, Code = "D" + id, CreatedAt = DateTime.UtcNow });
            await db.SaveChangesAsync();
        }
        var quality = await Centre("QC", department: first); var plant = await Centre("PLANT", department: second);
        await Approved((consumables, quality, Even(12_000)), (consumables, plant, Even(24_000)));
        await Books.Rate(10, new(2026, 6, 8));
        var answer = await Hold(Step("order", [Wants("order:1", 700, consumables, currency: Books.Dollar, department: first), Wants("order:2", 9_000, consumables, currency: Books.Cedi, department: second)], FinanceCommitmentStage.Ordered));
        Assert.Equal((FinanceBudgetOutcome.Within, true), (answer.Outcome, answer.Held)); Assert.Equal([700m, 900m], answer.Lines.Select(line => line.Amount));
        Assert.Equal((5_300m, 11_100m), (await Free(quality), await Free(plant)));
    }

    protected async Task A_budget_is_approved_by_another_person_and_then_never_changes()
    {
        await Books.Account("Bank", FinanceAccountType.Asset); consumables = await Books.Account("Consumables", FinanceAccountType.Expense); var travel = await Books.Account("Travel", FinanceAccountType.Expense);
        var request = New(); var id = Good(await Budgets(b => b.Create(Books.Company, request, Books.Maker)));
        Assert.Equal(id, Good(await Budgets(b => b.Create(Books.Company, request, Books.Maker))));
        Refused(await Budgets(b => b.Submit(Books.Company, id, false, new() { Version = 0 }, Books.Maker)), "FinanceLedger.BudgetLines");
        Good(await Budgets(b => b.SetLine(Books.Company, id, false, new() { AccountId = consumables, Total = 1_000, Version = 0 }, Books.Maker)));
        var first = (await See(id)).Lines.Single(); Assert.Equal((1_000m, 83.33m), (first.Total, first.Months[0])); Assert.All(first.Months, month => Assert.InRange(month, 83.33m, 83.34m));
        Refused(await Budgets(b => b.SetLine(Books.Company, id, false, new() { AccountId = travel, Total = 5, Version = 0 }, Books.Maker)), "FinanceLedger.Changed");
        Refused(await Budgets(b => b.SetLine(Books.Company, id, false, new() { AccountId = Books.Accounts["Bank"], Total = 5, Version = 1 }, Books.Maker)), "FinanceLedger.Account");
        await Line(id, travel, null, Even(1_200));
        Refused(await Approve(id), "FinanceLedger.Decided");
        // Whoever changed a line cannot approve it either.
        Good(await Budgets(b => b.SetLine(Books.Company, id, false, new() { AccountId = travel, Months = Even(2_400), Version = 2 }, Books.Checker)));
        Good(await Budgets(b => b.Submit(Books.Company, id, false, new() { Version = 3 }, Books.Maker)));
        Refused(await Approve(id), "FinanceLedger.OwnWork"); Refused(await Approve(id, who: Books.Maker), "FinanceLedger.OwnWork"); Refused(await Approve(id, FinanceBudgetTask.Forecast), "FinanceLedger.Budget");
        Assert.True((await See(id, Books.Checker)).OwnWork);
        var third = await Books.Person(Keys); Good(await Books.Setup(s => s.SetMembers(Books.Company, new() { UserIds = [Books.Maker, Books.Checker, third] }, Books.Maker)));
        Assert.False((await See(id, third)).OwnWork); Good(await Approve(id, who: third));
        Refused(await Budgets(b => b.SetLine(Books.Company, id, false, new() { AccountId = travel, Total = 5, Version = 5 }, Books.Maker)), "FinanceLedger.BudgetFixed");

        // A change is a new version with a reason. The first one stays as it was.
        Refused(await Budgets(b => b.Create(Books.Company, New(), Books.Maker)), "FinanceLedger.Reason");
        var next = Good(await Budgets(b => b.Create(Books.Company, New(reason: "One site less"), Books.Maker))); var late = Good(await Budgets(b => b.Create(Books.Company, New(reason: "Another idea"), Books.Maker)));
        await Line(next, travel, null, Even(1_200)); var gone = (await See(next)).Lines.Single(line => line.AccountId == consumables);
        Good(await Budgets(b => b.RemoveLine(Books.Company, next, false, gone.Id, 1, Books.Maker)));
        var shown = await See(next);
        Assert.Equal((FinanceBudgetKind.Revision, 1_200m, (decimal?)2_400m, 1_000m), (shown.Kind, shown.Lines.Single().Total, shown.Lines.Single().Before, shown.Removed.Single().Total));
        Good(await Budgets(b => b.Submit(Books.Company, next, false, new() { Version = 2 }, Books.Maker))); Good(await Approve(next));
        Refused(await Budgets(b => b.Submit(Books.Company, late, false, new() { Version = 0 }, Books.Maker)), "FinanceLedger.BudgetOvertaken");
        Good(await Budgets(b => b.Discard(Books.Company, late, false, new() { Version = 0 }, Books.Maker)));
        var row = Good(await Figures(f => f.Compare(Books.Company, Year, 1, 12, null, false, Books.Maker))).Rows.Single(item => item.AccountId == travel);
        Assert.Equal((2_400m, 1_200m), (row.Original, row.Budget)); Assert.Equal(3_400, (await See(id)).Costs);
        var list = Good(await Budgets(b => b.List(Books.Company, Year, null, null, 1, 20, Books.Maker)));
        Assert.Equal([(3, false), (2, true), (1, false)], list.Data.Select(item => (item.Number, item.IsCurrent)));
    }

    protected async Task A_move_keeps_the_total_and_takes_only_what_is_there()
    {
        await Books.Account("Bank", FinanceAccountType.Asset); consumables = await Books.Account("Consumables", FinanceAccountType.Expense); var travel = await Books.Account("Travel", FinanceAccountType.Expense); var sales = await Books.Account("Sales", FinanceAccountType.Income);
        List<decimal> July(decimal amount) => [.. Enumerable.Range(1, 12).Select(month => month == 7 ? amount : 0)];
        CreateFinanceBudgetTransferRequest Move(decimal amount, Guid? to = null, string reason = "More visits") => new() { RequestId = Guid.NewGuid(), Year = Year, Reason = reason, FromAccountId = consumables, ToAccountId = to ?? travel, Months = July(amount) };
        Task<Result<Guid>> Send(CreateFinanceBudgetTransferRequest request) => Budgets(b => b.CreateTransfer(Books.Company, request, Books.Maker));
        Refused(await Send(Move(5)), "FinanceLedger.NoBudget");
        var first = await Approved((consumables, null, Even(12_000)), (sales, null, Even(24_000)));
        Refused(await Send(Move(1_000.01m)), "FinanceLedger.TransferAmount"); Refused(await Send(Move(5, sales)), "FinanceLedger.Transfer"); Refused(await Send(Move(5, consumables)), "FinanceLedger.Transfer"); Refused(await Send(Move(5, reason: null)), "FinanceLedger.Reason");
        var one = Good(await Send(Move(600))); var two = Good(await Send(Move(600)));
        Refused(await Approve(one), "FinanceLedger.Budget"); Refused(await Approve(one, FinanceBudgetTask.Transfer, Books.Maker), "FinanceLedger.OwnWork");
        Good(await Approve(one, FinanceBudgetTask.Transfer));
        // The second one was possible when it was asked for, and is not any more.
        Refused(await Approve(two, FinanceBudgetTask.Transfer), "FinanceLedger.TransferAmount");
        Good(await Budgets(b => b.Reject(Books.Company, two, FinanceBudgetTask.Transfer, new() { Reason = "Used up" }, Books.Checker)));
        var after = await See(one); Assert.Equal((12_000m, first, true), (after.Costs, after.BasedOn.Id, after.IsCurrent));
        Assert.Equal((400m, 600m), (after.Lines.Single(line => line.AccountId == consumables).Months[6], after.Lines.Single(line => line.AccountId == travel).Months[6]));
        Assert.Equal(600, after.Moves.Single().Total);
    }

    protected async Task Actual_figures_equal_the_ledger_for_every_account_and_month()
    {
        await Books.PharmaceuticalExample();
        var known = Good(await Books.Setup(s => s.Accounts(Books.Company, Books.Maker))).Where(item => item.Type is FinanceAccountType.Income or FinanceAccountType.Expense).ToList();
        for (var month = 1; month <= 12; month++)
        {
            var (from, to) = (new DateOnly(Year, month, 1), new DateOnly(Year, month, 1).AddMonths(1).AddDays(-1));
            var rows = Good(await Figures(f => f.Compare(Books.Company, Year, month, month, null, false, Books.Maker))).Rows;
            var profit = 0m;
            foreach (var account in known)
            {
                await using var db = Books.Open();
                var moves = Good(await new FinanceStatements(db).Movements(Books.Company, account.Id, from, to, 1, 100, Books.Maker));
                var posted = account.Type == FinanceAccountType.Income ? moves.Credit - moves.Debit : moves.Debit - moves.Credit;
                Assert.Equal(posted, rows.SingleOrDefault(row => row.AccountId == account.Id)?.Actual ?? 0);
                Assert.Equal(posted, Good(await Figures(f => f.Months(Books.Company, Year, account.Id, null, false, false, Books.Maker))).Months[month - 1].Actual);
                profit += account.Type == FinanceAccountType.Income ? posted : -posted;
            }
            Assert.Equal(profit, rows[^1].Actual);
        }
    }

    protected async Task Moving_the_profit_of_a_year_is_no_cost_or_income_of_the_next()
    {
        var id = Books.Company = await Company("pharmaceutical", Books.Dollar);
        var accounts = Good(await Books.Setup(s => s.Accounts(id, Books.Maker))); Books.Accounts.Clear(); foreach (var item in accounts) Books.Accounts[item.Name] = item.Id;
        var (cost, bank) = (accounts.First(item => item.Name == "Administration"), accounts.First(item => item.Role == FinanceAccountRole.Bank));
        await Books.Post(id, new(2026, 12, 5), Books.Dr(cost.Name, 700), Books.Cr(bank.Name, 700));
        await CloseYear(id);
        await using (var db = Books.Open()) Good(await new FinanceYears(db).OpenNext(id, 2027, Books.Maker));
        Guid moved; await using (var db = Books.Open()) moved = Good(await new FinanceYears(db).Transfer(id, 2026, Books.Maker));
        Good(await Books.Ledger(l => l.Approve(id, moved, Books.Checker)));
        async Task<decimal> Spent(int year) => Good(await Figures(f => f.Compare(id, year, 1, 12, null, false, Books.Maker))).Rows.SingleOrDefault(row => row.AccountId == cost.Id)?.Actual ?? 0;
        Assert.Equal((700m, 0m), (await Spent(2026), await Spent(2027)));
        await using (var db = Books.Open())
        {
            var lines = await new FinanceStatements(db).Movements(id, cost.Id, new(2027, 1, 1), new(2027, 1, 31), 1, 20, Books.Maker);
            var own = await new FinanceStatements(db).Movements(id, cost.Id, new(2027, 1, 1), new(2027, 1, 31), 1, 20, Books.Maker, withoutYearTransfer: true);
            Assert.Equal((1, 0), (Good(lines).TotalRecordCount, Good(own).TotalRecordCount));
        }
        // Next year starts from what was really posted, five percent more.
        var request = New(2027, start: FinanceBudgetStart.LastYear); request.ChangePercent = 5;
        Assert.Equal((735m, 735m), ((await See(Good(await Budgets(b => b.Create(id, request, Books.Maker))))).Lines.Single().Total, 700m * 1.05m));
        Refused(await Budgets(b => b.Create(id, New(2040), Books.Maker)), "FinanceLedger.BudgetYear");
    }

    protected async Task A_forecast_starts_from_what_was_posted_and_never_allows_spending()
    {
        var quality = await ExampleK();
        var id = Good(await Budgets(b => b.CreateForecast(Books.Company, new() { RequestId = Guid.NewGuid(), Year = Year, Name = "After March", ActualMonths = 3 }, Books.Maker)));
        var line = (await See(id)).Lines.Single(); Assert.Equal([0, 0, 41_000, 10_000], line.Months.Take(4)); Assert.Equal(131_000, line.Total);
        Refused(await Budgets(b => b.Submit(Books.Company, id, false, new() { Version = 0 }, Books.Maker)), "FinanceLedger.Budget");
        await Line(id, consumables, quality, Even(600_000), forecast: true);
        Good(await Budgets(b => b.Submit(Books.Company, id, true, new() { Version = 1 }, Books.Maker)));
        Refused(await Approve(id), "FinanceLedger.Budget"); Refused(await Approve(id, FinanceBudgetTask.Forecast, Books.Maker), "FinanceLedger.OwnWork"); Good(await Approve(id, FinanceBudgetTask.Forecast));
        Assert.Equal(4_000, await Free(quality));
        var row = Good(await Figures(f => f.Compare(Books.Company, Year, 1, 12, null, false, Books.Maker))).Rows.Single(item => item.AccountId == consumables);
        Assert.Equal((120_000m, (decimal?)600_000m), (row.YearBudget, row.YearForecast));
    }

    protected async Task A_file_with_bad_rows_loads_nothing_and_names_each()
    {
        await Books.Account("Bank", FinanceAccountType.Asset); consumables = await Books.Account("Consumables", FinanceAccountType.Expense); var quality = await Centre("QC");
        var (bank, cost) = ("1000", "1001");
        var id = Good(await Budgets(b => b.Create(Books.Company, New(), Books.Maker))); await Line(id, consumables, null, Even(12));
        FinanceBudgetImportRow Row(int row, string account, string centre, string january = "1,000.50") => new() { Row = row, Account = account, CostCentre = centre, Months = [january, .. Enumerable.Repeat("", 11)] };
        async Task<FinanceBudgetImportDto> Load(params FinanceBudgetImportRow[] rows) { var version = (await See(id)).Version; return Good(await Budgets(b => b.Import(Books.Company, id, new() { Version = version, Rows = [.. rows] }, Books.Maker))); }
        var bad = await Load(Row(2, cost, "qc"), Row(3, "9999", ""), Row(4, cost, "XX"), Row(5, bank, ""), Row(6, cost, "", "ten"), Row(7, cost, "QC"));
        Assert.Equal([3, 4, 5, 6, 7], bad.Problems.Select(item => item.Row)); Assert.Equal(0, bad.Loaded); Assert.Equal(12, (await See(id)).Lines.Single().Total);
        Assert.Contains("There is no account 9999", bad.Problems[0].Reason);
        Assert.Equal(2, (await Load(Row(2, cost, "qc"), Row(3, cost, "", "-7"))).Loaded);
        var file = Good(await Budgets(b => b.Export(Books.Company, id, Books.Maker)));
        Assert.Equal([(null, -7m), ("QC", 1_000.50m)], file.Budget.Lines.Select(line => (line.CostCentreCode, line.Total))); Assert.Equal((FinanceStatements.Notice, "Ledger Person"), (file.Notice, file.ExportedBy));
    }

    protected async Task A_manager_sees_only_the_cost_centres_they_answer_for()
    {
        await Books.Account("Bank", FinanceAccountType.Asset); consumables = await Books.Account("Consumables", FinanceAccountType.Expense);
        var manager = await Books.Person(PermissionKeys.CanViewFinanceOwnBudget); Good(await Books.Setup(s => s.SetMembers(Books.Company, new() { UserIds = [Books.Maker, Books.Checker, manager] }, Books.Maker)));
        var own = await Centre("QC", manager: manager); var other = await Centre("LAB");
        await Approved((consumables, own, Even(120)), (consumables, other, Even(1_200)), (consumables, null, Even(12_000)));
        var shown = Good(await Figures(f => f.Compare(Books.Company, Year, 1, 12, null, true, manager)));
        Assert.Equal((120m, 1), (shown.Rows.Single(row => row.AccountId == consumables).Budget, shown.CostCentres.Count));
        Refused(await Figures(f => f.Compare(Books.Company, Year, 1, 12, other, true, manager)), "FinanceLedger.CostCentre"); Refused(await Figures(f => f.Months(Books.Company, Year, consumables, other, false, true, manager)), "FinanceLedger.CostCentre");
        Refused(await Figures(f => f.Compare(Books.Company, Year, 1, 12, null, true, Books.Checker)), "FinanceLedger.CostCentre");
        Refused(await Figures(f => f.Compare(Books.Company, Year, 7, 6, null, false, Books.Maker)), "FinanceLedger.BudgetMonths");
    }

    protected async Task A_company_may_let_one_person_decide_and_choose_how_far_ahead_it_plans()
    {
        await Books.Account("Bank", FinanceAccountType.Asset); consumables = await Books.Account("Consumables", FinanceAccountType.Expense);
        var before = await Submitted(New(), (consumables, null, Even(120)));
        async Task Set(string key, string value) { var change = Good(await Settings(s => s.Ask(Books.Company, new() { Key = key, Value = value, Reason = "Small team" }, Books.Maker))); Good(await Settings(s => s.Decide(Books.Company, change, FinanceDecision.Approved, null, Books.Checker))); }
        foreach (var key in new[] { FinanceBudgetSettings.Budget, FinanceBudgetSettings.Transfer, FinanceBudgetSettings.Forecast, FinanceBudgetSettings.Rule }) await Set(key, "off");
        // It keeps the rule it was made under.
        Refused(await Approve(before, who: Books.Maker), "FinanceLedger.OwnWork"); Good(await Approve(before));
        Good(await Approve(await Submitted(New(reason: "Less"), (consumables, null, Even(60))), who: Books.Maker));
        var forecast = Good(await Budgets(b => b.CreateForecast(Books.Company, new() { RequestId = Guid.NewGuid(), Year = Year, Name = "Forecast" }, Books.Maker)));
        Good(await Budgets(b => b.Submit(Books.Company, forecast, true, new(), Books.Maker))); Good(await Approve(forecast, FinanceBudgetTask.Forecast, Books.Maker));
        var travel = await Books.Account("Travel", FinanceAccountType.Expense);
        Good(await Approve(Good(await Budgets(b => b.CreateTransfer(Books.Company, new() { RequestId = Guid.NewGuid(), Year = Year, Reason = "Trip", FromAccountId = consumables, ToAccountId = travel, Months = Even(12) }, Books.Maker))), FinanceBudgetTask.Transfer, Books.Maker));
        var rule = Good(await Control(c => c.SetRule(Books.Company, new() { Action = FinanceBudgetAction.Stop, FromDate = June, Reason = "Now" }, Books.Maker)));
        Assert.True(Good(await Control(c => c.Rules(Books.Company, Books.Maker))).Single().OwnMayApprove);
        Good(await Control(c => c.DecideRule(Books.Company, rule, FinanceDecision.Approved, null, Books.Maker)));
        var far = DateTime.UtcNow.Year + 6; Refused(await Budgets(b => b.Create(Books.Company, New(far), Books.Maker)), "FinanceLedger.BudgetYear");
        await Set(FinanceBudgetSettings.YearsAhead, "6"); Good(await Budgets(b => b.Create(Books.Company, New(far), Books.Maker)));
    }

    protected async Task Every_budget_action_needs_its_own_key_and_membership()
    {
        await Books.Account("Bank", FinanceAccountType.Asset); consumables = await Books.Account("Consumables", FinanceAccountType.Expense);
        var none = Guid.NewGuid(); var c = Books.Company; var outsider = await Books.Person(Keys);
        Dictionary<string, Func<Guid, Task<Result<Guid>>>> actions = new()
        {
            [PermissionKeys.CanCreateFinanceBudget] = who => Budgets(b => b.Create(c, New(), who)),
            [PermissionKeys.CanEditFinanceBudget] = who => Budgets(b => b.SetLine(c, none, false, new(), who)),
            [PermissionKeys.CanSubmitFinanceBudget] = who => Budgets(b => b.Submit(c, none, false, new(), who)),
            [PermissionKeys.CanApproveFinanceBudget] = who => Budgets(b => b.Approve(c, none, FinanceBudgetTask.Budget, who)),
            [PermissionKeys.CanRejectFinanceBudget] = who => Budgets(b => b.Reject(c, none, FinanceBudgetTask.Budget, new() { Reason = "No" }, who)),
            [PermissionKeys.CanCreateFinanceBudgetTransfer] = who => Budgets(b => b.CreateTransfer(c, new(), who)),
            [PermissionKeys.CanApproveFinanceBudgetTransfer] = who => Budgets(b => b.Approve(c, none, FinanceBudgetTask.Transfer, who)),
            [PermissionKeys.CanRejectFinanceBudgetTransfer] = who => Budgets(b => b.Reject(c, none, FinanceBudgetTask.Transfer, new() { Reason = "No" }, who)),
            [PermissionKeys.CanCreateFinanceForecast] = who => Budgets(b => b.CreateForecast(c, new(), who)),
            [PermissionKeys.CanEditFinanceForecast] = who => Budgets(b => b.Discard(c, none, true, new(), who)),
            [PermissionKeys.CanSubmitFinanceForecast] = who => Budgets(b => b.Submit(c, none, true, new(), who)),
            [PermissionKeys.CanApproveFinanceForecast] = who => Budgets(b => b.Approve(c, none, FinanceBudgetTask.Forecast, who)),
            [PermissionKeys.CanRejectFinanceForecast] = who => Budgets(b => b.Reject(c, none, FinanceBudgetTask.Forecast, new() { Reason = "No" }, who)),
            [PermissionKeys.CanEditFinanceBudgetRules] = who => Control(b => b.SetRule(c, new(), who)),
            [PermissionKeys.CanApproveFinanceBudgetRules] = who => Control(b => b.DecideRule(c, none, FinanceDecision.Approved, null, who)),
            [PermissionKeys.CanRejectFinanceBudgetRules] = who => Control(b => b.DecideRule(c, none, FinanceDecision.Rejected, new() { Reason = "No" }, who)),
        };
        List<Guid> people = [Books.Maker, Books.Checker]; Dictionary<string, (Guid With, Guid Without)> staff = [];
        foreach (var key in actions.Keys.Append(PermissionKeys.CanImportFinanceBudget)) { staff[key] = (await Books.Person(key), await Books.Person([.. Keys.Where(item => item != key)])); people.AddRange([staff[key].With, staff[key].Without]); }
        Good(await Books.Setup(s => s.SetMembers(c, new() { UserIds = people }, Books.Maker)));
        foreach (var (key, act) in actions)
        {
            Refused(await act(staff[key].Without), "FinanceLedger.Permission"); Refused(await act(outsider), "FinanceLedger.Company");
            var allowed = await act(staff[key].With); if (allowed.IsFailure) Assert.DoesNotContain(allowed.Errors[0].Code, new[] { "FinanceLedger.Permission", "FinanceLedger.Company" });
        }
        Refused(await Budgets(b => b.Import(c, none, new(), staff[PermissionKeys.CanImportFinanceBudget].Without)), "FinanceLedger.Permission"); Refused(await Budgets(b => b.Import(c, none, new(), staff[PermissionKeys.CanImportFinanceBudget].With)), "FinanceLedger.Budget");
        Refused(await Budgets(b => b.List(c, null, null, null, 1, 20, outsider)), "FinanceLedger.Company"); Refused(await Budgets(b => b.Budget(c, none, outsider)), "FinanceLedger.Company"); Refused(await Budgets(b => b.Export(c, none, outsider)), "FinanceLedger.Company");
        Refused(await Figures(f => f.Compare(c, Year, 1, 12, null, false, outsider)), "FinanceLedger.Company"); Refused(await Figures(f => f.Months(c, Year, consumables, null, false, false, outsider)), "FinanceLedger.Company");
        Refused(await Control(b => b.Rules(c, outsider)), "FinanceLedger.Company"); Refused(await Control(b => b.Commitments(c, null, 1, 20, outsider)), "FinanceLedger.Company");
    }

    protected async Task Emptying_a_practice_company_takes_its_budgets_and_keeps_its_cost_centres()
    {
        await ExampleK(); await Rule(FinanceBudgetAction.Warn);
        await using (var db = Books.Open()) await db.FinanceCompanies.Where(item => item.Id == Books.Company && item.Kind == FinanceCompanyKind.Practice).SingleAsync();
        Good(await Practice(p => p.Reset(Books.Company, Books.Maker)));
        await using var after = Books.Open(); var id = Books.Company;
        Assert.Equal((0, 0, 1, 1), (await after.FinanceBudgets.CountAsync(item => item.CompanyId == id), await after.FinanceCommitments.CountAsync(item => item.CompanyId == id), await after.FinanceCostCentres.CountAsync(item => item.CompanyId == id), await after.FinanceBudgetRules.CountAsync(item => item.CompanyId == id)));
    }
}

public class FinanceBudgetTests : FinanceBudgetRules, IAsyncLifetime
{
    private readonly DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
    public Task InitializeAsync() { Books = new(options); return Books.Start(); }
    public Task DisposeAsync() => Task.CompletedTask;
    private protected override async Task CloseYear(Guid company)
    {
        await using var db = Books.Open();
        foreach (var month in await db.FinancePeriods.Where(item => item.CompanyId == company && item.Year == 2026).ToListAsync()) month.Status = FinancePeriodStatus.Closed;
        await db.SaveChangesAsync();
    }

    [Fact] public Task Example_K() => Example_K_keeps_the_same_money_free_at_every_step();
    [Fact] public Task Warning() => Going_over_warns_and_holds_only_with_a_reason();
    [Fact] public Task Stop() => A_stop_needs_another_person_with_the_key_and_a_reason();
    [Fact] public Task Rules() => A_rule_counts_from_its_day_once_another_person_approves_it();
    [Fact] public Task Basis() => The_months_compared_and_the_tolerance_are_the_choice_of_the_company();
    [Fact] public Task Cannot_check() => What_cannot_be_checked_is_said_and_listed();
    [Fact] public Task Departments() => One_order_for_two_departments_uses_the_budget_of_each();
    [Fact] public Task Versions() => A_budget_is_approved_by_another_person_and_then_never_changes();
    [Fact] public Task Moves() => A_move_keeps_the_total_and_takes_only_what_is_there();
    [Fact] public Task Actuals() => Actual_figures_equal_the_ledger_for_every_account_and_month();
    [Fact] public Task Year_end() => Moving_the_profit_of_a_year_is_no_cost_or_income_of_the_next();
    [Fact] public Task Forecasts() => A_forecast_starts_from_what_was_posted_and_never_allows_spending();
    [Fact] public Task Files() => A_file_with_bad_rows_loads_nothing_and_names_each();
    [Fact] public Task Managers() => A_manager_sees_only_the_cost_centres_they_answer_for();
    [Fact] public Task Company_settings() => A_company_may_let_one_person_decide_and_choose_how_far_ahead_it_plans();
    [Fact] public Task Keys_and_membership() => Every_budget_action_needs_its_own_key_and_membership();
}

public class FinanceBudgetPostgresTests(FinanceLedgerDatabase database) : FinanceBudgetRules, IClassFixture<FinanceLedgerDatabase>
{
    private async Task Run(Func<Task> rule) { Books = new(database.Options); await Books.Start(); await rule(); }
    private protected override async Task CloseYear(Guid company) { for (var month = 1; month <= 12; month++) await FinanceLedgerDatabase.Close(database.Options, company, month, Books.Checker); }

    [FinanceLedgerPostgresFact] public Task Example_K() => Run(Example_K_keeps_the_same_money_free_at_every_step);
    [FinanceLedgerPostgresFact] public Task Warning() => Run(Going_over_warns_and_holds_only_with_a_reason);
    [FinanceLedgerPostgresFact] public Task Stop() => Run(A_stop_needs_another_person_with_the_key_and_a_reason);
    [FinanceLedgerPostgresFact] public Task Rules() => Run(A_rule_counts_from_its_day_once_another_person_approves_it);
    [FinanceLedgerPostgresFact] public Task Basis() => Run(The_months_compared_and_the_tolerance_are_the_choice_of_the_company);
    [FinanceLedgerPostgresFact] public Task Cannot_check() => Run(What_cannot_be_checked_is_said_and_listed);
    [FinanceLedgerPostgresFact] public Task Departments() => Run(One_order_for_two_departments_uses_the_budget_of_each);
    [FinanceLedgerPostgresFact] public Task Versions() => Run(A_budget_is_approved_by_another_person_and_then_never_changes);
    [FinanceLedgerPostgresFact] public Task Moves() => Run(A_move_keeps_the_total_and_takes_only_what_is_there);
    [FinanceLedgerPostgresFact] public Task Actuals() => Run(Actual_figures_equal_the_ledger_for_every_account_and_month);
    [FinanceLedgerPostgresFact] public Task Year_end() => Run(Moving_the_profit_of_a_year_is_no_cost_or_income_of_the_next);
    [FinanceLedgerPostgresFact] public Task Forecasts() => Run(A_forecast_starts_from_what_was_posted_and_never_allows_spending);
    [FinanceLedgerPostgresFact] public Task Files() => Run(A_file_with_bad_rows_loads_nothing_and_names_each);
    [FinanceLedgerPostgresFact] public Task Managers() => Run(A_manager_sees_only_the_cost_centres_they_answer_for);
    [FinanceLedgerPostgresFact] public Task Company_settings() => Run(A_company_may_let_one_person_decide_and_choose_how_far_ahead_it_plans);
    [FinanceLedgerPostgresFact] public Task Keys_and_membership() => Run(Every_budget_action_needs_its_own_key_and_membership);
    [FinanceLedgerPostgresFact] public Task Practice_company() => Run(Emptying_a_practice_company_takes_its_budgets_and_keeps_its_cost_centres);

    [FinanceLedgerPostgresFact]
    public Task Two_requests_at_once_cannot_use_the_same_money() => Run(async () =>
    {
        var quality = await ExampleK(); var account = Books.Accounts["Consumables"];
        var answers = await Task.WhenAll(Enumerable.Range(1, 6).Select(number => Hold(Step($"together-{number}", [Wants($"together:{number}", 3_000, account, quality, Books.Dollar)]))));
        Assert.Single(answers, answer => answer is { Held: true, Outcome: FinanceBudgetOutcome.Within });
        Assert.Equal(5, answers.Count(answer => answer is { Held: false, Outcome: FinanceBudgetOutcome.Warning }));
    });

    [FinanceLedgerPostgresFact]
    public Task The_hold_is_lost_with_the_work_of_the_caller() => Run(async () =>
    {
        var quality = await ExampleK(); var account = Books.Accounts["Consumables"];
        await using (var db = database.Open())
        {
            await using var work = await db.Database.BeginTransactionAsync();
            Assert.True(Good(await Control(db).Hold(Books.Company, Step("undone", [Wants("undone", 1_000, account, quality, Books.Dollar)]))).Held);
        }
        Assert.Equal(4_000, await Free(quality));
    });

    [FinanceLedgerPostgresFact]
    public Task Direct_sql_cannot_get_round_the_rules() => Run(async () =>
    {
        async Task Stopped(string sql)
        {
            await using var db = database.Open();
            Assert.Equal("FL001", (await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync(sql))).SqlState);
        }
        await ExampleK(); var account = Books.Accounts["Consumables"]; var company = Books.Company;
        var next = await Submitted(New(reason: "Change")); var draft = Good(await Budgets(b => b.Create(company, New(reason: "Draft"), Books.Maker)));
        await Stopped($"""UPDATE "FinanceBudgets" SET "Name" = 'Other' WHERE "CompanyId" = '{company}' AND "Kind" = 0""");
        await Stopped($"""UPDATE "FinanceBudgets" SET "Status" = 2, "DecidedAt" = now(), "DecidedById" = '{Books.Maker}' WHERE "Id" = '{next}'""");
        await Stopped($"""UPDATE "FinanceBudgets" SET "Status" = 2, "DecidedAt" = now(), "DecidedById" = '{Books.Checker}' WHERE "Id" = '{draft}'""");
        await Stopped($"""UPDATE "FinanceBudgets" SET "Status" = 3, "DecidedAt" = now(), "DecidedById" = '{Books.Checker}' WHERE "Id" = '{next}'""");
        await Stopped($"""UPDATE "FinanceBudgetLines" SET "Months" = '[1,1,1,1,1,1,1,1,1,1,1,1]' WHERE "BudgetId" = '{next}'""");
        await Stopped($"""DELETE FROM "FinanceBudgetLines" WHERE "BudgetId" = '{next}'"""); await Stopped($"""DELETE FROM "FinanceBudgets" WHERE "Id" = '{next}'""");
        await Stopped($"""INSERT INTO "FinanceBudgetLines" ("Id", "BudgetId", "AccountId", "Months", "ChangedById") VALUES (gen_random_uuid(), '{draft}', '{Books.Accounts["Bank"]}', '[1,1,1,1,1,1,1,1,1,1,1,1]', '{Books.Maker}')""");
        await Stopped($"""UPDATE "FinanceCommitments" SET "Amount" = 1 WHERE "CompanyId" = '{company}'"""); await Stopped($"""DELETE FROM "FinanceCommitments" WHERE "CompanyId" = '{company}'""");
        var rule = Good(await Control(c => c.SetRule(company, new() { Action = FinanceBudgetAction.Stop, FromDate = June, Reason = "Now" }, Books.Maker)));
        await Stopped($"""UPDATE "FinanceBudgetRules" SET "Status" = 1, "DecidedAt" = now(), "DecidedById" = '{Books.Maker}' WHERE "Id" = '{rule}'"""); await Stopped($"""UPDATE "FinanceBudgetRules" SET "Action" = 0 WHERE "Id" = '{rule}'"""); await Stopped($"""DELETE FROM "FinanceBudgetRules" WHERE "Id" = '{rule}'""");
        await Stopped($"""
            INSERT INTO "FinanceCommitments" ("Id", "CompanyId", "SourceKey", "StepKey", "Order", "Stage", "IsRelease", "AccountId", "Date", "Amount", "CurrencyAmount", "Outcome", "Reason", "ApprovedOverById", "CreatedAt", "CreatedById")
            VALUES (gen_random_uuid(), '{company}', 'x', 'x', 1, 0, false, '{account}', '2026-06-01', 5, 5, 4, 'Because', '{Books.Maker}', now(), '{Books.Maker}')
            """);
    });
}
