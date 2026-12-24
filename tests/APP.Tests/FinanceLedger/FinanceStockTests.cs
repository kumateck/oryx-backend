using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using SHARED;
using Xunit;
using static APP.Tests.FinanceLedger.FinanceLedgerFixture;
using Place = DOMAIN.Entities.FinanceLedger.FinanceAccountRole;

namespace APP.Tests.FinanceLedger;

public abstract class FinanceStockRules : FinanceEventRules
{
    private protected static DateOnly Day(int month, int day) => new(2026, month, day);
    private static readonly Place[] InStock = [Place.QuarantineStock, Place.RawStock, Place.WorkInProgress, Place.FinishedStock];

    private protected async Task<T> Stock<T>(Func<FinanceStockValues, Task<T>> work) { await using var db = Books.Open(); return await work(new(db)); }
    private protected async Task<T> Rates<T>(Func<FinanceProductionRates, Task<T>> work) { await using var db = Books.Open(); return await work(new(db)); }
    private protected async Task<List<FinanceStockBatchDto>> Batches(Guid id, DateOnly? asOf = null, Place? place = null, string search = null) =>
        Good(await Stock(s => s.Batches(id, asOf ?? End, place, search, 1, 100, Books.Maker))).Data;

    private protected static FinanceEventLot Lot(string key, decimal quantity = 0, decimal? amount = null, string item = "material", string unit = "kg", bool rejected = false, Place? place = null) =>
        new() { Key = key, Number = key, ItemKey = item, ItemName = item, Unit = unit, Quantity = quantity, Amount = amount, Rejected = rejected, Place = place };
    private protected static FinanceEventLot Made(string key, decimal quantity = 0) => Lot(key, quantity, item: "tablets", unit: "pack");

    private protected FinanceEvent Goods(Guid company, FinanceEventType type, string key, DateOnly date, FinanceEventStock stock, decimal? value = null, Guid? currency = null) => new()
    {
        CompanyId = company, Type = type, SourceKey = key, EffectKey = key, Reference = key, Date = date, Description = key, CreatedById = Books.Maker, PartyKey = "party:Someone", PartyName = "Someone", Stock = stock,
        Amounts = value is null ? [] : [new() { Name = type == FinanceEventType.GoodsDelivered ? "sales" : "value", Amount = value.Value, CurrencyId = currency ?? Books.Dollar }],
    };
    private protected FinanceEvent Arrive(Guid id, string key, DateOnly date, decimal quantity, decimal value, string item = "material", Guid? currency = null) =>
        Goods(id, FinanceEventType.GoodsReceived, "R-" + key, date, new() { Lots = [Lot(key, quantity, item: item)] }, value, currency);
    private protected FinanceEvent Accept(Guid id, string key, DateOnly date, decimal quantity) => Goods(id, FinanceEventType.QualityDecided, "Q-" + key, date, new() { Lots = [Lot(key, quantity)] });
    private protected FinanceEvent Charge(Guid id, string name, string batch, DateOnly date, params FinanceEventLot[] lots) => Goods(id, FinanceEventType.BatchCharged, name, date, new() { Batch = Made(batch), Lots = [.. lots] });
    private protected FinanceEvent Finish(Guid id, string batch, DateOnly date, decimal quantity) => Goods(id, FinanceEventType.BatchCompleted, "F-" + batch, date, new() { Batch = Made(batch, quantity) });
    private protected FinanceEvent Sell(Guid id, string name, DateOnly date, params FinanceEventLot[] lots) => Goods(id, FinanceEventType.GoodsDelivered, name, date, new() { Lots = [.. lots] }, 100);
    private protected FinanceEvent Late(Guid id, string name, DateOnly date, decimal value, params string[] lots) => Goods(id, FinanceEventType.LateCostAdded, name, date, new() { Lots = [.. lots.Select(key => Lot(key))] }, value);
    private protected FinanceEvent Lose(Guid id, string name, DateOnly date, params FinanceEventLot[] lots) => Goods(id, FinanceEventType.StockWrittenOff, name, date, new() { Lots = [.. lots] });

    private protected async Task Record(params FinanceEvent[] facts) { foreach (var fact in facts) Assert.True(await Fact(f => f.Record(fact))); await PostAll(); }
    /// <summary>Each fact is posted, or the test says why it was not.</summary>
    private protected async Task Say(params FinanceEvent[] facts)
    {
        await Record(facts);
        foreach (var fact in facts) Assert.Equal((fact.Reference, (string)null), (fact.Reference, (await Read(fact.CompanyId, fact.Reference)).WaitReason));
    }
    /// <summary>The fact waits for this reason, and nothing of it is posted.</summary>
    private protected async Task Waits(FinanceEvent fact, string reason)
    {
        await Record(fact);
        var kept = await Read(fact.CompanyId, fact.Reference);
        Assert.Equal(FinanceEventStatus.Waiting, kept.Status); Assert.Contains(reason, kept.WaitReason);
        Good(await Fact(f => f.Dismiss(fact.CompanyId, kept.Id, new() { Reason = "Test" }, Books.Maker)));
    }
    private static void Near(decimal expected, decimal actual, decimal most) => Assert.True(Math.Abs(expected - actual) <= most, $"Expected {expected}, was {actual}.");
    private protected async Task<Guid> Entry(Guid id, string key) => (await Read(id, key)).Entry.Id;
    private protected async Task<Result<Guid>> Undo(Guid id, string key, DateOnly date)
    {
        var entry = await Entry(id, key);
        var made = await Books.Ledger(l => l.Reverse(id, entry, new() { RequestId = Guid.NewGuid(), Date = date, Reason = "Mistake" }, Books.Maker));
        return made.IsFailure ? made : await Books.Ledger(l => l.Approve(id, made.Value, Books.Checker));
    }
    private protected async Task<Dictionary<Place, (decimal Quantity, decimal Cost)>> Where(Guid id, string batch)
    {
        await using var db = Books.Open();
        var lot = await db.FinanceLots.Where(item => item.CompanyId == id && item.Key == batch).Select(item => item.Id).SingleAsync();
        var cost = Good(await Stock(s => s.Batch(id, lot, Books.Maker)));
        // What a batch cost is always fully explained: by what it is made of, and by where it went.
        Assert.Equal((cost.Cost, cost.Cost), (cost.Parts.Sum(item => item.Cost), cost.Places.Sum(item => item.Cost) + cost.UsedIn.Sum(item => item.Cost)));
        return cost.Places.ToDictionary(item => item.Place, item => (item.Quantity, item.Cost));
    }

    /// <summary>The test that decides this part: on each day, the batches add up to the ledger accounts, place by place.</summary>
    private protected async Task Agrees(Guid id, params DateOnly[] days)
    {
        var accounts = Good(await Books.Setup(s => s.Accounts(id, Books.Maker))).ToDictionary(item => item.Id, item => item.Role);
        foreach (var day in days)
        {
            var lines = Good(await Books.Ledger(l => l.TrialBalance(id, day, Books.Maker))).Lines;
            var value = Good(await Stock(s => s.Value(id, day, Books.Maker)));
            Assert.True(value.Agrees, $"{day}");
            var batches = await Batches(id, day);
            foreach (var place in value.Places)
            {
                var ledger = lines.Where(line => accounts[line.AccountId] == place.Place).Sum(line => line.Debit - line.Credit);
                var here = batches.Where(item => item.Place == place.Place).ToList();
                Assert.Equal((day, place.Place, ledger, ledger - place.WithoutBatch, place.ActualCost, place.Batches), (day, place.Place, place.Ledger, here.Sum(item => item.Value), here.Sum(item => item.ActualCost), here.Count));
            }
            Assert.All(batches, item => Assert.True(item.Quantity >= 0 && item.ActualCost >= 0 && item.Value >= 0 && (item.Quantity > 0 || item.Place == Place.WorkInProgress), $"{day} {item.Number} {item.Place} {item.Quantity} {item.Value} {item.ActualCost}"));
            Assert.Equal(value.Places.Sum(item => item.Ledger), value.Total.Ledger);
        }
    }

    protected async Task The_sample_story_works_out_every_amount_and_agrees_every_day()
    {
        var id = await Company("pharmaceutical", Books.Dollar);
        Good(await Practice(p => p.LoadSample(id, new() { OtherCurrencyId = Books.Cedi }, Books.Maker)));
        await PostAll();
        async Task<string[]> Amounts(string key) =>
            Good(await Books.Ledger(async l => await l.Entry(id, await Entry(id, key), Books.Maker))).Lines.Select(line => FormattableString.Invariant($"{line.AccountName} {line.Debit - line.Credit:0.##}")).ToArray();
        // None of these amounts is in the sample: the facts only say how much went where.
        Assert.Equal(["Raw and packaging materials 9000", "Stock in quarantine -9000", "Claims on suppliers 1000", "Stock in quarantine -1000"], await Amounts("SAMPLE-04"));
        Assert.Equal([4_950, -4_950, 800, -800, 550, -550], (await Amounts("SAMPLE-08")).Select(text => decimal.Parse(text.Split(' ')[^1])));
        Assert.Equal(["Finished goods 6300"], (await Amounts("SAMPLE-09")).Where(text => text.StartsWith("Finished")));
        Assert.Contains("Cost of sales 4200", await Amounts("SAMPLE-11"));
        Assert.Contains("Overhead not shared to batches 50", await Amounts("SAMPLE-12"));
        Assert.Equal([90, 25, 60, 5], (await Amounts("SAMPLE-13")).Select(text => decimal.Parse(text.Split(' ')[^1])).Where(value => value > 0));
        await Agrees(id, [.. Enumerable.Range(0, 62).Select(day => Day(1, 1).AddDays(day)), End]);

        var finished = await Where(id, "sample:TB-1");
        Assert.Equal(((2_500m, 1_775m), (6_000m, 4_260m), (500m, 355m)), (finished[Place.FinishedStock], finished[Place.CostOfSales], finished[Place.QualityLoss]));
        Assert.Equal((450m, 5_040m), (await Where(id, "sample:RM-A"))[Place.RawStock]);
        var row = Assert.Single(await Batches(id, search: "TB-26"));
        var cost = Good(await Stock(s => s.Batch(id, row.Id, Books.Maker)));
        Assert.Equal((true, false, 9_000m, 6_390m), (cost.Produced, cost.InProgress, cost.Quantity, cost.Cost));
        Assert.Equal([(FinanceCostPart.Material, 4_950m), (FinanceCostPart.Labour, 800m), (FinanceCostPart.Overhead, 550m), (FinanceCostPart.LateCost, 90m)], cost.Parts.Select(item => (item.Part, item.Cost)));
        Assert.Equal(("RM-2601-A", 450m, 5_040m), (cost.MadeFrom.Single().Number, cost.MadeFrom.Single().Quantity, cost.MadeFrom.Single().Cost));
        var history = Good(await Stock(s => s.History(id, row.Id, 1, 50, Books.Maker)));
        Assert.Equal("SAMPLE-13", history.Data[0].Reference); Assert.Equal("SAMPLE-08", history.Data[^1].Reference);
        var entry = Good(await Books.Ledger(async l => await l.Entry(id, await Entry(id, "SAMPLE-13"), Books.Maker)));
        Assert.Equal(180, entry.Stock.Sum(move => move.Value));
    }

    /// <summary>Annex A 2.2 of the costing research: the same thousand kilograms, now in five places.</summary>
    protected async Task A_late_bill_follows_the_goods_to_all_five_places()
    {
        var id = await Company("pharmaceutical", Books.Dollar);
        await Books.Rate(12m, Day(1, 18), id);
        await Say(Arrive(id, "M", Day(1, 5), 1_000, 5_000), Accept(id, "M", Day(1, 6), 1_000), Charge(id, "C-1", "B-1", Day(1, 7), Lot("M", 500)), Finish(id, "B-1", Day(1, 8), 100), Charge(id, "C-2", "B-2", Day(1, 9), Lot("M", 200)),
            Sell(id, "S-1", Day(1, 10), Made("B-1", 30)), Goods(id, FinanceEventType.FinishedGoodsRejected, "X-1", Day(1, 10), new() { Lots = [Made("B-1", 10)] }));
        await Say(Goods(id, FinanceEventType.LateCostAdded, "L-1", Day(1, 20), new() { Lots = [Lot("M")] }, 12_000, Books.Cedi));
        var lines = Good(await Books.Ledger(async l => await l.Entry(id, await Entry(id, "L-1"), Books.Maker))).Lines;
        Assert.Equal([(300m, 3_600m), (200m, 2_400m), (300m, 3_600m), (150m, 1_800m), (50m, 600m)], lines.Where(line => line.Debit > 0).Select(line => (line.Debit, line.CurrencyAmount)));
        await Agrees(id, Day(1, 8), Day(1, 19), Day(1, 20));
        // Goods still in quarantine, and a batch that is not in stock at all.
        await Say(Arrive(id, "N", Day(1, 21), 10, 10), Late(id, "L-2", Day(1, 22), 3, "N"));
        Assert.Equal((10m, 13m), (await Where(id, "N"))[Place.QuarantineStock]);
        await Waits(Late(id, "L-3", Day(1, 22), 3, "UNKNOWN"), "UNKNOWN is not in the ledger yet");
        // One bill for two batches is shared by what they cost, or by the parts the fact gives.
        await Say(Late(id, "L-4", Day(1, 23), 501, "M", "N"));
        Assert.Equal(14m, (await Where(id, "N"))[Place.QuarantineStock].Cost);
        await Say(Goods(id, FinanceEventType.PurchaseCostAdded, "L-5", Day(1, 23), new() { Lots = [Lot("M", amount: 0), Lot("N", amount: 6)] }, 6));
        Assert.Equal(20m, (await Where(id, "N"))[Place.QuarantineStock].Cost);
        await Agrees(id, Day(1, 22), Day(1, 23));
    }

    protected async Task Average_and_batch_cost_give_their_own_value_and_the_same_actual_cost()
    {
        foreach (var method in Enum.GetValues<FinanceStockCostMethod>())
        {
            var id = await Company("trading", Books.Dollar);
            var settings = (await Books.Setup(s => s.Companies(Books.Maker))).Single(item => item.Id == id);
            Assert.False(settings.StockCostMethodFixed);
            EditFinanceCompanySettingsRequest Wanted(int version, FinanceStockCostMethod? wanted) => new() { LegalName = settings.LegalName, RateMaxAgeDays = 7, Version = version, StockCostMethod = wanted };
            Good(await Books.Begin(s => s.EditSettings(id, Wanted(settings.Version, method), Books.Maker)));
            await Say(Arrive(id, "A", Day(1, 5), 100, 1_000), Arrive(id, "B", Day(1, 6), 300, 6_000), Sell(id, "S-1", Day(1, 7), Lot("A", 100)));
            var average = method == FinanceStockCostMethod.WeightedAverage;
            // The average is (1,000 + 6,000) / 400 = 17.50. By batch, the hundred sold cost 10 each.
            Assert.Equal(average ? 1_750m : 1_000m, (await Books.Balances(id, End))["Cost of sales"]);
            var left = Assert.Single(await Batches(id));
            Assert.Equal((300m, average ? 5_250m : 6_000m, 6_000m), (left.Quantity, left.Value, left.ActualCost));
            Assert.Equal((100m, 1_000m), (await Where(id, "A"))[Place.CostOfSales]);
            // The last of the goods take all that is left of the value.
            await Say(Sell(id, "S-2", Day(1, 8), Lot("B", 299.9999999999m)), Sell(id, "S-3", Day(1, 9), Lot("B", 0.0000000001m)));
            Assert.Empty(await Batches(id)); Assert.DoesNotContain("Goods for resale", (await Books.Balances(id, End)).Keys);
            await Agrees(id, Day(1, 5), Day(1, 6), Day(1, 7), Day(1, 8), Day(1, 9));
            settings = (await Books.Setup(s => s.Companies(Books.Maker))).Single(item => item.Id == id);
            Assert.Equal((method, true), (settings.StockCostMethod, settings.StockCostMethodFixed));
            Refused(await Books.Begin(s => s.EditSettings(id, Wanted(settings.Version, average ? FinanceStockCostMethod.ByBatch : FinanceStockCostMethod.WeightedAverage), Books.Maker)), "FinanceLedger.StockCostMethod");
            Good(await Books.Begin(s => s.EditSettings(id, Wanted(settings.Version, null), Books.Maker)));
        }
    }

    protected async Task Output_in_parts_ends_with_one_cost_for_every_unit()
    {
        var id = await Company("pharmaceutical", Books.Dollar);
        await Say(Arrive(id, "M", Day(1, 5), 100, 1_000), Accept(id, "M", Day(1, 5), 100), Charge(id, "C-1", "B", Day(1, 6), Lot("M", 60)));
        FinanceEvent Part(string name, DateOnly date, decimal quantity, decimal? expected) => Goods(id, FinanceEventType.BatchCompleted, name, date, new() { Batch = Made("B", quantity), MoreToCome = true, ExpectedQuantity = expected });
        await Waits(Part("F-0", Day(1, 7), 20, null), "how much the whole batch should give");
        await Say(Part("F-1", Day(1, 7), 20, 100), Sell(id, "S-1", Day(1, 8), Made("B", 15)));
        Assert.Equal(((5m, 30m), (15m, 90m)), ((await Where(id, "B"))[Place.FinishedStock], (await Where(id, "B"))[Place.CostOfSales]));
        // Forty kilograms more, and only eighty packs instead of a hundred: 1,000 / 80 = 12.50 for each.
        await Say(Charge(id, "C-2", "B", Day(1, 9), Lot("M", 40)), Finish(id, "B", Day(1, 10), 60));
        Assert.Equal(((65m, 812.5m), (15m, 187.5m)), ((await Where(id, "B"))[Place.FinishedStock], (await Where(id, "B"))[Place.CostOfSales]));
        await Waits(Charge(id, "C-3", "B", Day(1, 11), Lot("M", 1)), "already completed");
        await Waits(Finish(id, "B", Day(1, 11), 1) is var again ? Again(again) : null, "already completed");
        // The other way round: more came out than was expected, so the first packs were valued too high.
        await Say(Arrive(id, "N", Day(2, 1), 10, 100), Accept(id, "N", Day(2, 1), 10), Charge(id, "C-4", "D", Day(2, 2), Lot("N", 10)),
            Goods(id, FinanceEventType.BatchCompleted, "F-2", Day(2, 3), new() { Batch = Made("D", 5), MoreToCome = true, ExpectedQuantity = 10 }), Sell(id, "S-2", Day(2, 4), Made("D", 4)), Finish(id, "D", Day(2, 5), 15));
        Assert.Equal(((16m, 80m), (4m, 20m)), ((await Where(id, "D"))[Place.FinishedStock], (await Where(id, "D"))[Place.CostOfSales]));
        // Two outputs with different estimates, and the first is sold in between. Two hundred for twenty packs is ten each, sold or not.
        await Say(Arrive(id, "O", Day(3, 1), 20, 200), Accept(id, "O", Day(3, 1), 20), Charge(id, "C-5", "E", Day(3, 2), Lot("O", 10)), Goods(id, FinanceEventType.BatchCompleted, "F-3", Day(3, 3), new() { Batch = Made("E", 5), MoreToCome = true, ExpectedQuantity = 20 }),
            Sell(id, "S-3", Day(3, 4), Made("E", 5)), Charge(id, "C-6", "E", Day(3, 5), Lot("O", 10)), Goods(id, FinanceEventType.BatchCompleted, "F-4", Day(3, 6), new() { Batch = Made("E", 5), MoreToCome = true, ExpectedQuantity = 20 }));
        Assert.Equal(((5m, 58.33m), (5m, 25m)), ((await Where(id, "E"))[Place.FinishedStock], (await Where(id, "E"))[Place.CostOfSales]));
        await Say(Finish(id, "E", Day(3, 7), 10));
        Assert.Equal(((15m, 150m), (5m, 50m)), ((await Where(id, "E"))[Place.FinishedStock], (await Where(id, "E"))[Place.CostOfSales]));
        await Agrees(id, Day(1, 7), Day(1, 8), Day(1, 9), Day(1, 10), Day(2, 3), Day(2, 4), Day(2, 5), Day(3, 6), Day(3, 7));
        static FinanceEvent Again(FinanceEvent fact) { (fact.SourceKey, fact.EffectKey, fact.Reference) = ("AGAIN", "AGAIN", "AGAIN"); return fact; }
    }

    protected async Task Returned_and_lost_material_takes_its_whole_cost_along()
    {
        var id = await Company("pharmaceutical", Books.Dollar);
        await Say(Arrive(id, "M", Day(1, 5), 100, 1_000), Accept(id, "M", Day(1, 5), 60), Charge(id, "C-1", "B", Day(1, 6), Lot("M", 60)), Late(id, "L-1", Day(1, 7), 50, "M"));
        FinanceEvent Back(string name, decimal quantity) => Goods(id, FinanceEventType.MaterialReturned, name, Day(1, 8), new() { Batch = Made("B"), Lots = [Lot("M", quantity)] });
        await Waits(Back("T-0", 61), "used 60 kg of M, so 61 cannot come back");
        await Say(Back("T-1", 20));
        // 1,050 for a hundred kilograms: 40 in the batch, 20 back in stock, 40 still in quarantine.
        Assert.Equal(((20m, 210m), (40m, 420m)), ((await Where(id, "M"))[Place.RawStock], (await Where(id, "M"))[Place.QuarantineStock]));
        Assert.Equal(420, (await Where(id, "B"))[Place.WorkInProgress].Cost);
        await Waits(Lose(id, "W-0", Day(1, 9), Lot("M", 5)), "in more than one place");
        await Waits(Lose(id, "W-1", Day(1, 9), Lot("M", 41, place: Place.QuarantineStock)), "M has 40 kg as quarantine stock, and this needs 41");
        await Say(Lose(id, "W-2", Day(1, 9), Lot("M", 10, place: Place.QuarantineStock), Lot("M", 10, place: Place.RawStock)));
        Assert.Equal((20m, 210m), (await Where(id, "M"))[Place.QualityLoss]);
        await Say(Back("T-2", 40));
        await Waits(Finish(id, "B", Day(1, 10), 5), "Nothing is charged to B yet");
        await Agrees(id, Day(1, 6), Day(1, 7), Day(1, 8), Day(1, 9), Day(1, 10));
    }

    protected async Task Labour_and_overhead_take_the_approved_rate_and_the_rest_is_an_expense()
    {
        var id = await Company("pharmaceutical", Books.Dollar);
        FinanceEvent Hours(string name, string batch, DateOnly date, decimal labour, decimal overhead) => Goods(id, FinanceEventType.BatchCharged, name, date, new()
        {
            Batch = Made(batch), Hours = [new() { Kind = FinanceProductionCost.Labour, WorkCentre = " tablet LINE ", Hours = labour }, new() { Kind = FinanceProductionCost.Overhead, WorkCentre = "Tablet line", Hours = overhead }],
        });
        FinanceEvent Spent(FinanceEventType type, string key, DateOnly date, decimal value) { var fact = Goods(id, type, key, date, null, value); return fact; }
        FinanceEvent MonthEnd(DateOnly date) => Goods(id, FinanceEventType.OverheadNotShared, $"E-{date.Month}", date, new());
        async Task<Guid> Rate(FinanceProductionCost kind, decimal cost, decimal hours, DateOnly from) =>
            Good(await Rates(r => r.Create(id, new() { Kind = kind, WorkCentre = kind == FinanceProductionCost.Labour ? "Tablet line" : "TABLET LINE", MonthlyCost = cost, NormalHours = hours, FromDate = from }, Books.Maker)));
        async Task Approve(Guid rate) => Good(await Rates(r => r.Decide(id, rate, FinanceDecision.Approved, null, Books.Checker)));
        async Task<FinanceCheckState> Check() => Good(await Books.Begin(s => s.Readiness(id, Day(1, 20), Books.Maker))).Checks.Single(item => item.Code == FinanceCheckCode.ProductionRates).State;

        await Say(Spent(FinanceEventType.LabourCostIncurred, "P-1", Day(1, 10), 100), Spent(FinanceEventType.OverheadCostIncurred, "O-1", Day(1, 10), 200));
        await Record(Hours("C-1", "B-1", Day(1, 12), 10, 30));
        Assert.Contains("no approved labour rate for tablet LINE on 12 January 2026", (await Read(id, "C-1")).WaitReason);
        Assert.Equal(FinanceCheckState.Attention, await Check());
        var labour = await Rate(FinanceProductionCost.Labour, 100, 30, Day(1, 1));
        Refused(await Rates(r => r.Decide(id, labour, FinanceDecision.Approved, null, Books.Maker)), "FinanceLedger.OwnWork");
        Refused(await Rates(r => r.Decide(id, labour, FinanceDecision.Rejected, new() { Reason = " " }, Books.Checker)), "FinanceLedger.Reason");
        Refused(await Rates(r => r.Create(id, new() { Kind = FinanceProductionCost.Labour, WorkCentre = "tablet line", MonthlyCost = 1, NormalHours = 1, FromDate = Day(1, 1) }, Books.Maker)), "FinanceLedger.RateDay");
        foreach (var (cost, hours) in new[] { (0m, 1m), (1.001m, 1m), (1m, 0m), (1m, 0.001m) })
            Assert.True((await Rates(r => r.Create(id, new() { WorkCentre = "X", MonthlyCost = cost, NormalHours = hours, FromDate = Day(1, 1) }, Books.Maker))).IsFailure);
        await Approve(await Rate(FinanceProductionCost.Overhead, 200, 40, Day(1, 1))); await Approve(labour);
        Refused(await Rates(r => r.Decide(id, labour, FinanceDecision.Rejected, new() { Reason = "Late" }, Books.Checker)), "FinanceLedger.Decided");
        await PostAll();
        // The approval sent the waiting fact on. 100 x 10 / 30 = 33.33, and 200 x 30 / 40 = 150.
        Assert.Equal(183.33m, (await Where(id, "B-1"))[Place.WorkInProgress].Cost);
        Assert.Equal(FinanceCheckState.Ready, await Check());
        await Say(MonthEnd(Day(1, 31)));
        Assert.Equal(116.67m, (await Books.Balances(id, End))["Overhead not shared to batches"]);
        await Waits(Goods(id, FinanceEventType.OverheadNotShared, "E-AGAIN", Day(1, 31), new()), "nothing to post");

        // T7: a new rate from February, and a busy month in which batches take more than was spent.
        await Approve(await Rate(FinanceProductionCost.Labour, 400, 20, Day(2, 1)));
        await Say(Spent(FinanceEventType.LabourCostIncurred, "P-2", Day(2, 5), 300), Hours("C-2", "B-2", Day(2, 10), 10, 20), Hours("C-3", "B-3", Day(2, 11), 5, 0.01m),
            Spent(FinanceEventType.OverheadCostIncurred, "O-2", Day(2, 12), 50.05m), Hours("C-4", "B-4", Day(2, 13), 10, 0.01m), Finish(id, "B-2", Day(2, 14), 10), Sell(id, "S-1", Day(2, 15), Made("B-2", 5)));
        var before = (await Books.Balances(id, End)).Values.Sum(Math.Abs);
        await Say(MonthEnd(Day(2, 28)));
        var balances = await Books.Balances(id, End);
        // Batches took 600.10 and only 350.05 was spent. The excess leaves the batches again, not the profit of the month.
        Assert.Equal(116.67m, balances["Overhead not shared to batches"]);
        Assert.DoesNotContain(balances.Keys, name => name.Contains("to be shared"));
        var parts = new[] { await Where(id, "B-2"), await Where(id, "B-3"), await Where(id, "B-4") };
        Assert.Equal(350.05m, parts.Sum(item => item.Values.Sum(value => value.Cost)));
        Near(parts[0][Place.FinishedStock].Cost, parts[0][Place.CostOfSales].Cost, 0.01m);
        await Agrees(id, Day(1, 12), Day(1, 31), Day(2, 14), Day(2, 15), Day(2, 28));
        Assert.True(before > 0);
    }

    protected async Task A_fact_that_does_not_fit_the_stock_waits_and_says_why()
    {
        var id = await Company("trading", Books.Dollar);
        await Say(Arrive(id, "A", Day(1, 10), 10, 100));
        await Waits(Sell(id, "S-1", Day(1, 11), Lot("A", 11)), "A has 10 kg as finished stock, and this needs 11");
        await Waits(Sell(id, "S-2", Day(1, 9), Lot("A", 1)), "On 9 January 2026 there would be less than nothing of A");
        await Waits(Goods(id, FinanceEventType.GoodsReceived, "R-1", Day(1, 11), new() { Lots = [Lot("B", 1, 5), Lot("C", 1, 6)] }, 12), "does not add up to the amount");
        await Waits(Goods(id, FinanceEventType.GoodsReceived, "R-2", Day(1, 11), new() { Lots = [Lot("B", 1, 5), Lot("C", 1)] }, 12), "not what each one cost");
        await Waits(Goods(id, FinanceEventType.GoodsReceived, "R-3", Day(1, 11), new() { Lots = [Lot("B", 1)] }), "does not say what the goods");
        await Waits(Goods(id, FinanceEventType.GoodsReceived, "R-4", Day(1, 11), new() { Lots = [Lot("B", 1, 5), Lot("C", 1, 0)] }, 5), "no cost for C");
        await Waits(Goods(id, FinanceEventType.GoodsReceived, "R-5", Day(1, 11), new() { Lots = [Lot("B", 1, unit: "bag")] }, 5), "material is kept in kg, but this batch is in bag");
        await Waits(Goods(id, FinanceEventType.GoodsReceived, "R-6", Day(1, 11), new() { Lots = [new() { Key = "B", Quantity = 1 }] }, 5), "needs its number, its item and its unit");
        await Waits(Goods(id, FinanceEventType.GoodsReceived, "R-7", Day(1, 11), new() { Lots = [Lot("B", 0)] }, 5), "quantity above zero");
        await Waits(Goods(id, FinanceEventType.GoodsReceived, "R-8", Day(1, 11), new() { Lots = [Lot("B", 0.00000000001m)] }, 5), "a quantity ORYX cannot use");
        await Waits(Goods(id, FinanceEventType.GoodsReceived, "R-9", Day(1, 11), new(), 5), "quantity above zero");
        await Waits(Goods(id, FinanceEventType.MoneyIntroduced, "M-1", Day(1, 11), new(), 5), "does not work out the cost");
        var costed = Sell(id, "S-3", Day(1, 11), Lot("A", 1)); costed.Amounts.Add(new() { Name = "cost", Amount = 1, CurrencyId = Books.Dollar });
        await Waits(costed, "cannot also carry amounts of cost");
        // Dated before a late bill that raised the cost: it would take out more than the goods were worth that day.
        await Say(Late(id, "L-1", Day(1, 20), 900, "A"));
        await Waits(Sell(id, "S-4", Day(1, 15), Lot("A", 10)), "dated before a change in the cost of A");
        await Say(Sell(id, "S-5", Day(1, 20), Lot("A", 10)));
        // A bill for goods that are all gone goes to where they went.
        await Say(Late(id, "L-2", Day(1, 25), 7, "A"));
        Assert.Equal((10m, 1_007m), (await Where(id, "A"))[Place.CostOfSales]);
        await Agrees(id, Day(1, 10), Day(1, 19), Day(1, 20), Day(1, 25));
        // Facts that waited left no batch behind.
        await using var db = Books.Open(); Assert.Equal(["A"], await db.FinanceLots.Where(item => item.CompanyId == id).Select(item => item.Key).ToListAsync());
    }

    protected async Task An_entry_with_stock_is_reversed_last_first_and_leaves_nothing_behind()
    {
        var id = await Company("pharmaceutical", Books.Dollar);
        await Say(Arrive(id, "M", Day(1, 5), 100, 1_000), Accept(id, "M", Day(1, 6), 100), Charge(id, "C-1", "B", Day(1, 7), Lot("M", 60)), Finish(id, "B", Day(1, 8), 10), Sell(id, "S-1", Day(1, 9), Made("B", 4)));
        Refused(await Undo(id, "C-1", Day(1, 20)), "FinanceLedger.StockMoved"); Refused(await Undo(id, "F-B", Day(1, 20)), "FinanceLedger.StockMoved");
        // Asked for before the goods moved on, approved after: it is checked again.
        var sale = await Entry(id, "S-1");
        var asked = Good(await Books.Ledger(l => l.Reverse(id, sale, new() { RequestId = Guid.NewGuid(), Date = Day(1, 20), Reason = "Mistake" }, Books.Maker)));
        await Say(Sell(id, "S-2", Day(1, 10), Made("B", 1)));
        Refused(await Books.Ledger(l => l.Approve(id, asked, Books.Checker)), "FinanceLedger.StockMoved");
        Good(await Books.Ledger(l => l.Reject(id, asked, new() { Reason = "Later" }, Books.Checker)));
        Good(await Undo(id, "S-2", Day(1, 21)));
        Refused(await Undo(id, "S-1", Day(1, 20)), "FinanceLedger.ReversalDate");
        Good(await Undo(id, "S-1", Day(1, 21)));
        Assert.Equal((10m, 600m), Assert.Single(await Where(id, "B")).Value);
        Good(await Undo(id, "F-B", Day(1, 22)));
        // The batch is open again: it takes more material and is completed a second time.
        await Say(Charge(id, "C-2", "B", Day(1, 23), Lot("M", 20)), Goods(id, FinanceEventType.BatchCompleted, "F-2", Day(1, 24), new() { Batch = Made("B", 8) }));
        Assert.Equal((8m, 800m), Assert.Single(await Where(id, "B")).Value);
        foreach (var key in new[] { "F-2", "C-2", "C-1", "Q-M", "R-M" }) Good(await Undo(id, key, Day(1, 25)));
        Assert.Empty(await Batches(id)); Assert.Empty(await Books.Balances(id, End));
        await Agrees(id, Day(1, 8), Day(1, 20), Day(1, 21), Day(1, 22), Day(1, 24), Day(1, 25));
    }

    protected async Task Entries_by_hand_show_as_value_without_a_batch()
    {
        var id = await Company("trading", Books.Dollar);
        var accounts = Good(await Books.Setup(s => s.Accounts(id, Books.Maker))).Where(item => item.Role is not null).ToDictionary(item => item.Role!.Value, item => item);
        CreateFinanceEntryLineRequest Line(Place role, FinanceSide side, decimal amount) => new() { AccountId = accounts[role].Id, Side = side, Amount = amount, CurrencyId = Books.Dollar };
        await Books.Post(id, Day(1, 2), Line(Place.FinishedStock, FinanceSide.Debit, 250), Line(Place.Equity, FinanceSide.Credit, 250));
        await Say(Arrive(id, "A", Day(1, 5), 10, 100), Received(id, "OLD-WAY", 40, date: Day(1, 6)));
        var value = Good(await Stock(s => s.Value(id, End, Books.Maker)));
        Assert.Equal((100m, 290m, 390m, true, 1), (value.Total.Value, value.Total.WithoutBatch, value.Total.Ledger, value.Agrees, value.Total.Batches));
        await Agrees(id, Day(1, 1), Day(1, 2), Day(1, 5), Day(1, 6));
        // An account keeps the stock it already holds. Without its use, its history still counts.
        var stock = accounts[Place.FinishedStock];
        Refused(await Books.Setup(s => s.SetAccountRole(id, stock.Id, new() { Role = Place.RawStock, Version = stock.Version }, Books.Maker)), "FinanceLedger.Role");
        Good(await Books.Setup(s => s.SetAccountRole(id, stock.Id, new() { Role = null, Version = stock.Version }, Books.Maker)));
        Assert.Equal(390m, Good(await Stock(s => s.Value(id, End, Books.Maker))).Total.Ledger);
    }

    protected async Task A_newer_pack_brings_the_next_version_of_its_own_rules_only()
    {
        var id = await Company("trading", Books.Dollar);
        var old = FinancePacks.All.Single(pack => pack.Key == "pharmaceutical" && pack.Version == 4);
        var made = Good(await Books.Setup(s => s.CreateCompany(new() { LegalName = "Older " + Guid.NewGuid().ToString("N")[..8], LedgerCurrencyId = Books.Dollar, YearStart = new(2026, 1, 1) }, Books.Maker)));
        Good(await Books.Setup(s => s.SetMembers(made, new() { UserIds = [Books.Maker, Books.Checker] }, Books.Maker)));
        await using (var db = Books.Open()) { db.FinancePostingRules.AddRange(FinancePostingRules.FromPack(made, old, Day(1, 1), Books.Maker)); await db.SaveChangesAsync(); }
        // This company wrote its own version of one of them.
        CreateFinancePostingRuleRequest own = new() { Type = FinanceEventType.LateCostAdded, FromDate = Day(1, 1), Lines = old.Rules.Single(rule => rule.Type == FinanceEventType.LateCostAdded).Lines };
        var rule = Good(await Rule(r => r.Create(made, own, Books.Maker))); Good(await Rule(r => r.Decide(made, rule, FinanceDecision.Approved, null, Books.Checker)));
        var shown = Good(await Books.Begin(s => s.PackChange(made, "pharmaceutical", Books.Maker)));
        Assert.Equal([FinanceEventType.PurchaseCostAdded, FinanceEventType.BatchCompleted, FinanceEventType.OverheadNotShared, FinanceEventType.SettlementDifference], shown.RulesUpdated.Order());
        // Every kind of fact that came after version 4. The rule for tax comes with the pack of a country.
        Assert.Equal(Enum.GetValues<FinanceEventType>().Except(old.Rules.Select(item => item.Type)).Except([FinanceEventType.TaxCharged]), shown.RulesAdded.Order());
        Good(await Books.Begin(s => s.ApplyPack(made, new() { Key = "pharmaceutical", PackVersion = FinancePacks.Latest("pharmaceutical").Version, Version = 0 }, Books.Maker)));
        var rules = Good(await Rule(r => r.List(made, Books.Maker)));
        Assert.Equal([(2, "pharmaceutical-v7"), (1, "pharmaceutical-v4")], rules.Where(item => item.Type == FinanceEventType.BatchCompleted).Select(item => (item.Version, item.Pack)));
        Assert.Equal([(2, (string)null), (1, "pharmaceutical-v4")], rules.Where(item => item.Type == FinanceEventType.LateCostAdded).Select(item => (item.Version, item.Pack)));
        shown = Good(await Books.Begin(s => s.PackChange(made, "pharmaceutical", Books.Maker))); Assert.Empty(shown.RulesUpdated); Assert.Empty(shown.RulesAdded);
        // The own rule knows no place for goods in quarantine, so the bill waits instead of going somewhere wrong.
        await Say(Arrive(made, "M", Day(1, 5), 10, 100));
        await Waits(Late(made, "L-1", Day(1, 6), 5, "M"), "does not say where cost goes for goods that are now quarantine stock");
        Assert.Empty(Good(await Books.Begin(s => s.PackChange(id, "trading", Books.Maker))).RulesUpdated);
    }

    protected async Task Each_step_needs_its_own_key_and_membership()
    {
        var id = await Company("trading", Books.Dollar); await Say(Arrive(id, "A", Day(1, 5), 10, 100));
        var lot = (await Batches(id)).Single().Id;
        CreateFinanceProductionRateRequest wanted = new() { WorkCentre = "Line", MonthlyCost = 1, NormalHours = 1, FromDate = Day(1, 1) };
        var rate = Good(await Rates(r => r.Create(id, wanted, Books.Maker)));
        var steps = new Dictionary<string, Func<Guid, Task<Result<Guid>>>>
        {
            [PermissionKeys.CanCreateFinanceProductionRate] = who => Rates(r => r.Create(id, wanted, who)),
            [PermissionKeys.CanApproveFinanceProductionRate] = who => Rates(r => r.Decide(id, rate, FinanceDecision.Approved, null, who)),
            [PermissionKeys.CanRejectFinanceProductionRate] = who => Rates(r => r.Decide(id, rate, FinanceDecision.Rejected, new() { Reason = "X" }, who)),
        };
        Assert.Equal(Keys.Where(key => !key.StartsWith("CanView") && (key.Contains("FinanceStock") || key.Contains("FinanceProduction"))).Order(), steps.Keys.Order());
        var outsider = await Books.Person(Keys);
        foreach (var (key, step) in steps)
        {
            var person = await Books.Person(Keys.Where(other => other != key).ToArray());
            Good(await Books.Setup(s => s.SetMembers(id, new() { UserIds = [Books.Maker, Books.Checker, person] }, Books.Maker)));
            Assert.Equal((key, "FinanceLedger.Permission"), (key, (await step(person)).Errors[0].Code));
            Assert.Equal((key, "FinanceLedger.Company"), (key, (await step(outsider)).Errors[0].Code));
        }
        Refused(await Stock(s => s.Value(id, End, outsider)), "FinanceLedger.Company"); Refused(await Stock(s => s.Batches(id, End, null, null, 1, 20, outsider)), "FinanceLedger.Company");
        Refused(await Stock(s => s.Batch(id, lot, outsider)), "FinanceLedger.Company"); Refused(await Stock(s => s.History(id, lot, 1, 20, outsider)), "FinanceLedger.Company");
        Refused(await Rates(r => r.List(id, null, 1, 20, outsider)), "FinanceLedger.Company");
        var second = await Company("trading", Books.Dollar);
        Refused(await Stock(s => s.Batch(second, lot, Books.Maker)), "FinanceLedger.Batch"); Refused(await Stock(s => s.History(second, lot, 1, 20, Books.Maker)), "FinanceLedger.Batch");
        Refused(await Rates(r => r.Decide(second, rate, FinanceDecision.Approved, null, Books.Checker)), "FinanceLedger.ProductionRate");
        // The same batch key in another company is another batch.
        await Say(Goods(second, FinanceEventType.GoodsReceived, "R-A", Day(1, 5), new() { Lots = [Lot("A", 3)] }, 9));
        Assert.Equal((3m, 9m), ((await Batches(second)).Single().Quantity, (await Batches(second)).Single().Value));
    }

    /// <summary>
    /// Random receipts, use, output, sales, losses, returns and late bills. Afterwards each unit of a batch must have the same cost, which the
    /// test works out in one line without the code under test: all that was paid for a batch, divided by its quantity.
    /// </summary>
    protected async Task<Guid> Random_work_equals_the_ledger_and_a_cost_worked_out_another_way(int seed)
    {
        var random = new Random(seed);
        var id = await Company("pharmaceutical", Books.Dollar);
        var method = (FinanceStockCostMethod)(seed % 2);
        await using (var db = Books.Open()) { (await db.FinanceCompanies.SingleAsync(item => item.Id == id)).StockCostMethod = method; await db.SaveChangesAsync(); }
        var paid = new Dictionary<string, (decimal Cost, decimal Quantity)>();
        var raw = new Dictionary<string, decimal>(); var used = new Dictionary<(string Batch, string Lot), decimal>();
        var made = new Dictionary<string, decimal>(); var open = new HashSet<string>(); var at = new Dictionary<(string Lot, Place Place), decimal>();
        var date = Day(1, 1); var number = 0; var posted = 0;
        async Task<bool> Try(FinanceEvent fact)
        {
            if (random.Next(8) == 0) fact.Date = fact.Date.AddDays(-random.Next(1, 6)) is var early && early >= Day(1, 1) ? early : fact.Date;
            await Record(fact);
            var kept = await Read2(id, fact.Reference);
            if (kept.Status == FinanceEventStatus.Posted) { posted++; return true; }
            Assert.Matches("less than nothing|dated before a change", kept.WaitReason);
            Good(await Fact(f => f.Dismiss(id, kept.Id, new() { Reason = "Random" }, Books.Maker))); return false;
        }
        T Any<T>(ICollection<T> items) => items.ElementAt(random.Next(items.Count));
        decimal Some(decimal most, int decimals) => random.Next(5) == 0 ? most : Math.Max((decimal)Math.Pow(10, -decimals), Math.Round(most * (decimal)random.NextDouble(), decimals));
        void Move(string lot, Place place, decimal quantity) => at[(lot, place)] = at.GetValueOrDefault((lot, place)) + quantity;
        for (var step = 0; step < 110; step++)
        {
            if (random.Next(2) == 0) date = date.AddDays(random.Next(0, 4));
            var name = $"N-{++number}";
            var inRaw = raw.Where(item => item.Value > 0).Select(item => item.Key).ToList();
            var finished = at.Where(item => item.Key.Place == Place.FinishedStock && item.Value > 0).Select(item => item.Key.Lot).ToList();
            switch (random.Next(10))
            {
                case 0 or 1:
                    var (lot, quantity, cost) = ($"M-{number}", random.Next(100, 100_000) / 100m, random.Next(1_000, 1_000_000) / 100m);
                    if (await Try(Goods(id, FinanceEventType.GoodsReceived, name, date, new() { Lots = [Lot(lot, quantity, item: $"material {number % 3}")] }, cost)))
                    {
                        await Say(Goods(id, FinanceEventType.QualityDecided, "Q" + name, date, new() { Lots = [Lot(lot, quantity)] }));
                        paid[lot] = (cost, quantity); raw[lot] = quantity;
                    }
                    break;
                case 2 or 3 or 4 when inRaw.Count > 0:
                    var batch = open.Count > 0 && random.Next(3) > 0 ? Any(open) : $"B-{number}";
                    var from = Any(inRaw); var use = Some(raw[from], 3);
                    if (await Try(Charge(id, name, batch, date, Lot(from, use)))) { raw[from] -= use; used[(batch, from)] = used.GetValueOrDefault((batch, from)) + use; open.Add(batch); }
                    break;
                case 5 when open.Count > 0:
                    var done = Any(open); var output = (decimal)random.Next(1, 500); var more = random.Next(2) == 0;
                    if (!used.Any(item => item.Key.Batch == done && item.Value > 0)) break;
                    if (await Try(Goods(id, FinanceEventType.BatchCompleted, name, date, new() { Batch = Made(done, output), MoreToCome = more, ExpectedQuantity = more ? made.GetValueOrDefault(done) + output * 3 : null })))
                    { made[done] = made.GetValueOrDefault(done) + output; Move(done, Place.FinishedStock, output); if (!more) open.Remove(done); }
                    break;
                case 6 or 7 when finished.Count > 0:
                    var sold = Any(finished); var pieces = Some(at[(sold, Place.FinishedStock)], 0);
                    var gone = random.Next(4) == 0;
                    if (await Try(gone ? Lose(id, name, date, Made(sold, pieces)) : Sell(id, name, date, Made(sold, pieces)))) { Move(sold, Place.FinishedStock, -pieces); Move(sold, gone ? Place.QualityLoss : Place.CostOfSales, pieces); }
                    break;
                case 8 when paid.Count > 0:
                    var bill = Any(paid.Keys); var extra = random.Next(1, 100_000) / 100m;
                    if (await Try(Late(id, name, date, extra, bill))) paid[bill] = (paid[bill].Cost + extra, paid[bill].Quantity);
                    break;
                case 9:
                    var back = used.Where(item => item.Value > 0 && open.Contains(item.Key.Batch) && !made.ContainsKey(item.Key.Batch)).Select(item => item.Key).ToList();
                    if (back.Count == 0) break;
                    var (into, material) = Any(back); var part = Some(used[(into, material)], 3);
                    if (await Try(Goods(id, FinanceEventType.MaterialReturned, name, date, new() { Batch = Made(into), Lots = [Lot(material, part)] }))) { used[(into, material)] -= part; raw[material] += part; }
                    break;
            }
        }
        Assert.True(posted >= 45, $"Too little happened: {posted}");
        await Agrees(id, [.. Enumerable.Range(0, 12).Select(_ => Day(1, 1).AddDays(random.Next(0, date.DayNumber - Day(1, 1).DayNumber + 1))), date, End]);
        // Finish what can be finished, so that no output is still valued by an estimate.
        foreach (var batch in open.ToList())
            if (used.Any(item => item.Key.Batch == batch && item.Value > 0)) { await Say(Goods(id, FinanceEventType.BatchCompleted, "END-" + batch, Day(12, 1), new() { Batch = Made(batch, 7) })); made[batch] = made.GetValueOrDefault(batch) + 7; Move(batch, Place.FinishedStock, 7); }
        await Agrees(id, End);
        decimal One(string lot) => paid[lot].Cost / paid[lot].Quantity;
        foreach (var lot in paid.Keys) Near(raw[lot] * One(lot), (await Where(id, lot)).GetValueOrDefault(Place.RawStock).Cost, 0.15m);
        foreach (var (batch, quantity) in made)
        {
            var unit = used.Where(item => item.Key.Batch == batch).Sum(item => item.Value * One(item.Key.Lot)) / quantity;
            var places = await Where(id, batch);
            foreach (var place in new[] { Place.FinishedStock, Place.CostOfSales, Place.QualityLoss })
            {
                var expected = at.GetValueOrDefault((batch, place));
                Assert.Equal(expected, places.GetValueOrDefault(place).Quantity);
                Near(expected * unit, places.GetValueOrDefault(place).Cost, 0.25m);
            }
        }
        return id;
        async Task<FinanceEventDto> Read2(Guid company, string key)
        {
            await using var db = Books.Open();
            return await db.FinanceEvents.Where(item => item.CompanyId == company && item.Reference == key).Select(item => new FinanceEventDto { Id = item.Id, Status = item.Status, WaitReason = item.WaitReason }).SingleAsync();
        }
    }
}

public class FinanceStockTests : FinanceStockRules, IAsyncLifetime
{
    private readonly DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
    public Task InitializeAsync() { Books = new(options); return Books.Start(); }
    public Task DisposeAsync() => Task.CompletedTask;

    [Fact] public Task Sample_story() => The_sample_story_works_out_every_amount_and_agrees_every_day();
    [Fact] public Task Late_bill() => A_late_bill_follows_the_goods_to_all_five_places();
    [Fact] public Task Methods() => Average_and_batch_cost_give_their_own_value_and_the_same_actual_cost();
    [Fact] public Task Output_in_parts() => Output_in_parts_ends_with_one_cost_for_every_unit();
    [Fact] public Task Returns_and_losses() => Returned_and_lost_material_takes_its_whole_cost_along();
    [Fact] public Task Labour_and_overhead() => Labour_and_overhead_take_the_approved_rate_and_the_rest_is_an_expense();
    [Fact] public Task Misfits() => A_fact_that_does_not_fit_the_stock_waits_and_says_why();
    [Fact] public Task Reversals() => An_entry_with_stock_is_reversed_last_first_and_leaves_nothing_behind();
    [Fact] public Task By_hand() => Entries_by_hand_show_as_value_without_a_batch();
    [Fact] public Task Newer_pack() => A_newer_pack_brings_the_next_version_of_its_own_rules_only();
    [Fact] public Task Keys_and_membership() => Each_step_needs_its_own_key_and_membership();
    [Theory, InlineData(1), InlineData(2), InlineData(3), InlineData(4), InlineData(5), InlineData(6)] public Task Any_work(int seed) => Random_work_equals_the_ledger_and_a_cost_worked_out_another_way(seed);

    [Theory]
    [InlineData(100, new[] { 1, 1, 1 }, new[] { 33.33, 33.34, 33.33 })]
    [InlineData(-100, new[] { 1, 1, 1 }, new[] { -33.33, -33.34, -33.33 })]
    [InlineData(0.01, new[] { 1, 1, 1 }, new[] { 0, 0.01, 0 })]
    [InlineData(180, new[] { 4500, 1250, 3000, 250 }, new[] { 90.0, 25, 60, 5 })]
    public void A_shared_total_never_loses_a_cent(double total, int[] weights, double[] expected) =>
        Assert.Equal(expected.Select(item => (decimal)item), FinanceStockCosting.Split((decimal)total, weights.Select(item => (decimal)item).ToList(), 2));
}

/// <summary>The same rules on real PostgreSQL, and those only a real database can show.</summary>
public class FinanceStockPostgresTests(FinanceLedgerDatabase database) : FinanceStockRules, IClassFixture<FinanceLedgerDatabase>
{
    private async Task Run(Func<Task> rule) { Books = new(database.Options); await Books.Start(); await rule(); }

    [FinanceLedgerPostgresFact] public Task Sample_story() => Run(The_sample_story_works_out_every_amount_and_agrees_every_day);
    [FinanceLedgerPostgresFact] public Task Late_bill() => Run(A_late_bill_follows_the_goods_to_all_five_places);
    [FinanceLedgerPostgresFact] public Task Methods() => Run(Average_and_batch_cost_give_their_own_value_and_the_same_actual_cost);
    [FinanceLedgerPostgresFact] public Task Output_in_parts() => Run(Output_in_parts_ends_with_one_cost_for_every_unit);
    [FinanceLedgerPostgresFact] public Task Returns_and_losses() => Run(Returned_and_lost_material_takes_its_whole_cost_along);
    [FinanceLedgerPostgresFact] public Task Labour_and_overhead() => Run(Labour_and_overhead_take_the_approved_rate_and_the_rest_is_an_expense);
    [FinanceLedgerPostgresFact] public Task Misfits() => Run(A_fact_that_does_not_fit_the_stock_waits_and_says_why);
    [FinanceLedgerPostgresFact] public Task Reversals() => Run(An_entry_with_stock_is_reversed_last_first_and_leaves_nothing_behind);
    [FinanceLedgerPostgresFact] public Task By_hand() => Run(Entries_by_hand_show_as_value_without_a_batch);
    [FinanceLedgerPostgresFact] public Task Newer_pack() => Run(A_newer_pack_brings_the_next_version_of_its_own_rules_only);
    [FinanceLedgerPostgresFact] public Task Keys_and_membership() => Run(Each_step_needs_its_own_key_and_membership);
    [FinanceLedgerPostgresFact] public Task Any_work_by_average() => Run(() => Random_work_equals_the_ledger_and_a_cost_worked_out_another_way(20_260_106));
    [FinanceLedgerPostgresFact] public Task Any_work_by_batch() => Run(() => Random_work_equals_the_ledger_and_a_cost_worked_out_another_way(20_260_107));

    [FinanceLedgerPostgresFact]
    public Task Sales_at_the_same_time_never_take_more_than_there_is() => Run(async () =>
    {
        var id = await Company("trading", Books.Dollar);
        await Say(Arrive(id, "A", Day(1, 5), 10, 100));
        for (var i = 1; i <= 12; i++) { var fact = Sell(id, $"S-{i:00}", Day(1, 6), Lot("A", 3)); Assert.True(await Fact(f => f.Record(fact))); }
        await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => PostAll()));
        Assert.Equal((1m, 10m), (await Where(id, "A"))[Place.FinishedStock]); Assert.Equal((9m, 90m), (await Where(id, "A"))[Place.CostOfSales]);
        await Agrees(id, Day(1, 5), Day(1, 6));
    });

    [FinanceLedgerPostgresFact]
    public Task Direct_sql_cannot_make_change_or_remove_wrong_stock() => Run(async () =>
    {
        var id = await Company("trading", Books.Dollar); var other = await Company("trading", Books.Dollar);
        await Say(Arrive(id, "A", Day(1, 5), 10, 100), Sell(id, "S-1", Day(1, 8), Lot("A", 4)), Goods(other, FinanceEventType.GoodsReceived, "R-A", Day(1, 5), new() { Lots = [Lot("A", 1)] }, 1));
        var rate = Good(await Rates(r => r.Create(id, new() { WorkCentre = "Line", MonthlyCost = 1, NormalHours = 1, FromDate = Day(1, 1) }, Books.Maker)));
        await using var read = database.Open();
        var lot = await read.FinanceLots.Where(item => item.CompanyId == id).Select(item => item.Id).SingleAsync(); var foreign = await read.FinanceLots.Where(item => item.CompanyId == other).Select(item => item.Id).SingleAsync();
        var (receipt, sale) = (await Entry(id, "R-A"), await Entry(id, "S-1"));
        var waiting = Good(await Books.Ledger(l => l.Reverse(id, sale, new() { RequestId = Guid.NewGuid(), Date = Day(1, 9), Reason = "X" }, Books.Maker)));
        async Task Stopped(string sql)
        {
            await using var db = database.Open(); await using var transaction = await db.Database.BeginTransactionAsync();
            Assert.Equal("FL001", (await Assert.ThrowsAsync<PostgresException>(async () => { await db.Database.ExecuteSqlRawAsync(sql); await transaction.CommitAsync(); })).SqlState);
        }
        string Move(Guid entry, Guid batch, int place, decimal quantity, decimal value, int order = 9) => FormattableString.Invariant($"""
            INSERT INTO "FinanceStockMoves" ("Id", "CompanyId", "EntryId", "Order", "LotId", "Place", "Quantity", "Value", "ActualCost", "FromQuantity", "FinishesBatch") VALUES (gen_random_uuid(), '{id}', '{entry}', {order}, '{batch}', {place}, {quantity}, {value}, {value}, 0, false);
            """);
        await Stopped(Move(receipt, lot, 9, 1, 1)); // The entry has no line for it.
        await Stopped(Move(receipt, lot, 9, 0, 1) + Move(receipt, lot, 7, 0, -1, 10)); // Nor for a move between places.
        await Stopped(Move(sale, lot, 9, -7, 0)); // Only six are left.
        await Stopped(Move(waiting, lot, 9, 4, 40)); // Not approved.
        await Stopped(Move(receipt, foreign, 9, 1, 0)); // Goods of another company.
        // A reversal must give the goods back.
        await Stopped($"""UPDATE "FinanceEntries" SET "Status" = 1, "Number" = 99, "DecidedAt" = now(), "DecidedById" = '{Books.Checker}' WHERE "Id" = '{waiting}'""");
        foreach (var table in new[] { "FinanceStockMoves", "FinanceLots" })
        {
            await Stopped($"""DELETE FROM "{table}" WHERE "CompanyId" = '{id}'"""); await Stopped($"""TRUNCATE "{table}" CASCADE""");
        }
        await Stopped($"""UPDATE "FinanceStockMoves" SET "Quantity" = 1 WHERE "EntryId" = '{sale}'"""); await Stopped($"""UPDATE "FinanceLots" SET "Unit" = 'bag' WHERE "Id" = '{lot}'""");
        await Stopped($"""UPDATE "FinanceCompanies" SET "StockCostMethod" = 1 WHERE "Id" = '{id}'""");
        await Stopped($"""UPDATE "FinanceProductionRates" SET "MonthlyCost" = 2 WHERE "Id" = '{rate}'"""); await Stopped($"""DELETE FROM "FinanceProductionRates" WHERE "Id" = '{rate}'""");
        await Stopped($"""UPDATE "FinanceProductionRates" SET "Status" = 1, "DecidedById" = '{Books.Maker}' WHERE "Id" = '{rate}'""");
        await Record(Sell(id, "LATER", Day(1, 9), Lot("A", 99)));
        await Stopped($"""UPDATE "FinanceEvents" SET "Stock" = NULL WHERE "CompanyId" = '{id}' AND "Reference" = 'LATER'""");
        Good(await Books.Ledger(l => l.Approve(id, waiting, Books.Checker)));
        await Agrees(id, Day(1, 5), Day(1, 8), Day(1, 9));
    });

    [FinanceLedgerPostgresFact]
    public Task A_reset_removes_batches_and_production_rates_of_one_company() => Run(async () =>
    {
        var id = await Company("pharmaceutical", Books.Dollar); var other = await Company("pharmaceutical", Books.Dollar);
        foreach (var company in new[] { id, other }) Good(await Practice(p => p.LoadSample(company, new() { OtherCurrencyId = Books.Cedi }, Books.Maker)));
        await PostAll();
        Good(await Practice(p => p.Reset(id, Books.Maker)));
        Assert.Empty(await Batches(id)); Assert.Empty(Good(await Rates(r => r.List(id, null, 1, 20, Books.Maker))).Data);
        Assert.Equal(2, (await Batches(other)).Count);
        Good(await Practice(p => p.LoadSample(id, new() { OtherCurrencyId = Books.Cedi }, Books.Maker))); await PostAll();
        Assert.Equal((await Batches(other)).Select(item => (item.Number, item.Quantity, item.Value)), (await Batches(id)).Select(item => (item.Number, item.Quantity, item.Value)));
    });

    /// <summary>A company that was in use before this part: its stock has no batches, and it still counts.</summary>
    [FinanceLedgerPostgresFact]
    public async Task Stock_from_before_the_migration_shows_without_a_batch()
    {
        var other = new FinanceLedgerDatabase(); await other.InitializeAsync();
        try
        {
            Books = new(other.Options); await Books.Start();
            var id = await Company("trading", Books.Dollar);
            await Say(Received(id, "OLD", 40, date: Day(1, 6)));
            await using var db = other.Open();
            var migrator = db.GetService<IMigrator>(); var all = db.Database.GetMigrations().ToList();
            var (before, target) = (all.Single(name => name.EndsWith("_AddFinanceOpenItems")), all.Single(name => name.EndsWith("_AddFinanceTaxBankAndOperations")));
            await db.Database.ExecuteSqlRawAsync(migrator.GenerateScript(target, before)); await db.Database.ExecuteSqlRawAsync(migrator.GenerateScript(before, target));
            Assert.Equal((40m, 40m, true), (Good(await Stock(s => s.Value(id, End, Books.Maker))).Total.WithoutBatch, Good(await Stock(s => s.Value(id, End, Books.Maker))).Total.Ledger, Good(await Stock(s => s.Value(id, End, Books.Maker))).Agrees));
            await Say(Arrive(id, "A", Day(1, 7), 10, 100)); await Agrees(id, Day(1, 5), Day(1, 6), Day(1, 7));
        }
        finally { await other.DisposeAsync(); }
    }
}
