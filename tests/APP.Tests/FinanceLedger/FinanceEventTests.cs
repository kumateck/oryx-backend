using APP.Services.FinanceLedger;
using APP.Tests.ApprovedVendorLists;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;
using SHARED;
using Xunit;
using static APP.Tests.FinanceLedger.FinanceLedgerFixture;

namespace APP.Tests.FinanceLedger;

public class FinancePostingRuleFileTests
{
    [Fact]
    public void Every_kind_of_fact_is_known_and_every_pack_rule_can_balance()
    {
        Assert.Equal(Enum.GetValues<FinanceEventType>(), FinanceEventTypes.Amounts.Keys.Order());
        Assert.Equal(Enum.GetValues<FinanceEventType>(), FinancePacks.Latest("pharmaceutical").Rules.Concat(FinancePacks.Latest("ghana").Rules).Select(rule => rule.Type).Order());
        foreach (var pack in FinancePacks.All)
        {
            Assert.Equal(pack.Rules.Count, pack.Rules.DistinctBy(rule => rule.Type).Count());
            var uses = pack.Accounts.Select(item => item.Role).OfType<FinanceAccountRole>().ToHashSet();
            Assert.All(pack.Rules, rule =>
            {
                Assert.Null(FinancePostingRules.Wrong(rule.Type, rule.Lines, rule.Difference));
                Assert.All(rule.Lines, line => Assert.True(line.Role == FinanceAccountRole.NamedAccount || uses.Contains(line.Role), $"{rule.Type}: {line.Role}"));
            });
        }
    }

    [Fact]
    public void Every_sample_uses_only_facts_its_pack_has_rules_for()
    {
        Assert.Equal(FinancePacks.LatestOfEach.Where(pack => pack.Kind == FinancePackKind.Industry).Select(pack => pack.Key).Order(), FinanceSample.All.Keys.Order());
        Assert.All(FinanceSample.All.Values, sample =>
        {
            Assert.All(sample.Events, item => Assert.All(item.Amounts ?? [], amount => Assert.Contains(amount.Name, FinanceEventTypes.Amounts[item.Type])));
            Assert.All(sample.Rates, rate => Assert.True(rate.OtherForOneLedger is null != rate.LedgerForOneOther is null));
            Assert.Equal(sample.Events.Count, sample.Events.DistinctBy(item => item.Reference).Count());
        });
    }

    [Theory]
    [InlineData(FinanceEventType.GoodsReceived, "value", "value", null)]
    [InlineData(FinanceEventType.GoodsReceived, "value", "cost", "is not an amount")]
    [InlineData(FinanceEventType.GoodsDelivered, "sales", "cost", "debited as often as it is credited")]
    public void A_rule_that_could_never_balance_is_refused(FinanceEventType type, string debit, string credit, string expected)
    {
        var wrong = FinancePostingRules.Wrong(type, [new() { Side = FinanceSide.Debit, Role = FinanceAccountRole.RawStock, Amount = debit }, new() { Side = FinanceSide.Credit, Role = FinanceAccountRole.Suppliers, Amount = credit }], null);
        if (expected is null) Assert.Null(wrong); else Assert.Contains(expected, wrong);
    }
}

public abstract class FinanceEventRules
{
    private protected FinanceLedgerFixture Books;
    private protected static readonly DateOnly End = new(2026, 12, 31);

    private protected static void Refused<T>(Result<T> result, string code) { Assert.True(result.IsFailure, "It was accepted."); Assert.Equal(code, result.Errors[0].Code); }

    private protected static FinanceEvents Facts(ApplicationDbContext db, bool enabled = true) => new(db, new FinanceLedgerService(db), Options.Create(new FinanceLedgerOptions { Enabled = enabled }), NullLogger<FinanceEvents>.Instance);

    private protected async Task<T> Fact<T>(Func<FinanceEvents, Task<T>> work) { await using var db = Books.Open(); return await work(Facts(db)); }
    private protected async Task<T> Rule<T>(Func<FinancePostingRules, Task<T>> work) { await using var db = Books.Open(); return await work(new(db)); }
    private protected async Task<T> Practice<T>(Func<FinancePractice, Task<T>> work) { await using var db = Books.Open(); return await work(new(db, Facts(db))); }

    private protected async Task PostAll(DateTime? now = null) { for (var i = 0; i < 200; i++) if (!await Fact(f => f.PostNext(now ?? DateTime.UtcNow.AddSeconds(5)))) return; Assert.Fail("Facts never run out."); }

    private protected async Task<Guid> Company(string industry, Guid currency)
    {
        var id = Good(await Books.Setup(s => s.CreateCompany(new() { LegalName = "Practice " + Guid.NewGuid().ToString("N")[..8], LedgerCurrencyId = currency, YearStart = new(2026, 1, 1), CountryPack = "ghana", IndustryPack = industry }, Books.Maker)));
        Good(await Books.Setup(s => s.SetMembers(id, new() { UserIds = [Books.Maker, Books.Checker] }, Books.Maker)));
        return id;
    }

    private protected FinanceEvent Received(Guid company, string key, decimal amount = 10, Guid? currency = null, DateOnly? date = null, string effect = null) => new()
    {
        CompanyId = company, Type = FinanceEventType.GoodsReceived, SourceKey = key, EffectKey = effect ?? key, Date = date ?? new(2026, 3, 4), Reference = key, Description = "Goods arrive",
        Amounts = [new() { Name = "value", Amount = amount, CurrencyId = currency ?? Books.Dollar }], CreatedById = Books.Maker,
    };

    private protected async Task<FinanceEventDto> Read(Guid company, string key) => Good(await Fact(f => f.List(company, null, 1, 100, Books.Maker))).Data.Single(item => item.Reference == key);

    /// <summary>Example 1 of FIN-PLAN-01, from the sample facts alone.</summary>
    protected async Task The_sample_pharmaceutical_story_gives_the_exact_closing_balances()
    {
        var id = await Company("pharmaceutical", Books.Dollar);
        Assert.Equal(17, Good(await Practice(p => p.LoadSample(id, new() { OtherCurrencyId = Books.Cedi }, Books.Maker))));
        await PostAll();
        Assert.All(Good(await Fact(f => f.List(id, null, 1, 100, Books.Maker))).Data, fact => { Assert.Null(fact.WaitReason); Assert.Equal((FinanceEventStatus.Posted, FinanceEntryStatus.Posted), (fact.Status, fact.Entry.Status)); });
        Assert.Equal(new Dictionary<string, decimal>
        {
            ["Bank"] = 14_336, ["Customers"] = 4_000, ["Raw and packaging materials"] = 5_040, ["Finished goods"] = 1_775, ["Other creditors"] = -780, ["Owners' capital"] = -20_000,
            ["Sales"] = -9_000, ["Exchange gains and losses"] = -36, ["Cost of sales"] = 4_260, ["Rejected and lost goods"] = 355, ["Overhead not shared to batches"] = 50,
        }.OrderBy(item => item.Key), (await Books.Balances(id, End)).OrderBy(item => item.Key));
        Refused(await Practice(p => p.LoadSample(id, new() { OtherCurrencyId = Books.Cedi }, Books.Maker)), "FinanceLedger.Sample");
        // The entry names the fact and the rule instead of an approver.
        var link = (await Read(id, "SAMPLE-16")).Entry;
        var entry = Good(await Books.Ledger(l => l.Entry(id, link.Id, Books.Maker)));
        Assert.Equal((FinanceEventType.CreditorPaid, "SAMPLE-16", 1, (string)null), (entry.Source.Type, entry.Source.Reference, entry.Source.RuleVersion, entry.DecidedBy));
        Assert.Equal((900m, 864m, 36m), (entry.Lines[0].Debit, entry.Lines[1].Credit, entry.Lines[2].Credit));
    }

    protected async Task The_sample_trading_story_works_in_another_currency_without_code()
    {
        var id = await Company("trading", Books.Cedi);
        Good(await Practice(p => p.LoadSample(id, new() { OtherCurrencyId = Books.Dollar }, Books.Maker)));
        await PostAll();
        Assert.Equal(new Dictionary<string, decimal>
        {
            ["Bank"] = 49_500, ["Goods for resale"] = 4_800, ["Owners' capital"] = -50_000, ["Sales"] = -12_000, ["Cost of sales"] = 7_200, ["Exchange gains and losses"] = 500,
        }.OrderBy(item => item.Key), (await Books.Balances(id, End)).OrderBy(item => item.Key));
        Refused(await Practice(async p => await p.LoadSample(await Company("trading", Books.Cedi), new() { OtherCurrencyId = Books.Cedi }, Books.Maker)), "FinanceLedger.Currency");
    }

    protected async Task A_fact_that_cannot_be_posted_waits_with_the_reason_and_goes_through_once_it_is_settled()
    {
        var id = await Company("pharmaceutical", Books.Dollar);
        Assert.True(await Fact(f => f.Record(Received(id, "GRN-1", 120, Books.Cedi))));
        Assert.True(await Fact(f => f.Record(Received(id, "GRN-2"))));
        await PostAll();
        var waiting = await Read(id, "GRN-1");
        Assert.Equal((FinanceEventStatus.Waiting, 1), (waiting.Status, waiting.Attempts));
        Assert.Contains("no approved rate for Ghanaian Cedi", waiting.WaitReason);
        // One fact that waits does not stop the next, and the readiness check shows it.
        Assert.Equal(FinanceEventStatus.Posted, (await Read(id, "GRN-2")).Status);
        Assert.Equal(FinanceCheckState.Attention, Good(await Books.Begin(s => s.Readiness(id, new(2026, 3, 4), Books.Maker))).Checks.Single(item => item.Code == FinanceCheckCode.WaitingFacts).State);
        await Books.Rate(12m, new(2026, 3, 1), id);
        await PostAll();
        Assert.Equal((FinanceEventStatus.Posted, (string)null), ((await Read(id, "GRN-1")).Status, (await Read(id, "GRN-1")).WaitReason));
        Assert.Equal(20, (await Books.Balances(id, End))["Stock in quarantine"]);

        // Without its account, then outside the financial year, then with an amount the rule does not know.
        var stock = Good(await Books.Setup(s => s.Accounts(id, Books.Maker))).Single(item => item.Role == FinanceAccountRole.QuarantineStock);
        Good(await Books.Setup(s => s.SetAccountRole(id, stock.Id, new() { Role = null, Version = stock.Version }, Books.Maker)));
        Assert.Equal(FinanceCheckState.Missing, Good(await Books.Begin(s => s.Readiness(id, new(2026, 3, 4), Books.Maker))).Checks.Single(item => item.Code == FinanceCheckCode.PostingRules).State);
        await Fact(f => f.Record(Received(id, "GRN-3")));
        await PostAll();
        Assert.Contains("quarantine stock", (await Read(id, "GRN-3")).WaitReason);
        Good(await Books.Setup(s => s.SetAccountRole(id, stock.Id, new() { Role = FinanceAccountRole.QuarantineStock, Version = stock.Version + 1 }, Books.Maker)));
        var strange = Received(id, "GRN-5"); strange.Amounts.Add(new() { Name = "gift", Amount = 1, CurrencyId = Books.Dollar });
        await Fact(f => f.Record(Received(id, "GRN-4", date: new(2027, 2, 1)))); await Fact(f => f.Record(strange));
        await PostAll();
        Assert.Equal(FinanceEventStatus.Posted, (await Read(id, "GRN-3")).Status);
        Assert.Contains("outside this company's financial periods", (await Read(id, "GRN-4")).WaitReason);
        Assert.Contains("\"gift\"", (await Read(id, "GRN-5")).WaitReason);
    }

    protected async Task The_same_action_makes_one_fact_and_the_same_effect_is_posted_once()
    {
        var id = await Company("trading", Books.Dollar);
        Assert.True(await Fact(f => f.Record(Received(id, "GRN-1", effect: "goods-1"))));
        Assert.False(await Fact(f => f.Record(Received(id, "GRN-1", 99, effect: "goods-1"))));
        Assert.True(await Fact(f => f.Record(Received(id, "SCREEN-2", effect: "goods-1"))));
        await PostAll();
        Assert.Equal(10, (await Books.Balances(id, End))["Goods for resale"]);
        var facts = Good(await Fact(f => f.List(id, FinanceEventStatus.Waiting, 1, 20, Books.Maker))).Data;
        Assert.Contains("already posted from", Assert.Single(facts).WaitReason);
        Refused(await Fact(f => f.Dismiss(id, facts[0].Id, new() { Reason = " " }, Books.Maker)), "FinanceLedger.Reason");
        Good(await Fact(f => f.Dismiss(id, facts[0].Id, new() { Reason = "The same goods" }, Books.Maker)));
        Refused(await Fact(f => f.Dismiss(id, facts[0].Id, new() { Reason = "Again" }, Books.Maker)), "FinanceLedger.FactDecided");
        await PostAll();
        Assert.Equal("The same goods", (Assert.Single(Good(await Fact(f => f.List(id, FinanceEventStatus.Dismissed, 1, 20, Books.Maker))).Data)).DismissReason);
        // Set aside by mistake: it comes back and says why it waits.
        Good(await Fact(f => f.Retry(id, facts[0].Id, Books.Maker)));
        var posted = Good(await Fact(f => f.List(id, FinanceEventStatus.Posted, 1, 20, Books.Maker))).Data[0];
        Refused(await Fact(f => f.Retry(id, posted.Id, Books.Maker)), "FinanceLedger.FactPosted");
    }

    protected async Task A_new_rule_version_needs_another_person_and_applies_from_its_date()
    {
        var id = await Company("trading", Books.Dollar);
        CreateFinancePostingRuleRequest Request(FinanceAccountRole debit) => new()
        {
            Type = FinanceEventType.GoodsReceived, FromDate = new(2026, 3, 1),
            Lines = [new() { Side = FinanceSide.Debit, Role = debit, Amount = "value" }, new() { Side = FinanceSide.Credit, Role = FinanceAccountRole.Suppliers, Amount = "value" }],
        };
        var rule = Good(await Rule(r => r.Create(id, Request(FinanceAccountRole.CostOfSales), Books.Maker)));
        Refused(await Rule(r => r.Create(id, Request(FinanceAccountRole.CostOfSales), Books.Checker)), "FinanceLedger.RuleWaiting");
        Refused(await Rule(r => r.Decide(id, rule, FinanceDecision.Approved, null, Books.Maker)), "FinanceLedger.OwnWork");
        await Fact(f => f.Record(Received(id, "BEFORE", 1, date: new(2026, 2, 28)))); await Fact(f => f.Record(Received(id, "EARLY", 2)));
        await PostAll();
        Good(await Rule(r => r.Decide(id, rule, FinanceDecision.Approved, null, Books.Checker)));
        Refused(await Rule(r => r.Decide(id, rule, FinanceDecision.Rejected, new() { Reason = "Late" }, Books.Checker)), "FinanceLedger.Decided");
        await Fact(f => f.Record(Received(id, "OLD", 4, date: new(2026, 2, 28)))); await Fact(f => f.Record(Received(id, "NEW", 8)));
        await PostAll();
        var balances = await Books.Balances(id, End);
        // What was already posted stays; later facts use the version of their own date.
        Assert.Equal((7m, 8m), (balances["Goods for resale"], balances["Cost of sales"]));
        var versions = Good(await Rule(r => r.List(id, Books.Maker))).Where(item => item.Type == FinanceEventType.GoodsReceived).ToList();
        Assert.Equal([(2, (string)null), (1, "trading-v8")], versions.Select(item => (item.Version, item.Pack)));
    }

    protected async Task An_older_company_gets_its_rules_from_the_newer_pack_and_keeps_its_own()
    {
        var id = Good(await Books.Setup(s => s.CreateCompany(new() { LegalName = "Older " + Guid.NewGuid().ToString("N")[..8], LedgerCurrencyId = Books.Dollar, YearStart = new(2026, 1, 1) }, Books.Maker)));
        Refused(await Practice(p => p.LoadSample(id, new() { OtherCurrencyId = Books.Cedi }, Books.Maker)), "FinanceLedger.Sample");
        CreateFinancePostingRuleRequest own = new()
        {
            Type = FinanceEventType.GoodsReceived, FromDate = new(2026, 1, 1),
            Lines = [new() { Side = FinanceSide.Debit, Role = FinanceAccountRole.CostOfSales, Amount = "value" }, new() { Side = FinanceSide.Credit, Role = FinanceAccountRole.Suppliers, Amount = "value" }],
        };
        Good(await Rule(r => r.Create(id, own, Books.Maker)));
        var pack = FinancePacks.Latest("trading");
        var change = Good(await Books.Begin(s => s.ApplyPack(id, new() { Key = "trading", PackVersion = pack.Version }, Books.Maker)));
        Assert.Equal(pack.Rules.Select(rule => rule.Type).Where(type => type != FinanceEventType.GoodsReceived).Order(), change.RulesAdded.Order());
        Assert.Equal(FinanceAccountRole.CostOfSales, Good(await Rule(r => r.List(id, Books.Maker))).Single(item => item.Type == FinanceEventType.GoodsReceived).Lines[0].Role);
        Assert.Empty(Good(await Books.Begin(s => s.PackChange(id, "trading", Books.Maker))).RulesAdded);
    }

    protected async Task Every_step_needs_its_own_key_and_membership()
    {
        var id = await Company("trading", Books.Dollar); await Fact(f => f.Record(Received(id, "GRN-1")));
        var fact = (await Read(id, "GRN-1")).Id;
        CreateFinancePostingRuleRequest request = new() { Type = FinanceEventType.GoodsReceived, FromDate = new(2026, 1, 1), Lines = FinancePacks.Latest("trading").Rules.Single(rule => rule.Type == FinanceEventType.GoodsReceived).Lines };
        var rule = Good(await Rule(r => r.Create(id, request, Books.Maker)));
        var steps = new Dictionary<string, Func<Guid, Task<Result>>>
        {
            [PermissionKeys.CanRetryFinanceWaitingEvent] = async who => await Fact(f => f.Retry(id, fact, who)),
            [PermissionKeys.CanDismissFinanceWaitingEvent] = async who => await Fact(f => f.Dismiss(id, fact, new() { Reason = "X" }, who)),
            [PermissionKeys.CanCreateFinancePostingRule] = async who => await Rule(r => r.Create(id, request, who)),
            [PermissionKeys.CanApproveFinancePostingRule] = async who => await Rule(r => r.Decide(id, rule, FinanceDecision.Approved, null, who)),
            [PermissionKeys.CanRejectFinancePostingRule] = async who => await Rule(r => r.Decide(id, rule, FinanceDecision.Rejected, new() { Reason = "X" }, who)),
            [PermissionKeys.CanLoadFinanceSampleData] = async who => await Practice(p => p.LoadSample(id, new() { OtherCurrencyId = Books.Cedi }, who)),
            [PermissionKeys.CanResetFinancePracticeCompany] = async who => await Practice(p => p.Reset(id, who)),
        };
        Assert.Equal(Keys.Where(key => !key.StartsWith("CanView") && key != PermissionKeys.CanDeleteFinancePracticeGroup && new[] { "Waiting", "Posting", "Sample", "Practice" }.Any(key.Contains)).Order(), steps.Keys.Order());
        var outsider = await Books.Person(Keys);
        foreach (var (key, step) in steps)
        {
            var person = await Books.Person(Keys.Where(other => other != key).ToArray());
            Good(await Books.Setup(s => s.SetMembers(id, new() { UserIds = [Books.Maker, Books.Checker, person] }, Books.Maker)));
            Assert.Equal((key, "FinanceLedger.Permission"), (key, (await step(person)).Errors[0].Code));
            Assert.Equal((key, "FinanceLedger.Company"), (key, (await step(outsider)).Errors[0].Code));
        }
        Refused(await Fact(f => f.List(id, null, 1, 20, outsider)), "FinanceLedger.Company");
        Refused(await Rule(r => r.List(id, outsider)), "FinanceLedger.Company");
        var second = await Company("trading", Books.Dollar);
        Refused(await Fact(f => f.Retry(second, fact, Books.Maker)), "FinanceLedger.Fact");
        Refused(await Rule(r => r.Decide(second, rule, FinanceDecision.Approved, null, Books.Checker)), "FinanceLedger.Rule");
        Good(await Rule(r => r.Decide(id, rule, FinanceDecision.Rejected, new() { Reason = "Test" }, Books.Checker)));
    }
}

public class FinanceEventTests : FinanceEventRules, IAsyncLifetime
{
    private readonly DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
    public Task InitializeAsync() { Books = new(options); return Books.Start(); }
    public Task DisposeAsync() => Task.CompletedTask;

    [Fact] public Task Pharmaceutical_sample() => The_sample_pharmaceutical_story_gives_the_exact_closing_balances();
    [Fact] public Task Trading_sample() => The_sample_trading_story_works_in_another_currency_without_code();
    [Fact] public Task Waiting() => A_fact_that_cannot_be_posted_waits_with_the_reason_and_goes_through_once_it_is_settled();
    [Fact] public Task Once() => The_same_action_makes_one_fact_and_the_same_effect_is_posted_once();
    [Fact] public Task Rule_versions() => A_new_rule_version_needs_another_person_and_applies_from_its_date();
    [Fact] public Task Older_company() => An_older_company_gets_its_rules_from_the_newer_pack_and_keeps_its_own();
    [Fact] public Task Keys_and_membership() => Every_step_needs_its_own_key_and_membership();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_worker_posts_only_while_the_ledger_is_switched_on(bool enabled)
    {
        var id = await Company("trading", Books.Dollar); await Fact(f => f.Record(Received(id, "GRN-1")));
        await using var services = new ServiceCollection().AddLogging().Configure<FinanceLedgerOptions>(item => item.Enabled = enabled).AddScoped(_ => Books.Open()).AddScoped<FinanceLedgerService>().AddScoped<FinanceEvents>().BuildServiceProvider();
        using var worker = new FinanceEventWorker(services.GetRequiredService<IServiceScopeFactory>(), Options.Create(new FinanceLedgerOptions { Enabled = enabled }), NullLogger<FinanceEventWorker>.Instance);
        await worker.StartAsync(default);
        for (var i = 0; i < (enabled ? 100 : 10) && (await Read(id, "GRN-1")).Status == FinanceEventStatus.Waiting; i++) await Task.Delay(50);
        await worker.StopAsync(default);
        await using (var db = Books.Open()) Assert.Equal(enabled, await Facts(db, enabled).Record(Received(id, "GRN-2")));
        Assert.Equal(enabled ? FinanceEventStatus.Posted : FinanceEventStatus.Waiting, (await Read(id, "GRN-1")).Status);
    }
}

/// <summary>The same rules on real PostgreSQL, and those only a real database can show.</summary>
public class FinanceEventPostgresTests(FinanceLedgerDatabase database) : FinanceEventRules, IClassFixture<FinanceLedgerDatabase>
{
    private async Task Run(Func<Task> rule) { Books = new(database.Options); await Books.Start(); await rule(); }

    [FinanceLedgerPostgresFact] public Task Pharmaceutical_sample() => Run(The_sample_pharmaceutical_story_gives_the_exact_closing_balances);
    [FinanceLedgerPostgresFact] public Task Trading_sample() => Run(The_sample_trading_story_works_in_another_currency_without_code);
    [FinanceLedgerPostgresFact] public Task Waiting() => Run(A_fact_that_cannot_be_posted_waits_with_the_reason_and_goes_through_once_it_is_settled);
    [FinanceLedgerPostgresFact] public Task Once() => Run(The_same_action_makes_one_fact_and_the_same_effect_is_posted_once);
    [FinanceLedgerPostgresFact] public Task Rule_versions() => Run(A_new_rule_version_needs_another_person_and_applies_from_its_date);
    [FinanceLedgerPostgresFact] public Task Older_company() => Run(An_older_company_gets_its_rules_from_the_newer_pack_and_keeps_its_own);
    [FinanceLedgerPostgresFact] public Task Keys_and_membership() => Run(Every_step_needs_its_own_key_and_membership);

    /// <summary>FB05: the same fact sent twenty times at once, then posted by eight workers at once.</summary>
    [FinanceLedgerPostgresFact]
    public Task Many_senders_and_many_workers_make_one_entry() => Run(async () =>
    {
        var id = await Company("trading", Books.Dollar);
        var sent = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Fact(f => f.Record(Received(id, "GRN-1")))));
        Assert.Single(sent, isNew => isNew);
        for (var i = 2; i <= 12; i++) await Fact(f => f.Record(Received(id, $"GRN-{i}")));
        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => PostAll()));
        await using var db = database.Open();
        Assert.Equal(Enumerable.Range(1, 12), await db.FinanceEntries.Where(item => item.CompanyId == id).OrderBy(item => item.Number).Select(item => item.Number!.Value).ToListAsync());
        Assert.Equal(120, (await Books.Balances(id, End))["Goods for resale"]);
    });

    private sealed class StopOnce(int save) : SaveChangesInterceptor
    {
        private int saves;
        public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default) =>
            Interlocked.Increment(ref saves) == save ? throw new OperationCanceledException("The worker stopped here.") : ValueTask.FromResult(result);
    }

    /// <summary>FB07: whichever save the worker stops after, nothing is left behind and the next run finishes the work.</summary>
    [FinanceLedgerPostgresFact]
    public Task A_worker_that_stops_in_the_middle_leaves_nothing_half_done() => Run(async () =>
    {
        for (var save = 1; save <= 3; save++)
        {
            var id = await Company("trading", Books.Dollar); await Fact(f => f.Record(Received(id, "GRN-1")));
            var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(database.Connection).AddInterceptors(new StopOnce(save)).Options;
            await using (var stopping = new ApplicationDbContext(options, new AvlActor()))
                await Assert.ThrowsAsync<OperationCanceledException>(() => Facts(stopping).PostNext(DateTime.UtcNow.AddSeconds(5)));
            await using var db = database.Open();
            Assert.Equal((0, 0), (await db.FinanceEntries.CountAsync(item => item.CompanyId == id), await db.FinanceCompanies.Where(item => item.Id == id).Select(item => item.LastEntryNumber).SingleAsync()));
            await PostAll();
            Assert.Equal(1, await db.FinanceEntries.CountAsync(item => item.CompanyId == id && item.Number == 1));
        }
    });

    /// <summary>FB15: the fact lives and dies with the work it describes.</summary>
    [FinanceLedgerPostgresFact]
    public Task A_fact_is_lost_when_the_work_around_it_is_not_saved() => Run(async () =>
    {
        var id = await Company("trading", Books.Dollar);
        await using (var db = Books.Open())
        {
            await using var transaction = await db.Database.BeginTransactionAsync();
            Assert.True(await Facts(db).Record(Received(id, "GRN-1")));
            await transaction.RollbackAsync();
        }
        Assert.Empty(Good(await Fact(f => f.List(id, null, 1, 20, Books.Maker))).Data);
    });

    [FinanceLedgerPostgresFact]
    public Task A_reset_empties_one_practice_company_and_leaves_the_others() => Run(async () =>
    {
        var id = await Company("pharmaceutical", Books.Dollar); var other = await Company("pharmaceutical", Books.Dollar);
        foreach (var company in new[] { id, other }) Good(await Practice(p => p.LoadSample(company, new() { OtherCurrencyId = Books.Cedi }, Books.Maker)));
        await PostAll();
        var before = await Books.Balances(id, End);
        var entry = (await Read(id, "SAMPLE-01")).Entry.Id;
        var reversal = Good(await Books.Ledger(l => l.Reverse(id, entry, new() { RequestId = Guid.NewGuid(), Date = new(2026, 3, 1), Reason = "Practice" }, Books.Maker)));
        Good(await Books.Ledger(l => l.Approve(id, reversal, Books.Checker)));
        var accounts = Good(await Books.Setup(s => s.Accounts(id, Books.Maker))).Count;
        await FinanceLedgerDatabase.Close(database.Options, id, 1, Books.Maker);

        Good(await Practice(p => p.Reset(id, Books.Maker)));
        Assert.Empty(await Books.Balances(id, End));
        Assert.Empty(Good(await Fact(f => f.List(id, null, 1, 20, Books.Maker))).Data);
        Assert.Equal((accounts, FinancePacks.Latest("pharmaceutical").Rules.Count + FinancePacks.Latest("ghana").Rules.Count), (Good(await Books.Setup(s => s.Accounts(id, Books.Maker))).Count, Good(await Rule(r => r.List(id, Books.Maker))).Count));
        Assert.Equal(before, await Books.Balances(other, End));
        // The story can be told again from the first number.
        Good(await Practice(p => p.LoadSample(id, new() { OtherCurrencyId = Books.Cedi }, Books.Maker))); await PostAll();
        Assert.Equal(before, await Books.Balances(id, End));
        Assert.Equal(1, Good(await Books.Ledger(l => l.Entry(id, (Read(id, "SAMPLE-01").Result).Entry.Id, Books.Maker))).Number);
    });

    [FinanceLedgerPostgresFact]
    public Task Direct_sql_cannot_go_around_facts_rules_or_the_reset() => Run(async () =>
    {
        var id = await Company("trading", Books.Dollar); await Fact(f => f.Record(Received(id, "GRN-1"))); await Fact(f => f.Record(Received(id, "GRN-2", 5, Books.Cedi))); await PostAll();
        await using var db = database.Open();
        async Task Stopped(string sql)
        {
            await using var transaction = await db.Database.BeginTransactionAsync();
            Assert.Equal("FL001", (await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync(sql))).SqlState);
        }
        await Stopped($"""UPDATE "FinanceEvents" SET "Status" = 0 WHERE "CompanyId" = '{id}' AND "Reference" = 'GRN-1'""");
        await Stopped($"""UPDATE "FinanceEvents" SET "Amounts" = '[]' WHERE "CompanyId" = '{id}' AND "Reference" = 'GRN-2'""");
        await Stopped($"""UPDATE "FinanceEvents" SET "Status" = 1 WHERE "CompanyId" = '{id}' AND "Reference" = 'GRN-2'""");
        await Stopped($"""UPDATE "FinanceEvents" SET "Status" = 2 WHERE "CompanyId" = '{id}' AND "Reference" = 'GRN-2'""");
        await Stopped($"""UPDATE "FinancePostingRules" SET "Lines" = '[]' WHERE "CompanyId" = '{id}'""");
        await Stopped($"""DELETE FROM "FinancePostingRules" WHERE "CompanyId" = '{id}'""");
        foreach (var table in new[] { "FinanceEvents", "FinanceEntries" }) await Stopped($"""DELETE FROM "{table}" WHERE "CompanyId" = '{id}'""");
        await Stopped("""TRUNCATE "FinanceEvents" CASCADE""");
        // Permission to reset one company does not reach another.
        var second = await Company("trading", Books.Dollar);
        await Stopped($"""SELECT set_config('oryx.finance_reset', '{second}', true); DELETE FROM "FinanceEntryLines" WHERE "EntryId" IN (SELECT "Id" FROM "FinanceEntries" WHERE "CompanyId" = '{id}')""");
        // A manual entry still needs a second person, even when it borrows a fact.
        await Stopped($"""
            INSERT INTO "FinancePostingRules" ("Id", "CompanyId", "Type", "Version", "FromDate", "Lines", "Status", "CreatedAt", "CreatedById", "DecidedAt")
            VALUES (gen_random_uuid(), '{id}', 1, 9, '2026-01-01', '[]', 1, now(), '{Books.Maker}', now())
            """);
        await Stopped($"""
            INSERT INTO "FinanceRates" ("Id", "CompanyId", "BaseCurrencyId", "QuoteCurrencyId", "Rate", "Date", "Source", "IsSample", "Status", "CreatedAt", "CreatedById")
            VALUES (gen_random_uuid(), '{id}', '{Books.Dollar}', '{Books.Cedi}', 12, '2026-03-01', 'Straight in', false, 1, now(), '{Books.Maker}')
            """);
        // An official company is never emptied, whatever the setting says.
        await Stopped($"""
            ALTER TABLE "FinanceCompanies" DISABLE TRIGGER finance_company_guard; UPDATE "FinanceCompanies" SET "Kind" = 1 WHERE "Id" = '{id}';
            SELECT set_config('oryx.finance_reset', '{id}', true); DELETE FROM "FinanceEvents" WHERE "CompanyId" = '{id}' AND "Reference" = 'GRN-2'
            """);
    });
}
