using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SHARED;
using Xunit;
using static APP.Tests.FinanceLedger.FinanceLedgerFixture;

namespace APP.Tests.FinanceLedger;

public abstract class FinanceSettingsRules : FinanceCloseRules
{
    private protected Task<T> Settings<T>(Func<FinanceSettings, Task<T>> work) => With(work);
    private protected async Task<FinanceSettingsDto> Shown(Guid company) => Good(await Settings(s => s.Read(company, Books.Maker)));
    private protected Task<Result<Guid>> Ask(Guid company, string key, string value, Guid? who = null, string reason = "Small team") =>
        Settings(s => s.Ask(company, new() { Key = key, Value = value, Reason = reason }, who ?? Books.Maker));
    private protected Task<Result<Guid>> Decide(Guid company, Guid change, Guid? who = null, FinanceDecision decision = FinanceDecision.Approved) =>
        Settings(s => s.Decide(company, change, decision, new() { Reason = "Agreed" }, who ?? Books.Checker));
    private protected async Task Set(Guid company, string key, string value) => Good(await Decide(company, Good(await Ask(company, key, value))));
    private protected async Task<Guid> OwnTask(Guid company, ChangeFinanceCloseTaskRequest request) { var change = Good(await Settings(s => s.AskCloseTask(company, request, Books.Maker))); return Good(await Decide(company, change)); }

    protected async Task A_setting_changes_only_when_another_person_approves_it()
    {
        var id = await Company("trading", Books.Dollar); var other = await Company("trading", Books.Dollar);
        var shown = await Shown(id);
        Assert.Equal(shown.Settings.Count, shown.Settings.Select(item => item.Key).Distinct().Count());
        Assert.All(shown.Settings, item => Assert.Equal(item.Default, item.Value));
        // What must stay right for the books, and what always needs two people, is not offered.
        Assert.DoesNotContain(shown.Settings, item => item.Key is "close.month-over" or "close.earlier-months" or "close.year-moved" or "close.entries-to-approve");
        foreach (var key in new[] { "close.month-over", "approval.payment-run", "approval.settings", "made-up" }) Refused(await Ask(id, key, "off"), "FinanceLedger.Setting");
        Refused(await Ask(id, FinanceSecondPerson.Entry, "perhaps"), "FinanceLedger.SettingValue");
        Refused(await Ask(id, FinanceSecondPerson.Entry, null), "FinanceLedger.SettingValue");
        Refused(await Ask(id, FinanceSecondPerson.Entry, "on"), "FinanceLedger.SettingSame");
        Refused(await Ask(id, FinanceSecondPerson.Entry, "off", reason: " "), "FinanceLedger.Reason");

        var change = Good(await Ask(id, FinanceSecondPerson.Entry, "off"));
        Refused(await Ask(id, FinanceSecondPerson.Entry, "off"), "FinanceLedger.SettingWaits");
        shown = await Shown(id);
        Assert.Equal(("on", true), (shown.Settings.Single(item => item.Key == FinanceSecondPerson.Entry).Value, shown.Settings.Single(item => item.Key == FinanceSecondPerson.Entry).ChangeWaits));
        Refused(await Decide(id, change, Books.Maker), "FinanceLedger.OwnWork");
        Refused(await Decide(other, change), "FinanceLedger.SettingChange");
        Good(await Decide(id, change));
        Refused(await Decide(id, change), "FinanceLedger.Decided");
        // Switching the second person off does not switch it off for settings.
        Refused(await Decide(id, Good(await Ask(id, FinanceSecondPerson.Rate, "off")), Books.Maker), "FinanceLedger.OwnWork");

        shown = await Shown(id);
        Assert.Equal("off", shown.Settings.Single(item => item.Key == FinanceSecondPerson.Entry).Value);
        var kept = shown.Changes.Single(item => item.Status == FinanceDecision.Approved);
        Assert.Equal(("On", "Off", "Small team", "Agreed"), (kept.OldValue, kept.Value, kept.Reason, kept.DecisionReason));
        Assert.Equal("on", (await Shown(other)).Settings.Single(item => item.Key == FinanceSecondPerson.Entry).Value);
        // The person who asked may withdraw.
        Good(await Decide(id, shown.Changes.Single(item => item.Status == FinanceDecision.AwaitingApproval).Id, Books.Maker, FinanceDecision.Rejected));
        Assert.Equal("on", (await Shown(id)).Settings.Single(item => item.Key == FinanceSecondPerson.Rate).Value);
    }

    protected async Task One_person_may_approve_their_own_entry_only_while_the_company_allows_it()
    {
        var id = await Company("trading", Books.Dollar);
        var before = await Entry(id, Day(1, 5), "Bank", "Owners' capital", 10, approve: false);
        await Set(id, FinanceSecondPerson.Entry, "off");
        // It was prepared under the old rule and keeps it.
        Refused(await Books.Ledger(l => l.Approve(id, before, Books.Maker)), "FinanceLedger.OwnWork");
        Good(await Books.Ledger(l => l.Approve(id, before, Books.Checker)));
        var after = await Entry(id, Day(1, 6), "Bank", "Owners' capital", 20, approve: false);
        Good(await Books.Ledger(l => l.Approve(id, after, Books.Maker)));
        Assert.False(Good(await Books.Ledger(l => l.Entry(id, before, Books.Maker))).OwnMayApprove);
        var during = await Entry(id, Day(1, 7), "Bank", "Owners' capital", 30, approve: false);
        await Set(id, FinanceSecondPerson.Entry, "on");
        Assert.True(Good(await Books.Ledger(l => l.Entry(id, during, Books.Maker))).OwnMayApprove);
        Good(await Books.Ledger(l => l.Approve(id, during, Books.Maker)));
        var last = await Entry(id, Day(1, 8), "Bank", "Owners' capital", 40, approve: false);
        Refused(await Books.Ledger(l => l.Approve(id, last, Books.Maker)), "FinanceLedger.OwnWork");
    }

    protected async Task Every_other_document_follows_its_own_switch()
    {
        var id = await Company("trading", Books.Dollar); var january = await Period(id, 1);
        Task<Result<Guid>> Rate(int day) => Books.Setup(s => s.CreateRate(id, new() { BaseCurrencyId = Books.Dollar, QuoteCurrencyId = Books.Cedi, Rate = 12, Date = Day(1, day), Source = "Bank" }, Books.Maker));
        Refused(await Books.Setup(async s => await s.DecideRate(id, Good(await Rate(1)), FinanceDecision.Approved, null, Books.Maker)), "FinanceLedger.OwnWork");
        await Set(id, FinanceSecondPerson.Rate, "off");
        var rate = Good(await Rate(2)); Good(await Books.Setup(s => s.DecideRate(id, rate, FinanceDecision.Approved, null, Books.Maker)));

        // The list says who may approve, so the page offers the right button.
        Assert.Equal([(Day(1, 2), true), (Day(1, 1), false)], Good(await Books.Setup(s => s.Rates(id, null, 1, 10, Books.Maker))).Data.Select(item => (item.Date, item.OwnMayApprove)));

        await SignAll(id, january);
        Refused(await Close(id, january, Books.Maker), "FinanceLedger.OwnWork");
        await Set(id, FinanceSecondPerson.Close, "off");
        Assert.False((await Month(id, january)).SignedByMe);
        Good(await Close(id, january, Books.Maker));

        var asked = Good(await Closing(c => c.AskReopening(id, january, new() { Reason = "X" }, Books.Maker)));
        Refused(await Closing(c => c.DecideReopening(id, asked, FinanceDecision.Approved, null, Books.Maker)), "FinanceLedger.OwnWork");
        Good(await Closing(c => c.DecideReopening(id, asked, FinanceDecision.Rejected, new() { Reason = "Later" }, Books.Maker)));
        await Set(id, FinanceSecondPerson.Reopening, "off");
        asked = Good(await Closing(c => c.AskReopening(id, january, new() { Reason = "X" }, Books.Maker)));
        Good(await Closing(c => c.DecideReopening(id, asked, FinanceDecision.Approved, null, Books.Maker)));
        Assert.Equal(FinancePeriodStatus.Open, (await Month(id, january)).Status);
    }

    protected async Task A_company_decides_how_each_check_of_the_close_counts()
    {
        var id = await Company("trading", Books.Dollar); var january = await Period(id, 1);
        await Entry(id, Day(1, 5), "Bank", "Owners' capital", 1_000);
        Assert.True(await Fact(f => f.Record(Received(id, "GRN-1", 5, Books.Cedi, Day(1, 8))))); await PostAll();
        Assert.Equal(FinanceCloseState.Blocked, (await Check(id, january, "waiting-facts")).State);
        await Set(id, "close.waiting-facts", "sign");
        var waiting = await Check(id, january, "waiting-facts");
        Assert.Equal((FinanceCloseState.ToSign, true), (waiting.State, waiting.CanSign));
        Good(await Sign(id, january, waiting));
        Assert.Equal(FinanceCloseState.Ready, (await Check(id, january, "waiting-facts")).State);
        await Set(id, "close.bank-agreed", "left-out");
        var bank = await Check(id, january, "bank-agreed");
        Assert.Equal(FinanceCloseState.Ready, bank.State); Assert.Contains("Not checked", bank.Detail);
        foreach (var key in new[] { "closing-rates", "revalued" }.Where(key => Shown(id).Result.Settings.Any(item => item.Key == $"close.{key}"))) await Set(id, $"close.{key}", "left-out");
        await SignAndClose(id, january);
        // The record of the closing says what was left out.
        Assert.Contains("Not checked", (await Check(id, january, "bank-agreed")).Detail);
    }

    protected async Task A_company_adds_its_own_close_tasks()
    {
        var id = await Company("trading", Books.Dollar); var january = await Period(id, 1);
        Refused(await Settings(s => s.AskCloseTask(id, new() { Name = " ", Detail = "X", Reason = "X" }, Books.Maker)), "FinanceLedger.CloseTaskName");
        Refused(await Settings(s => s.AskCloseTask(id, new() { Name = "X", Reason = "X" }, Books.Maker)), "FinanceLedger.CloseTaskDetail");
        Refused(await Settings(s => s.AskCloseTask(id, new() { Name = "X", Detail = "X", Reason = "X", SignerId = Guid.NewGuid() }, Books.Maker)), "FinanceLedger.CloseTaskSigner");
        Refused(await Settings(s => s.AskCloseTask(id, new() { Id = Guid.NewGuid(), Name = "X", Detail = "X", Reason = "X" }, Books.Maker)), "FinanceLedger.CloseTask");
        await OwnTask(id, new() { Name = "Count the petty cash", Detail = "Two people count it.", SignerId = Books.Maker, Reason = "House rule" });
        var own = (await Shown(id)).CloseTasks.Single();
        Assert.Equal(("Count the petty cash", (Guid?)Books.Maker), (own.Name, own.SignerId));
        var task = (await Month(id, january)).Tasks.Single(item => item.Name == own.Name);
        Assert.Equal((FinanceCloseState.ToSign, (Guid?)Books.Maker), (task.State, task.SignerId));
        Refused(await Sign(id, january, task, Books.Checker), "FinanceLedger.CloseSigner");
        await SignAll(id, january);
        // Another text is another task to sign.
        await OwnTask(id, new() { Id = own.Id, Name = own.Name, Detail = "Three people count it.", SignerId = Books.Maker, Reason = "House rule" });
        Refused(await Close(id, january), "FinanceLedger.CloseNotReady");
        await SignAndClose(id, january);
        await OwnTask(id, new() { Id = own.Id, Name = own.Name, Detail = "Three people count it.", InUse = false, Reason = "No petty cash" });
        Assert.Empty((await Shown(id)).CloseTasks);
        Assert.DoesNotContain((await Month(id, await Period(id, 2))).Tasks, item => item.Name == own.Name);
        Assert.Equal("Statement 12", (await Month(id, january)).Tasks.Single(item => item.Name == own.Name).Evidence);
    }

    protected async Task Every_setting_action_needs_its_own_key()
    {
        var id = await Company("trading", Books.Dollar); var change = Good(await Ask(id, FinanceSecondPerson.Entry, "off"));
        var writes = new (string Key, Func<Guid, Task<Result<Guid>>> Write)[]
        {
            (PermissionKeys.CanChangeFinanceSettings, who => Ask(id, FinanceSecondPerson.Rate, "off", who)),
            (PermissionKeys.CanChangeFinanceSettings, who => Settings(s => s.AskCloseTask(id, new() { Name = "X", Detail = "X", Reason = "X" }, who))),
            (PermissionKeys.CanApproveFinanceSettings, who => Decide(id, change, who)),
            (PermissionKeys.CanRejectFinanceSettings, who => Decide(id, change, who, FinanceDecision.Rejected)),
        };
        var stranger = await Books.Person(Keys);
        foreach (var (key, write) in writes)
        {
            var person = await Books.Person(Keys.Where(other => other != key).ToArray());
            Good(await Books.Setup(s => s.SetMembers(id, new() { UserIds = [Books.Maker, Books.Checker, person] }, Books.Maker)));
            Refused(await write(person), "FinanceLedger.Permission"); Refused(await write(stranger), "FinanceLedger.Company");
        }
        Refused(await Settings(s => s.Read(id, stranger)), "FinanceLedger.Company");
    }
}

public class FinanceSettingsTests : FinanceSettingsRules, IAsyncLifetime
{
    public async Task InitializeAsync()
    {
        Books = new(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options); await Books.Start();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact] public Task Changing() => A_setting_changes_only_when_another_person_approves_it();
    [Fact] public Task Entries() => One_person_may_approve_their_own_entry_only_while_the_company_allows_it();
    [Fact] public Task Documents() => Every_other_document_follows_its_own_switch();
    [Fact] public Task Checks() => A_company_decides_how_each_check_of_the_close_counts();
    [Fact] public Task Tasks() => A_company_adds_its_own_close_tasks();
    [Fact] public Task Permissions() => Every_setting_action_needs_its_own_key();

    [Fact]
    public void A_number_stays_within_its_limits()
    {
        var days = new FinanceSetting("x", "X", "X", "X", FinanceSettingKind.Number, "7", Lowest: 1, Highest: 31, Unit: "days");
        Assert.True(days.Allows("1")); Assert.True(days.Allows("31")); Assert.Equal("7 days", days.Words("7"));
        foreach (var wrong in new[] { "0", "32", "-1", "07", " 7", "7.5", "", "x" }) Assert.False(days.Allows(wrong), wrong);
    }
}

public class FinanceSettingsPostgresTests(FinanceLedgerDatabase database) : FinanceSettingsRules, IClassFixture<FinanceLedgerDatabase>
{
    private async Task Run(Func<Task> rule) { Books = new(database.Options); await Books.Start(); await rule(); }

    [FinanceLedgerPostgresFact] public Task Changing() => Run(A_setting_changes_only_when_another_person_approves_it);
    [FinanceLedgerPostgresFact] public Task Entries() => Run(One_person_may_approve_their_own_entry_only_while_the_company_allows_it);
    [FinanceLedgerPostgresFact] public Task Documents() => Run(Every_other_document_follows_its_own_switch);
    [FinanceLedgerPostgresFact] public Task Checks() => Run(A_company_decides_how_each_check_of_the_close_counts);
    [FinanceLedgerPostgresFact] public Task Tasks() => Run(A_company_adds_its_own_close_tasks);
    [FinanceLedgerPostgresFact] public Task Permissions() => Run(Every_setting_action_needs_its_own_key);

    [FinanceLedgerPostgresFact]
    public Task The_database_itself_keeps_the_history_and_the_second_person() => Run(async () =>
    {
        var id = await Company("trading", Books.Dollar);
        async Task Sql(string text) { await using var db = Books.Open(); await db.Database.ExecuteSqlRawAsync(text); }
        async Task Stopped(string text) => Assert.Equal("FL001", (await Assert.ThrowsAsync<PostgresException>(() => Sql(text))).SqlState);
        string Insert(string key, int status = 0) => $"""INSERT INTO "FinanceSettingChanges" ("Id", "CompanyId", "Key", "Value", "Reason", "Status", "CreatedAt", "CreatedById") VALUES (gen_random_uuid(), '{id}', '{key}', 'off', 'X', {status}, now(), '{Books.Maker}')""";
        await Stopped(Insert("approval.entry", 1));
        foreach (var never in new[] { "approval.payment-run", "approval.bank-account", "approval.party-bank-detail" }) await Stopped(Insert(never));
        var change = Good(await Ask(id, FinanceSecondPerson.Entry, "off"));
        string Approve(Guid who) => $"""UPDATE "FinanceSettingChanges" SET "Status" = 1, "DecidedAt" = now(), "DecidedById" = '{who}' WHERE "Id" = '{change}'""";
        await Stopped(Approve(Books.Maker));
        await Stopped($"""UPDATE "FinanceSettingChanges" SET "Value" = 'on' WHERE "Id" = '{change}'""");
        await Sql(Approve(Books.Checker));
        await Stopped(Approve(Books.Checker));
        await Stopped($"""DELETE FROM "FinanceSettingChanges" WHERE "Id" = '{change}'""");
        await Stopped("""TRUNCATE "FinanceSettingChanges" """);
    });
}
