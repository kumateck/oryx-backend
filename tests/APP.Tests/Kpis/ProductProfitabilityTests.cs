using System.Reflection;
using API.Controllers;
using APP.Services.FinanceLedger;
using APP.Services.Kpis;
using APP.Tests.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using DOMAIN.Entities.Reports.Kpis;
using DOMAIN.Entities.Reports.Profitability;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SHARED;
using Xunit;
using static APP.Tests.FinanceLedger.FinanceLedgerFixture;

namespace APP.Tests.Kpis;

public abstract class ProductProfitabilityRules : FinanceStockRules
{
    private static readonly KpiQuery February = new() { Year = 2026, Month = 2, Months = 1 };

    private protected async Task<Result<ProductProfitabilityDto>> Ask(Guid company, KpiQuery query = null, Guid? person = null)
    {
        await using var db = Books.Open();
        return await new ProductProfitability(db, new(db), Options.Create(new FinanceLedgerOptions { Enabled = true })).Get(company, query ?? February, person ?? Books.Maker);
    }

    private FinanceEvent Deliver(Guid id, string name, DateOnly date, string customer, decimal sales, params FinanceEventLot[] lots)
    {
        var fact = Goods(id, FinanceEventType.GoodsDelivered, name, date, new() { Lots = [.. lots] }, sales);
        (fact.PartyKey, fact.PartyName) = ("party:" + customer, customer);
        return fact;
    }

    private static FinanceEventLot Syrup(string key, decimal quantity) => Lot(key, quantity, item: "syrup", unit: "bottle");
    private static FinanceEventLot Drops(string key, decimal quantity) => Lot(key, quantity, item: "drops", unit: "bottle");

    private static void Adds(ProductProfitabilityDto report)
    {
        foreach (var row in report.Products.Cast<ProductProfitFiguresDto>().Append(report.Total))
        {
            Assert.Equal(row.Sales - row.Cost, row.Profit);
            Assert.Equal(row.Profit - row.PreviousProfit, row.Change.Volume + row.Change.Price + row.Change.Cost + row.Change.NewlySold + row.Change.NoLongerSold);
            Assert.Equal(row.Cost, row.MadeOf.Materials + row.MadeOf.Labour + row.MadeOf.Overhead + row.MadeOf.LateCosts + row.MadeOf.NotKnown);
        }
        foreach (var row in report.Products) Assert.Equal((row.Sales, row.Cost, row.Quantity), (row.Customers.Sum(item => item.Sales), row.Customers.Sum(item => item.Cost) + row.CostOutsideDeliveries, row.Customers.Sum(item => item.Quantity)));
        Assert.Equal((report.Total.Sales, report.Total.Cost, report.Total.PreviousProfit, report.Total.Lost), (report.Products.Sum(item => item.Sales), report.Products.Sum(item => item.Cost), report.Products.Sum(item => item.PreviousProfit), report.Products.Sum(item => item.Lost)));
        Assert.All(report.Checks, item => Assert.Equal(item.Ledger, item.Batches + item.WithoutBatch));
    }

    /// <summary>
    /// Tablets cost 2 a pack in January and 3 in February. January: 10 packs for 50. February: 20 packs for 120, so 6 instead of 5 a pack.
    /// Profit goes from 30 to 60: ten more packs at 3 bring 30, one more a pack on 20 brings 20, one more cost takes 20.
    /// </summary>
    protected async Task The_change_in_profit_is_the_one_worked_out_by_hand()
    {
        var id = await Company("pharmaceutical", Books.Dollar);
        await Say(Arrive(id, "M", Day(1, 5), 1000, 1000), Accept(id, "M", Day(1, 6), 1000),
            Charge(id, "C-1", "B-1", Day(1, 7), Lot("M", 20)), Finish(id, "B-1", Day(1, 8), 10), Deliver(id, "S-1", Day(1, 20), "Alpha", 50, Made("B-1", 10)),
            Charge(id, "C-2", "B-2", Day(2, 2), Lot("M", 90)), Finish(id, "B-2", Day(2, 3), 30), Deliver(id, "S-2", Day(2, 10), "Alpha", 60, Made("B-2", 12)), Deliver(id, "S-3", Day(2, 11), "Beta", 60, Made("B-2", 8)));
        var report = Good(await Ask(id));
        Adds(report);
        var tablets = Assert.Single(report.Products);
        Assert.Equal((120m, 60m, 60m, 50m, 20m, 10m), (tablets.Sales, tablets.Cost, tablets.Profit, tablets.Margin, tablets.Quantity, tablets.PreviousQuantity));
        Assert.Equal((50m, 20m, 30m, 60m), (tablets.PreviousSales, tablets.PreviousCost, tablets.PreviousProfit, tablets.PreviousMargin));
        Assert.Equal((30m, 20m, -20m, 0m, 0m), (tablets.Change.Volume, tablets.Change.Price, tablets.Change.Cost, tablets.Change.NewlySold, tablets.Change.NoLongerSold));
        Assert.Equal((6m, 3m, 3m, 100m), (tablets.UnitPrice, tablets.UnitCost, tablets.UnitProfit, tablets.ShareOfSales));
        Assert.Equal(60m, tablets.MadeOf.Materials);
        Assert.Equal([("Alpha", 12m, 60m, 36m, 24m, 40m), ("Beta", 8m, 60m, 24m, 36m, 60m)], tablets.Customers.Select(item => (item.Name, item.Quantity, item.Sales, item.Cost, item.Profit, item.Margin!.Value)));
        Assert.Contains(report.Warnings, item => item.Contains("not closed yet")); Assert.DoesNotContain(report.Warnings, item => item.Contains("name no product"));
    }

    protected async Task New_stopped_and_losing_products_late_bills_and_reversals_are_told_apart()
    {
        var id = await Company("pharmaceutical", Books.Dollar);
        await Say(Arrive(id, "M", Day(1, 5), 1000, 1000), Accept(id, "M", Day(1, 6), 1000));
        foreach (var (batch, charge) in new[] { (Syrup("SY", 0), "C-SY"), (Drops("DR", 0), "C-DR"), (Made("TB"), "C-TB") })
            await Say(Goods(id, FinanceEventType.BatchCharged, charge, Day(1, 7), new() { Batch = batch, Lots = [Lot("M", 100)] }), Goods(id, FinanceEventType.BatchCompleted, "F-" + charge, Day(1, 8), new() { Batch = new() { Key = batch.Key, Number = batch.Number, ItemKey = batch.ItemKey, ItemName = batch.ItemName, Unit = batch.Unit, Quantity = 10 } }));
        await Say(Deliver(id, "S-1", Day(1, 20), "Alpha", 150, Syrup("SY", 5)), Deliver(id, "S-2", Day(2, 10), "Alpha", 40, Drops("DR", 5)), Deliver(id, "S-3", Day(2, 11), "Beta", 80, Made("TB", 5)), Deliver(id, "S-4", Day(2, 12), "Gamma", 500, Made("TB", 5)));
        Good(await Undo(id, "S-4", Day(2, 13)));
        await Say(Late(id, "L-1", Day(2, 20), 100, "M"));

        var report = Good(await Ask(id));
        Adds(report);
        ProductProfitDto Row(string name) => report.Products.Single(item => item.Name == name);
        // Syrup was sold only in January. Of the bill in February, 100 for 1,000 kg, five of its bottles carry 5.
        Assert.Equal((0m, 0m, 5m, -5m, 100m, (decimal?)null, (decimal?)null), (Row("syrup").Quantity, Row("syrup").Sales, Row("syrup").Cost, Row("syrup").Profit, Row("syrup").PreviousProfit, Row("syrup").Margin, Row("syrup").UnitCost));
        Assert.Equal((-105m, 5m, 5m, 0m), (Row("syrup").Change.NoLongerSold, Row("syrup").CostOutsideDeliveries, Row("syrup").MadeOf.LateCosts, Row("syrup").MadeOf.Materials));
        Assert.Empty(Row("syrup").Customers);
        Assert.Equal((40m, 55m, -15m, -15m), (Row("drops").Sales, Row("drops").Cost, Row("drops").Profit, Row("drops").Change.NewlySold));
        // The bill came after the drops were delivered, so it is no part of their materials.
        Assert.Equal((50m, 5m), (Row("drops").MadeOf.Materials, Row("drops").MadeOf.LateCosts));
        // The delivery that was reversed leaves nothing: no sales, no cost and no customer.
        Assert.Equal((80m, 55m, 5m, "Beta"), (Row("tablets").Sales, Row("tablets").Cost, Row("tablets").Quantity, Assert.Single(Row("tablets").Customers).Name));
        Assert.Equal((2, 2), (report.Total.Products, report.Total.AtALoss));
        Assert.Equal(["tablets", "syrup", "drops"], report.Products.Select(item => item.Name));
    }

    /// <summary>The same figures as the batch profit page, for the sample stories of two industries.</summary>
    protected async Task It_agrees_with_the_batch_profit_page()
    {
        foreach (var industry in new[] { "pharmaceutical", "trading" })
        {
            var id = await Company(industry, Books.Dollar);
            Good(await Practice(p => p.LoadSample(id, new() { OtherCurrencyId = Books.Cedi }, Books.Maker))); await PostAll();
            foreach (var query in new[] { new KpiQuery { Year = 2026, Month = 1, Months = 1 }, February, new KpiQuery { Year = 2026, Month = 3, Months = 3 } })
            {
                var report = Good(await Ask(id, query));
                Adds(report);
                await using var db = Books.Open();
                var page = Good(await new FinanceBatchProfit(db).Total(id, report.From, report.To, Books.Maker));
                Assert.Equal((page.Total.Sales, page.Total.Cost, page.Total.Profit, page.Total.Margin, page.Total.Lost), (report.Total.Sales, report.Total.Cost, report.Total.Profit, report.Total.Margin, report.Total.Lost));
                Assert.Equal(page.Checks.Select(item => (item.Role, item.Ledger, item.WithoutBatch)), report.Checks.Select(item => (item.Role, item.Ledger, item.WithoutBatch)));
            }
        }
    }

    protected async Task Only_a_member_sees_a_company()
    {
        var id = await Company("pharmaceutical", Books.Dollar);
        Refused(await Ask(id, person: Guid.NewGuid()), "FinanceLedger.Company");
        Refused(await Ask(id, new() { Year = 2026, Month = 2, Months = 5 }), "Kpi.Months");
        var empty = Good(await Ask(id));
        Assert.Empty(empty.Products); Assert.Null(empty.Total.Margin);
        await using var db = Books.Open();
        Assert.Contains(await new ProductProfitability(db, new(db), Options.Create(new FinanceLedgerOptions { Enabled = true })).Companies(Books.Maker), item => item.Id == id);
        Assert.Empty(await new ProductProfitability(db, new(db), Options.Create(new FinanceLedgerOptions { Enabled = true })).Companies(Guid.NewGuid()));
        Assert.Empty(await new ProductProfitability(db, new(db), Options.Create(new FinanceLedgerOptions())).Companies(Books.Maker));
    }
}

public class ProductProfitabilityTests : ProductProfitabilityRules, IAsyncLifetime
{
    public Task InitializeAsync() { Books = new(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options); return Books.Start(); }
    public Task DisposeAsync() => Task.CompletedTask;

    [Fact] public Task By_hand() => The_change_in_profit_is_the_one_worked_out_by_hand();
    [Fact] public Task Told_apart() => New_stopped_and_losing_products_late_bills_and_reversals_are_told_apart();
    [Fact] public Task Batch_profit() => It_agrees_with_the_batch_profit_page();
    [Fact] public Task Members() => Only_a_member_sees_a_company();

    [Fact]
    public void Both_addresses_need_the_key_of_this_report_and_the_ledger_switch_guards_the_figures()
    {
        foreach (var action in new[] { nameof(ProductProfitabilityController.GetProductProfitability), nameof(ProductProfitabilityController.GetProductProfitabilityCompanies) })
            Assert.Equal(PermissionKeys.CanViewProductProfitabilityReport, Assert.Single(typeof(ProductProfitabilityController).GetMethod(action)!.GetCustomAttributes<AuthorizeAttribute>()).Policy);
        Assert.Equal(typeof(FinanceLedgerSwitchFilter), typeof(ProductProfitabilityController).GetMethod(nameof(ProductProfitabilityController.GetProductProfitability))!.GetCustomAttribute<ServiceFilterAttribute>()!.ServiceType);
        Assert.Single(PermissionUtils.GeneratePermissions(), item => item.Key == PermissionKeys.CanViewProductProfitabilityReport);
    }
}

public class ProductProfitabilityPostgresTests(FinanceLedgerDatabase database) : ProductProfitabilityRules, IClassFixture<FinanceLedgerDatabase>
{
    private async Task Run(Func<Task> rule) { Books = new(database.Options); await Books.Start(); await rule(); }

    [FinanceLedgerPostgresFact] public Task By_hand() => Run(The_change_in_profit_is_the_one_worked_out_by_hand);
    [FinanceLedgerPostgresFact] public Task Told_apart() => Run(New_stopped_and_losing_products_late_bills_and_reversals_are_told_apart);
    [FinanceLedgerPostgresFact] public Task Batch_profit() => Run(It_agrees_with_the_batch_profit_page);
    [FinanceLedgerPostgresFact] public Task Members() => Run(Only_a_member_sees_a_company);
}
