using System.Reflection;
using API.Controllers;
using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using SHARED;
using Xunit;
using static APP.Tests.FinanceLedger.FinanceLedgerFixture;
using Place = DOMAIN.Entities.FinanceLedger.FinanceAccountRole;

namespace APP.Tests.FinanceLedger;

public abstract class FinanceTraceRules : FinanceStockRules
{
    private protected async Task<T> Trace<T>(Func<FinanceTrace, Task<T>> work) { await using var db = Books.Open(); return await work(new(db, new(db))); }
    private protected async Task<T> Profit<T>(Func<FinanceBatchProfit, Task<T>> work) { await using var db = Books.Open(); return await work(new(db)); }
    private protected async Task<FinanceTraceDto> Follow(Guid id, Guid start) => Good(await Trace(t => t.Of(id, start, Books.Maker)));
    private protected async Task<FinanceRecallDto> Recall(Guid id, string batch, DateOnly? asOf = null) { var lot = await LotId(id, batch); return Good(await Trace(t => t.Recall(id, lot, asOf ?? End, Books.Maker))); }
    private protected async Task<List<FinanceProfitRowDto>> Rows(Guid id, DateOnly from, DateOnly to, FinanceProfitBy by = FinanceProfitBy.Batch, string search = null)
    {
        var rows = new List<FinanceProfitRowDto>();
        for (var page = 1; ; page++) { var part = Good(await Profit(p => p.Rows(id, from, to, by, search, page, 7, Books.Maker))); rows.AddRange(part.Data); if (page >= part.PageCount) return rows; }
    }
    private protected async Task<Guid> LotId(Guid id, string key) { await using var db = Books.Open(); return await db.FinanceLots.Where(lot => lot.CompanyId == id && lot.Key == key).Select(lot => lot.Id).SingleAsync(); }
    private protected static decimal At(FinanceRecallDto recall, Place place) => recall.Batches.SelectMany(batch => batch.Places).Where(item => item.Place == place).Sum(item => item.Value);
    private protected async Task<Guid> Sample(string industry, Guid ledger, Guid other)
    {
        var id = await Company(industry, ledger);
        Good(await Practice(p => p.LoadSample(id, new() { OtherCurrencyId = other }, Books.Maker)));
        await PostAll();
        return id;
    }

    /// <summary>
    /// The test that decides this part. Every figure is added up from the plain entry lines, open items and batch costs, which this
    /// part does not use, and must be the same: profit for any days, recall of every batch, and the trace of every invoice and batch.
    /// </summary>
    private protected async Task Ties(Guid id, DateOnly day)
    {
        await using var db = Books.Open();
        var first = Day(1, 1);
        async Task<decimal> Ledger(Place role, DateOnly from, DateOnly to) => await db.FinanceEntryLines.Where(line => line.Entry.CompanyId == id && line.Entry.Status == FinanceEntryStatus.Posted && line.Account.Role == role
            && line.Entry.Date >= from && line.Entry.Date <= to).SumAsync(line => line.Debit - line.Credit);
        foreach (var (from, to) in new[] { (first, day), (day, day), (new DateOnly(day.Year, day.Month, 1), day), (first, End) })
        {
            var profit = Good(await Profit(p => p.Total(id, from, to, Books.Maker)));
            Assert.True(profit.Agrees, $"{from} {to}");
            foreach (var check in profit.Checks) Assert.Equal((from, check.Role, (check.Role == Place.Revenue ? -1 : 1) * await Ledger(check.Role, from, to)), (from, check.Role, check.Ledger));
            var batches = await Rows(id, from, to); var products = await Rows(id, from, to, FinanceProfitBy.Product);
            foreach (var rows in new[] { batches, products })
                Assert.Equal((profit.Total.Sales, profit.Total.Cost, profit.Total.CostInBooks, profit.Total.Profit, profit.Total.Lost), (rows.Sum(row => row.Sales), rows.Sum(row => row.Cost), rows.Sum(row => row.CostInBooks), rows.Sum(row => row.Profit), rows.Sum(row => row.Lost)));
            Assert.Equal(profit.Total.Sales - profit.Total.Cost, profit.Total.Profit);
            Assert.Equal(profit.Total.Sales, profit.Checks.Where(check => check.Role == Place.Revenue).Sum(check => check.Batches));
        }
        var lots = await db.FinanceLots.Where(lot => lot.CompanyId == id).ToListAsync();
        var own = new Dictionary<Place, (decimal Value, decimal Cost)>();
        var invoices = new Dictionary<Guid, FinanceTraceSaleDto>();
        decimal sold = 0;
        foreach (var lot in lots)
        {
            var recall = Good(await Trace(t => t.Recall(id, lot.Id, day, Books.Maker)));
            Assert.Equal((At(recall, Place.QuarantineStock) + At(recall, Place.RawStock) + At(recall, Place.FinishedStock), At(recall, Place.WorkInProgress)), (recall.InStock, recall.InProduction));
            Assert.Equal((recall.Sold, recall.Owed), (recall.Customers.Sum(item => item.Sales), recall.Customers.Sum(item => item.Owed)));
            Assert.Equal(recall.Customers.SelectMany(item => item.Invoices).Count(), recall.Customers.SelectMany(item => item.Invoices).DistinctBy(item => item.Entry.Id).Count());
            foreach (var place in recall.Batches.Single(batch => batch.Id == lot.Id).Places) own[place.Place] = (own.GetValueOrDefault(place.Place).Value + place.Value, own.GetValueOrDefault(place.Place).Cost + place.ActualCost);
            // Each batch on an invoice is counted once: in the recall of that very batch.
            foreach (var sale in recall.Customers.SelectMany(item => item.Invoices)) { invoices[sale.Entry.Id] = sale; sold += sale.Goods.Where(item => item.BatchId == lot.Id).Sum(item => item.Sales); }
            // What a recall says was sold cost the same as the batches it reaches.
            Assert.Equal(recall.Batches.Sum(batch => batch.Places.Where(item => item.Place == Place.CostOfSales && item.Quantity != 0).Sum(item => item.ActualCost)), recall.Customers.SelectMany(item => item.Invoices).Sum(sale => sale.Cost));

            var trace = await Follow(id, lot.Id);
            var cost = Good(await Stock(s => s.Batch(id, lot.Id, Books.Maker)));
            var batch = trace.Batches.Concat(trace.Materials).Single(item => item.Id == lot.Id);
            Assert.Equal((cost.Quantity, cost.Cost, cost.InProgress, cost.Produced), (batch.Quantity, batch.Cost, batch.InProgress, trace.Batches.Any(item => item.Id == lot.Id)));
            Assert.Equal(cost.UsedIn.Where(item => item.Quantity != 0).Select(item => (item.Number, item.Quantity, item.Cost)), batch.UsedIn.Select(item => (item.Number, item.Quantity, item.Cost)));
            if (cost.Produced) Assert.Equal(cost.MadeFrom.Where(item => item.Quantity != 0).Select(item => item.Id).Order(), trace.Materials.Where(item => item.UsedIn.Any(use => use.Id == lot.Id)).Select(item => item.Id).Order());
            else Assert.Equal(cost.Parts.Where(part => part.Part is FinanceCostPart.Goods or FinanceCostPart.PurchaseCost or FinanceCostPart.LateCost).Sum(part => part.Cost), trace.Bills.Where(bill => bill.Source != FinanceEventType.SupplierInvoiced).Sum(bill => bill.ForTheseGoods));
        }
        var stock = Good(await Stock(s => s.Value(id, day, Books.Maker)));
        foreach (var place in stock.Places) Assert.Equal((place.Place, place.Ledger - place.WithoutBatch, place.ActualCost), (place.Place, own.GetValueOrDefault(place.Place!.Value).Value, own.GetValueOrDefault(place.Place.Value).Cost));
        var whole = Good(await Profit(p => p.Total(id, first, day, Books.Maker)));
        Assert.Equal((whole.Total.Sales, whole.Total.Cost, whole.Total.CostInBooks, whole.Total.Lost), (sold, own.GetValueOrDefault(Place.CostOfSales).Cost, own.GetValueOrDefault(Place.CostOfSales).Value, own.GetValueOrDefault(Place.QualityLoss).Cost));

        await using var open = Books.Open();
        var items = Good(await new FinanceOpenItems(open, Facts(open)).Items(id, FinanceItemArea.Customers, day, null, false, true, 1, 100, Books.Maker));
        Assert.True(items.PageCount <= 1);
        foreach (var (entry, sale) in invoices)
        {
            var item = items.Data.Single(other => other.EntryId == entry);
            Assert.Equal((item.Document, item.Party, item.Amount, item.Open, item.DueDate), (sale.Document, sale.Party, sale.Amount, sale.Owed, sale.DueDate));
            Assert.Equal(sale.Amount - sale.Owed, sale.Settled.Sum(paid => paid.Amount));
            var trace = await Follow(id, entry);
            if (day == End) Assert.Equal((sale.Amount, sale.Owed), (trace.Sales.Single().Amount, trace.Sales.Single().Owed));
            Assert.Equal((FinanceTraceKind.Sale, trace.Sales.Single().Amount), (trace.Kind, trace.Sales.Single().Sales));
            Assert.Contains(trace.Entries, item2 => item2.Entry.Id == entry);
        }
    }

    /// <summary>Scenes 7, 8 and 9 of the demonstration, from the sample story.</summary>
    protected async Task The_sample_story_is_traced_recalled_and_earns_what_the_plan_says()
    {
        var id = await Sample("pharmaceutical", Books.Dollar, Books.Cedi);
        foreach (var day in new[] { Day(1, 5), Day(1, 22), Day(1, 27), Day(2, 5), Day(2, 12), End }) await Ties(id, day);

        var start = Assert.Single(Good(await Trace(t => t.Starts(id, FinanceTraceKind.Sale, "pharmacy", 1, 20, Books.Maker))).Data);
        Assert.Equal(("SAMPLE-11", "Example Pharmacy Group", 9_000m), (start.Number, start.Name, start.Amount));
        var trace = await Follow(id, start.Id);
        var sale = trace.Sales.Single();
        Assert.Equal((9_000m, 9_000m, 4_260m, 4_000m, false), (sale.Amount, sale.Sales, sale.Cost, sale.Owed, sale.Shared));
        Assert.Equal((Day(2, 20), 5_000m), (sale.Settled.Single().Date, sale.Settled.Single().Amount));
        Assert.Equal(("TB-2601", 9_000m, 6_390m), (trace.Batches.Single().Number, trace.Batches.Single().Quantity, trace.Batches.Single().Cost));
        var material = trace.Materials.Single();
        Assert.Equal(("RM-2601-A", 900m, 10_080m, 450m, 5_040m), (material.Number, material.Quantity, material.Cost, material.UsedIn.Single().Quantity, material.UsedIn.Single().Cost));
        Assert.Equal([("SAMPLE-02", "Example Chemicals Ltd", 10_000m, 9_000m, (decimal?)null), ("SAMPLE-03", "Example Chemicals Ltd", 10_000m, 9_000m, 0m), ("SAMPLE-05", "Example Clearing Agency", 900m, 900m, 0m), ("SAMPLE-13", "Example Clearing Agency", 180m, 180m, 180m)],
            trace.Bills.Select(bill => (bill.Document, bill.Party, bill.Amount, bill.ForTheseGoods!.Value, bill.Owed)));
        Assert.Equal([9_000m, 1_000m], trace.Bills[1].Settled.Select(item => item.Amount));
        Assert.Equal(["SAMPLE-02", "SAMPLE-03", "SAMPLE-04", "SAMPLE-05", "SAMPLE-08", "SAMPLE-09", "SAMPLE-10", "SAMPLE-11", "SAMPLE-13", "SAMPLE-14", "SAMPLE-15", "SAMPLE-16", "SAMPLE-17"], trace.Entries.Select(entry => entry.Reference));

        // The same chain from the batch, from the material, and from the supplier's bill.
        foreach (var from in new[] { await LotId(id, "sample:TB-1"), await LotId(id, "sample:RM-A"), await Entry(id, "SAMPLE-03"), await Entry(id, "SAMPLE-02") })
        {
            var other = await Follow(id, from);
            Assert.Equal((start.Id, "TB-2601"), (other.Sales.Single().Entry.Id, other.Batches.Single().Number)); Assert.Contains(other.Bills, bill => bill.Document == "SAMPLE-03");
        }
        var refused = await Follow(id, await LotId(id, "sample:RM-B"));
        Assert.Empty(refused.Sales); Assert.Empty(refused.Batches); Assert.Equal(1_000m, refused.Bills.Single(bill => bill.Document == "SAMPLE-03").ForTheseGoods);

        // On the day of the delivery nothing was paid, and freight had not arrived.
        var first = await Recall(id, "sample:TB-1", Day(1, 27));
        Assert.Equal((1_750m, 0m, 9_000m, 9_000m), (first.InStock, first.InProduction, first.Sold, first.Owed));
        var recall = await Recall(id, "sample:TB-1");
        Assert.Equal((1_775m, 0m, 9_000m, 4_000m), (recall.InStock, recall.InProduction, recall.Sold, recall.Owed));
        Assert.Equal((6_000m, "pack", 4_260m), (recall.Customers.Single().Invoices.Single().Goods.Single().Quantity, recall.Customers.Single().Invoices.Single().Goods.Single().Unit, recall.Customers.Single().Invoices.Single().Cost));
        // The material reaches what is left of it as well: 5,040 and 1,775.
        Assert.Equal((6_815m, 9_000m, 2), ((await Recall(id, "sample:RM-A")).InStock, (await Recall(id, "sample:RM-A")).Sold, (await Recall(id, "sample:RM-A")).Batches.Count));
        Assert.Equal(6_300m, (await Recall(id, "sample:RM-A", Day(1, 22))).InProduction);

        var profit = Good(await Profit(p => p.Total(id, Day(1, 1), End, Books.Maker)));
        Assert.Equal((9_000m, 4_260m, 4_740m, 52.7m, 355m), (profit.Total.Sales, profit.Total.Cost, profit.Total.Profit, profit.Total.Margin, profit.Total.Lost));
        Assert.Equal((50m, 50m), (profit.Checks.Single(check => check.Role == Place.UnabsorbedOverhead).WithoutBatch, profit.Checks.Single(check => check.Role == Place.UnabsorbedOverhead).Ledger));
        Assert.Equal((4_800m, 350m), (Good(await Profit(p => p.Total(id, Day(1, 1), Day(1, 31), Books.Maker))).Total.Profit, Good(await Profit(p => p.Total(id, Day(1, 1), Day(1, 31), Books.Maker))).Total.Lost));
        // February has no sales, only the freight for what was already sold.
        var later = Good(await Profit(p => p.Total(id, Day(2, 1), Day(2, 28), Books.Maker))).Total;
        Assert.Equal((0m, 60m, -60m, (decimal?)null), (later.Sales, later.Cost, later.Profit, later.Margin));
        Assert.Empty(await Rows(id, Day(1, 1), End, search: "nothing")); Assert.Single(await Rows(id, Day(1, 1), End, FinanceProfitBy.Product, "tablets")); Assert.Empty(await Rows(id, Day(1, 1), End, FinanceProfitBy.Product, "TB-26"));
    }

    protected async Task A_trading_company_traces_goods_it_only_bought()
    {
        var id = await Sample("trading", Books.Cedi, Books.Dollar);
        await Ties(id, End);
        var trace = await Follow(id, await Entry(id, "SAMPLE-04"));
        Assert.Equal((12_000m, 7_200m, 0m), (trace.Sales.Single().Sales, trace.Sales.Single().Cost, trace.Sales.Single().Owed));
        Assert.Empty(trace.Batches); Assert.Equal("LOT-01", trace.Materials.Single().Number);
        var bill = trace.Bills.Single(item => item.Source == FinanceEventType.SupplierInvoiced);
        Assert.Equal((12_000m, 12_000m, 0m), (bill.Amount, bill.ForTheseGoods, bill.Owed));
        Assert.Equal((4_800m, 12_000m), ((await Recall(id, "sample:LOT-1")).InStock, (await Recall(id, "sample:LOT-1")).Sold));
    }

    protected async Task An_invoice_with_several_batches_gives_each_its_part()
    {
        var id = await Company("pharmaceutical", Books.Dollar);
        await Say(Arrive(id, "M", Day(1, 5), 300, 300), Accept(id, "M", Day(1, 6), 300), Charge(id, "C-1", "B-1", Day(1, 7), Lot("M", 100)), Finish(id, "B-1", Day(1, 8), 30), Charge(id, "C-2", "B-2", Day(1, 7), Lot("M", 150)), Finish(id, "B-2", Day(1, 8), 30));
        // One item: by quantity, to the last cent. The page says that ORYX shared it.
        await Say(Goods(id, FinanceEventType.GoodsDelivered, "S-1", Day(1, 10), new() { Lots = [Made("B-1", 10), Made("B-2", 5)] }, 100));
        var shared = (await Follow(id, await Entry(id, "S-1"))).Sales.Single();
        Assert.True(shared.Shared); Assert.Equal([("B-1", 66.67m), ("B-2", 33.33m)], shared.Goods.Select(item => (item.Batch, item.Sales)));
        // The invoice says what each was sold for.
        var said = Goods(id, FinanceEventType.GoodsDelivered, "S-2", Day(1, 11), new() { Lots = [Made("B-1", 10), Made("B-2", 5)] }, 100);
        (said.Stock.Lots[0].Amount, said.Stock.Lots[1].Amount) = (40, 60);
        said.PartyKey = "party:Other"; said.PartyName = "Other";
        await Say(said);
        var exact = (await Follow(id, await Entry(id, "S-2"))).Sales.Single();
        Assert.False(exact.Shared); Assert.Equal([40m, 60m], exact.Goods.Select(item => item.Sales));
        // A recall of one batch counts its part of the sales, and says what is owed on the whole invoices.
        var recall = await Recall(id, "B-1");
        Assert.Equal((106.67m, 200m), (recall.Sold, recall.Owed)); Assert.Equal([("Someone", 66.67m), ("Other", 40m)], recall.Customers.Select(item => (item.Name, item.Sales)));
        Assert.Equal((200m, 2), ((await Recall(id, "M")).Sold, (await Recall(id, "M")).Customers.Count));
        // Freight after the sale reaches both invoices by quantity: 110 for 30 packs, so 36.67 for the 10 on each.
        await Say(Late(id, "L-1", Day(2, 1), 30, "M"));
        Assert.Equal([36.67m, 36.67m], new[] { (await Follow(id, await Entry(id, "S-1"))).Sales.Single(), (await Follow(id, await Entry(id, "S-2"))).Sales.Single() }.Select(item => item.Goods[0].Cost));
        await Ties(id, Day(1, 10)); await Ties(id, End);

        // A reversed sale is no sale, from the day it was reversed.
        var gone = await Entry(id, "S-1");
        Refused(await Undo(id, "S-1", Day(2, 2)), "FinanceLedger.StockMoved");
        Good(await Undo(id, "L-1", Day(2, 2))); Good(await Undo(id, "S-2", Day(2, 2))); Good(await Undo(id, "S-1", Day(2, 2)));
        Assert.Equal((106.67m, 0m), ((await Recall(id, "B-1", Day(2, 1))).Sold, (await Recall(id, "B-1", Day(2, 2))).Sold));
        var nothing = await Follow(id, gone);
        Assert.Equal((FinanceTraceKind.Sale, 0), (nothing.Kind, nothing.Sales.Count)); Assert.Equal(2, nothing.Entries.Count(item => item.Description == "S-1" || item.Description == "Mistake" && item.Total == nothing.Entries.Single(other => other.Reference == "S-1").Total));
        await Ties(id, End);
    }

    protected async Task Bills_that_cover_more_and_entries_by_hand_are_said_so()
    {
        var id = await Company("trading", Books.Dollar);
        await Say(Arrive(id, "A", Day(1, 5), 10, 100), Arrive(id, "B", Day(1, 5), 10, 300));
        FinanceEvent Bill(string key, decimal value, params FinanceEventLot[] lots) { var bill = Goods(id, FinanceEventType.SupplierInvoiced, key, Day(1, 6), new() { Lots = [.. lots] }, value); return bill; }
        await Say(Bill("B-both", 400, Lot("A", 10), Lot("B", 10)), Bill("B-shares", 40, Lot("A", 10, 1), Lot("B", 10, 3)), Bill("B-early", 5, Lot("Not here yet", 1)));
        var trace = await Follow(id, await LotId(id, "A"));
        Assert.Equal([(100m, (decimal?)100m), (400m, null), (40m, 10m)], trace.Bills.Select(bill => (bill.Amount, bill.ForTheseGoods)));
        // A bill moves no goods, so the stock is still what was received.
        Assert.Equal(400m, Good(await Stock(s => s.Value(id, End, Books.Maker))).Total.Value);
        Assert.Equal(400m, (await Follow(id, await Entry(id, "B-both"))).Bills.Single(bill => bill.Document == "B-both").ForTheseGoods);
        Refused(await Trace(async t => await t.Of(id, await Entry(id, "B-early"), Books.Maker)), "FinanceLedger.Trace");
        Good(await Undo(id, "B-shares", Day(1, 9)));
        Assert.DoesNotContain((await Follow(id, await LotId(id, "A"))).Bills, bill => bill.Document == "B-shares");

        // A sale by hand is on the ledger but on no batch, and the proof shows it apart.
        await Say(Sell(id, "S-1", Day(1, 10), Lot("A", 4)));
        var accounts = Good(await Books.Setup(s => s.Accounts(id, Books.Maker)));
        Guid Used(Place role) => accounts.Single(item => item.Role == role).Id;
        await Books.Post(id, Day(1, 11), new CreateFinanceEntryLineRequest { AccountId = Used(Place.Bank), Side = FinanceSide.Debit, Amount = 7, CurrencyId = Books.Dollar }, new CreateFinanceEntryLineRequest { AccountId = Used(Place.Revenue), Side = FinanceSide.Credit, Amount = 7, CurrencyId = Books.Dollar });
        var revenue = Good(await Profit(p => p.Total(id, Day(1, 1), End, Books.Maker))).Checks.Single(check => check.Role == Place.Revenue);
        Assert.Equal((100m, 7m, 107m), (revenue.Batches, revenue.WithoutBatch, revenue.Ledger));
        Refused(await Profit(p => p.Total(id, End, Day(1, 1), Books.Maker)), "FinanceLedger.Dates");
        // The use moves to another account. What was posted before still counts.
        var sales = accounts.Single(item => item.Role == Place.Revenue);
        Good(await Books.Setup(s => s.SetAccountRole(id, sales.Id, new() { Version = sales.Version, Role = null }, Books.Maker)));
        var next = Good(await Books.Setup(s => s.CreateAccount(id, new() { Number = "4999", Name = "New sales", Type = FinanceAccountType.Income, Group = FinanceStatementGroup.Revenue }, Books.Maker)));
        Good(await Books.Setup(s => s.SetAccountRole(id, next, new() { Version = 0, Role = Place.Revenue }, Books.Maker)));
        await Say(Sell(id, "S-2", Day(1, 12), Lot("A", 1)));
        var both = Good(await Profit(p => p.Total(id, Day(1, 1), End, Books.Maker)));
        Assert.True(both.Agrees); Assert.Equal((200m, 207m), (both.Total.Sales, both.Checks.Single(check => check.Role == Place.Revenue).Ledger));
    }

    protected async Task Only_a_member_of_the_company_sees_its_goods()
    {
        var id = await Company("trading", Books.Dollar); var second = await Company("trading", Books.Dollar);
        await Say(Arrive(id, "A", Day(1, 5), 10, 100), Sell(id, "S-1", Day(1, 6), Lot("A", 1)), Goods(second, FinanceEventType.GoodsReceived, "R-A", Day(1, 5), new() { Lots = [Lot("A", 1)] }, 1));
        var (lot, sale, outsider) = (await LotId(id, "A"), await Entry(id, "S-1"), await Books.Person(Keys));
        Refused(await Trace(t => t.Starts(id, FinanceTraceKind.Sale, null, 1, 20, outsider)), "FinanceLedger.Company"); Refused(await Trace(t => t.Of(id, lot, outsider)), "FinanceLedger.Company");
        Refused(await Trace(t => t.Recall(id, lot, End, outsider)), "FinanceLedger.Company"); Refused(await Profit(p => p.Total(id, Day(1, 1), End, outsider)), "FinanceLedger.Company");
        Refused(await Profit(p => p.Rows(id, Day(1, 1), End, FinanceProfitBy.Batch, null, 1, 20, outsider)), "FinanceLedger.Company");
        foreach (var start in new[] { lot, sale, Guid.NewGuid() }) Refused(await Trace(t => t.Of(second, start, Books.Maker)), "FinanceLedger.Trace");
        Refused(await Trace(t => t.Recall(second, lot, End, Books.Maker)), "FinanceLedger.Batch");
        Refused(await Trace(t => t.Starts(id, FinanceTraceKind.Document, null, 1, 20, Books.Maker)), "FinanceLedger.Trace");
        Assert.Empty((await Follow(second, await LotId(second, "A"))).Sales); Assert.Empty(Good(await Trace(t => t.Starts(second, FinanceTraceKind.Sale, null, 1, 20, Books.Maker))).Data);
        Assert.Equal(["A"], Good(await Trace(t => t.Starts(id, FinanceTraceKind.Batch, "a", 1, 20, Books.Maker))).Data.Select(item => item.Number));
    }

    protected async Task Random_work_ties_to_the_ledger(int seed)
    {
        var id = await Random_work_equals_the_ledger_and_a_cost_worked_out_another_way(seed);
        await Ties(id, Day(2, 10)); await Ties(id, End);
    }
}

public class FinanceTraceTests : FinanceTraceRules, IAsyncLifetime
{
    private readonly DbContextOptions<ApplicationDbContext> options = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
    public Task InitializeAsync() { Books = new(options); return Books.Start(); }
    public Task DisposeAsync() => Task.CompletedTask;

    [Fact] public Task Sample_story() => The_sample_story_is_traced_recalled_and_earns_what_the_plan_says();
    [Fact] public Task Trading() => A_trading_company_traces_goods_it_only_bought();
    [Fact] public Task Several_batches() => An_invoice_with_several_batches_gives_each_its_part();
    [Fact] public Task Bills_and_hand() => Bills_that_cover_more_and_entries_by_hand_are_said_so();
    [Fact] public Task Membership() => Only_a_member_of_the_company_sees_its_goods();
    [Theory, InlineData(11), InlineData(12), InlineData(13), InlineData(14)] public Task Any_work(int seed) => Random_work_ties_to_the_ledger(seed);

    /// <summary>One key for each task, registered once, so an account without it is refused by the server.</summary>
    [Theory]
    [InlineData(nameof(FinanceTraceController.GetFinanceTraceStarts), PermissionKeys.CanViewFinanceTrace)]
    [InlineData(nameof(FinanceTraceController.GetFinanceTrace), PermissionKeys.CanViewFinanceTrace)]
    [InlineData(nameof(FinanceTraceController.GetFinanceRecallBatches), PermissionKeys.CanViewFinanceRecallValue)]
    [InlineData(nameof(FinanceTraceController.GetFinanceRecallValue), PermissionKeys.CanViewFinanceRecallValue)]
    [InlineData(nameof(FinanceTraceController.GetFinanceBatchProfit), PermissionKeys.CanViewFinanceBatchProfit)]
    [InlineData(nameof(FinanceTraceController.GetFinanceBatchProfitRows), PermissionKeys.CanViewFinanceBatchProfit)]
    public void Each_task_needs_its_own_key(string action, string key)
    {
        var method = typeof(FinanceTraceController).GetMethod(action)!;
        Assert.Equal(key, method.GetCustomAttribute<AuthorizeAttribute>()!.Policy); Assert.Null(method.GetCustomAttribute<AllowAnonymousAttribute>());
        Assert.Single(PermissionUtils.GeneratePermissions().Where(item => item.Key == key));
    }

    [Fact]
    public void Different_items_on_one_invoice_share_it_by_cost()
    {
        static FinanceBatchProfit.Goods One(string number, string item, decimal quantity, decimal cost) => new(new() { Id = Guid.NewGuid(), Number = number, Key = number, ItemKey = item }, quantity, cost);
        Assert.Equal([75m, 25m], FinanceBatchProfit.Share(100, [One("B", "syrup", 90, 1), One("A", "tablets", 1, 3)], null, 2, out var shared).Select(item => item.Sales)); Assert.True(shared);
        Assert.Equal([50m, 50m], FinanceBatchProfit.Share(100, [One("B", "syrup", 90, 0), One("A", "tablets", 1, 0)], null, 2, out _).Select(item => item.Sales));
        Assert.Equal([-100m], FinanceBatchProfit.Share(-100, [One("A", "tablets", -1, -3)], null, 2, out shared).Select(item => item.Sales)); Assert.False(shared);
    }
}

/// <summary>The same rules on real PostgreSQL.</summary>
public class FinanceTracePostgresTests(FinanceLedgerDatabase database) : FinanceTraceRules, IClassFixture<FinanceLedgerDatabase>
{
    private async Task Run(Func<Task> rule) { Books = new(database.Options); await Books.Start(); await rule(); }

    [FinanceLedgerPostgresFact] public Task Sample_story() => Run(The_sample_story_is_traced_recalled_and_earns_what_the_plan_says);
    [FinanceLedgerPostgresFact] public Task Trading() => Run(A_trading_company_traces_goods_it_only_bought);
    [FinanceLedgerPostgresFact] public Task Several_batches() => Run(An_invoice_with_several_batches_gives_each_its_part);
    [FinanceLedgerPostgresFact] public Task Bills_and_hand() => Run(Bills_that_cover_more_and_entries_by_hand_are_said_so);
    [FinanceLedgerPostgresFact] public Task Membership() => Run(Only_a_member_of_the_company_sees_its_goods);
    [FinanceLedgerPostgresFact] public Task Any_work_by_average() => Run(() => Random_work_ties_to_the_ledger(20_260_110));
    [FinanceLedgerPostgresFact] public Task Any_work_by_batch() => Run(() => Random_work_ties_to_the_ledger(20_260_111));
}
