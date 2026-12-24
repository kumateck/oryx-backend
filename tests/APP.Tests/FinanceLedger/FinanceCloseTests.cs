using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using SHARED;
using Xunit;
using static APP.Tests.FinanceLedger.FinanceLedgerFixture;

namespace APP.Tests.FinanceLedger;

public abstract class FinanceCloseRules : FinanceOpenItemRules
{
    /// <summary>The day after the last month used here, so every month is over.</summary>
    private protected static readonly DateOnly Later = new(2028, 6, 1);

    /// <summary>The services as the application registers them, so a check that is not registered is missed here too.</summary>
    private protected async Task<T> With<TService, T>(Func<TService, Task<T>> work, Action<IServiceCollection> more = null)
    {
        var services = new ServiceCollection();
        services.AddScoped(_ => Books.Open()).AddScoped(provider => new FinanceLedgerService(provider.GetRequiredService<ApplicationDbContext>())).AddScoped(provider => Facts(provider.GetRequiredService<ApplicationDbContext>()));
        FinanceCloseChecks.Add(services); more?.Invoke(services);
        await using var built = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        await using var scope = built.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<TService>());
    }

    private protected Task<T> Closing<T>(Func<FinanceClosing, Task<T>> work) => With(work);
    private protected Task<T> Worth<T>(Func<FinanceRevaluation, Task<T>> work) => With(work);
    private protected Task<T> Years<T>(Func<FinanceYears, Task<T>> work) => With(work);

    private protected async Task<Guid> Period(Guid company, int month, int year = 2026)
    {
        await using var db = Books.Open();
        return await db.FinancePeriods.Where(item => item.CompanyId == company && item.Number == month && item.Year == year).Select(item => item.Id).SingleAsync();
    }

    private protected async Task<FinanceCloseMonthDto> Month(Guid company, Guid period, DateOnly? today = null, Guid? who = null) =>
        Good(await Closing(c => c.Month(company, period, today ?? Later, who ?? Books.Maker)));

    private protected async Task<FinanceCloseTaskDto> Check(Guid company, Guid period, string key, DateOnly? today = null) => (await Month(company, period, today)).Tasks.Single(item => item.Key == key);

    private protected Task<Result<Guid>> Sign(Guid company, Guid period, FinanceCloseTaskDto task, Guid? who = null, FinanceCloseResult result = FinanceCloseResult.Done, string evidence = "Statement 12") =>
        Closing(c => c.Sign(company, period, new() { Task = task.Key, Result = result, Evidence = evidence, Seen = task.Seen }, Later, who ?? Books.Maker));

    private protected async Task SignAll(Guid company, Guid period, DateOnly? today = null)
    {
        foreach (var task in (await Month(company, period, today)).Tasks.Where(item => item.State == FinanceCloseState.ToSign)) Good(await Sign(company, period, task));
    }

    private protected Task<Result<Guid>> Close(Guid company, Guid period, Guid? who = null, DateOnly? today = null) => Closing(c => c.Close(company, period, today ?? Later, who ?? Books.Checker));
    private protected async Task SignAndClose(Guid company, Guid period) { await SignAll(company, period); Good(await Close(company, period)); }

    private protected async Task Reopen(Guid company, Guid period, string reason = "A bill was missed")
    {
        var asked = Good(await Closing(c => c.AskReopening(company, period, new() { Reason = reason }, Books.Maker)));
        Good(await Closing(c => c.DecideReopening(company, asked, FinanceDecision.Approved, null, Books.Checker)));
    }

    private protected async Task<Guid> Revalue(Guid company, Guid period)
    {
        var shown = Good(await Worth(r => r.Preview(company, period, Books.Maker)));
        Assert.Null(shown.Refusal);
        return Good(await Worth(r => r.Post(company, period, new() { RequestId = Guid.NewGuid(), ToPost = shown.ToPost }, Books.Maker)));
    }

    private protected async Task<Dictionary<string, Guid>> AccountsOf(Guid company) => Good(await Books.Setup(s => s.Accounts(company, Books.Maker))).ToDictionary(item => item.Name, item => item.Id);

    private protected async Task<Guid> Entry(Guid company, DateOnly date, string debit, string credit, decimal amount, Guid? currency = null, bool approve = true)
    {
        var accounts = await AccountsOf(company);
        CreateFinanceEntryLineRequest Line(string name, FinanceSide side) => new() { AccountId = accounts[name], Side = side, Amount = amount, CurrencyId = currency ?? Books.Dollar };
        var id = Good(await Books.Ledger(l => l.Create(company, Request(date, Line(debit, FinanceSide.Debit), Line(credit, FinanceSide.Credit)), Books.Maker)));
        return approve ? Good(await Books.Ledger(l => l.Approve(company, id, Books.Checker))) : id;
    }

    protected async Task A_month_closes_only_when_every_check_is_ready_or_signed_by_somebody_else()
    {
        var id = await Company("trading", Books.Dollar); var january = await Period(id, 1);
        await Entry(id, Day(1, 5), "Bank", "Owners' capital", 1_000);
        var month = await Month(id, january);
        Assert.False(month.Ready);
        Assert.Equal(month.Tasks.Count, month.Tasks.Select(item => item.Key).Distinct().Count());
        Assert.Equal(["bank-agreed", "costs-complete", "statements-reviewed"], month.Tasks.Where(item => item.State == FinanceCloseState.ToSign).Select(item => item.Key));
        Refused(await Close(id, january), "FinanceLedger.CloseNotReady");

        var bank = month.Tasks.Single(item => item.Key == "bank-agreed");
        Assert.Contains("1,000.00", bank.Detail);
        Refused(await Sign(id, january, bank, evidence: "  "), "FinanceLedger.CloseEvidence");
        Refused(await Sign(id, january, bank, evidence: new string('x', 1001)), "FinanceLedger.CloseEvidence");
        Refused(await Sign(id, january, bank, result: (FinanceCloseResult)9), "FinanceLedger.CloseResult");
        Refused(await Sign(id, january, new() { Key = "made-up", Seen = "x" }), "FinanceLedger.CloseTask");
        Refused(await Sign(id, january, month.Tasks.Single(item => item.Key == "waiting-facts")), "FinanceLedger.CloseTask");
        // A problem somebody writes down stops the close until it is signed as done.
        Good(await Sign(id, january, bank, result: FinanceCloseResult.Problem, evidence: "50 is missing"));
        Assert.Equal((FinanceCloseState.Blocked, "50 is missing"), ((await Check(id, january, "bank-agreed")).State, (await Check(id, january, "bank-agreed")).Evidence));
        await SignAll(id, january);
        Refused(await Close(id, january), "FinanceLedger.CloseNotReady");
        Good(await Sign(id, january, bank));

        month = await Month(id, january);
        Assert.True(month.Ready); Assert.True(month.SignedByMe); Assert.False((await Month(id, january, who: Books.Checker)).SignedByMe);
        Refused(await Close(id, january, Books.Maker), "FinanceLedger.OwnWork");
        Good(await Close(id, january));
        Refused(await Close(id, january), "FinanceLedger.PeriodClosed");
        Refused(await Sign(id, january, bank), "FinanceLedger.PeriodClosed");

        month = await Month(id, january);
        Assert.Equal((FinancePeriodStatus.Closed, true, 1), (month.Status, month.IsLastClosed, month.Closings.Count));
        Assert.Equal("Statement 12", month.Tasks.Single(item => item.Key == "bank-agreed").Evidence);
        Refused(await Books.Ledger(l => l.Create(id, Request(Day(1, 31), new CreateFinanceEntryLineRequest { AccountId = (AccountsOf(id).Result)["Bank"], Side = FinanceSide.Debit, Amount = 1, CurrencyId = Books.Dollar },
            new CreateFinanceEntryLineRequest { AccountId = (AccountsOf(id).Result)["Owners' capital"], Side = FinanceSide.Credit, Amount = 1, CurrencyId = Books.Dollar }), Books.Maker)), "FinanceLedger.PeriodClosed");
        var overview = Good(await Closing(c => c.Overview(id, Books.Maker))).Years.Single();
        Assert.Equal((12, 2, 1), (overview.Months.Count, overview.Months.Single(item => item.IsNextToClose).Number, overview.Months.Single(item => item.IsLastClosed).Number));
    }

    protected async Task A_signature_stops_counting_when_the_figures_change()
    {
        var id = await Company("trading", Books.Dollar); var january = await Period(id, 1);
        await Entry(id, Day(1, 5), "Bank", "Owners' capital", 1_000);
        var old = await Check(id, january, "bank-agreed");
        await SignAll(id, january);
        Assert.True((await Month(id, january)).Ready);
        // An entry of February changes nothing for January.
        await Entry(id, Day(2, 1), "Bank", "Owners' capital", 1);
        Assert.True((await Month(id, january)).Ready);
        await Entry(id, Day(1, 31), "Bank", "Owners' capital", 5);
        var task = await Check(id, january, "bank-agreed");
        Assert.Equal((FinanceCloseState.ToSign, true), (task.State, task.Outdated));
        Refused(await Close(id, january), "FinanceLedger.CloseNotReady");
        Refused(await Sign(id, january, old), "FinanceLedger.CloseSeen");
        await SignAndClose(id, january);
    }

    protected async Task What_must_be_put_right_cannot_be_signed_away()
    {
        var id = await Company("trading", Books.Dollar); var (january, february) = (await Period(id, 1), await Period(id, 2));
        async Task Blocked(Guid period, string key)
        {
            var task = await Check(id, period, key);
            Assert.Equal((key, FinanceCloseState.Blocked), (task.Key, task.State)); Assert.False(string.IsNullOrWhiteSpace(task.Detail));
            Refused(await Sign(id, period, task), "FinanceLedger.CloseTask");
        }
        await Blocked(february, "earlier-months");
        var entry = await Entry(id, Day(1, 5), "Bank", "Owners' capital", 10, approve: false);
        await Blocked(january, "entries-to-approve");
        Good(await Books.Ledger(l => l.Approve(id, entry, Books.Checker)));
        Assert.Equal(FinanceCloseState.Ready, (await Check(id, january, "entries-to-approve")).State);

        // A fact without a rate waits; setting it aside needs a signature that says why.
        Assert.True(await Fact(f => f.Record(Received(id, "GRN-1", 5, Books.Cedi, Day(1, 8))))); await PostAll();
        await Blocked(january, "waiting-facts");
        var fact = await Read(id, "GRN-1");
        Good(await Fact(f => f.Dismiss(id, fact.Id, new() { Reason = "Entered twice" }, Books.Maker)));
        Assert.Equal(FinanceCloseState.Ready, (await Check(id, january, "waiting-facts")).State);
        var aside = await Check(id, january, "facts-set-aside");
        Assert.Equal(FinanceCloseState.ToSign, aside.State); Assert.Contains("Entered twice", aside.Detail);
        // Shown once: the next month does not ask again.
        await SignAndClose(id, january);
        Assert.Equal(FinanceCloseState.Ready, (await Check(id, february, "facts-set-aside")).State);
        Assert.Equal(FinanceCloseState.Ready, (await Check(id, february, "earlier-months")).State);
    }

    protected async Task A_practice_month_may_close_early_with_a_signature_and_an_official_one_may_not()
    {
        var id = await Company("trading", Books.Dollar); var january = await Period(id, 1);
        Assert.Equal(FinanceCloseState.ToSign, (await Check(id, january, "month-over", Day(1, 31))).State);
        Assert.Equal(FinanceCloseState.Ready, (await Check(id, january, "month-over", Day(2, 1))).State);
        await using var db = Books.Open();
        var (company, period) = (await db.FinanceCompanies.AsNoTracking().SingleAsync(item => item.Id == id), await db.FinancePeriods.AsNoTracking().SingleAsync(item => item.Id == january));
        company.Kind = FinanceCompanyKind.Official;
        Task<FinanceCloseFinding> Look(DateOnly today) => With((IEnumerable<IFinanceCloseCheck> all) => all.Single(item => item.Key == "month-over").Look(new(company, period, today)));
        Assert.Equal((FinanceCloseState.Blocked, FinanceCloseState.Ready), ((await Look(Day(1, 31))).State, (await Look(Day(2, 1))).State));
    }

    protected async Task Opening_a_month_again_takes_two_people_and_every_signature_anew()
    {
        var id = await Company("trading", Books.Dollar); var (january, february) = (await Period(id, 1), await Period(id, 2));
        Refused(await Closing(c => c.AskReopening(id, january, new() { Reason = "X" }, Books.Maker)), "FinanceLedger.PeriodOpen");
        await SignAndClose(id, january); await SignAndClose(id, february);
        Refused(await Closing(c => c.AskReopening(id, january, new() { Reason = "X" }, Books.Maker)), "FinanceLedger.ReopeningOrder");
        Refused(await Closing(c => c.AskReopening(id, february, new() { Reason = " " }, Books.Maker)), "FinanceLedger.Reason");
        // A late fact waits, and says so on the closed month.
        Assert.True(await Fact(f => f.Record(Received(id, "LATE", 5, date: Day(2, 8))))); await PostAll();
        Assert.Equal(1, (await Month(id, february)).LateFacts);

        var asked = Good(await Closing(c => c.AskReopening(id, february, new() { Reason = "A delivery was missed" }, Books.Maker)));
        Refused(await Closing(c => c.AskReopening(id, february, new() { Reason = "Again" }, Books.Checker)), "FinanceLedger.ReopeningWaits");
        Refused(await Closing(c => c.DecideReopening(id, asked, FinanceDecision.Approved, null, Books.Maker)), "FinanceLedger.OwnWork");
        Refused(await Closing(c => c.DecideReopening(id, asked, FinanceDecision.Rejected, new(), Books.Checker)), "FinanceLedger.Reason");
        Good(await Closing(c => c.DecideReopening(id, asked, FinanceDecision.Rejected, new() { Reason = "Not needed" }, Books.Checker)));
        Refused(await Closing(c => c.DecideReopening(id, asked, FinanceDecision.Approved, null, Books.Checker)), "FinanceLedger.Decided");
        Assert.Equal(FinancePeriodStatus.Closed, (await Month(id, february)).Status);

        await Reopen(id, february); await PostAll();
        Assert.Equal(FinanceEventStatus.Posted, (await Read(id, "LATE")).Status);
        var month = await Month(id, february);
        Assert.Equal((FinancePeriodStatus.Open, false, 2), (month.Status, month.SignedByMe, month.Reopenings.Count));
        Assert.All(month.Tasks, task => Assert.Null(task.SignedBy));
        await SignAndClose(id, february);
        Assert.Equal(2, (await Month(id, february)).Closings.Count);
        await Reopen(id, february); await Reopen(id, january);
        Assert.Equal(1, Good(await Closing(c => c.Overview(id, Books.Maker))).Years.Single().Months.Single(item => item.IsNextToClose).Number);
    }

    protected async Task Open_balances_stand_at_the_closing_rate_and_go_back_the_next_day()
    {
        // Ledger in dollars. A bill of 1,200 cedis at 12 is 100; at 10 it is 120, a loss of 20. Bank of 600 cedis was 50, now 60, a gain of 10.
        var id = await Company("trading", Books.Dollar); var (january, february) = (await Period(id, 1), await Period(id, 2));
        await Books.Rate(12, Day(1, 5), id);
        await Say(Bill(id, "B-1", Day(1, 5), 1_200, Books.Cedi));
        await Entry(id, Day(1, 5), "Bank", "Owners' capital", 600, Books.Cedi);
        var before = await Books.Balances(id, End);
        Assert.Equal(FinanceCloseState.Blocked, (await Check(id, january, "closing-rates")).State);
        Assert.NotNull(Good(await Worth(r => r.Preview(id, january, Books.Maker))).Refusal);
        Refused(await Worth(r => r.Post(id, january, new() { RequestId = Guid.NewGuid() }, Books.Maker)), "FinanceLedger.RateMissing");
        await Books.Rate(10, Day(1, 31), id);

        var shown = Good(await Worth(r => r.Preview(id, january, Books.Maker)));
        Assert.Equal((-10m, 0m, -10m, true, 2), (shown.Needed, shown.Posted, shown.ToPost, shown.Outstanding, shown.Lines.Count));
        Assert.Equal(FinanceCloseState.Blocked, (await Check(id, january, "revalued")).State);
        Refused(await Worth(r => r.Post(id, january, new() { RequestId = Guid.NewGuid(), ToPost = -9 }, Books.Maker)), "FinanceLedger.Revaluation");
        PostFinanceRevaluationRequest request = new() { RequestId = Guid.NewGuid(), ToPost = -10 };
        Good(await Worth(r => r.Post(id, january, request, Books.Maker)));
        Good(await Worth(r => r.Post(id, january, request, Books.Maker)));
        Refused(await Worth(r => r.Post(id, january, new() { RequestId = Guid.NewGuid() }, Books.Maker)), "FinanceLedger.Revaluation");
        Assert.Equal(FinanceCloseState.Ready, (await Check(id, january, "revalued")).State);
        var last = await Books.Balances(id, Day(1, 31));
        Assert.Equal((-20m, 10m, 10m), (last["Payables, change in exchange rates"], last["Bank and cash, change in exchange rates"], last["Exchange differences on open balances"]));
        // Documents keep their amount, so ageing agrees on both days, and the next day everything is as it was.
        await Agrees(id, Day(1, 31), Day(2, 1));
        Assert.Equal(before, await Books.Balances(id, Day(2, 1)));

        // A bill that arrives after the first run: only the rest is posted.
        await Books.Rate(12, Day(1, 18), id);
        await Say(Bill(id, "B-2", Day(1, 20), 120, Books.Cedi));
        shown = Good(await Worth(r => r.Preview(id, january, Books.Maker)));
        Assert.Equal((-12m, -10m, -2m), (shown.Needed, shown.Posted, shown.ToPost));
        await Revalue(id, january);
        Assert.Equal(-22m, (await Books.Balances(id, Day(1, 31)))["Payables, change in exchange rates"]);
        Assert.DoesNotContain("Payables, change in exchange rates", (await Books.Balances(id, Day(2, 1))).Keys);

        // Paid in February at 10: the real loss is posted once, not on top of the one of January.
        await Books.Rate(10, Day(2, 3), id);
        await Say(Paid(id, "P-1", Day(2, 3), 1_320, Books.Cedi, For("B-1"), For("B-2")));
        var after = await Books.Balances(id, Day(2, 28));
        Assert.Equal(22m, after["Exchange gains and losses"]);
        Assert.DoesNotContain("Exchange differences on open balances", after.Keys);
        Assert.DoesNotContain("Suppliers", after.Keys);
        await SignAndClose(id, january);
        Refused(await Worth(r => r.Post(id, january, new() { RequestId = Guid.NewGuid() }, Books.Maker)), "FinanceLedger.PeriodClosed");
        // Bank stays: 600 less 1,320 cedis are 720 owed to the bank. Without a rate for the last day nothing is worked out, and that is said.
        shown = Good(await Worth(r => r.Preview(id, february, Books.Maker)));
        Assert.Equal((false, "There is no approved rate for Ghanaian Cedi for the last day of the month. Add one and have it approved first."), (shown.Outstanding, shown.Refusal));
        await Books.Rate(8, Day(2, 28), id);
        Assert.True(Good(await Worth(r => r.Preview(id, february, Books.Maker))).Outstanding);
    }

    protected async Task The_profit_of_a_year_moves_once_every_month_is_closed()
    {
        var id = await Company("trading", Books.Dollar);
        await Entry(id, Day(3, 5), "Bank", "Other income", 500);
        await Entry(id, Day(4, 5), "Exchange gains and losses", "Bank", 120);
        Refused(await Years(y => y.Transfer(id, 2026, Books.Maker)), "FinanceLedger.YearOpen");
        Refused(await Years(y => y.Transfer(id, 2020, Books.Maker)), "FinanceLedger.Year");
        for (var month = 1; month <= 12; month++) await SignAndClose(id, await Period(id, month));
        Refused(await Years(y => y.Transfer(id, 2026, Books.Maker)), "FinanceLedger.NextYear");
        Refused(await Years(y => y.OpenNext(id, 2028, Books.Maker)), "FinanceLedger.NextYear");
        Good(await Years(y => y.OpenNext(id, 2027, Books.Maker))); Good(await Years(y => y.OpenNext(id, 2027, Books.Maker)));
        var january = await Period(id, 1, 2027);
        Assert.Equal(FinanceCloseState.Blocked, (await Check(id, january, "year-moved")).State);

        var closing = await Books.Balances(id, End);
        var entry = Good(await Years(y => y.Transfer(id, 2026, Books.Maker)));
        Refused(await Years(y => y.Transfer(id, 2026, Books.Maker)), "FinanceLedger.YearTransfer");
        Refused(await Books.Ledger(l => l.Approve(id, entry, Books.Maker)), "FinanceLedger.OwnWork");
        Good(await Books.Ledger(l => l.Approve(id, entry, Books.Checker)));
        Refused(await Years(y => y.Transfer(id, 2026, Books.Maker)), "FinanceLedger.YearTransfer");
        // The last day of the old year is untouched; the new year starts with the profit in equity.
        Assert.Equal(closing, await Books.Balances(id, End));
        Assert.Equal(new Dictionary<string, decimal> { ["Bank"] = 380, ["Retained earnings"] = -380 }, await Books.Balances(id, new(2027, 1, 1)));
        Assert.True((await Books.Ledger(l => l.Reverse(id, entry, new() { RequestId = Guid.NewGuid(), Date = new(2027, 1, 5), Reason = "Back" }, Books.Maker))).IsFailure);
        Assert.Equal(FinanceCloseState.Ready, (await Check(id, january, "year-moved")).State);
        var year = Good(await Closing(c => c.Overview(id, Books.Maker))).Years.Single(item => item.Year == 2026);
        Assert.Equal((380m, 0m, true, entry), (year.Profit, year.ProfitToMove, year.Moved, year.Transfer.Id));

        // The auditor changes the old year: only the difference is left to move.
        await Reopen(id, await Period(id, 12));
        await Entry(id, End, "Exchange gains and losses", "Bank", 30);
        Assert.Equal(FinanceCloseState.Blocked, (await Check(id, january, "year-moved")).State);
        await SignAndClose(id, await Period(id, 12));
        Good(await Books.Ledger(async l => await l.Approve(id, Good(await Years(y => y.Transfer(id, 2026, Books.Maker))), Books.Checker)));
        Assert.Equal(new Dictionary<string, decimal> { ["Bank"] = 350, ["Retained earnings"] = -350 }, await Books.Balances(id, new(2027, 1, 1)));
    }

    protected async Task Another_area_adds_a_check_with_one_class()
    {
        var id = await Company("trading", Books.Dollar); var january = await Period(id, 1);
        var month = Good(await With((FinanceClosing c) => c.Month(id, january, Later, Books.Maker), services => services.AddScoped<IFinanceCloseCheck, Extra>()));
        Assert.Equal(("extra", FinanceCloseState.Blocked), (month.Tasks[^1].Key, month.Tasks[^1].State));
        await SignAll(id, january);
        Refused(await With((FinanceClosing c) => c.Close(id, january, Later, Books.Checker), services => services.AddScoped<IFinanceCloseCheck, Extra>()), "FinanceLedger.CloseNotReady");
        Good(await Close(id, january));
    }

    private sealed class Extra : IFinanceCloseCheck
    {
        public string Key => "extra"; public string Name => "Extra"; public int Order => 500; public string Page => null;
        public Task<FinanceCloseFinding> Look(FinanceCloseMonth month) => Task.FromResult(FinanceCloseFinding.Blocked("Not yet."));
    }

    /// <summary>Every write, with the one key it needs. Holding all the other ledger keys is not enough, and a stranger sees nothing.</summary>
    protected async Task Every_write_needs_its_own_key_and_membership()
    {
        var id = await Company("trading", Books.Dollar); var january = await Period(id, 1); var bank = await Check(id, january, "bank-agreed");
        await SignAndClose(id, january);
        var asked = Good(await Closing(c => c.AskReopening(id, january, new() { Reason = "X" }, Books.Maker)));
        var february = await Period(id, 2);
        var writes = new Dictionary<string, Func<Guid, Task<Result>>>
        {
            [PermissionKeys.CanSignFinanceCloseTask] = async who => await Sign(id, february, bank, who),
            [PermissionKeys.CanCloseFinancePeriod] = async who => await Close(id, february, who),
            [PermissionKeys.CanRequestFinancePeriodReopening] = async who => await Closing(c => c.AskReopening(id, january, new() { Reason = "X" }, who)),
            [PermissionKeys.CanApproveFinancePeriodReopening] = async who => await Closing(c => c.DecideReopening(id, asked, FinanceDecision.Approved, null, who)),
            [PermissionKeys.CanRejectFinancePeriodReopening] = async who => await Closing(c => c.DecideReopening(id, asked, FinanceDecision.Rejected, new() { Reason = "X" }, who)),
            [PermissionKeys.CanPostFinanceRevaluation] = async who => await Worth(r => r.Post(id, february, new() { RequestId = Guid.NewGuid() }, who)),
            [PermissionKeys.CanOpenFinanceYear] = async who => await Years(y => y.OpenNext(id, 2027, who)),
            [PermissionKeys.CanPrepareFinanceYearTransfer] = async who => await Years(y => y.Transfer(id, 2026, who)),
        };
        Assert.Equal(Keys.Where(key => !key.StartsWith("CanView") && new[] { "FinanceClose", "FinancePeriod", "FinanceRevaluation", "FinanceYear" }.Any(key.Contains)).Order(), writes.Keys.Order());
        var stranger = await Books.Person(Keys);
        foreach (var (key, write) in writes)
        {
            var person = await Books.Person(Keys.Where(other => other != key).ToArray());
            Good(await Books.Setup(s => s.SetMembers(id, new() { UserIds = [Books.Maker, Books.Checker, person] }, Books.Maker)));
            foreach (var (who, code) in new[] { (person, "FinanceLedger.Permission"), (stranger, "FinanceLedger.Company") })
            {
                var refused = await write(who);
                Assert.True(refused.IsFailure, key); Assert.Equal((key, code), (key, refused.Errors[0].Code));
            }
        }
        Refused(await Closing(c => c.Overview(id, stranger)), "FinanceLedger.Company");
        Refused(await Closing(c => c.Month(id, january, Later, stranger)), "FinanceLedger.Company");
        Refused(await Worth(r => r.Preview(id, january, stranger)), "FinanceLedger.Company");
        var other = await Company("trading", Books.Dollar);
        Refused(await Closing(c => c.Month(other, january, Later, Books.Maker)), "FinanceLedger.Period");
        Refused(await Close(other, january), "FinanceLedger.Period");
    }
}

public class FinanceCloseTests : FinanceCloseRules, IAsyncLifetime
{
    public async Task InitializeAsync()
    {
        Books = new(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options); await Books.Start();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact] public Task Closing_a_month() => A_month_closes_only_when_every_check_is_ready_or_signed_by_somebody_else();
    [Fact] public Task Signatures() => A_signature_stops_counting_when_the_figures_change();
    [Fact] public Task Blocked() => What_must_be_put_right_cannot_be_signed_away();
    [Fact] public Task Early() => A_practice_month_may_close_early_with_a_signature_and_an_official_one_may_not();
    [Fact] public Task Reopening() => Opening_a_month_again_takes_two_people_and_every_signature_anew();
    [Fact] public Task Revaluation() => Open_balances_stand_at_the_closing_rate_and_go_back_the_next_day();
    [Fact] public Task Year_end() => The_profit_of_a_year_moves_once_every_month_is_closed();
    [Fact] public Task More_checks() => Another_area_adds_a_check_with_one_class();
    [Fact] public Task Permissions() => Every_write_needs_its_own_key_and_membership();
}

public class FinanceClosePostgresTests(FinanceLedgerDatabase database) : FinanceCloseRules, IClassFixture<FinanceLedgerDatabase>
{
    private async Task Run(Func<Task> rule) { Books = new(database.Options); await Books.Start(); await rule(); }

    [FinanceLedgerPostgresFact] public Task Closing_a_month() => Run(A_month_closes_only_when_every_check_is_ready_or_signed_by_somebody_else);
    [FinanceLedgerPostgresFact] public Task Signatures() => Run(A_signature_stops_counting_when_the_figures_change);
    [FinanceLedgerPostgresFact] public Task Blocked() => Run(What_must_be_put_right_cannot_be_signed_away);
    [FinanceLedgerPostgresFact] public Task Early() => Run(A_practice_month_may_close_early_with_a_signature_and_an_official_one_may_not);
    [FinanceLedgerPostgresFact] public Task Reopening() => Run(Opening_a_month_again_takes_two_people_and_every_signature_anew);
    [FinanceLedgerPostgresFact] public Task Revaluation() => Run(Open_balances_stand_at_the_closing_rate_and_go_back_the_next_day);
    [FinanceLedgerPostgresFact] public Task Year_end() => Run(The_profit_of_a_year_moves_once_every_month_is_closed);
    [FinanceLedgerPostgresFact] public Task More_checks() => Run(Another_area_adds_a_check_with_one_class);
    [FinanceLedgerPostgresFact] public Task Permissions() => Run(Every_write_needs_its_own_key_and_membership);

    [FinanceLedgerPostgresFact]
    public Task Direct_sql_cannot_go_around_the_close() => Run(async () =>
    {
        async Task Stopped(string sql)
        {
            await using var db = database.Open(); await using var transaction = await db.Database.BeginTransactionAsync();
            // Some rules are checked when the transaction commits.
            var error = await Assert.ThrowsAsync<PostgresException>(async () => { await db.Database.ExecuteSqlRawAsync(sql.Replace("{", "{{").Replace("}", "}}")); await transaction.CommitAsync(); });
            Assert.True(error.SqlState == "FL001", $"{error.MessageText}: {sql}");
        }
        var id = await Company("trading", Books.Dollar); var (january, february) = (await Period(id, 1), await Period(id, 2));
        await Entry(id, Day(1, 5), "Bank", "Owners' capital", 10);
        string Record(Guid period, Guid who, int number, int round = 0) => $"""
            INSERT INTO "FinancePeriodClosings" ("Id", "CompanyId", "PeriodId", "Round", "LastEntryNumber", "Tasks", "CreatedAt", "CreatedById") VALUES (gen_random_uuid(), '{id}', '{period}', {round}, {number}, '[]', now(), '{who}');
            """;
        string Status(Guid period, int status) => $"""UPDATE "FinancePeriods" SET "Status" = {status} WHERE "Id" = '{period}';""";
        await Stopped(Status(january, 2)); await Stopped(Status(january, 1));
        await Stopped(Record(january, Books.Checker, 1));                                  // a record without closing the month
        await Stopped(Record(january, Books.Checker, 0) + Status(january, 2));              // it missed an entry
        await Stopped(Record(february, Books.Checker, 1) + Status(february, 2));            // January is open
        var bank = await Check(id, january, "bank-agreed"); Good(await Sign(id, january, bank));
        await Stopped(Record(january, Books.Maker, 1) + Status(january, 2));                // signed a task
        var waiting = await Entry(id, Day(1, 6), "Bank", "Owners' capital", 10, approve: false);
        await Stopped(Record(january, Books.Checker, 1) + Status(january, 2));
        Good(await Books.Ledger(l => l.Reject(id, waiting, new() { Reason = "Not needed" }, Books.Checker)));
        await Stopped($"""UPDATE "FinanceCloseSignatures" SET "Evidence" = 'x' WHERE "CompanyId" = '{id}'""");
        await Stopped($"""DELETE FROM "FinanceCloseSignatures" WHERE "CompanyId" = '{id}'""");
        await SignAndClose(id, january);

        await Stopped(Status(january, 0));
        await Stopped($"""UPDATE "FinancePeriodClosings" SET "LastEntryNumber" = 99 WHERE "CompanyId" = '{id}'""");
        await Stopped($"""DELETE FROM "FinancePeriodClosings" WHERE "CompanyId" = '{id}'""");
        await Stopped("""TRUNCATE "FinancePeriodClosings" """); await Stopped("""TRUNCATE "FinanceCloseSignatures" """); await Stopped("""TRUNCATE "FinancePeriodReopenings" """);
        await Stopped($"""INSERT INTO "FinanceCloseSignatures" ("Id", "CompanyId", "PeriodId", "Round", "Task", "Result", "Evidence", "Seen", "CreatedAt", "CreatedById") VALUES (gen_random_uuid(), '{id}', '{january}', 0, 'x', 0, 'x', 'x', now(), '{Books.Maker}')""");
        string Ask(int status) => $"""INSERT INTO "FinancePeriodReopenings" ("Id", "CompanyId", "PeriodId", "Reason", "Status", "CreatedAt", "CreatedById") VALUES (gen_random_uuid(), '{id}', '{january}', 'x', {status}, now(), '{Books.Maker}');""";
        await Stopped(Ask(1));
        var asked = Good(await Closing(c => c.AskReopening(id, january, new() { Reason = "X" }, Books.Maker)));
        string Decide(Guid who) => $"""UPDATE "FinancePeriodReopenings" SET "Status" = 1, "DecidedAt" = now(), "DecidedById" = '{who}' WHERE "Id" = '{asked}';""";
        await Stopped(Decide(Books.Maker) + Status(january, 0));
        await Stopped(Decide(Books.Checker));                                               // approved, but the month stays closed
        await Stopped($"""UPDATE "FinancePeriodReopenings" SET "Reason" = 'y' WHERE "Id" = '{asked}'""");
        await Stopped($"""DELETE FROM "FinancePeriodReopenings" WHERE "Id" = '{asked}'""");
        await Stopped($"""
            INSERT INTO "FinanceEntries" ("Id", "CompanyId", "RequestId", "Date", "PeriodId", "Reason", "Status", "Kind", "CreatedAt", "CreatedById")
            VALUES (gen_random_uuid(), '{id}', gen_random_uuid(), '2026-02-01', '{february}', 'x', 0, 1, now(), '{Books.Maker}')
            """);
        await Stopped($"""
            INSERT INTO "FinancePeriods" ("Id", "CompanyId", "Year", "Number", "StartDate", "EndDate", "Status") VALUES (gen_random_uuid(), '{id}', 2025, 12, '2025-12-01', '2025-12-31', 0)
            """);
        Assert.Equal(FinancePeriodStatus.Closed, (await Month(id, january)).Status);
    });

    [FinanceLedgerPostgresFact]
    public Task A_reset_opens_the_months_of_a_practice_company_again() => Run(async () =>
    {
        var id = await Company("trading", Books.Dollar); await Entry(id, Day(1, 5), "Bank", "Owners' capital", 10);
        await SignAndClose(id, await Period(id, 1)); await Reopen(id, await Period(id, 1)); await SignAndClose(id, await Period(id, 1));
        Good(await Practice(p => p.Reset(id, Books.Maker)));
        var month = await Month(id, await Period(id, 1));
        Assert.Equal((FinancePeriodStatus.Open, 0, 0), (month.Status, month.Closings.Count, month.Reopenings.Count));
        await Entry(id, Day(1, 5), "Bank", "Owners' capital", 10); await SignAndClose(id, await Period(id, 1));
    });

    /// <summary>What the closing person counted must stay true: nothing slips into a month after it closes, by any route.</summary>
    [FinanceLedgerPostgresFact]
    public Task Nothing_slips_into_a_month_that_closes_at_the_same_moment() => Run(async () =>
    {
        const int companies = 3, months = 12, each = 2;
        var tally = new System.Collections.Concurrent.ConcurrentDictionary<string, int>();
        void Count(string route, bool ok) => tally.AddOrUpdate($"{route} {(ok ? "in" : "out")}", 1, (_, now) => now + 1);

        async Task Story(int seed)
        {
            var random = new Random(seed);
            var id = await Company("trading", Books.Dollar); var accounts = await AccountsOf(id);
            CreateFinanceEntryRequest Ask(DateOnly date) => Request(date, new CreateFinanceEntryLineRequest { AccountId = accounts["Bank"], Side = FinanceSide.Debit, Amount = 1, CurrencyId = Books.Dollar },
                new CreateFinanceEntryLineRequest { AccountId = accounts["Owners' capital"], Side = FinanceSide.Credit, Amount = 1, CurrencyId = Books.Dollar });
            for (var number = 1; number <= months; number++)
            {
                var (date, period) = (Day(number, 10), await Period(id, number));
                await Say(Bill(id, $"B-{number}", date, 10), Paid(id, $"P-{number}", date, 10));
                var pair = (await Items(id, FinanceItemArea.Suppliers)).Where(item => item.Document == $"B-{number}" || item.Document == $"P-{number}").ToList();
                Assert.Equal(2, pair.Count);

                // By the service, which takes the company's lock.
                async Task Service(int wait)
                {
                    await Task.Delay(wait);
                    var made = await Books.Ledger(l => l.Create(id, Ask(date), Books.Maker));
                    Count("service", made.IsSuccess);
                    // The hand-made entry below may take the same number first; the person then approves again. Until then the month cannot close.
                    for (var turn = 0; made.IsSuccess && !(await Books.Ledger(l => l.Approve(id, made.Value, Books.Checker))).IsSuccess; turn++) { Assert.True(turn < 50); await Task.Delay(2); }
                }
                // By a fact, as daily work does it.
                async Task Daily(int wait, string key)
                {
                    await Task.Delay(wait);
                    Assert.True(await Fact(f => f.Record(Received(id, key, 3, date: date))));
                    // Another story may take it first; what became of it is counted after the month.
                    for (var turn = 0; turn < 3; turn++) await Fact(f => f.PostNext(DateTime.UtcNow.AddSeconds(5)));
                }
                // By hand in the database, without the company's lock: made and posted in one transaction.
                async Task Direct(int wait)
                {
                    await Task.Delay(wait);
                    await using var db = database.Open(); await using var transaction = await db.Database.BeginTransactionAsync();
                    try
                    {
                        var entry = Guid.NewGuid();
                        await db.Database.ExecuteSqlInterpolatedAsync($"""
                            INSERT INTO "FinanceEntries" ("Id", "CompanyId", "RequestId", "Date", "PeriodId", "Reason", "Status", "Kind", "CreatedAt", "CreatedById") VALUES ({entry}, {id}, gen_random_uuid(), {date}, {period}, 'By hand', 0, 0, now(), {Books.Maker});
                            INSERT INTO "FinanceEntryLines" ("Id", "EntryId", "Order", "AccountId", "Debit", "Credit", "CurrencyId", "CurrencyAmount")
                            VALUES (gen_random_uuid(), {entry}, 1, {accounts["Bank"]}, 1, 0, {Books.Dollar}, 1), (gen_random_uuid(), {entry}, 2, {accounts["Owners' capital"]}, 0, 1, {Books.Dollar}, 1);
                            UPDATE "FinanceCompanies" SET "LastEntryNumber" = "LastEntryNumber" + 1 WHERE "Id" = {id};
                            UPDATE "FinanceEntries" SET "Status" = 1, "Number" = (SELECT "LastEntryNumber" FROM "FinanceCompanies" WHERE "Id" = {id}), "DecidedAt" = now(), "DecidedById" = {Books.Checker} WHERE "Id" = {entry};
                            """);
                        await Task.Delay(5); await transaction.CommitAsync(); Count("direct", true);
                    }
                    catch (PostgresException error) when (error.SqlState is "FL001" or "40P01" or "23505") { Count("direct", false); }
                }
                async Task Match(int wait)
                {
                    await Task.Delay(wait);
                    Count("match", (await Open(o => o.Match(id, Pair(date, 0, (pair[0].Id, 10), (pair[1].Id, 10)), Books.Maker))).IsSuccess);
                }
                // Without checks, so what stops a wrong close here is the lock and the database alone.
                async Task End(int wait)
                {
                    await Task.Delay(wait);
                    var answer = await CloseNow();
                    for (var turn = 0; turn < 200 && answer.IsFailure; turn++) { Count("close", false); await Task.Delay(5); answer = await CloseNow(); }
                    Assert.True(answer.IsSuccess, answer.IsFailure ? answer.Errors[0].Description : null); Count("close", true);
                }
                async Task<Result<Guid>> CloseNow()
                {
                    await using var db = database.Open();
                    return await new FinanceClosing(db, []).Close(id, period, Later, Books.Checker);
                }
                var work = new List<Task> { End(random.Next(0, 90)), Match(random.Next(0, 60)) };
                for (var i = 0; i < each; i++) work.AddRange([Service(random.Next(0, 90)), Direct(random.Next(0, 90)), Daily(random.Next(0, 90), $"G-{number}-{i}")]);
                await Task.WhenAll(work);
                await using var after = database.Open();
                foreach (var status in await after.FinanceEvents.Where(item => item.CompanyId == id && item.SourceKey.StartsWith($"G-{number}-")).Select(item => item.Status).ToListAsync()) Count("fact", status == FinanceEventStatus.Posted);
            }

            await using var books = database.Open();
            var closings = await books.FinancePeriodClosings.Where(item => item.CompanyId == id).ToDictionaryAsync(item => item.PeriodId);
            Assert.Equal(months, closings.Count);
            var entries = await books.FinanceEntries.Where(item => item.CompanyId == id && item.Status == FinanceEntryStatus.Posted).Select(item => new { item.PeriodId, item.Number }).ToListAsync();
            Assert.All(entries, entry => Assert.True(entry.Number <= closings[entry.PeriodId].LastEntryNumber, $"Entry {entry.Number} is in a month that closed at {closings[entry.PeriodId].LastEntryNumber}."));
            var ends = await books.FinancePeriods.Where(item => item.CompanyId == id).ToDictionaryAsync(item => item.Id);
            var matches = await books.FinanceMatches.Where(item => item.CompanyId == id).Select(item => new { item.Date, item.CreatedAt }).ToListAsync();
            Assert.All(matches, match => Assert.True(match.CreatedAt <= closings[ends.Values.Single(item => item.StartDate <= match.Date && item.EndDate >= match.Date).Id].CreatedAt));
        }
        await Task.WhenAll(Enumerable.Range(1, companies).Select(Story));
        // Both orders really happened on every route, otherwise this proves nothing.
        var seen = string.Join(", ", tally.OrderBy(item => item.Key).Select(item => $"{item.Key} {item.Value}"));
        foreach (var route in new[] { "service", "fact", "direct", "match" }) Assert.True(tally.ContainsKey($"{route} in") && tally.ContainsKey($"{route} out"), seen);
    });
}
