using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SHARED;
using Xunit;
using static APP.Tests.FinanceLedger.FinanceLedgerFixture;
using Place = DOMAIN.Entities.FinanceLedger.FinanceAccountRole;

namespace APP.Tests.FinanceLedger;

public class FinanceRebateTermsTests
{
    private static FinanceRebateAgreement Terms(FinanceRebateReward reward, FinanceRebateScope scope, decimal? earlier, params (decimal From, decimal Reward)[] steps) => new()
    {
        Reward = reward, Scope = scope, GrowthBase = earlier, Steps = [.. steps.Select(step => new FinanceRebateStep { From = step.From, Reward = step.Reward })],
    };

    [Theory]
    [InlineData(99.99, 0)] // Not reached.
    [InlineData(100, 2)] // Reached at this very figure.
    [InlineData(199, 3.98)]
    [InlineData(200, 10)] // The higher step counts for everything.
    public void A_step_for_all_purchases_counts_from_the_first_unit(double total, double expected) =>
        Assert.Equal((decimal)expected, FinanceRebateTerms.Rebate(Terms(FinanceRebateReward.Percentage, FinanceRebateScope.AllPurchases, null, (100, 2), (200, 5)), (decimal)total, (decimal)total, 2));

    [Theory]
    [InlineData(100, 0)]
    [InlineData(150, 1)]
    [InlineData(300, 7)] // 2% of the second hundred and 5% of the third.
    public void A_step_above_the_line_counts_only_what_is_above_it(double total, double expected) =>
        Assert.Equal((decimal)expected, FinanceRebateTerms.Rebate(Terms(FinanceRebateReward.Percentage, FinanceRebateScope.AboveStep, null, (100, 2), (200, 5)), (decimal)total, (decimal)total, 2));

    [Fact]
    public void Growth_moves_every_step_and_an_expected_total_shares_the_whole_rebate_evenly()
    {
        var growth = Terms(FinanceRebateReward.AmountPerUnit, FinanceRebateScope.AllPurchases, 1_000, (10, 0.5m));
        Assert.Equal(1_100, FinanceRebateTerms.Needed(growth, growth.Steps[0]));
        Assert.Equal((0m, 550m), (FinanceRebateTerms.Rebate(growth, 1_099, 1_099, 2), FinanceRebateTerms.Rebate(growth, 1_100, 1_100, 2)));
        // 400 bought of 1,100 expected: 400 of the 1,100 shares of the rebate.
        Assert.Equal(200m, FinanceRebateTerms.Rebate(growth, 1_100, 400, 2));
        var above = Terms(FinanceRebateReward.Percentage, FinanceRebateScope.AboveStep, null, (500, 10));
        Assert.Equal(25m, FinanceRebateTerms.Rebate(above, 1_000, 500, 2));
    }

    [Fact]
    public void Terms_that_could_never_work_are_refused()
    {
        foreach (var (steps, words) in new ((decimal, decimal)[], string)[] { ([], "1 to 10"), ([(-1, 2)], "zero or more"), ([(1, 0)], "above zero"), ([(5, 1), (5, 2)], "above the one before"), ([(0, 100)], "less than 100%") })
            Assert.Contains(words, FinanceRebateTerms.Wrong(Terms(FinanceRebateReward.Percentage, FinanceRebateScope.AllPurchases, null, steps)));
        Assert.Contains("earlier purchases", FinanceRebateTerms.Wrong(Terms(FinanceRebateReward.Percentage, FinanceRebateScope.AllPurchases, 0, (1, 1))));
        Assert.Null(FinanceRebateTerms.Wrong(Terms(FinanceRebateReward.Percentage, FinanceRebateScope.AllPurchases, 10, (0, 1), (5, 99))));
    }
}

public abstract class FinanceRebateRules : FinanceStockRules
{
    private protected async Task<T> Rebates<T>(Func<FinanceRebates, Task<T>> work) { await using var db = Books.Open(); return await work(new(db, Facts(db), new FinanceLedgerService(db))); }
    private async Task<Guid> Supplier(Guid id, string key = "party:Someone") { await using var db = Books.Open(); return await db.FinanceParties.Where(item => item.CompanyId == id && item.Key == key).Select(item => item.Id).SingleAsync(); }

    /// <summary>4% of the value once 50,000 is bought in the year, unless the test says otherwise.</summary>
    private protected async Task<CreateFinanceRebateAgreementRequest> Terms(Guid id, Action<CreateFinanceRebateAgreementRequest> change = null)
    {
        var request = new CreateFinanceRebateAgreementRequest
        {
            RequestId = Guid.NewGuid(), PartyId = await Supplier(id), Name = "Yearly bonus", Reference = "LETTER-1", StartDate = Day(1, 1), EndDate = Day(12, 31), CurrencyId = Books.Dollar,
            Measure = FinanceRebateMeasure.Value, Reward = FinanceRebateReward.Percentage, Steps = [new() { From = 50_000, Reward = 4 }], ClaimDays = 30, CreditDays = 30,
        };
        change?.Invoke(request);
        return request;
    }

    private protected async Task<Guid> Agreed(Guid id, Action<CreateFinanceRebateAgreementRequest> change = null)
    {
        var request = await Terms(id, change);
        var made = Good(await Rebates(r => r.Create(id, request, Books.Maker)));
        return Good(await Rebates(r => r.Decide(id, made, FinanceDecision.Approved, null, Books.Checker)));
    }

    private protected Task<Result<Guid>> Prepare(Guid id, Guid agreement, DateOnly date, decimal? expected = null) =>
        Rebates(r => r.Record(id, agreement, new() { RequestId = Guid.NewGuid(), Date = date, ExpectedTotal = expected, Reason = expected is null ? null : "Orders already placed" }, Books.Maker));
    private protected Task<Result<Guid>> Decide(Guid id, Guid change, FinanceRebateChangeKind kind = FinanceRebateChangeKind.Expected, Guid? who = null) => Rebates(r => r.DecideChange(id, change, kind, FinanceDecision.Approved, null, who ?? Books.Checker));
    private protected async Task<Guid> Recorded(Guid id, Guid agreement, DateOnly date, decimal? expected = null) => Good(await Decide(id, Good(await Prepare(id, agreement, date, expected))));
    private protected Task<Result<Guid>> Claim(Guid id, Guid agreement, DateOnly date, decimal amount) => Rebates(r => r.Claim(id, agreement, new() { RequestId = Guid.NewGuid(), Date = date, Amount = amount }, Books.Maker));
    private protected Task<Result<Guid>> Credit(Guid id, Guid claim, DateOnly date, decimal amount, string document) => Rebates(r => r.Credit(id, claim, new() { RequestId = Guid.NewGuid(), Date = date, Amount = amount, Document = document }, Books.Maker));
    private protected Task<Result<Guid>> Differ(Guid id, Guid claim, DateOnly date, decimal amount) => Rebates(r => r.Differ(id, claim, new() { RequestId = Guid.NewGuid(), Date = date, Amount = amount, Reason = "The supplier counted otherwise" }, Books.Maker));
    /// <summary>Reverses an entry as people do it: what it is matched with is undone first.</summary>
    private protected async Task Back(Guid id, Guid entry, DateOnly date)
    {
        async Task<Guid> Reversed() => Good(await Books.Ledger(l => l.Reverse(id, entry, new() { RequestId = Guid.NewGuid(), Date = date, Reason = "Mistake" }, Books.Maker)));
        List<Guid> matches;
        await using (var db = Books.Open()) matches = await db.FinanceMatches.Where(item => item.CompanyId == id && item.UndoesMatchId == null && item.ReversalId == null && item.Lines.Any(line => line.EntryLine.EntryId == entry) && !db.FinanceMatches.Any(other => other.UndoesMatchId == item.Id)).Select(item => item.Id).ToListAsync();
        foreach (var match in matches)
        {
            Refused(await Books.Ledger(l => l.Reverse(id, entry, new() { RequestId = Guid.NewGuid(), Date = date, Reason = "Mistake" }, Books.Maker)), "FinanceLedger.Matched");
            await using var db = Books.Open(); Good(await new FinanceOpenItems(db, Facts(db)).Undo(id, match, new() { RequestId = Guid.NewGuid(), Date = date, Reason = "Mistake" }, Books.Maker));
        }
        var made = await Reversed(); Good(await Books.Ledger(l => l.Approve(id, made, Books.Checker)));
    }
    private protected async Task<FinanceRebateDto> See(Guid id, Guid agreement, DateOnly? asOf = null) => Good(await Rebates(r => r.Get(id, agreement, asOf ?? End, Books.Maker)));
    private async Task<List<FinanceRebatePurchaseDto>> Bought(Guid id, Guid agreement, DateOnly? asOf = null) => Good(await Rebates(r => r.PurchaseList(id, agreement, asOf ?? End, 1, 100, Books.Maker))).Data;
    private protected async Task<decimal> Balance(Guid id, string account, DateOnly? asOf = null) => (await Books.Balances(id, asOf ?? End)).GetValueOrDefault(account);
    private protected const string Held = "Supplier rebates recorded, not claimed", Asked = "Rebate claims on suppliers";

    /// <summary>The test that decides this part: rebates and claims equal their accounts, open claims equal the items, and stock equals the ledger.</summary>
    private protected async Task AllAgrees(Guid id, params DateOnly[] days)
    {
        await Agrees(id, days);
        foreach (var day in days)
        {
            var proof = Good(await Rebates(r => r.Proof(id, day, Books.Maker)));
            Assert.True(proof.Agrees, $"{day}: {proof.Recorded.Rebates} {proof.Recorded.Ledger}, {proof.Claims.Rebates} {proof.Claims.Ledger}");
            Assert.Equal((await Balance(id, Held, day), await Balance(id, Asked, day)), (proof.Recorded.Ledger, proof.Claims.Ledger));
            await using var db = Books.Open();
            Assert.True(Good(await new FinanceOpenItems(db, Facts(db)).Ageing(id, FinanceItemArea.Claims, day, Books.Maker)).Agrees);
        }
    }

    /// <summary>Example S of FIN-R16: 10,000 kg at 5 dollars, of which 2,000 are in the store, 1,000 finished and 7,000 sold.</summary>
    private protected async Task<Guid> ExampleS()
    {
        var id = await Company("pharmaceutical", Books.Dollar);
        await Say(Arrive(id, "RM", Day(1, 5), 10_000, 50_000), Accept(id, "RM", Day(1, 6), 10_000), Charge(id, "C-1", "B-1", Day(1, 10), Lot("RM", 8_000)), Finish(id, "B-1", Day(1, 15), 800), Sell(id, "S-1", Day(1, 20), Made("B-1", 700)));
        return id;
    }

    protected async Task A_rebate_lowers_the_cost_of_the_goods_wherever_they_are()
    {
        var id = await ExampleS();
        var agreement = await Agreed(id);
        var shown = Good(await Rebates(r => r.Preview(id, agreement, Day(1, 31), null, Books.Maker)));
        Assert.Equal((50_000m, 2_000m, 0m, 2_000m, 1), (shown.Counted, shown.Total, shown.RecordedBefore, shown.Amount, shown.Batches));
        await Recorded(id, agreement, Day(1, 31));
        Assert.Equal((2_000m, 9_600m), (await Where(id, "RM"))[Place.RawStock]);
        var made = await Where(id, "B-1");
        Assert.Equal(((100m, 4_800m), (700m, 33_600m)), (made[Place.FinishedStock], made[Place.CostOfSales]));
        Assert.Equal((2_000m, 33_600m, 0m), (await Balance(id, Held), await Balance(id, "Cost of sales"), await Balance(id, "Other income")));
        var change = Assert.Single((await See(id, agreement)).Changes);
        Assert.Equal([(Place.RawStock, -400m), (Place.FinishedStock, -200m), (Place.CostOfSales, -1_400m)], change.Places.Select(item => (item.Place, item.Value)).OrderByDescending(item => item.Value == -400).ThenByDescending(item => item.Value));
        await AllAgrees(id, Day(1, 5), Day(1, 10), Day(1, 20), Day(1, 30), Day(1, 31), End);
        // The same purchases bring nothing a second time.
        Refused(await Prepare(id, agreement, Day(2, 1)), "FinanceLedger.RebateSame");
        // What is used later carries the lower cost.
        await Say(Charge(id, "C-2", "B-2", Day(2, 2), Lot("RM", 1_000)));
        Assert.Equal((0m, 4_800m), (await Where(id, "B-2"))[Place.WorkInProgress]);
        await AllAgrees(id, Day(2, 2));
    }

    protected async Task A_target_that_is_missed_goes_back_the_same_way()
    {
        var id = await Company("pharmaceutical", Books.Dollar);
        await Say(Arrive(id, "RM", Day(1, 5), 6_000, 30_000), Accept(id, "RM", Day(1, 6), 6_000), Charge(id, "C-1", "B-1", Day(1, 10), Lot("RM", 3_000)), Goods(id, FinanceEventType.BatchCompleted, "F-1", Day(1, 15), new() { Batch = Made("B-1", 100), MoreToCome = true, ExpectedQuantity = 300 }),
            Sell(id, "S-1", Day(1, 20), Made("B-1", 40)));
        var before = await Books.Balances(id, End);
        var agreement = await Agreed(id);
        Refused(await Prepare(id, agreement, Day(1, 31)), "FinanceLedger.RebateSame"); // Nothing is earned yet.
        Refused(await Rebates(r => r.Record(id, agreement, new() { RequestId = Guid.NewGuid(), Date = Day(1, 31), ExpectedTotal = 60_000 }, Books.Maker)), "FinanceLedger.Reason");
        Refused(await Prepare(id, agreement, Day(1, 31), 20_000), "FinanceLedger.RebateExpected");
        await Recorded(id, agreement, Day(1, 31), 60_000);
        Assert.Equal(1_200m, await Balance(id, Held)); // 4% of what is bought so far, not of what is expected.
        await AllAgrees(id, Day(1, 31), End);
        Refused(await Claim(id, agreement, Day(2, 1), 1), "FinanceLedger.RebateEarned"); // Counted on is not earned.
        Assert.Equal((0m, 1_200m, 0m), ((await See(id, agreement)).Progress.Earned, (await See(id, agreement)).Progress.RecordedTotal, (await See(id, agreement)).Progress.Claimable));
        Refused(await Prepare(id, agreement, End, 60_000), "FinanceLedger.RebateExpected"); // The period is over.
        await Recorded(id, agreement, End);
        Assert.Equal(before.OrderBy(item => item.Key), (await Books.Balances(id, End)).OrderBy(item => item.Key));
        await AllAgrees(id, Day(1, 31), Day(6, 1), End);
    }

    protected async Task Only_accepted_goods_of_the_supplier_the_items_and_the_days_count()
    {
        var id = await Company("pharmaceutical", Books.Dollar);
        var other = Arrive(id, "X", Day(2, 5), 100, 1_000); (other.PartyKey, other.PartyName) = ("party:Another", "Another");
        await Say(Arrive(id, "EARLY", Day(1, 5), 100, 1_000), Arrive(id, "A", Day(2, 5), 100, 1_000), other, Arrive(id, "PAPER", Day(2, 6), 100, 1_000, "paper"));
        var agreement = await Agreed(id, item => { item.StartDate = Day(2, 1); item.EndDate = Day(6, 30); item.ItemKeys = ["material"]; item.Steps = [new() { From = 0, Reward = 10 }]; });
        var row = Assert.Single(await Bought(id, agreement));
        Assert.Equal(("A", 100m, 100m, 0m, 0m), (row.Batch, row.Received, row.WaitingForQuality, row.Rejected, row.Counted));
        var progress = (await See(id, agreement)).Progress;
        Assert.Equal((0m, 1_000m, 1_000m, 0m), (progress.Counted, progress.Received, progress.WaitingForQuality, progress.Earned));
        // Quality control decides after the period; the day of the receipt decides what counts.
        await Say(Goods(id, FinanceEventType.QualityDecided, "Q-A", Day(7, 3), new() { Lots = [Lot("A", 60), Lot("A", 30, rejected: true)] }));
        row = Assert.Single(await Bought(id, agreement));
        Assert.Equal((10m, 30m, 60m, 600m), (row.WaitingForQuality, row.Rejected, row.Counted, row.Value));
        progress = (await See(id, agreement)).Progress;
        Assert.Equal((600m, 1_000m, 100m, 300m, 60m), (progress.Counted, progress.Received, progress.WaitingForQuality, progress.Rejected, progress.Earned));
        Assert.Equal(0m, (await See(id, agreement, Day(7, 2))).Progress.Counted);
        await Recorded(id, agreement, Day(7, 5));
        // What still waits keeps its full price, because it may go back at it.
        Assert.Equal((100m, 540m), ((await Where(id, "A"))[Place.QuarantineStock].Cost, (await Where(id, "A"))[Place.RawStock].Cost));
        await AllAgrees(id, Day(7, 3), Day(7, 5), End);
        // A decision is taken back after the rebate that counted it; then the rebate is worked out again.
        await Say(Goods(id, FinanceEventType.QualityDecided, "Q-A2", Day(7, 8), new() { Lots = [Lot("A", 10)] }));
        var last = await Recorded(id, agreement, Day(7, 9)); Assert.Equal(70m, await Balance(id, Held));
        Refused(await Undo(id, "Q-A2", Day(7, 10)), "FinanceLedger.StockMoved");
        await Back(id, (await See(id, agreement)).Changes.Single(item => item.Id == last).Entries.Single().Id, Day(7, 10)); Assert.Equal(60m, await Balance(id, Held));
        Good(await Undo(id, "Q-A2", Day(7, 10))); Assert.Equal(60m, (await Bought(id, agreement)).Single().Counted);
        Refused(await Prepare(id, agreement, Day(7, 11)), "FinanceLedger.RebateSame");
        await AllAgrees(id, Day(7, 8), Day(7, 9), Day(7, 10), End);
    }

    protected async Task A_purchase_never_counts_twice()
    {
        var id = await Company("trading", Books.Dollar);
        // One batch in two deliveries, in the periods of two agreements.
        await Say(Arrive(id, "A", Day(3, 1), 100, 1_000), Goods(id, FinanceEventType.GoodsReceived, "R-A2", Day(8, 1), new() { Lots = [Lot("A", 300)] }, 3_600), Arrive(id, "B", Day(3, 1), 10, 50, "paper"));
        void Flat(CreateFinanceRebateAgreementRequest item) => item.Steps = [new() { From = 0, Reward = 10 }];
        var first = await Agreed(id, item => { Flat(item); item.EndDate = Day(6, 30); item.ItemKeys = ["material"]; });
        var second = await Agreed(id, item => { Flat(item); item.StartDate = Day(7, 1); item.ItemKeys = ["material"]; });
        Assert.Equal((100m, 1_000m, 300m, 3_600m), ((await Bought(id, first)).Single().Counted, (await Bought(id, first)).Single().Value, (await Bought(id, second)).Single().Counted, (await Bought(id, second)).Single().Value));

        async Task Overlaps(Action<CreateFinanceRebateAgreementRequest> change) { var request = await Terms(id, item => { Flat(item); change(item); }); Refused(await Rebates(r => r.Create(id, request, Books.Maker)), "FinanceLedger.RebateOverlap"); }
        await Overlaps(_ => { }); // Everything covers these items too.
        await Overlaps(item => { item.ItemKeys = ["material", "paper"]; item.StartDate = item.EndDate = Day(6, 30); });
        var paper = await Agreed(id, item => { Flat(item); item.ItemKeys = ["paper"]; });
        Assert.Equal(50m, (await Bought(id, paper)).Single().Value);

        // Two that wait may overlap; only one of them can be approved.
        var next = await Terms(id, item => { Flat(item); (item.StartDate, item.EndDate) = (new(2027, 1, 1), new(2027, 12, 31)); }); var twin = await Terms(id, item => { Flat(item); (item.StartDate, item.EndDate) = (new(2027, 6, 1), new(2028, 5, 31)); });
        var (one, two) = (Good(await Rebates(r => r.Create(id, next, Books.Maker))), Good(await Rebates(r => r.Create(id, twin, Books.Maker))));
        Assert.Equal(one, Good(await Rebates(r => r.Create(id, next, Books.Maker)))); // The same form sent again.
        Good(await Rebates(r => r.Decide(id, one, FinanceDecision.Approved, null, Books.Checker)));
        Refused(await Rebates(r => r.Decide(id, two, FinanceDecision.Approved, null, Books.Checker)), "FinanceLedger.RebateOverlap");
        // Ended early, the days after are free again.
        Refused(await Rebates(r => r.End(id, one, new() { LastDay = new(2027, 5, 31) }, Books.Maker)), "FinanceLedger.Reason");
        Good(await Rebates(r => r.End(id, one, new() { LastDay = new(2027, 5, 31), Reason = "New terms" }, Books.Maker)));
        Refused(await Rebates(r => r.End(id, one, new() { LastDay = new(2027, 4, 30), Reason = "Again" }, Books.Maker)), "FinanceLedger.RebateEnded");
        Good(await Rebates(r => r.Decide(id, two, FinanceDecision.Approved, null, Books.Checker)));

        // The two halves together record no more than each earned, on one batch.
        await Recorded(id, first, Day(8, 2)); await Recorded(id, second, Day(8, 2));
        Assert.Equal((460m, (400m, 4_140m)), (await Balance(id, Held), (await Where(id, "A"))[Place.FinishedStock]));
        await AllAgrees(id, Day(3, 1), Day(8, 1), Day(8, 2), End);
    }

    protected async Task Terms_are_checked_and_another_person_approves()
    {
        var id = await Company("trading", Books.Dollar);
        await Say(Arrive(id, "A", Day(3, 1), 100, 1_000), Goods(id, FinanceEventType.GoodsReceived, "R-T", Day(3, 1), new() { Lots = [Lot("T", 5, item: "tape", unit: "roll")] }, 10));
        foreach (var (change, code) in new (Action<CreateFinanceRebateAgreementRequest>, string)[]
        {
            (item => item.RequestId = Guid.Empty, "FinanceLedger.Request"), (item => item.Name = " ", "FinanceLedger.RebateName"), (item => item.Reference = null, "FinanceLedger.RebateReference"), (item => item.PartyId = Guid.NewGuid(), "FinanceLedger.Party"),
            (item => item.EndDate = Day(1, 1).AddDays(-1), "FinanceLedger.RebatePeriod"), (item => item.ClaimDays = 366, "FinanceLedger.RebateDays"), (item => item.CurrencyId = Guid.NewGuid(), "FinanceLedger.Currency"),
            (item => item.ItemKeys = ["never received"], "FinanceLedger.RebateItems"), (item => item.Measure = FinanceRebateMeasure.Quantity, "FinanceLedger.RebateItems"),
            (item => { item.Reward = FinanceRebateReward.AmountPerUnit; item.ItemKeys = ["material", "tape"]; }, "FinanceLedger.RebateItems"), (item => item.Steps = [], "FinanceLedger.RebateSteps"),
        })
        {
            var wrong = await Terms(id, change);
            Refused(await Rebates(r => r.Create(id, wrong, Books.Maker)), code);
        }
        var request = await Terms(id, item => item.Steps = [new() { From = 0, Reward = 10 }]);
        var made = Good(await Rebates(r => r.Create(id, request, Books.Maker)));
        Refused(await Prepare(id, made, Day(3, 2)), "FinanceLedger.RebateStatus");
        Refused(await Rebates(r => r.Decide(id, made, FinanceDecision.Approved, null, Books.Maker)), "FinanceLedger.OwnWork");
        Refused(await Rebates(r => r.Decide(id, made, FinanceDecision.Rejected, new(), Books.Checker)), "FinanceLedger.Reason");
        Good(await Rebates(r => r.Decide(id, made, FinanceDecision.Approved, null, Books.Checker)));
        Refused(await Rebates(r => r.Decide(id, made, FinanceDecision.Rejected, new() { Reason = "Late" }, Books.Checker)), "FinanceLedger.Decided");

        var change1 = Good(await Prepare(id, made, Day(3, 2)));
        Refused(await Decide(id, change1, who: Books.Maker), "FinanceLedger.OwnWork");
        Refused(await Prepare(id, made, Day(3, 3)), "FinanceLedger.RebateWaiting"); Refused(await Claim(id, made, Day(3, 3), 1), "FinanceLedger.RebateWaiting");
        Refused(await Rebates(r => r.End(id, made, new() { LastDay = Day(5, 1), Reason = "X" }, Books.Maker)), "FinanceLedger.RebateWaiting");
        // Goods that arrive in between change the answer, so it is prepared again.
        await Say(Arrive(id, "B", Day(3, 2), 100, 2_000));
        Refused(await Decide(id, change1), "FinanceLedger.RebateChanged"); Assert.Equal(0m, await Balance(id, Held));
        Good(await Rebates(r => r.DecideChange(id, change1, FinanceRebateChangeKind.Expected, FinanceDecision.Rejected, new() { Reason = "More came" }, Books.Checker)));
        await Recorded(id, made, Day(3, 2)); Assert.Equal(301m, await Balance(id, Held)); // 10% of 1,000, 10 and 2,000.
        Refused(await Prepare(id, made, Day(3, 1)), "FinanceLedger.RebateDate");
        // Quantity and an amount for each unit, with a forecast to the next step.
        var units = await Agreed(id, item => { (item.StartDate, item.EndDate) = (new(2027, 1, 1), new(2027, 12, 31)); item.ItemKeys = ["material"]; item.Measure = FinanceRebateMeasure.Quantity; item.Reward = FinanceRebateReward.AmountPerUnit; item.Steps = [new() { From = 10, Reward = 0.25m }, new() { From = 5_000, Reward = 0.5m }]; });
        Assert.Equal("kg", (await See(id, units)).Unit);
    }

    protected async Task The_forecast_shows_what_the_next_step_needs()
    {
        var id = await Company("trading", Books.Dollar);
        await Say(Arrive(id, "A", Day(1, 10), 1_000, 5_000));
        var agreement = await Agreed(id, item => { item.EndDate = Day(4, 10); item.ItemKeys = ["material"]; item.Measure = FinanceRebateMeasure.Quantity; item.Steps = [new() { From = 500, Reward = 2 }, new() { From = 8_000, Reward = 5 }, new() { From = 20_000, Reward = 6 }]; });
        var progress = (await See(id, agreement, Day(1, 10))).Progress; // Ten of a hundred days.
        Assert.Equal((1_000m, 100m, 10_000m, 2_500m), (progress.Counted, progress.Earned, progress.ForecastTotal, progress.ForecastRebate));
        Assert.Equal([true, false, false], progress.Steps.Select(item => item.Reached));
        Assert.Equal((8_000m, 7_000m, 5m, 2_000m, true), (progress.Next.Needed, progress.Next.Missing, progress.Next.Reward, progress.Next.Rebate, progress.Next.Forecast));
        Assert.Null((await See(id, agreement, Day(4, 11))).Progress.Next);
        // Growth is counted from the same days one year earlier.
        var party = await Supplier(id);
        var earlier = Good(await Rebates(r => r.Earlier(id, new() { PartyId = party, ItemKeys = ["material"], StartDate = new(2027, 1, 1), EndDate = new(2027, 6, 30), CurrencyId = Books.Dollar }, Books.Maker)));
        Assert.Equal((Day(1, 1), Day(6, 30), 1_000m, 5_000m, (string)null), (earlier.From, earlier.To, earlier.Quantity, earlier.Value, earlier.Problem));
        Assert.Equal(["material"], Good(await Rebates(r => r.ItemsOf(id, party, Books.Maker))).Select(item => item.Key)); Assert.Equal([party], Good(await Rebates(r => r.Suppliers(id, "some", Books.Maker))).Select(item => item.Id));
    }

    /// <summary>The company switches the second person off for these documents. That change itself needs two people.</summary>
    private async Task Alone(Guid company, params string[] keys)
    {
        foreach (var key in keys)
        {
            await using var db = Books.Open(); var settings = new FinanceSettings(db, [new FinanceRebateSettings()]);
            var change = Good(await settings.Ask(company, new() { Key = key, Value = "off", Reason = "Small team" }, Books.Maker));
            Good(await settings.Decide(company, change, FinanceDecision.Approved, new() { Reason = "Agreed" }, Books.Checker));
        }
    }

    protected async Task A_company_may_let_one_person_decide_rebates()
    {
        var id = await ExampleS();
        var request = await Terms(id, item => item.EndDate = Day(1, 31));
        var made = Good(await Rebates(r => r.Create(id, request, Books.Maker)));
        await Alone(id, FinanceRebateSettings.Agreement, FinanceRebateSettings.Accrual, FinanceRebateSettings.Difference);
        // It keeps the rule it was made under.
        Refused(await Rebates(r => r.Decide(id, made, FinanceDecision.Approved, null, Books.Maker)), "FinanceLedger.OwnWork");
        Good(await Rebates(r => r.Decide(id, made, FinanceDecision.Rejected, new() { Reason = "Again" }, Books.Checker)));
        request.RequestId = Guid.NewGuid();
        var agreement = Good(await Rebates(r => r.Create(id, request, Books.Maker)));
        Assert.True(Good(await Rebates(r => r.Get(id, agreement, Day(1, 31), Books.Maker))).OwnMayApprove);
        Good(await Rebates(r => r.Decide(id, agreement, FinanceDecision.Approved, null, Books.Maker)));
        var change = Good(await Prepare(id, agreement, Day(1, 31)));
        Assert.True(Assert.Single(Good(await Rebates(r => r.Get(id, agreement, Day(1, 31), Books.Maker))).Changes).OwnMayApprove);
        Good(await Decide(id, change, who: Books.Maker));
        var claim = Good(await Claim(id, agreement, Day(2, 1), 1_500));
        Good(await Decide(id, Good(await Differ(id, claim, Day(2, 11), -100)), FinanceRebateChangeKind.Difference, Books.Maker));
    }

    protected async Task A_claim_is_credited_or_its_difference_goes_to_the_goods_with_a_reason()
    {
        var id = await ExampleS();
        var agreement = await Agreed(id, item => item.EndDate = Day(1, 31));
        Refused(await Claim(id, agreement, Day(1, 31), 2_000), "FinanceLedger.RebateRecorded");
        Assert.Equal(FinanceRebateLateKind.NotClaimed, Assert.Single(Good(await Rebates(r => r.Late(id, Day(3, 3), 1, 20, Books.Maker))).Data).Kind);
        await Recorded(id, agreement, Day(1, 31));
        Refused(await Claim(id, agreement, Day(1, 30), 1), "FinanceLedger.RebateDate"); Refused(await Claim(id, agreement, Day(2, 1), 2_000.01m), "FinanceLedger.RebateEarned"); Refused(await Claim(id, agreement, Day(2, 1), 0.001m), "FinanceLedger.Amount");
        var claim = Good(await Claim(id, agreement, Day(2, 1), 1_500));
        Assert.Equal((500m, 1_500m), (await Balance(id, Held), await Balance(id, Asked)));
        Refused(await Claim(id, agreement, Day(2, 1), 501), "FinanceLedger.RebateEarned");
        // Late from the day after the due date, 30 days after the claim.
        Assert.Empty(Good(await Rebates(r => r.Late(id, Day(3, 2), 1, 20, Books.Maker))).Data);
        var late = Good(await Rebates(r => r.Late(id, Day(3, 5), 1, 20, Books.Maker))).Data;
        Assert.Equal([(FinanceRebateLateKind.NotClaimed, 3, 500m), (FinanceRebateLateKind.NotCredited, 2, 1_500m)], late.Select(item => (item.Kind, item.DaysLate, item.Amount)));

        var owed = await Balance(id, "Suppliers");
        Refused(await Credit(id, claim, Day(1, 31), 1, "CN-1"), "FinanceLedger.RebateDate"); Refused(await Credit(id, claim, Day(2, 10), 1_501, "CN-1"), "FinanceLedger.RebateCredit"); Refused(await Credit(id, claim, Day(2, 10), 1, " "), "FinanceLedger.Document");
        Good(await Credit(id, claim, Day(2, 10), 1_200, "CN-1"));
        Refused(await Credit(id, claim, Day(2, 10), 100, "cn-1"), "FinanceLedger.RebateDocument");
        Assert.Equal((owed + 1_200m, 300m), (await Balance(id, "Suppliers"), await Balance(id, Asked)));

        // The supplier gives 100 less: another person approves, and the goods take it where they are.
        Refused(await Differ(id, claim, Day(2, 11), -301), "FinanceLedger.RebateCredit");
        Refused(await Rebates(r => r.Differ(id, claim, new() { RequestId = Guid.NewGuid(), Date = Day(2, 11), Amount = -100 }, Books.Maker)), "FinanceLedger.Reason");
        var less = Good(await Differ(id, claim, Day(2, 11), -100));
        Refused(await Decide(id, less, FinanceRebateChangeKind.Difference, Books.Maker), "FinanceLedger.OwnWork"); Refused(await Decide(id, less), "FinanceLedger.RebateChange"); // Each kind has its own key.
        Good(await Decide(id, less, FinanceRebateChangeKind.Difference));
        Assert.Equal((200m, 500m), (await Balance(id, Asked), await Balance(id, Held)));
        Assert.Equal((9_620m, 4_810m, 33_670m), ((await Where(id, "RM"))[Place.RawStock].Cost, (await Where(id, "B-1"))[Place.FinishedStock].Cost, (await Where(id, "B-1"))[Place.CostOfSales].Cost));

        // Then it gives 50 more than was claimed.
        Good(await Decide(id, Good(await Differ(id, claim, Day(2, 12), 50)), FinanceRebateChangeKind.Difference));
        Assert.Equal((250m, 500m), (await Balance(id, Asked), await Balance(id, Held)));
        var credited = Good(await Credit(id, claim, Day(2, 13), 250, "CN-2")); Assert.NotEqual(Guid.Empty, credited);
        var shown = Assert.Single((await See(id, agreement)).Claims);
        Assert.Equal(("RC-0001", 1_500m, 50m, 1_450m, 100m, 0m, 0), (shown.Document, shown.Amount, shown.Extra, shown.Credited, shown.WrittenOff, shown.Open, shown.DaysLate));
        Assert.Equal(0m, await Balance(id, Asked));
        Good(await Claim(id, agreement, Day(2, 14), 500)); Assert.Equal((0m, 500m), (await Balance(id, Held), await Balance(id, Asked)));
        await AllAgrees(id, Day(1, 31), Day(2, 1), Day(2, 10), Day(2, 11), Day(2, 12), Day(2, 13), Day(2, 14), End);
        // What was claimed is no longer earned when goods are refused later: the claim is settled, not hidden.
        await Say(Goods(id, FinanceEventType.GoodsReceived, "R-N", Day(2, 15), new() { Lots = [Lot("N", 1)] }, 1));
        Refused(await Rebates(r => r.End(id, agreement, new() { LastDay = Day(1, 1), Reason = "X" }, Books.Maker)), "FinanceLedger.RebateClaimed");
    }

    protected async Task A_reversed_entry_does_not_count_any_more()
    {
        var id = await ExampleS();
        var agreement = await Agreed(id, item => item.EndDate = Day(1, 31));
        await Recorded(id, agreement, Day(1, 31));
        var claim = Good(await Claim(id, agreement, Day(2, 1), 2_000)); Good(await Credit(id, claim, Day(2, 2), 2_000, "CN-1"));
        var shown = (await See(id, agreement)).Claims.Single();
        await Back(id, shown.Credits.Single().Entry.Id, Day(2, 3));
        Assert.Equal((2_000m, 2_000m), (await Balance(id, Asked), (await See(id, agreement)).Claims.Single().Open));
        Good(await Credit(id, claim, Day(2, 4), 500, "CN-1")); // The number is free again.
        await Back(id, (await See(id, agreement)).Claims.Single().Credits.Single(item => !item.Reversed).Entry.Id, Day(2, 5));
        await Back(id, shown.Entry.Id, Day(2, 6));
        Assert.True((await See(id, agreement)).Claims.Single().Reversed); Assert.Equal((0m, 2_000m), (await Balance(id, Asked), await Balance(id, Held)));
        Refused(await Credit(id, claim, Day(2, 7), 1, "CN-9"), "FinanceLedger.RebateCredit"); Refused(await Differ(id, claim, Day(2, 7), -1), "FinanceLedger.RebateReversed");
        await Back(id, (await See(id, agreement)).Changes.Single().Entries.Single().Id, Day(2, 7));
        Assert.Equal((0m, 10_000m), (await Balance(id, Held), (await Where(id, "RM"))[Place.RawStock].Cost));
        await AllAgrees(id, Day(1, 31), Day(2, 1), Day(2, 2), Day(2, 3), Day(2, 4), Day(2, 5), Day(2, 6), Day(2, 7), End);
        // All of it can be done again.
        await Recorded(id, agreement, Day(2, 8)); Good(await Claim(id, agreement, Day(2, 8), 2_000)); await AllAgrees(id, Day(2, 8));
    }

    protected async Task An_agreement_in_another_currency_leaves_only_exchange_differences()
    {
        var id = await Company("trading", Books.Dollar);
        foreach (var (rate, date) in new[] { (10m, Day(1, 5)), (12.5m, Day(1, 31)), (8m, Day(2, 10)), (16m, Day(2, 28)) }) await Books.Rate(rate, date, id);
        await Say(Arrive(id, "A", Day(1, 5), 100, 10_000, currency: Books.Cedi), Sell(id, "S-1", Day(1, 6), Lot("A", 25)));
        var agreement = await Agreed(id, item => { item.CurrencyId = Books.Cedi; item.Steps = [new() { From = 10_000, Reward = 10 }]; });
        await Recorded(id, agreement, Day(1, 31));
        // 1,000 cedis at 12.5 are 80 dollars; the goods cost 1,000 dollars.
        Assert.Equal((80m, (75m, 690m)), (await Balance(id, Held), (await Where(id, "A"))[Place.FinishedStock]));
        var claim = Good(await Claim(id, agreement, Day(2, 10), 600));
        Assert.Equal((32m, 75m, -27m), (await Balance(id, Held), await Balance(id, Asked), await Balance(id, "Exchange gains and losses")));
        // At the end of the month the open claim is something the company is owed, not something it owes.
        await using (var db = Books.Open())
        {
            var period = await db.FinancePeriods.Where(item => item.CompanyId == id && item.Number == 2).Select(item => item.Id).SingleAsync();
            var revaluation = new FinanceRevaluation(db, new FinanceLedgerService(db), Facts(db), []);
            var toPost = Good(await revaluation.Preview(id, period, Books.Maker)).ToPost;
            Good(await revaluation.Post(id, period, new() { RequestId = Guid.NewGuid(), ToPost = toPost }, Books.Maker));
        }
        Assert.Equal(-37.5m, await Balance(id, "Receivables, change in exchange rates", Day(2, 28)));
        await AllAgrees(id, Day(1, 31), Day(2, 10), Day(2, 28));
        await Books.Rate(10m, Day(3, 5), id);
        Good(await Credit(id, claim, Day(3, 5), 400, "CN-1"));
        Assert.Equal(25m, await Balance(id, Asked));
        // A credit entered by hand is matched by hand, and the difference in rates is posted.
        var accounts = Good(await Books.Setup(s => s.Accounts(id, Books.Maker))).Where(item => item.Role is not null).ToDictionary(item => item.Role!.Value, item => item.Id);
        var party = await Supplier(id);
        await Books.Post(id, Day(3, 5), new CreateFinanceEntryLineRequest { AccountId = accounts[Place.Bank], Side = FinanceSide.Debit, Amount = 200, CurrencyId = Books.Cedi },
            new CreateFinanceEntryLineRequest { AccountId = accounts[Place.SupplierRebateClaims], PartyId = party, Side = FinanceSide.Credit, Amount = 200, CurrencyId = Books.Cedi });
        await using (var db = Books.Open())
        {
            var open = new FinanceOpenItems(db, Facts(db));
            var items = Good(await open.Items(id, FinanceItemArea.Claims, End, null, false, false, 1, 20, Books.Maker)).Data;
            MatchFinanceItemsRequest match = new() { RequestId = Guid.NewGuid(), Date = Day(3, 5), Items = [.. items.Select(item => new MatchFinanceItemRequest { Id = item.Id, Amount = 200 })] };
            match.ExchangeGain = Good(await open.Preview(id, match, Books.Maker)).ExchangeGain;
            Assert.Equal(-5m, match.ExchangeGain);
            Good(await open.Match(id, match, Books.Maker));
        }
        Assert.Equal((0m, 0m), (await Balance(id, Asked), (await See(id, agreement)).Claims.Single().Open));
        Good(await Claim(id, agreement, Day(3, 5), 400)); Assert.Equal((0m, 40m), (await Balance(id, Held), await Balance(id, Asked)));
        await AllAgrees(id, Day(3, 5), End);
        // Without a rate, purchases in dollars cannot be valued in cedis, and nothing is guessed.
        await Say(Arrive(id, "B", Day(5, 20), 1, 5));
        Assert.Contains("cannot be valued", (await See(id, agreement)).Progress.Problem); Refused(await Prepare(id, agreement, Day(5, 20)), "FinanceLedger.RebateValue");
    }

    protected async Task Cheap_goods_never_cost_less_than_nothing()
    {
        var id = await Company("trading", Books.Dollar);
        // A free bonus batch at a token cost, beside the batch it came with.
        await Say(Arrive(id, "A", Day(1, 5), 100, 1_000), Arrive(id, "BONUS", Day(1, 5), 100, 0.5m));
        void Each(CreateFinanceRebateAgreementRequest item, decimal amount) { item.ItemKeys = ["material"]; item.Reward = FinanceRebateReward.AmountPerUnit; item.Steps = [new() { From = 0, Reward = amount }]; }
        var agreement = await Agreed(id, item => { Each(item, 1); item.EndDate = Day(1, 31); });
        await Recorded(id, agreement, Day(1, 6)); Assert.Equal(200m, await Balance(id, Held));
        Assert.Equal((800.1m, 0.4m), ((await Where(id, "A"))[Place.FinishedStock].Cost, (await Where(id, "BONUS"))[Place.FinishedStock].Cost));
        await AllAgrees(id, Day(1, 6), End);
        await Say(Arrive(id, "C", Day(2, 5), 100, 90));
        var dear = await Agreed(id, item => { Each(item, 1); item.StartDate = Day(2, 1); });
        Refused(await Prepare(id, dear, Day(2, 6)), "FinanceLedger.RebateValue");
    }

    protected async Task Average_cost_puts_what_does_not_fit_in_the_cost_of_sales()
    {
        var id = await Company("trading", Books.Dollar);
        await using (var db = Books.Open()) { (await db.FinanceCompanies.SingleAsync(item => item.Id == id)).StockCostMethod = FinanceStockCostMethod.WeightedAverage; await db.SaveChangesAsync(); }
        await Say(Arrive(id, "CHEAP", Day(1, 5), 100, 1), Arrive(id, "DEAR", Day(1, 6), 100, 1_000), Sell(id, "S-1", Day(1, 7), Lot("CHEAP", 99), Lot("DEAR", 99)));
        var agreement = await Agreed(id, item => item.Steps = [new() { From = 0, Reward = 90 }]);
        await Recorded(id, agreement, Day(1, 8));
        await AllAgrees(id, Day(1, 5), Day(1, 6), Day(1, 7), Day(1, 8), End);
        Assert.Equal(900.9m, await Balance(id, Held));
    }

    protected async Task Readiness_and_the_month_close_ask_for_what_is_missing()
    {
        var id = await ExampleS();
        async Task<FinanceCheckDto> Ready(DateOnly today) => Good(await Books.Begin(s => s.Readiness(id, today, Books.Maker))).Checks.SingleOrDefault(item => item.Code == FinanceCheckCode.SupplierRebates);
        async Task<FinanceCloseFinding> Look(int month) => await Rebates(async r =>
        {
            await using var db = Books.Open();
            return await new RebatesRecorded(r).Look(new(await db.FinanceCompanies.AsNoTracking().SingleAsync(item => item.Id == id), await db.FinancePeriods.AsNoTracking().SingleAsync(item => item.CompanyId == id && item.Number == month), End));
        });
        Assert.Null(await Ready(Day(1, 31))); Assert.Equal(FinanceCloseState.Ready, (await Look(1)).State);
        var agreement = await Agreed(id, item => item.EndDate = Day(1, 31));
        Assert.Equal(FinanceCheckState.Ready, (await Ready(Day(1, 31))).State);
        var found = await Look(1); Assert.Equal(FinanceCloseState.ToSign, found.State); Assert.Contains("earned 2,000.00, recorded 0.00", found.Detail);
        var waiting = Good(await Prepare(id, agreement, Day(1, 31))); Assert.Equal(FinanceCloseState.Blocked, (await Look(1)).State);
        Good(await Decide(id, waiting)); Assert.Equal((FinanceCloseState.Ready, FinanceCloseState.Ready), ((await Look(1)).State, (await Look(2)).State));
        Good(await Claim(id, agreement, Day(2, 1), 2_000));
        Assert.Equal((FinanceCheckState.Ready, FinanceCheckState.Attention), ((await Ready(Day(3, 3))).State, (await Ready(Day(3, 4))).State));
        await using (var db = Books.Open()) { (await db.FinanceAccounts.SingleAsync(item => item.CompanyId == id && item.Role == Place.SupplierRebates)).Role = null; await db.SaveChangesAsync(); }
        Assert.Equal(FinanceCheckState.Missing, (await Ready(Day(3, 3))).State);
    }

    protected async Task Each_step_needs_its_own_key_and_membership()
    {
        var id = await ExampleS(); var terms = await Terms(id, item => item.EndDate = Day(1, 31)); var decline = await Terms(id, item => { item.Name = "Declined"; (item.StartDate, item.EndDate) = (new(2027, 1, 1), new(2027, 12, 31)); }); var ending = await Terms(id, item => { item.Name = "Ending"; (item.StartDate, item.EndDate) = (new(2028, 1, 1), new(2028, 12, 31)); });
        FinanceDecisionRequest no = new() { Reason = "Test" };
        async Task<Guid> Alone(params string[] keys)
        {
            var person = await Books.Person(keys); await using var db = Books.Open();
            db.FinanceCompanyMembers.Add(new() { Id = Guid.NewGuid(), CompanyId = id, UserId = person, CreatedById = Books.Maker, CreatedAt = DateTime.UtcNow }); await db.SaveChangesAsync(); return person;
        }
        var outsider = await Books.Person(Keys); var used = new HashSet<string>();
        // First without the key, then from outside the company, then with this one key and no other.
        async Task<Guid> Only(string key, Func<Guid, Task<Result<Guid>>> work)
        {
            Refused(await work(await Alone(Keys.Where(other => other != key).ToArray())), "FinanceLedger.Permission"); Refused(await work(outsider), "FinanceLedger.Company");
            used.Add(key); return Good(await work(await Alone(key)));
        }
        var agreement = await Only(PermissionKeys.CanCreateFinanceRebateAgreement, who => Rebates(r => r.Create(id, terms, who)));
        await Only(PermissionKeys.CanApproveFinanceRebateAgreement, who => Rebates(r => r.Decide(id, agreement, FinanceDecision.Approved, null, who)));
        var refused = Good(await Rebates(r => r.Create(id, decline, Books.Maker)));
        await Only(PermissionKeys.CanRejectFinanceRebateAgreement, who => Rebates(r => r.Decide(id, refused, FinanceDecision.Rejected, no, who)));
        var ended = Good(await Rebates(r => r.Create(id, ending, Books.Maker))); Good(await Rebates(r => r.Decide(id, ended, FinanceDecision.Approved, null, Books.Checker)));
        await Only(PermissionKeys.CanEndFinanceRebateAgreement, who => Rebates(r => r.End(id, ended, new() { LastDay = new(2028, 5, 1), Reason = "Test" }, who)));
        CreateFinanceRebateAccrualRequest Now() => new() { RequestId = Guid.NewGuid(), Date = Day(1, 31) };
        var first = await Only(PermissionKeys.CanCreateFinanceRebateAccrual, who => Rebates(r => r.Record(id, agreement, Now(), who)));
        await Only(PermissionKeys.CanRejectFinanceRebateAccrual, who => Rebates(r => r.DecideChange(id, first, FinanceRebateChangeKind.Expected, FinanceDecision.Rejected, no, who)));
        var again = Good(await Prepare(id, agreement, Day(1, 31)));
        await Only(PermissionKeys.CanApproveFinanceRebateAccrual, who => Decide(id, again, who: who));
        var claim = await Only(PermissionKeys.CanCreateFinanceRebateClaim, who => Rebates(r => r.Claim(id, agreement, new() { RequestId = Guid.NewGuid(), Date = Day(2, 1), Amount = 2_000 }, who)));
        await Only(PermissionKeys.CanCreateFinanceRebateCredit, who => Rebates(r => r.Credit(id, claim, new() { RequestId = Guid.NewGuid(), Date = Day(2, 2), Amount = 1_000, Document = "CN-1" }, who)));
        var one = await Only(PermissionKeys.CanCreateFinanceRebateDifference, who => Rebates(r => r.Differ(id, claim, new() { RequestId = Guid.NewGuid(), Date = Day(2, 3), Amount = -10, Reason = "Test" }, who)));
        await Only(PermissionKeys.CanRejectFinanceRebateDifference, who => Rebates(r => r.DecideChange(id, one, FinanceRebateChangeKind.Difference, FinanceDecision.Rejected, no, who)));
        var two = Good(await Differ(id, claim, Day(2, 3), -10));
        await Only(PermissionKeys.CanApproveFinanceRebateDifference, who => Decide(id, two, FinanceRebateChangeKind.Difference, who));
        Assert.Equal(Keys.Where(key => key.Contains("FinanceRebate") && !key.StartsWith("CanView")).Order(), used.Order());
        Assert.Equal((0m, 990m), (await Balance(id, Held), await Balance(id, Asked)));
        Refused(await Rebates(r => r.List(id, End, null, null, 1, 20, outsider)), "FinanceLedger.Company"); Refused(await Rebates(r => r.Get(id, agreement, End, outsider)), "FinanceLedger.Company"); Refused(await Rebates(r => r.PurchaseList(id, agreement, End, 1, 20, outsider)), "FinanceLedger.Company");
        Refused(await Rebates(r => r.Late(id, End, 1, 20, outsider)), "FinanceLedger.Company"); Refused(await Rebates(r => r.Proof(id, End, outsider)), "FinanceLedger.Company"); Refused(await Rebates(r => r.Preview(id, agreement, End, null, outsider)), "FinanceLedger.Company");
        var rows = Good(await Rebates(r => r.List(id, End, null, "bonus", 1, 20, Books.Maker))).Data;
        Assert.Equal((2_000m, 0m, 990m, false), (rows.Single().Earned, rows.Single().Recorded, rows.Single().Claimed, rows.Single().ChangeWaiting));
        Assert.Equal("Declined", Good(await Rebates(r => r.List(id, End, FinanceDecision.Rejected, null, 1, 20, Books.Maker))).Data.Single().Name);
    }

    /// <summary>Random purchases, quality decisions, production, sales, losses, late bills, and every step of a rebate, some of them taken back.</summary>
    protected async Task Random_work_agrees_on_any_day(int seed)
    {
        var random = new Random(seed); var id = await Company("pharmaceutical", Books.Dollar);
        await using (var db = Books.Open()) { (await db.FinanceCompanies.SingleAsync(item => item.Id == id)).StockCostMethod = (FinanceStockCostMethod)(seed % 2); await db.SaveChangesAsync(); }
        await Say(Arrive(id, "M-0", Day(1, 2), 500, 5_000), Accept(id, "M-0", Day(1, 2), 500));
        var agreement = await Agreed(id, item => { item.Scope = (FinanceRebateScope)(seed / 2 % 2); item.Steps = [new() { From = 0, Reward = 1.5m }, new() { From = 20_000, Reward = 4 }, new() { From = 60_000, Reward = 7.25m }]; });
        var raw = new Dictionary<string, decimal> { ["M-0"] = 500 }; var finished = new Dictionary<string, decimal>(); var open = new HashSet<string>(); var bought = new Dictionary<string, decimal> { ["M-0"] = 5_000 };
        var date = Day(1, 3); var tally = new Dictionary<string, int>(); var claims = new List<Guid>();
        void Count(string name, bool done) { if (done) tally[name] = tally.GetValueOrDefault(name) + 1; }
        T Any<T>(ICollection<T> items) => items.ElementAt(random.Next(items.Count));
        decimal Some(decimal most) => random.Next(4) == 0 ? most : Math.Max(0.01m, Math.Round(most * (decimal)random.NextDouble(), 2));
        for (var step = 0; step < 130; step++)
        {
            date = date.AddDays(random.Next(0, 4)); var name = $"N-{step}"; var here = raw.Where(item => item.Value > 0).Select(item => item.Key).ToList(); var ready = finished.Where(item => item.Value > 0).Select(item => item.Key).ToList();
            switch (random.Next(14))
            {
                case 0 or 1 or 2:
                    decimal quantity = random.Next(100, 40_000) / 100m, value = random.Next(100, 900_000) / 100m, good = Some(quantity);
                    var lots = new List<FinanceEventLot> { Lot(name, good, item: $"material {step % 2}") }; if (good < quantity) lots.Add(Lot(name, quantity - good, item: $"material {step % 2}", rejected: true));
                    await Say(Arrive(id, name, date, quantity, value, $"material {step % 2}"), Goods(id, FinanceEventType.QualityDecided, "Q-" + name, date, new() { Lots = lots }));
                    raw[name] = good; bought[name] = value * good / quantity; Count("bought", true); break;
                case 3 or 4 when here.Count > 0:
                    var lot = Any(here); var use = Some(raw[lot]); var batch = open.Count > 0 && random.Next(2) == 0 ? Any(open) : "B" + name;
                    await Record(Charge(id, name, batch, date, Lot(lot, use)));
                    if ((await Read3(name)).WaitReason is null) { raw[lot] -= use; open.Add(batch); }
                    break;
                case 5 when open.Count > 0:
                    var done = Any(open); var output = (decimal)random.Next(1, 300); var more = random.Next(2) == 0;
                    await Record(Goods(id, FinanceEventType.BatchCompleted, name, date, new() { Batch = Made(done, output), MoreToCome = more, ExpectedQuantity = more ? finished.GetValueOrDefault(done) + output * 4 : null }));
                    if ((await Read3(name)).WaitReason is null) { finished[done] = finished.GetValueOrDefault(done) + output; if (!more) open.Remove(done); Count("made", true); }
                    break;
                case 6 or 7 when ready.Count > 0:
                    var sold = Any(ready); var pieces = Math.Ceiling(Some(finished[sold]));
                    await Record(random.Next(4) == 0 ? Lose(id, name, date, Made(sold, pieces)) : Sell(id, name, date, Made(sold, pieces)));
                    if ((await Read3(name)).WaitReason is null) { finished[sold] -= pieces; Count("sold", true); }
                    break;
                case 8: await Record(Late(id, name, date, random.Next(1, 20_000) / 100m, Any(bought.Keys))); break;
                case 9 or 10:
                    var prepared = await Prepare(id, agreement, date, random.Next(3) == 0 ? 150_000 : null);
                    if (prepared.IsFailure) { Assert.Matches("RebateSame|RebateClaimed|RebateExpected", prepared.Errors[0].Code); break; }
                    Good(await Decide(id, prepared.Value)); Count("recorded", true); break;
                case 11:
                    var free = (await See(id, agreement, date)).Progress.Claimable;
                    if (free > 0) { claims.Add(Good(await Claim(id, agreement, date, Some(free)))); Count("claimed", true); }
                    break;
                case 12 when claims.Count > 0:
                    var chosen = Any(claims); var mine = (await See(id, agreement, date)).Claims.Single(item => item.Id == chosen);
                    if (mine.Open <= 0) break;
                    if (random.Next(2) == 0) { Good(await Credit(id, mine.Id, date, Some(mine.Open), name)); Count("credited", true); }
                    else { Good(await Decide(id, Good(await Differ(id, mine.Id, date, random.Next(3) == 0 ? 25.5m : -Some(mine.Open))), FinanceRebateChangeKind.Difference)); Count("different", true); }
                    break;
                case 13 when claims.Count > 0:
                    // A credit by mistake.
                    var credit = (await See(id, agreement, date)).Claims.SelectMany(item => item.Credits).FirstOrDefault(item => !item.Reversed);
                    if (credit is null) break;
                    await Back(id, credit.Entry.Id, date); Count("reversed", true); break;
            }
            foreach (var fact in await Left()) Good(await Fact(f => f.Dismiss(id, fact, new() { Reason = "Random" }, Books.Maker)));
        }
        Assert.True(tally.Count == 8, string.Join(", ", tally));
        await AllAgrees(id, [.. Enumerable.Range(0, 10).Select(_ => Day(1, 1).AddDays(random.Next(0, date.DayNumber - Day(1, 1).DayNumber + 1))), date, End]);
        // What counted, worked out another way: each batch once, by its accepted part.
        Assert.Equal(bought.Values.Sum(value => Math.Round(value, 2, MidpointRounding.AwayFromZero)), (await See(id, agreement)).Progress.Counted);
        Assert.Equal(bought.Count, (await Bought(id, agreement)).Count);

        async Task<FinanceEventDto> Read3(string key) { await using var db = Books.Open(); return await db.FinanceEvents.Where(item => item.CompanyId == id && item.Reference == key).Select(item => new FinanceEventDto { Id = item.Id, WaitReason = item.WaitReason }).SingleAsync(); }
        async Task<List<Guid>> Left() { await using var db = Books.Open(); return await db.FinanceEvents.Where(item => item.CompanyId == id && item.Status == FinanceEventStatus.Waiting).Select(item => item.Id).ToListAsync(); }
    }
}

public class FinanceRebateTests : FinanceRebateRules, IAsyncLifetime
{
    public Task InitializeAsync()
    {
        Books = new(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        return Books.Start();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact] public Task A_rebate_lowers_the() => A_rebate_lowers_the_cost_of_the_goods_wherever_they_are();
    [Fact] public Task A_target_that_is() => A_target_that_is_missed_goes_back_the_same_way();
    [Fact] public Task Only_accepted_goods_of() => Only_accepted_goods_of_the_supplier_the_items_and_the_days_count();
    [Fact] public Task A_purchase_never_counts() => A_purchase_never_counts_twice();
    [Fact] public Task Terms_are_checked_and() => Terms_are_checked_and_another_person_approves();
    [Fact] public Task The_forecast_shows_what() => The_forecast_shows_what_the_next_step_needs();
    [Fact] public Task One_person() => A_company_may_let_one_person_decide_rebates();
    [Fact] public Task A_claim_is_credited() => A_claim_is_credited_or_its_difference_goes_to_the_goods_with_a_reason();
    [Fact] public Task A_reversed_entry_does() => A_reversed_entry_does_not_count_any_more();
    [Fact] public Task An_agreement_in_another() => An_agreement_in_another_currency_leaves_only_exchange_differences();
    [Fact] public Task Cheap_goods_never_cost() => Cheap_goods_never_cost_less_than_nothing();
    [Fact] public Task Average_cost_puts_what() => Average_cost_puts_what_does_not_fit_in_the_cost_of_sales();
    [Fact] public Task Readiness_and_the_month() => Readiness_and_the_month_close_ask_for_what_is_missing();
    [Fact] public Task Each_step_needs_its() => Each_step_needs_its_own_key_and_membership();
    [Fact] public Task Any_work_4() => Random_work_agrees_on_any_day(20_260_104);
    [Fact] public Task Any_work_5() => Random_work_agrees_on_any_day(20_260_105);
    [Fact] public Task Any_work_6() => Random_work_agrees_on_any_day(20_260_106);
    [Fact] public Task Any_work_7() => Random_work_agrees_on_any_day(20_260_107);
}

/// <summary>The same rules on real PostgreSQL, with the tables and triggers made by the migrations.</summary>
public class FinanceRebatePostgresTests(FinanceLedgerDatabase database) : FinanceRebateRules, IClassFixture<FinanceLedgerDatabase>
{
    private async Task Run(Func<Task> rule) { Books = new(database.Options); await Books.Start(); await rule(); }

    [FinanceLedgerPostgresFact] public Task A_rebate_lowers_the() => Run(A_rebate_lowers_the_cost_of_the_goods_wherever_they_are);
    [FinanceLedgerPostgresFact] public Task A_target_that_is() => Run(A_target_that_is_missed_goes_back_the_same_way);
    [FinanceLedgerPostgresFact] public Task Only_accepted_goods_of() => Run(Only_accepted_goods_of_the_supplier_the_items_and_the_days_count);
    [FinanceLedgerPostgresFact] public Task A_purchase_never_counts() => Run(A_purchase_never_counts_twice);
    [FinanceLedgerPostgresFact] public Task Terms_are_checked_and() => Run(Terms_are_checked_and_another_person_approves);
    [FinanceLedgerPostgresFact] public Task The_forecast_shows_what() => Run(The_forecast_shows_what_the_next_step_needs);
    [FinanceLedgerPostgresFact] public Task One_person() => Run(A_company_may_let_one_person_decide_rebates);
    [FinanceLedgerPostgresFact] public Task A_claim_is_credited() => Run(A_claim_is_credited_or_its_difference_goes_to_the_goods_with_a_reason);
    [FinanceLedgerPostgresFact] public Task A_reversed_entry_does() => Run(A_reversed_entry_does_not_count_any_more);
    [FinanceLedgerPostgresFact] public Task An_agreement_in_another() => Run(An_agreement_in_another_currency_leaves_only_exchange_differences);
    [FinanceLedgerPostgresFact] public Task Cheap_goods_never_cost() => Run(Cheap_goods_never_cost_less_than_nothing);
    [FinanceLedgerPostgresFact] public Task Average_cost_puts_what() => Run(Average_cost_puts_what_does_not_fit_in_the_cost_of_sales);
    [FinanceLedgerPostgresFact] public Task Readiness_and_the_month() => Run(Readiness_and_the_month_close_ask_for_what_is_missing);
    [FinanceLedgerPostgresFact] public Task Each_step_needs_its() => Run(Each_step_needs_its_own_key_and_membership);
    [FinanceLedgerPostgresFact] public Task Any_work_4() => Run(() => Random_work_agrees_on_any_day(20_260_104));
    [FinanceLedgerPostgresFact] public Task Any_work_5() => Run(() => Random_work_agrees_on_any_day(20_260_105));
    [FinanceLedgerPostgresFact] public Task Any_work_6() => Run(() => Random_work_agrees_on_any_day(20_260_106));
    [FinanceLedgerPostgresFact] public Task Any_work_7() => Run(() => Random_work_agrees_on_any_day(20_260_107));

    [FinanceLedgerPostgresFact]
    public Task The_same_click_many_times_at_once_counts_once() => Run(async () =>
    {
        var id = await ExampleS();
        var request = await Terms(id, item => item.EndDate = Day(1, 31)); var twin = await Terms(id);
        var made = (await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Rebates(r => r.Create(id, request, Books.Maker))))).Select(Good).Distinct().Single();
        var other = Good(await Rebates(r => r.Create(id, twin, Books.Maker)));
        // Both cover the same purchases, so only one is approved, whoever clicks first.
        var approved = await Task.WhenAll(new[] { made, other, made, other }.Select(item => Rebates(r => r.Decide(id, item, FinanceDecision.Approved, null, Books.Checker))));
        var agreement = Good(Assert.Single(approved, item => item.IsSuccess));
        var prepared = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Prepare(id, agreement, Day(1, 31))));
        var change = Good(Assert.Single(prepared, item => item.IsSuccess));
        Assert.Single(await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Decide(id, change))), item => item.IsSuccess);
        Assert.Equal(2_000m, await Balance(id, Held));
        // Five people claim 900 of the 2,000: only two fit.
        var claimed = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Claim(id, agreement, Day(1, 31), 900)));
        Assert.Equal(2, claimed.Count(item => item.IsSuccess));
        var first = Good(claimed.First(item => item.IsSuccess));
        Assert.Equal(1, (await Task.WhenAll(Enumerable.Range(0, 4).Select(number => Credit(id, first, Day(2, 1), 500, $"CN-{number}")))).Count(item => item.IsSuccess));
        Assert.Equal((200m, 1_300m), (await Balance(id, Held), await Balance(id, Asked)));
        await AllAgrees(id, Day(1, 31), Day(2, 1), End);
    });

    [FinanceLedgerPostgresFact]
    public Task Direct_sql_cannot_change_terms_approve_alone_or_count_twice() => Run(async () =>
    {
        var id = await ExampleS(); var foreign = await Company("trading", Books.Dollar);
        var request = await Terms(id); var twin = await Terms(id, item => item.StartDate = Day(12, 31));
        var waiting = Good(await Rebates(r => r.Create(id, request, Books.Maker))); var second = Good(await Rebates(r => r.Create(id, twin, Books.Maker)));
        async Task Stopped(FormattableString sql)
        {
            await using var db = database.Open();
            Assert.Equal("FL001", (await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(sql))).SqlState);
        }
        FormattableString Approve(Guid agreement, Guid who) => $"""UPDATE "FinanceRebateAgreements" SET "Status" = 1, "DecidedById" = {who}, "DecidedAt" = now() WHERE "Id" = {agreement}""";
        await Stopped($"""UPDATE "FinanceRebateAgreements" SET "EndDate" = '2027-12-31' WHERE "Id" = {waiting}"""); await Stopped(Approve(waiting, Books.Maker));
        await Stopped($"""UPDATE "FinanceRebateAgreements" SET "CompanyId" = {foreign} WHERE "Id" = {waiting}""");
        Good(await Rebates(r => r.Decide(id, waiting, FinanceDecision.Approved, null, Books.Checker)));
        await Stopped(Approve(second, Books.Checker)); // The last day of the year would count for both.
        await Stopped($"""UPDATE "FinanceRebateAgreements" SET "Steps" = '[]' WHERE "Id" = {waiting}"""); await Stopped($"""UPDATE "FinanceRebateAgreements" SET "EndedOn" = '2026-06-30', "EndedById" = {Books.Maker} WHERE "Id" = {waiting}""");
        var change = Good(await Prepare(id, waiting, Day(1, 31)));
        await Stopped($"""UPDATE "FinanceRebateChanges" SET "Amount" = 1 WHERE "Id" = {change}"""); await Stopped($"""UPDATE "FinanceRebateChanges" SET "Status" = 1, "DecidedById" = {Books.Maker} WHERE "Id" = {change}""");
        Good(await Decide(id, change)); await Stopped($"""UPDATE "FinanceRebateChanges" SET "Status" = 2 WHERE "Id" = {change}""");
        var claim = Good(await Claim(id, waiting, Day(2, 1), 2_000)); var credit = Good(await Credit(id, claim, Day(2, 2), 100, "CN-1"));
        await Stopped($"""UPDATE "FinanceRebateClaims" SET "Amount" = 1 WHERE "Id" = {claim}"""); await Stopped($"""UPDATE "FinanceRebateCredits" SET "Amount" = 1 WHERE "Id" = {credit}""");
        await Stopped($"""DELETE FROM "FinanceRebateCredits" WHERE "Id" = {credit}"""); await Stopped($"""DELETE FROM "FinanceRebateClaims" WHERE "Id" = {claim}"""); await Stopped($"""DELETE FROM "FinanceRebateChanges" WHERE "Id" = {change}"""); await Stopped($"""DELETE FROM "FinanceRebateAgreements" WHERE "Id" = {waiting}""");
        await Stopped($"""TRUNCATE "FinanceRebateCredits" CASCADE"""); await Stopped($"""TRUNCATE "FinanceRebateClaims" CASCADE"""); await Stopped($"""TRUNCATE "FinanceRebateChanges" CASCADE"""); await Stopped($"""TRUNCATE "FinanceRebateAgreements" CASCADE""");
        await AllAgrees(id, Day(2, 2));
    });

    [FinanceLedgerPostgresFact]
    public Task A_closed_month_takes_no_rebate_and_a_reset_removes_them() => Run(async () =>
    {
        var id = await ExampleS(); var agreement = await Agreed(id); var change = Good(await Prepare(id, agreement, Day(1, 31)));
        await FinanceLedgerDatabase.Close(database.Options, id, 1, Books.Checker);
        Refused(await Decide(id, change), "FinanceLedger.PeriodClosed");
        // Nothing of the refused approval was kept.
        Assert.Equal((FinanceDecision.AwaitingApproval, 0m), ((await See(id, agreement)).Changes.Single().Status, await Balance(id, Held)));
        Good(await Rebates(r => r.DecideChange(id, change, FinanceRebateChangeKind.Expected, FinanceDecision.Rejected, new() { Reason = "Closed" }, Books.Checker)));
        await Recorded(id, agreement, Day(2, 1)); Good(await Credit(id, Good(await Claim(id, agreement, Day(2, 1), 2_000)), Day(2, 1), 5, "CN-1"));
        Good(await Practice(p => p.Reset(id, Books.Maker)));
        Assert.Empty(Good(await Rebates(r => r.List(id, End, null, null, 1, 20, Books.Maker))).Data);
        await AllAgrees(id, End);
    });
}
