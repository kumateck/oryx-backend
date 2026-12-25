using APP.Utils;
using DOMAIN.Entities.Costing;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.ProductionSchedules;
using DOMAIN.Entities.PurchaseOrders;
using DOMAIN.Entities.Warehouses;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace APP.Tests.Costing;

/// <summary>The monthly Product Costing Schedule: materials used in production at the cost of their batches.</summary>
public partial class LandedCostTests
{
    private readonly Guid floor = Guid.NewGuid(), store = Guid.NewGuid(), tablet = Guid.NewGuid();
    private static DateTime MonthStart => new(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1, 0, 0, 0, DateTimeKind.Utc);
    private Task<SHARED.Result<ProductCostingScheduleDto>> Products(DateTime month) => Costs().ProductSchedule(month.Year, month.Month);

    private async Task Floor()
    {
        db.Warehouses.AddRange(new Warehouse { Id = floor, Name = "Production floor", Type = WarehouseType.Production }, new Warehouse { Id = store, Name = "Raw store", Type = WarehouseType.RawMaterialStorage });
        db.Products.Add(new Product { Id = tablet, Name = "Tablet", Code = "FG-1" });
        await db.SaveChangesAsync();
    }

    private async Task<Guid> Run(string number)
    {
        var id = Guid.NewGuid();
        db.ProductionScheduleProducts.Add(new ProductionScheduleProduct { Id = id, ProductId = tablet, ProductionScheduleId = Guid.NewGuid(), BatchNumber = number });
        await db.SaveChangesAsync();
        return id;
    }

    private async Task Use(Guid batch, decimal quantity, Guid? run, DateTime at, Guid? where = null)
    {
        db.MaterialBatchEvents.Add(new MaterialBatchEvent
        {
            Id = Guid.NewGuid(), BatchId = batch, Quantity = quantity, Type = EventType.Consumed, ProductionScheduleProductId = run, ConsumptionWarehouseId = where ?? floor, ConsumedAt = at, UserId = Guid.NewGuid(),
        });
        await db.SaveChangesAsync();
    }

    private async Task Leftover(Guid run, Guid material, Guid? batch, decimal grams, DateTime at)
    {
        db.MaterialReturnNotes.Add(new MaterialReturnNote
        {
            Id = Guid.NewGuid(), ProductionScheduleProductId = run, ReturnDate = at,
            PartialReturns = [new() { Id = Guid.NewGuid(), MaterialId = material, MaterialBatchId = batch, Quantity = grams, UoMId = gram, DestinationWarehouseId = store }],
        });
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task Materials_used_are_costed_by_product_and_returned_leftovers_are_taken_off()
    {
        await Consignment();
        await Floor();
        (await db.Materials.SingleAsync(item => item.Id == second)).Kind = MaterialKind.Package;
        var raw = await Batch(first, "A-1", 100, 40);
        var pack = await Batch(second, "B-1", 50, 8);
        await Costs().Post(Air(), await Person(PermissionKeys.CanPostLandedCost));
        var now = DateTime.UtcNow; var before = MonthStart.AddDays(-1);
        var one = await Run("T001"); var two = await Run("T002");
        await Use(raw, 10, one, now);
        await Use(raw, 20, two, now);
        await Use(raw, 10, one, before);
        await Use(pack, 8, one, now);
        await Leftover(one, second, pack, 3_000, now);
        // Shelving that leftover reverses its use in stock; it must not come off the cost a second time.
        await Use(pack, -3, one, now);
        // A trial or placebo takes material from the store, not from the production floor.
        await Use(raw, 5, null, now, store);

        var schedule = (await Products(now)).Value;
        var product = Assert.Single(schedule.Products);
        Assert.Equal(("Tablet", "FG-1", "T001,T002"), (product.ProductName, product.ProductCode, string.Join(",", product.BatchNumbers)));
        Assert.Equal((375m, 375m, 750m, 0m, 0), (Cents(schedule.RawUsd), Cents(schedule.PackagingUsd), Cents(schedule.TotalUsd), schedule.TopUpUsd, schedule.LinesToCost));
        Assert.Equal([("A-1", 30m, 0m, 30m, 12.5m, 375m), ("B-1", 8m, 3m, 5m, 75m, 375m)],
            product.Lines.Select(line => (line.BatchNumber, line.UsedQuantity, line.ReturnedQuantity, line.Quantity, Cents(line.UnitCostUsd), Cents(line.TotalUsd))));
        Assert.Equal(125m, Cents((await Products(before)).Value.TotalUsd));
    }

    [Fact]
    public async Task A_top_up_leaves_the_closed_month_alone_and_never_counts_twice()
    {
        await Consignment();
        await Floor();
        var batch = await Batch(first, "A-1", 100, 30);
        var user = await Person(PermissionKeys.CanPostLandedCost, PermissionKeys.CanPostLandedCostTopUp);
        var id = (await Costs().Post(Air(), user)).Value;
        var run = await Run("T001"); var before = MonthStart.AddDays(-1);
        await Use(batch, 20, run, before);
        await Use(batch, 10, run, MonthStart);
        db.BillingSheetCharges.Add(new BillingSheetCharge { Id = Guid.NewGuid(), BillingSheetId = sheet, ChargeId = charge, CurrencyId = cedi, Amount = 4_800, IsTopUp = true });
        await db.SaveChangesAsync();
        Assert.True((await Costs().PostTopUp(id, new() { Version = 1 }, user)).IsSuccess);
        await Use(batch, 5, run, DateTime.UtcNow.AddSeconds(1));

        var closed = (await Products(before)).Value;
        Assert.Equal((250m, 0m), (Cents(closed.TotalUsd), closed.TopUpUsd));
        var current = (await Products(DateTime.UtcNow)).Value;
        // $1 a kg came later: 10 kg used before it, 5 kg after it, and the $30 for the 30 kg already used is on its own.
        Assert.Equal([(10m, 12.5m), (5m, 13.5m)], current.Products.Single().Lines.Select(line => (line.Quantity, Cents(line.UnitCostUsd))));
        Assert.Equal((192.5m, 30m), (Cents(current.TotalUsd), Cents(current.TopUpUsd)));
        Assert.Equal(("A-1", 30m, "SUP-1"), (current.TopUps.Single().BatchNumber, current.TopUps.Single().UsedQuantity, current.TopUps.Single().InvoiceCode));
    }

    [Fact]
    public async Task Materials_without_a_cost_are_listed_with_the_reason_and_never_as_zero()
    {
        await Consignment();
        await Floor();
        var old = await Batch(first, "OLD-1", 100, 10, linked: false);
        var waiting = await Batch(second, "B-1", 50, 5);
        var water = Guid.NewGuid();
        db.Materials.Add(new Material { Id = water, Name = "Purified water", Code = "RM-W", IsUnlimited = true });
        await db.SaveChangesAsync();
        var tap = await Batch(water, "W", 0, 0, linked: false);
        var run = await Run("T001"); var now = DateTime.UtcNow;
        await Use(old, 10, null, now);
        await Use(waiting, 5, run, now);
        await Use(tap, 900, run, now);
        await Leftover(run, first, null, 500, now);

        var schedule = (await Products(now)).Value;
        Assert.Equal((0m, 3), (schedule.TotalUsd, schedule.LinesToCost));
        Assert.Equal(["Tablet", null], schedule.Products.Select(product => product.ProductName));
        var lines = schedule.Products.SelectMany(product => product.Lines).ToList();
        Assert.All(lines, line => Assert.True(line.TotalUsd is null && line.UnitCostUsd is null && line.NotCosted.Length > 0));
        Assert.False(lines.Single(line => line.MaterialId == water).NeedsCost);
        Assert.Equal("ProductCostingSchedule.Month", (await Costs().ProductSchedule(2026, 0)).Error.Code);
    }

    private async Task ProductScheduleOnPostgres(Guid batch)
    {
        await Floor();
        var run = await Run("T001");
        await Use(batch, 10, run, DateTime.UtcNow.AddSeconds(1));
        await Use(batch, 4, null, DateTime.UtcNow.AddSeconds(1));
        await Leftover(run, first, batch, 2_000, DateTime.UtcNow.AddSeconds(1));
        await Leftover(run, first, null, 500, DateTime.UtcNow.AddSeconds(1));
        db.ChangeTracker.Clear();
        var schedule = (await Products(DateTime.UtcNow)).Value;
        // 10 kg less 2 kg left over, and 4 kg with no production batch, at $13.50.
        Assert.Equal((162m, 30m, 1), (Cents(schedule.TotalUsd), Cents(schedule.TopUpUsd), schedule.LinesToCost));
        Assert.Equal([108m, 54m], schedule.Products.Select(product => Cents(product.TotalUsd)));
    }
}
