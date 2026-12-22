using APP.Utils;
using DOMAIN.Entities.Costing;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.PurchaseOrders;
using DOMAIN.Entities.Shipments;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace APP.Tests.Costing;

/// <summary>The monthly Material Cost Schedule, and the local invoices it includes.</summary>
public partial class LandedCostTests
{
    private readonly Guid localInvoice = Guid.NewGuid();
    private static LandedCostRequest Local(Guid id) => new() { ShipmentInvoiceId = id, Mode = ConsignmentMode.Local };
    private static decimal Cents(decimal? value) => Math.Round(value!.Value, 6);
    private Task<SHARED.Result<MaterialCostScheduleDto>> Schedule(DateTime month) => Costs().MaterialSchedule(month.Year, month.Month);

    /// <summary>40 kg at GHS 24, on a waybill: $2 a kg at 12 to the dollar.</summary>
    private async Task LocalInvoice(bool arrived = true)
    {
        db.ShipmentInvoices.Add(new ShipmentInvoice
        {
            Id = localInvoice, Code = "LOC-1", CurrencyId = cedi,
            Items = [new() { Id = Guid.NewGuid(), MaterialId = first, UoMId = kg, ManufacturerId = maker, PurchaseOrderId = Guid.NewGuid(), ReceivedQuantity = 40, Price = 24, PriceUoM = "kg", CurrencyId = cedi }],
        });
        db.ShipmentDocuments.Add(new ShipmentDocument { Id = Guid.NewGuid(), ShipmentInvoiceId = localInvoice, Type = DocType.Waybill, ArrivedAt = arrived ? Cleared : null });
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task A_local_invoice_is_costed_at_its_price_alone_at_the_arrival_day_rate()
    {
        await Consignment();
        await LocalInvoice();
        var user = await Person(PermissionKeys.CanPostLandedCost, PermissionKeys.CanPostLandedCostTopUp);
        Assert.Equal("LandedCost.Mode", (await Costs().Preview(new() { ShipmentInvoiceId = localInvoice, Mode = ConsignmentMode.Air })).Error.Code);
        Assert.Equal("LandedCost.Mode", (await Costs().Preview(Local(invoice))).Error.Code);
        Assert.Equal("LandedCost.LocalCharges", (await Costs().Preview(new() { ShipmentInvoiceId = localInvoice, Mode = ConsignmentMode.Local, Freight = 5 })).Error.Code);
        // A billing sheet someone made for it does not change the cost.
        db.BillingSheets.Add(new BillingSheet { Id = Guid.NewGuid(), InvoiceId = localInvoice, Approved = true, Charges = [new() { Id = Guid.NewGuid(), ChargeId = charge, CurrencyId = cedi, Amount = 900 }] });
        await db.SaveChangesAsync();
        var id = (await Costs().Post(Local(localInvoice), user)).Value;
        var cost = (await Costs().Get(id)).Value;
        Assert.Equal((80m, 0m, 0), (Cents(cost.FobUsd), cost.OtherChargesUsd, cost.PendingCharges));
        Assert.Equal((2m, 0m), (Cents(cost.Lines.Single().UnitCostUsd), cost.Lines.Single().AllocationUsd));
        Assert.Equal("LandedCost.LocalCharges", (await Costs().PostTopUp(id, new() { Version = 1 }, user)).Error.Code);
    }

    [Fact]
    public async Task Local_goods_that_have_not_arrived_are_refused()
    {
        await Consignment();
        await LocalInvoice(arrived: false);
        Assert.Equal("LandedCost.NotArrived", (await Costs().Preview(Local(localInvoice))).Error.Code);
    }

    [Fact]
    public async Task The_schedule_splits_each_material_over_its_batches_and_adds_up_to_the_posted_costs()
    {
        await Consignment();
        await LocalInvoice();
        (await db.Materials.SingleAsync(item => item.Id == second)).Kind = MaterialKind.Package;
        await Batch(first, "A-1", 60, 30);
        await Batch(first, "A-2", 20, 20);
        await Batch(second, "B-1", 50, 0);
        var user = await Person(PermissionKeys.CanPostLandedCost);
        var today = DateTime.UtcNow;
        Assert.Equal(2, (await Schedule(today)).Value.InvoicesToCost);
        await Costs().Post(Air(), user);
        await Costs().Post(Local(localInvoice), user);

        var schedule = (await Schedule(today)).Value;
        Assert.Equal((4_080m, 1_000m, 5_080m, 0m, 0), (Cents(schedule.AmountUsd), Cents(schedule.AllocationUsd), Cents(schedule.TotalUsd), schedule.TopUpUsd, schedule.InvoicesToCost));
        // Raw materials first. 20 kg of the 100 has no batch in stock records yet, and neither has the local delivery.
        Assert.Equal([("LOC-1", null, 40m, 80m), ("SUP-1", "A-1", 60m, 750m), ("SUP-1", "A-2", 20m, 250m), ("SUP-1", null, 20m, 250m), ("SUP-1", "B-1", 50m, 3_750m)],
            schedule.Lines.Select(line => (line.InvoiceCode, line.BatchNumber, line.Quantity, Cents(line.TotalUsd))));
        var batch = schedule.Lines[1];
        Assert.Equal((10m, 600m, 150m, 2.5m, 12.5m, MaterialKind.Raw), (batch.RateUsd, Cents(batch.AmountUsd), Cents(batch.AllocationUsd), Cents(batch.AllocationPerUnitUsd), Cents(batch.UnitCostUsd), batch.Kind));
        Assert.Equal(MaterialKind.Package, schedule.Lines[^1].Kind);
    }

    [Fact]
    public async Task A_top_up_belongs_to_the_month_it_was_posted_and_the_closed_month_does_not_change()
    {
        await Consignment();
        await Batch(first, "A-1", 100, 30);
        var user = await Person(PermissionKeys.CanPostLandedCost, PermissionKeys.CanPostLandedCostTopUp);
        var id = (await Costs().Post(Air(), user)).Value;
        var today = DateTime.UtcNow; var before = new DateTime(today.Year, today.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddDays(-1);
        (await db.LandedCosts.SingleAsync()).CreatedAt = before;
        db.BillingSheetCharges.Add(new BillingSheetCharge { Id = Guid.NewGuid(), BillingSheetId = sheet, ChargeId = charge, CurrencyId = cedi, Amount = 4_800, IsTopUp = true });
        await db.SaveChangesAsync();
        Assert.True((await Costs().PostTopUp(id, new() { Version = 1 }, user)).IsSuccess);

        var closed = (await Schedule(before)).Value;
        Assert.Equal((5_000m, 0m), (Cents(closed.TotalUsd), closed.TopUpUsd));
        Assert.Empty(closed.TopUps);
        Assert.Equal(12.5m, Cents(closed.Lines.Single(line => line.BatchNumber == "A-1").UnitCostUsd));
        var current = (await Schedule(today)).Value;
        Assert.Empty(current.Lines);
        Assert.Equal((0m, 400m), (current.TotalUsd, Cents(current.TopUpUsd)));
        var part = current.TopUps.Single(line => line.BatchNumber == "A-1");
        Assert.Equal((70m, 30m, 70m, 30m, 100m), (part.OnHandQuantity, part.UsedQuantity, Cents(part.OnHandUsd), Cents(part.UsedUsd), Cents(part.TotalUsd)));
    }

    [Fact]
    public async Task A_cancelled_cost_and_a_wrong_month_are_left_out()
    {
        await Consignment();
        var user = await Person(PermissionKeys.CanPostLandedCost, PermissionKeys.CanCancelLandedCost);
        var id = (await Costs().Post(Air(), user)).Value;
        await Costs().Cancel(id, new() { Version = 1, Reason = "Wrong freight" }, user);
        Assert.Empty((await Schedule(DateTime.UtcNow)).Value.Lines);
        Assert.Equal("MaterialCostSchedule.Month", (await Costs().MaterialSchedule(2026, 13)).Error.Code);
    }

    private async Task ScheduleOnPostgres(Guid batch)
    {
        await LocalInvoice();
        db.ChangeTracker.Clear();
        var waiting = Assert.Single((await Costs().Pending(1, 20, "loc")).Data);
        Assert.Equal((true, Cleared.Date, 0m), (waiting.Local, waiting.ClearedAt.Date, waiting.SuggestedFreight));
        var schedule = (await Schedule(DateTime.UtcNow)).Value;
        Assert.Equal((1, 400m), (schedule.InvoicesToCost, Cents(schedule.TopUpUsd)));
        Assert.Equal(schedule.Lines.Sum(line => line.TotalUsd), schedule.TotalUsd);
        var number = await db.MaterialBatches.IgnoreAutoIncludes().Where(item => item.Id == batch).Select(item => item.BatchNumber).SingleAsync();
        Assert.Contains(schedule.Lines, line => line.BatchNumber == number);
        Assert.Contains(schedule.TopUps, line => line.BatchNumber == number);
    }
}
