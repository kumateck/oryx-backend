using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;
using static APP.Tests.FinanceLedger.FinanceLedgerFixture;

namespace APP.Tests.FinanceLedger;

public class FinanceCreditTests : FinanceCreditRules, IAsyncLifetime
{
    public Task InitializeAsync()
    {
        Books = new(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        return Books.Start();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact] public Task Rule_a_limit_needs_a_second_person_and_keeps_its_history() => A_limit_needs_a_second_person_and_keeps_its_history();
    [Fact] public Task Rule_what_a_customer_owes_in_total_is_open_items_deliveries_and_orders_once() => What_a_customer_owes_in_total_is_open_items_deliveries_and_orders_once();
    [Fact] public Task Rule_late_invoices_put_a_customer_on_hold_unless_money_or_a_dispute_covers_them() => Late_invoices_put_a_customer_on_hold_unless_money_or_a_dispute_covers_them();
    [Fact] public Task Rule_a_delivery_of_a_customer_on_hold_is_warned_stopped_or_released() => A_delivery_of_a_customer_on_hold_is_warned_stopped_or_released();
    [Fact] public Task Rule_whatever_goes_wrong_in_finance_the_goods_leave() => Whatever_goes_wrong_in_finance_the_goods_leave();
    [Fact] public Task Rule_only_one_company_checks_deliveries_and_a_change_needs_two_people() => Only_one_company_checks_deliveries_and_a_change_needs_two_people();
    [Fact] public Task Rule_reminders_go_level_by_level_and_only_a_person_sends_them() => Reminders_go_level_by_level_and_only_a_person_sends_them();
    [Fact] public Task Rule_a_promise_is_kept_only_by_money_that_came_in_after_it() => A_promise_is_kept_only_by_money_that_came_in_after_it();
    [Fact] public Task Rule_a_statement_adds_up_in_each_currency_and_leaves_exchange_differences_out() => A_statement_adds_up_in_each_currency_and_leaves_exchange_differences_out();
    [Fact] public Task Rule_a_dispute_has_an_owner_and_ends_once() => A_dispute_has_an_owner_and_ends_once();
    [Fact] public Task Rule_expected_losses_follow_the_rates_the_assessment_and_a_second_person() => Expected_losses_follow_the_rates_the_assessment_and_a_second_person();
    [Fact] public Task Rule_a_write_off_uses_the_allowance_and_can_come_back() => A_write_off_uses_the_allowance_and_can_come_back();
    [Fact] public Task Rule_each_step_needs_its_own_key_and_membership() => Each_step_needs_its_own_key_and_membership();
}

/// <summary>The same rules on real PostgreSQL, with the tables and triggers made by the migrations.</summary>
public class FinanceCreditPostgresTests(FinanceLedgerDatabase database) : FinanceCreditRules, IClassFixture<FinanceLedgerDatabase>
{
    private async Task Run(Func<Task> rule) { Books = new(database.Options); await Books.Start(); await rule(); }

    [FinanceLedgerPostgresFact] public Task Rule_a_limit_needs_a_second_person_and_keeps_its_history() => Run(A_limit_needs_a_second_person_and_keeps_its_history);
    [FinanceLedgerPostgresFact] public Task Rule_what_a_customer_owes_in_total_is_open_items_deliveries_and_orders_once() => Run(What_a_customer_owes_in_total_is_open_items_deliveries_and_orders_once);
    [FinanceLedgerPostgresFact] public Task Rule_late_invoices_put_a_customer_on_hold_unless_money_or_a_dispute_covers_them() => Run(Late_invoices_put_a_customer_on_hold_unless_money_or_a_dispute_covers_them);
    [FinanceLedgerPostgresFact] public Task Rule_a_delivery_of_a_customer_on_hold_is_warned_stopped_or_released() => Run(A_delivery_of_a_customer_on_hold_is_warned_stopped_or_released);
    [FinanceLedgerPostgresFact] public Task Rule_whatever_goes_wrong_in_finance_the_goods_leave() => Run(Whatever_goes_wrong_in_finance_the_goods_leave);
    [FinanceLedgerPostgresFact] public Task Rule_only_one_company_checks_deliveries_and_a_change_needs_two_people() => Run(Only_one_company_checks_deliveries_and_a_change_needs_two_people);
    [FinanceLedgerPostgresFact] public Task Rule_reminders_go_level_by_level_and_only_a_person_sends_them() => Run(Reminders_go_level_by_level_and_only_a_person_sends_them);
    [FinanceLedgerPostgresFact] public Task Rule_a_promise_is_kept_only_by_money_that_came_in_after_it() => Run(A_promise_is_kept_only_by_money_that_came_in_after_it);
    [FinanceLedgerPostgresFact] public Task Rule_a_statement_adds_up_in_each_currency_and_leaves_exchange_differences_out() => Run(A_statement_adds_up_in_each_currency_and_leaves_exchange_differences_out);
    [FinanceLedgerPostgresFact] public Task Rule_a_dispute_has_an_owner_and_ends_once() => Run(A_dispute_has_an_owner_and_ends_once);
    [FinanceLedgerPostgresFact] public Task Rule_expected_losses_follow_the_rates_the_assessment_and_a_second_person() => Run(Expected_losses_follow_the_rates_the_assessment_and_a_second_person);
    [FinanceLedgerPostgresFact] public Task Rule_a_write_off_uses_the_allowance_and_can_come_back() => Run(A_write_off_uses_the_allowance_and_can_come_back);
    [FinanceLedgerPostgresFact] public Task Rule_a_practice_company_starts_again_and_keeps_its_setup() => Run(A_practice_company_starts_again_and_keeps_its_setup);
    [FinanceLedgerPostgresFact] public Task Rule_each_step_needs_its_own_key_and_membership() => Run(Each_step_needs_its_own_key_and_membership);

    /// <summary>What the services refuse, the database refuses too when something writes past them.</summary>
    [FinanceLedgerPostgresFact]
    public Task The_database_keeps_the_rules_without_the_services() => Run(async () =>
    {
        var id = await Company("trading", Books.Dollar); var other = await Company("trading", Books.Dollar);
        await Say(Sale(id, "S-1", Ago(9), 100), Sale(other, "S-2", Ago(9), 100, "Stranger"));
        var (party, line, stranger) = (await PartyOf(id, "Buyer"), await LineOf(id, "S-1"), await PartyOf(other, "Stranger"));
        await Limit(id, party, 100);
        await using var db = Books.Open();
        async Task Stops(string sql, string words)
        {
            var error = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync(sql));
            Assert.Contains(words, error.MessageText);
        }
        string Row(string table, string columns, string values) => $"INSERT INTO \"{table}\" (\"Id\", \"CompanyId\", \"CreatedAt\", \"CreatedById\", {columns}) VALUES (gen_random_uuid(), '{id}', now(), '{Books.Maker}', {values})";
        await Stops($"UPDATE \"FinanceCreditLimits\" SET \"Amount\" = 1 WHERE \"CompanyId\" = '{id}'", "");
        await Stops("TRUNCATE \"FinanceCreditChecks\" CASCADE", "");
        await Stops(Row("FinanceCreditLimits", "\"RequestId\", \"PartyId\", \"FromDate\", \"Amount\", \"CurrencyId\", \"Reason\", \"Status\"", $"gen_random_uuid(), '{stranger}', now(), 5, '{Books.Dollar}', 'X', 0"), "another company");
        const string lost = "\"RequestId\", \"PartyId\", \"EntryLineId\", \"Document\", \"Amount\", \"CurrencyId\", \"Date\", \"Reason\", \"Status\"";
        await Stops(Row("FinanceWriteOffs", lost, $"gen_random_uuid(), '{party}', '{line}', 'S-1', 101, '{Books.Dollar}', now(), 'X', 0"), "not that large");
        await db.Database.ExecuteSqlRawAsync(Row("FinanceWriteOffs", lost, $"gen_random_uuid(), '{party}', '{line}', 'S-1', 100, '{Books.Dollar}', now(), 'X', 0"));
        string Decide(Guid who) => $"UPDATE \"FinanceWriteOffs\" SET \"Status\" = 1, \"DecidedAt\" = now(), \"DecidedById\" = '{who}' WHERE \"CompanyId\" = '{id}'";
        await Stops(Decide(Books.Checker), "must record its fact");
        await Stops(Decide(Books.Maker), "");
        await Stops(Row("FinanceCreditReleases", "\"RequestId\", \"PartyId\", \"UntilDate\", \"Reason\", \"Status\"", $"gen_random_uuid(), '{party}', now(), 'X', 1"), "waits for approval");
    });
}
