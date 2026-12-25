using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;
using static APP.Tests.FinanceLedger.FinanceLedgerFixture;

namespace APP.Tests.FinanceLedger;

public class FinancePayrollTests : FinancePayrollRules, IAsyncLifetime
{
    public Task InitializeAsync()
    {
        Books = new(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        return Books.Start();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact] public Task Rule_cost_centres() => The_cost_of_a_department_goes_to_its_cost_centre();
    [Fact] public Task Rule_example_R_balances_and_goes_to_its_accounts() => Example_R_balances_and_goes_to_its_accounts();
    [Fact] public Task Rule_net_pay_paid_at_another_rate_is_an_exchange_gain() => Net_pay_paid_at_another_rate_is_an_exchange_gain();
    [Fact] public Task Rule_a_cancelled_run_is_shown_and_reversed_and_can_come_in_again() => A_cancelled_run_is_shown_and_reversed_and_can_come_in_again();
    [Fact] public Task Rule_the_same_payroll_never_posts_twice() => The_same_payroll_never_posts_twice();
    [Fact] public Task Rule_someone_who_moves_department_leaves_the_old_month_as_it_was() => Someone_who_moves_department_leaves_the_old_month_as_it_was();
    [Fact] public Task Rule_a_run_that_changed_since_it_came_in_is_not_approved() => A_run_that_changed_since_it_came_in_is_not_approved();
    [Fact] public Task Rule_no_answer_and_no_ledger_record_holds_a_person_or_one_pay() => No_answer_and_no_ledger_record_holds_a_person_or_one_pay();
    [Fact] public Task Rule_few_people_are_joined_before_anything_is_saved() => Few_people_are_joined_before_anything_is_saved();
    [Fact] public Task Rule_a_loan_closes_when_payroll_took_the_rest_and_too_much_is_shown() => A_loan_closes_when_payroll_took_the_rest_and_too_much_is_shown();
    [Fact] public Task Rule_a_payment_that_differs_from_the_debt_is_stopped() => A_payment_that_differs_from_the_debt_is_stopped();
    [Fact] public Task Rule_a_correction_lowers_or_adds_to_what_is_owed() => A_correction_lowers_or_adds_to_what_is_owed();
    [Fact] public Task Rule_a_sheet_is_refused_as_a_whole_and_says_what_is_wrong_without_repeating_it() => A_sheet_is_refused_as_a_whole_and_says_what_is_wrong_without_repeating_it();
    [Fact] public Task Rule_what_is_set_aside_for_leave_follows_the_amount_owed() => What_is_set_aside_for_leave_follows_the_amount_owed();
    [Fact] public Task Rule_amounts_set_aside_are_posted_in_the_order_of_their_days() => Amounts_set_aside_are_posted_in_the_order_of_their_days();
    [Fact] public Task Rule_the_actual_cost_of_labour_stands_beside_the_rate_and_changes_nothing() => The_actual_cost_of_labour_stands_beside_the_rate_and_changes_nothing();
    [Fact] public Task Rule_the_smallest_group_changes_only_when_another_person_agrees() => The_smallest_group_changes_only_when_another_person_agrees();
    [Fact] public Task Rule_the_setup_refuses_what_could_not_be_posted() => The_setup_refuses_what_could_not_be_posted();
    [Fact] public Task Rule_each_step_needs_its_own_key_and_membership() => Each_step_needs_its_own_key_and_membership();
    /// <summary>A fingerprint may hold any digits by chance. The same digits anywhere else are still found.</summary>
    [Fact]
    public void The_search_for_a_figure_skips_fingerprints_only()
    {
        List<Person> people = [new(Guid.NewGuid(), "Zyxfirst", "Zyxlast", "ZYX-1", new() { Id = Guid.NewGuid(), NetPay = 803m, BasicSalary = 98_765m, TotalAllowances = 98_765m, TotalAdditions = 98_765m, GrossPay = 98_765m, PayeTax = 98_765m, SsnitEmployeeContribution = 98_765m, SsnitEmployerContribution = 98_765m, Tier2Contribution = 98_765m, TotalDeductions = 98_765m })];
        var print = "AB803C".PadRight(64, 'D');
        NoPerson("A row", $$"""{"Fingerprint": "{{print}}"}""", people);
        foreach (var text in new[] { $$"""{"Fingerprint": "{{print}}", "Amount": 803.00}""", $$"""{"Note": "AB803C"}""", $$"""{"Note": "{{print}}D"}""" })
            Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => NoPerson("A row", text, people));
    }
    [Theory, InlineData(110), InlineData(111), InlineData(112)] public Task Rule_random_months(int seed) => Random_months_equal_the_ledger_on_every_day(seed);
}

/// <summary>The same rules on real PostgreSQL, with the tables and triggers made by the migrations.</summary>
public class FinancePayrollPostgresTests(FinanceLedgerDatabase database) : FinancePayrollRules, IClassFixture<FinanceLedgerDatabase>
{
    private async Task Run(Func<Task> rule) { Books = new(database.Options); await Books.Start(); await rule(); }

    [FinanceLedgerPostgresFact] public Task Rule_cost_centres() => Run(The_cost_of_a_department_goes_to_its_cost_centre);
    [FinanceLedgerPostgresFact] public Task Rule_example_R_balances_and_goes_to_its_accounts() => Run(Example_R_balances_and_goes_to_its_accounts);
    [FinanceLedgerPostgresFact] public Task Rule_net_pay_paid_at_another_rate_is_an_exchange_gain() => Run(Net_pay_paid_at_another_rate_is_an_exchange_gain);
    [FinanceLedgerPostgresFact] public Task Rule_a_cancelled_run_is_shown_and_reversed_and_can_come_in_again() => Run(A_cancelled_run_is_shown_and_reversed_and_can_come_in_again);
    [FinanceLedgerPostgresFact] public Task Rule_the_same_payroll_never_posts_twice() => Run(The_same_payroll_never_posts_twice);
    [FinanceLedgerPostgresFact] public Task Rule_someone_who_moves_department_leaves_the_old_month_as_it_was() => Run(Someone_who_moves_department_leaves_the_old_month_as_it_was);
    [FinanceLedgerPostgresFact] public Task Rule_a_run_that_changed_since_it_came_in_is_not_approved() => Run(A_run_that_changed_since_it_came_in_is_not_approved);
    [FinanceLedgerPostgresFact] public Task Rule_no_answer_and_no_ledger_record_holds_a_person_or_one_pay() => Run(No_answer_and_no_ledger_record_holds_a_person_or_one_pay);
    [FinanceLedgerPostgresFact] public Task Rule_few_people_are_joined_before_anything_is_saved() => Run(Few_people_are_joined_before_anything_is_saved);
    [FinanceLedgerPostgresFact] public Task Rule_a_loan_closes_when_payroll_took_the_rest_and_too_much_is_shown() => Run(A_loan_closes_when_payroll_took_the_rest_and_too_much_is_shown);
    [FinanceLedgerPostgresFact] public Task Rule_a_payment_that_differs_from_the_debt_is_stopped() => Run(A_payment_that_differs_from_the_debt_is_stopped);
    [FinanceLedgerPostgresFact] public Task Rule_a_correction_lowers_or_adds_to_what_is_owed() => Run(A_correction_lowers_or_adds_to_what_is_owed);
    [FinanceLedgerPostgresFact] public Task Rule_a_sheet_is_refused_as_a_whole_and_says_what_is_wrong_without_repeating_it() => Run(A_sheet_is_refused_as_a_whole_and_says_what_is_wrong_without_repeating_it);
    [FinanceLedgerPostgresFact] public Task Rule_what_is_set_aside_for_leave_follows_the_amount_owed() => Run(What_is_set_aside_for_leave_follows_the_amount_owed);
    [FinanceLedgerPostgresFact] public Task Rule_amounts_set_aside_are_posted_in_the_order_of_their_days() => Run(Amounts_set_aside_are_posted_in_the_order_of_their_days);
    [FinanceLedgerPostgresFact] public Task Rule_the_actual_cost_of_labour_stands_beside_the_rate_and_changes_nothing() => Run(The_actual_cost_of_labour_stands_beside_the_rate_and_changes_nothing);
    [FinanceLedgerPostgresFact] public Task Rule_the_smallest_group_changes_only_when_another_person_agrees() => Run(The_smallest_group_changes_only_when_another_person_agrees);
    [FinanceLedgerPostgresFact] public Task Rule_the_setup_refuses_what_could_not_be_posted() => Run(The_setup_refuses_what_could_not_be_posted);
    [FinanceLedgerPostgresFact] public Task Rule_each_step_needs_its_own_key_and_membership() => Run(Each_step_needs_its_own_key_and_membership);
    [FinanceLedgerPostgresFact] public Task Rule_random_months() => Run(() => Random_months_equal_the_ledger_on_every_day(20_260_110));

    /// <summary>Every column of every finance table is read as text, so a figure of one person has nowhere to hide.</summary>
    [FinanceLedgerPostgresFact]
    public Task No_finance_table_holds_a_person_or_one_pay() => Run(async () =>
    {
        var (id, run, _, people) = await ReadyRun();
        await Approve(id, Good(await Payrolls(p => p.ImportRun(id, Import(run), Books.Maker))));
        await using var db = database.Open();
        var tables = await db.Database.SqlQueryRaw<string>("""SELECT tablename::text AS "Value" FROM pg_tables WHERE schemaname = 'public' AND tablename LIKE 'Finance%'""").ToListAsync();
        Assert.Contains("FinancePayrolls", tables); Assert.Contains("FinanceEntryLines", tables);
        foreach (var table in tables)
            foreach (var row in await db.Database.SqlQueryRaw<string>($"""SELECT to_jsonb(item)::text AS "Value" FROM "{table}" item""").ToListAsync()) NoPerson(table, row, people);
    });

    [FinanceLedgerPostgresFact]
    public Task The_same_run_brought_in_and_approved_by_many_at_once_posts_once() => Run(async () =>
    {
        var (id, run, places, _) = await ReadyRun(); var other = await Ready();
        await using (var db = database.Open()) { foreach (var item in await db.FinancePayDepartments.Where(item => item.CompanyId == other).ToListAsync()) item.DepartmentId = places[item.Name == Production ? 0 : item.Name == Quality ? 1 : 2]; await db.SaveChangesAsync(); }
        var brought = await Task.WhenAll(Enumerable.Range(0, 12).Select(i => { var (company, request) = (i % 2 == 0 ? id : other, Import(run, $"PR-{i}")); return Payrolls(p => p.ImportRun(company, request, Books.Maker)); }));
        var made = Assert.Single(brought, answer => answer.IsSuccess).Value;
        await using var read = database.Open();
        var place = await read.FinancePayrolls.Where(item => item.Id == made).Select(item => item.CompanyId).SingleAsync();
        var approved = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Payrolls(p => p.Decide(place, made, true, null, Books.Checker))));
        Assert.Single(approved, answer => answer.IsSuccess);
        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => PostAll()));
        Assert.Equal(1, await read.FinanceEntries.CountAsync(item => (item.CompanyId == id || item.CompanyId == other) && item.Event.Type == FinanceEventType.PayrollApproved));
        await Agrees(place, MonthEnd, End);
    });

    [FinanceLedgerPostgresFact]
    public Task Direct_sql_cannot_approve_change_or_remove_a_payroll() => Run(async () =>
    {
        var id = await Ready(); var posted = await BringIn(id, "PR-01");
        var waiting = await Upload(id, Form("PR-02", Sheet((Quality, "BASIC", 10, 9_000)), 9_000, 10, new(2026, 2, 28)));
        var change = Good(await Setup(s => s.AskSmallestGroup(id, new() { SmallestGroup = 9, Reason = "X" }, Books.Maker)));
        var leave = Good(await Provisions(p => p.Create(id, new() { RequestId = Guid.NewGuid(), Date = MonthEnd, CurrencyId = Books.Dollar, Amount = 5, People = 50, Basis = "X" }, Books.Maker)));
        async Task Stopped(string sql, string state = "FL001")
        {
            await using var db = database.Open(); await using var transaction = await db.Database.BeginTransactionAsync();
            Assert.Equal((sql, state), (sql, (await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync(sql))).SqlState));
        }
        await Stopped($"""UPDATE "FinancePayrolls" SET "NetPay" = 1, "GrossPay" = 1, "Deductions" = 0 WHERE "Id" = '{posted.Id}'""");
        await Stopped($"""UPDATE "FinancePayrolls" SET "Status" = 3 WHERE "Id" = '{posted.Id}'""");
        await Stopped($"""UPDATE "FinancePayrolls" SET "Status" = 0 WHERE "Id" = '{posted.Id}'""");
        await Stopped($"""UPDATE "FinancePayrolls" SET "Status" = 1, "DecidedById" = '{Books.Checker}', "DecidedAt" = now() WHERE "Id" = '{waiting}'""");
        await Stopped($"""UPDATE "FinanceStaffProvisions" SET "Amount" = 6 WHERE "Id" = '{leave}'""");
        await Stopped($"""UPDATE "FinanceStaffProvisions" SET "Status" = 1, "DecidedById" = '{Books.Maker}', "DecidedAt" = now() WHERE "Id" = '{leave}'""");
        await Stopped($"""UPDATE "FinancePayrollGroupChanges" SET "Status" = 1, "DecidedById" = '{Books.Maker}', "DecidedAt" = now() WHERE "Id" = '{change}'""");
        await Stopped($"""UPDATE "FinancePayrollGroupChanges" SET "People" = 3 WHERE "Id" = '{change}'""");
        Good(await Setup(s => s.DecideSmallestGroup(id, change, FinanceDecision.Approved, null, Books.Checker)));
        await Stopped($"""UPDATE "FinancePayrollGroupChanges" SET "Status" = 2 WHERE "Id" = '{change}'""");
        foreach (var table in new[] { "FinancePayrolls", "FinanceStaffProvisions", "FinancePayrollGroupChanges" })
        {
            await Stopped($"""DELETE FROM "{table}" WHERE "CompanyId" = '{id}'"""); await Stopped($"""TRUNCATE "{table}" CASCADE""");
        }
    });

    [FinanceLedgerPostgresFact]
    public Task A_reset_removes_payrolls_of_one_company_and_keeps_its_setup() => Run(async () =>
    {
        var (id, other) = (await Ready(), await Ready());
        foreach (var company in new[] { id, other })
        {
            var first = await BringIn(company, "PR-01");
            await Approve(company, await Upload(company, Form("PR-01-C", Sheet((Quality, "BASIC", 10, -1_000)), -1_000, 10, kind: FinancePayrollKind.Correction, corrects: first.Id)));
            Good(await Provisions(p => p.Create(company, new() { RequestId = Guid.NewGuid(), Date = MonthEnd, CurrencyId = Books.Dollar, Amount = 5, People = 50, Basis = "X" }, Books.Maker)));
        }
        Good(await Practice(p => p.Reset(id, Books.Maker)));
        Assert.Empty(Good(await Payrolls(p => p.List(id, null, 1, 20, Books.Maker))).Data); Assert.Empty(Good(await Provisions(p => p.List(id, 1, 20, Books.Maker))).Data);
        Assert.Equal((3, 14), (Good(await Setup(s => s.Read(id, Books.Maker))).Departments.Count, Good(await Setup(s => s.Read(id, Books.Maker))).Items.Count));
        Assert.Equal(2, Good(await Payrolls(p => p.List(other, null, 1, 20, Books.Maker))).Data.Count);
        await Books.Rate(12.5m, new(2026, 1, 28), id);
        await BringIn(id, "PR-01"); await Agrees(id, MonthEnd); await Agrees(other, MonthEnd);
    });
}
