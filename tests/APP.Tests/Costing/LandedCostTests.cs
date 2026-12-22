using System.Reflection;
using API.Controllers;
using APP.Services.Costing;
using APP.Tests.ApprovedVendorLists;
using APP.Utils;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Charges;
using DOMAIN.Entities.Checklists;
using DOMAIN.Entities.Costing;
using DOMAIN.Entities.Currencies;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.Permissions;
using DOMAIN.Entities.PurchaseOrders;
using DOMAIN.Entities.Roles;
using DOMAIN.Entities.Shipments;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace APP.Tests.Costing;

public partial class LandedCostTests
{
    private static readonly DateTime Cleared = DateTime.UtcNow.Date.AddDays(-10).AddHours(9);
    private readonly AvlActor actor = new();
    private ApplicationDbContext db;
    private int claim;
    private readonly Guid cedi = Guid.NewGuid(), dollar = Guid.NewGuid(), kg = Guid.NewGuid(), gram = Guid.NewGuid(), invoice = Guid.NewGuid(),
        first = Guid.NewGuid(), second = Guid.NewGuid(), maker = Guid.NewGuid(), sheet = Guid.NewGuid(), charge = Guid.NewGuid();

    public LandedCostTests() => db = new(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, actor);

    private LandedCostService Costs() => new(db);

    private async Task<Guid> Person(params string[] keys)
    {
        var id = Guid.NewGuid(); var role = Guid.NewGuid();
        db.Users.Add(new User { Id = id, UserName = id.ToString(), FirstName = "Cost", LastName = "Officer" });
        db.Roles.Add(new Role { Id = role, Name = role.ToString() });
        db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = id, RoleId = role });
        foreach (var key in keys)
        {
            var number = ++claim;
            db.RoleClaims.Add(new IdentityRoleClaim<Guid> { Id = number, RoleId = role, ClaimType = AppConstants.Permission, ClaimValue = key });
            db.PermissionTypes.Add(new PermissionType { Id = Guid.NewGuid(), RoleClaimId = number, Key = key, Type = "View" });
        }
        await db.SaveChangesAsync();
        actor.Current = id;
        return id;
    }

    /// <summary>An invoice of 100 kg at $10 and 50 kg at $60 (FOB $4,000), with GHS 6,000 of charges at 12 to the dollar ($500).</summary>
    private async Task Consignment(bool cleared = true, bool approved = true, decimal? rate = 12m)
    {
        db.Currencies.AddRange(new Currency { Id = cedi, Name = "Ghanaian Cedi", Symbol = "GH₵", IsBaseCurrency = true },
            new Currency { Id = dollar, Name = "US Dollar", Symbol = "$" }, new Currency { Id = Guid.NewGuid(), Name = "Namibian Dollar", Symbol = "$" });
        if (rate is { } value) db.ExchangeRates.Add(new ExchangeRate { Id = Guid.NewGuid(), CurrencyId = dollar, RateToBase = value, EffectiveDate = Cleared.Date });
        db.ExchangeRates.Add(new ExchangeRate { Id = Guid.NewGuid(), CurrencyId = dollar, RateToBase = 99m, EffectiveDate = Cleared.Date.AddDays(1) });
        db.UnitOfMeasures.AddRange(new UnitOfMeasure { Id = kg, Name = "Kilogram", Symbol = "kg" }, new UnitOfMeasure { Id = gram, Name = "Gram", Symbol = "g" });
        db.Materials.AddRange(new Material { Id = first, Name = "Material A", Code = "RM-A" }, new Material { Id = second, Name = "Material B", Code = "RM-B" });
        db.ShipmentInvoices.Add(new ShipmentInvoice
        {
            Id = invoice, Code = "SUP-1", CurrencyId = dollar,
            Items =
            [
                new() { Id = Guid.NewGuid(), MaterialId = first, UoMId = gram, ManufacturerId = maker, PurchaseOrderId = Guid.NewGuid(), ReceivedQuantity = 100_000, Price = 10, PriceUoM = "kg", CurrencyId = dollar },
                new() { Id = Guid.NewGuid(), MaterialId = second, UoMId = kg, ManufacturerId = maker, PurchaseOrderId = Guid.NewGuid(), ReceivedQuantity = 50, Price = 60, PriceUoM = "kg", CurrencyId = dollar },
            ],
        });
        db.ShipmentDocuments.Add(new ShipmentDocument { Id = Guid.NewGuid(), ShipmentInvoiceId = invoice, Type = DocType.Shipment, ClearedAt = cleared ? Cleared : null });
        db.Set<Charge>().Add(new Charge { Id = charge, Name = "Clearing" });
        db.BillingSheets.Add(new BillingSheet { Id = sheet, InvoiceId = invoice, Approved = approved, Charges = [new() { Id = Guid.NewGuid(), ChargeId = charge, CurrencyId = cedi, Amount = 6_000 }] });
        await db.SaveChangesAsync();
    }

    private async Task<Guid> Batch(Guid material, string number, decimal total, decimal used, bool linked = true)
    {
        var id = Guid.NewGuid();
        db.MaterialBatches.Add(new MaterialBatch
        {
            Id = id, MaterialId = material, BatchNumber = number, UoMId = kg, TotalQuantity = total, ConsumedQuantity = used, DateReceived = Cleared,
            Checklist = linked ? new Checklist { Id = Guid.NewGuid(), MaterialId = material, ShipmentInvoiceId = invoice, ManufacturerId = maker } : null,
        });
        await db.SaveChangesAsync();
        return id;
    }

    private LandedCostRequest Air(decimal freight = 400, decimal insurance = 100) => new() { ShipmentInvoiceId = invoice, Mode = ConsignmentMode.Air, Freight = freight, Insurance = insurance };

    [Fact]
    public void Charges_are_shared_by_value_over_the_whole_invoice()
    {
        var costed = LandedCostCalculator.Allocate([new(100, 10), new(50, 60)], 1_000);
        Assert.Equal((1_000m, 250m, 2.5m, 12.5m), (costed[0].Amount, costed[0].Allocation, costed[0].AllocationPerUnit, costed[0].UnitCost));
        Assert.Equal((3_000m, 750m, 15m, 75m), (costed[1].Amount, costed[1].Allocation, costed[1].AllocationPerUnit, costed[1].UnitCost));
        // The same material alone on the invoice would carry everything.
        Assert.Equal(80m, LandedCostCalculator.Allocate([new(50, 60)], 1_000)[0].UnitCost);
    }

    [Fact]
    public void Shares_always_add_up_to_the_amount()
    {
        var shares = LandedCostCalculator.Share([1, 1, 1], 100);
        Assert.Equal(100m, shares.Sum());
    }

    [Fact]
    public async Task Posting_uses_the_clearing_date_rate_the_price_unit_and_every_charge()
    {
        await Consignment();
        var user = await Person(PermissionKeys.CanPostLandedCost);
        var posted = await Costs().Post(Air(), user);
        Assert.True(posted.IsSuccess, posted.IsFailure ? posted.Error.Description : "");
        var cost = (await Costs().Get(posted.Value)).Value;
        Assert.Equal((4_000m, 500m, 500m, 1_000m, 12m), (cost.FobUsd, cost.BillingUsd, cost.FreightInsuranceUsd, cost.OtherChargesUsd, cost.DollarRate));
        Assert.Equal((100m, "kg", 12.5m), (cost.Lines[0].Quantity, cost.Lines[0].Unit, Math.Round(cost.Lines[0].UnitCostUsd, 6)));
        Assert.Equal(75m, Math.Round(cost.Lines[1].UnitCostUsd, 6));
        Assert.Equal(0, cost.PendingCharges);
        var again = await Costs().Post(Air(), user);
        Assert.Equal("LandedCost.Posted", again.Error.Code);
    }

    [Fact]
    public async Task Sea_adds_the_fee_in_force_on_the_clearing_date_for_each_container()
    {
        await Consignment();
        var user = await Person(PermissionKeys.CanPostLandedCost, PermissionKeys.CanSetFreeZonesRate);
        var sea = new LandedCostRequest { ShipmentInvoiceId = invoice, Mode = ConsignmentMode.Sea, Containers = 2 };
        Assert.Equal("LandedCost.FreeZonesRate", (await Costs().Preview(sea)).Error.Code);
        Assert.True((await Costs().SetFreeZonesRate(new() { AmountPerContainer = 600, CurrencyId = cedi, EffectiveDate = Cleared.AddDays(-30) }, user)).IsSuccess);
        Assert.True((await Costs().SetFreeZonesRate(new() { AmountPerContainer = 9_999, CurrencyId = cedi, EffectiveDate = Cleared.AddDays(5) }, user)).IsSuccess);
        Assert.Equal("FreeZonesRate.Duplicate", (await Costs().SetFreeZonesRate(new() { AmountPerContainer = 1, CurrencyId = cedi, EffectiveDate = Cleared.AddDays(5) }, user)).Error.Code);
        var cost = (await Costs().Preview(sea)).Value;
        Assert.Equal((100m, 600m), (cost.FreeZonesUsd, cost.OtherChargesUsd));
        Assert.Empty(db.LandedCosts);
        sea.Containers = 0;
        Assert.Equal("LandedCost.Containers", (await Costs().Preview(sea)).Error.Code);
    }

    [Theory]
    [InlineData(false, true, true, "LandedCost.NotCleared")]
    [InlineData(true, false, true, "LandedCost.BillingSheet")]
    [InlineData(true, true, false, "LandedCost.ExchangeRate")]
    public async Task An_invoice_that_is_not_ready_is_refused_with_the_reason(bool cleared, bool approved, bool rated, string code)
    {
        await Consignment(cleared, approved, rated ? 12m : null);
        Assert.Equal(code, (await Costs().Preview(Air())).Error.Code);
    }

    [Fact]
    public async Task A_top_up_is_split_between_stock_on_hand_and_stock_already_used()
    {
        await Consignment();
        var half = await Batch(first, "A-1", 60, 30);
        var finished = await Batch(first, "A-2", 20, 20);
        var old = await Batch(second, "OLD-1", 10, 0, linked: false);
        var user = await Person(PermissionKeys.CanPostLandedCost, PermissionKeys.CanPostLandedCostTopUp);
        var id = (await Costs().Post(Air(), user)).Value;
        Assert.Equal("LandedCost.NoTopUp", (await Costs().PostTopUp(id, new() { Version = 1 }, user)).Error.Code);

        // GHS 4,800 at the clearing-date rate is $400: $100 for material A ($1 a kg), $300 for material B ($6 a kg).
        db.BillingSheetCharges.Add(new BillingSheetCharge { Id = Guid.NewGuid(), BillingSheetId = sheet, ChargeId = charge, CurrencyId = cedi, Amount = 4_800, IsTopUp = true });
        await db.SaveChangesAsync();
        Assert.Equal("LandedCost.Changed", (await Costs().PostTopUp(id, new() { Version = 9 }, user)).Error.Code);
        var result = await Costs().PostTopUp(id, new() { Version = 1 }, user);
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Description : "");

        var cost = (await Costs().Get(id)).Value;
        var topUp = Assert.Single(cost.TopUps);
        Assert.Equal((400m, 50m, 350m), (topUp.AmountUsd, topUp.UsedUsd, topUp.OnHandUsd));
        Assert.Equal((DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1), (topUp.Month.Year, topUp.Month.Month, topUp.Month.Day));
        Assert.Equal(1_000m, cost.OtherChargesUsd);
        Assert.Equal(0, cost.PendingCharges);

        var batches = (await Costs().BatchCosts(1, 20, null)).Data.ToDictionary(batch => batch.MaterialBatchId);
        Assert.Equal(13.5m, Math.Round(batches[half].UnitCostUsd!.Value, 6));
        Assert.Equal(12.5m, Math.Round(batches[finished].UnitCostUsd!.Value, 6));
        Assert.Null(batches[old].UnitCostUsd);
        Assert.NotNull(batches[old].NotCosted);
        // Stock received after the top-up carries it too.
        var late = await Batch(first, "A-3", 20, 0);
        Assert.Equal(13.5m, Math.Round((await Costs().BatchCosts(1, 20, "a-3")).Data.Single(batch => batch.MaterialBatchId == late).UnitCostUsd!.Value, 6));
    }

    [Fact]
    public async Task A_cost_is_cancelled_only_in_the_month_it_was_posted()
    {
        await Consignment();
        var user = await Person(PermissionKeys.CanPostLandedCost, PermissionKeys.CanCancelLandedCost);
        var id = (await Costs().Post(Air(), user)).Value;
        Assert.Equal("LandedCost.Reason", (await Costs().Cancel(id, new() { Version = 1 }, user)).Error.Code);
        var cost = await db.LandedCosts.SingleAsync();
        cost.CreatedAt = DateTime.UtcNow.AddMonths(-2);
        await db.SaveChangesAsync();
        Assert.Equal("LandedCost.Closed", (await Costs().Cancel(id, new() { Version = 1, Reason = "Wrong freight" }, user)).Error.Code);
        cost = await db.LandedCosts.SingleAsync();
        cost.CreatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        Assert.True((await Costs().Cancel(id, new() { Version = 1, Reason = "Wrong freight" }, user)).IsSuccess);
        Assert.True((await Costs().Post(Air(freight: 0), user)).IsSuccess);
    }

    [Fact]
    public async Task Nothing_changes_without_the_exact_key()
    {
        await Consignment();
        var poster = await Person(PermissionKeys.CanPostLandedCost);
        var id = (await Costs().Post(Air(), poster)).Value;
        var viewer = await Person(PermissionKeys.CanViewLandedCosts, PermissionKeys.CanManageCosting);
        Assert.Equal("FinishedGoods.Permission", (await Costs().Post(Air(), viewer)).Error.Code);
        Assert.Equal("FinishedGoods.Permission", (await Costs().PostTopUp(id, new() { Version = 1 }, poster)).Error.Code);
        Assert.Equal("FinishedGoods.Permission", (await Costs().Cancel(id, new() { Version = 1, Reason = "x" }, poster)).Error.Code);
        Assert.Equal("FinishedGoods.Permission", (await Costs().SetFreeZonesRate(new() { AmountPerContainer = 1, CurrencyId = cedi, EffectiveDate = Cleared }, poster)).Error.Code);
    }

    [CostingPostgresFact]
    public async Task The_whole_run_works_on_postgres()
    {
        var name = "oryx_landed_" + Guid.NewGuid().ToString("N");
        await using var admin = new NpgsqlConnection(Environment.GetEnvironmentVariable("ORYX_COSTING_TEST_CONNECTION"));
        await admin.OpenAsync();
        await new NpgsqlCommand($"CREATE DATABASE {name}", admin).ExecuteNonQueryAsync();
        try
        {
            var connection = new NpgsqlConnectionStringBuilder(admin.ConnectionString) { Database = name, Pooling = false }.ConnectionString;
            db = new(new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(connection).Options, actor);
            await db.Database.EnsureCreatedAsync();
            await db.Database.OpenConnectionAsync();
            // Only the records this feature reads are seeded, so their unrelated parents are not enforced.
            await db.Database.ExecuteSqlRawAsync("SET session_replication_role = replica");
            await Consignment();
            var half = await Batch(first, "A-1", 60, 30);
            await Batch(second, "OLD-1", 10, 0, linked: false);
            var user = await Person(PermissionKeys.CanPostLandedCost, PermissionKeys.CanPostLandedCostTopUp, PermissionKeys.CanCancelLandedCost, PermissionKeys.CanSetFreeZonesRate);
            db.ChangeTracker.Clear();
            var pending = Assert.Single((await Costs().Pending(1, 20, "sup")).Data);
            Assert.Equal((invoice, 2), (pending.ShipmentInvoiceId, pending.Materials));
            Assert.Empty((await Costs().Pending(1, 20, "nothing like it")).Data);
            Assert.True((await Costs().SetFreeZonesRate(new() { AmountPerContainer = 600, CurrencyId = cedi, EffectiveDate = Cleared.AddDays(-30) }, user)).IsSuccess);
            Assert.Single(await Costs().FreeZonesRates());
            var posted = await Costs().Post(new() { ShipmentInvoiceId = invoice, Mode = ConsignmentMode.Sea, Containers = 2, Freight = 400 }, user);
            Assert.True(posted.IsSuccess, posted.IsFailure ? posted.Error.Description : "");
            Assert.Empty((await Costs().Pending(1, 20, null)).Data);
            db.BillingSheetCharges.Add(new BillingSheetCharge { Id = Guid.NewGuid(), BillingSheetId = sheet, ChargeId = charge, CurrencyId = cedi, Amount = 4_800, IsTopUp = true });
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            Assert.Equal(1, Assert.Single((await Costs().List(1, 20, "rm-a")).Data).PendingCharges);
            var topUp = await Costs().PostTopUp(posted.Value, new() { Version = 1 }, user);
            Assert.True(topUp.IsSuccess, topUp.IsFailure ? topUp.Error.Description : "");
            db.ChangeTracker.Clear();
            Assert.Equal(400m, (await Costs().Get(posted.Value)).Value.TopUps.Single().AmountUsd);
            var batches = (await Costs().BatchCosts(1, 20, null)).Data.ToDictionary(batch => batch.MaterialBatchId);
            Assert.Equal(13.5m, Math.Round(batches[half].UnitCostUsd!.Value, 6));
            Assert.Single(batches.Values, batch => batch.UnitCostUsd is null && batch.NotCosted is not null);
            await ScheduleOnPostgres(half);
            await ProductScheduleOnPostgres(half);
            Assert.True((await Costs().Cancel(posted.Value, new() { Version = 2, Reason = "Wrong freight" }, user)).IsSuccess);
            Assert.True((await Costs().Post(Air(), user)).IsSuccess);
            Assert.Equal(2, await db.LandedCosts.CountAsync());

            // Price list viewers can look costs up after the grant; they cannot post one. Running it twice adds nothing.
            var viewer = await Person(PermissionKeys.CanViewCostingPriceList);
            var grant = string.Concat(new INFRASTRUCTURE.Migrations.GrantLandedCostKeys().UpOperations
                .OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.SqlOperation>().Select(operation => operation.Sql));
            // The seeded claims carry their own numbers, so the table's counter has to move past them first.
            await db.Database.ExecuteSqlRawAsync("SELECT setval(pg_get_serial_sequence('roleclaims', 'Id'), 1000)");
            await db.Database.ExecuteSqlRawAsync(grant);
            await db.Database.ExecuteSqlRawAsync(grant);
            Assert.Equal(new[] { PermissionKeys.CanViewCostingPriceList, PermissionKeys.CanViewLandedCosts, PermissionKeys.CanViewMaterialBatchCosts }.Order(),
                (await APP.Services.Authorization.CurrentPermissionSet.Load(db, viewer)).Order());
            Assert.Equal(1, await db.RoleClaims.CountAsync(item => item.ClaimValue == PermissionKeys.CanViewLandedCosts));
            var schedule = string.Concat(new INFRASTRUCTURE.Migrations.GrantMaterialCostScheduleKey().UpOperations
                .OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.SqlOperation>().Select(operation => operation.Sql));
            await db.Database.ExecuteSqlRawAsync(schedule);
            await db.Database.ExecuteSqlRawAsync(schedule);
            Assert.Contains(PermissionKeys.CanViewMaterialCostSchedule, await APP.Services.Authorization.CurrentPermissionSet.Load(db, viewer));
            Assert.Equal(1, await db.RoleClaims.CountAsync(item => item.ClaimValue == PermissionKeys.CanViewMaterialCostSchedule));
            var product = string.Concat(new INFRASTRUCTURE.Migrations.GrantProductCostingScheduleKey().UpOperations
                .OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.SqlOperation>().Select(operation => operation.Sql));
            await db.Database.ExecuteSqlRawAsync(product);
            await db.Database.ExecuteSqlRawAsync(product);
            Assert.Contains(PermissionKeys.CanViewProductCostingSchedule, await APP.Services.Authorization.CurrentPermissionSet.Load(db, viewer));
            Assert.Equal(1, await db.RoleClaims.CountAsync(item => item.ClaimValue == PermissionKeys.CanViewProductCostingSchedule));
        }
        finally
        {
            await db.DisposeAsync();
            await new NpgsqlCommand($"DROP DATABASE IF EXISTS {name} WITH (FORCE)", admin).ExecuteNonQueryAsync();
        }
    }

    [Theory]
    [InlineData(nameof(LandedCostController.GetPendingLandedCosts), PermissionKeys.CanViewLandedCosts)]
    [InlineData(nameof(LandedCostController.GetLandedCosts), PermissionKeys.CanViewLandedCosts)]
    [InlineData(nameof(LandedCostController.GetLandedCost), PermissionKeys.CanViewLandedCosts)]
    [InlineData(nameof(LandedCostController.GetFreeZonesRates), PermissionKeys.CanViewLandedCosts)]
    [InlineData(nameof(LandedCostController.PreviewLandedCost), PermissionKeys.CanPostLandedCost)]
    [InlineData(nameof(LandedCostController.PostLandedCost), PermissionKeys.CanPostLandedCost)]
    [InlineData(nameof(LandedCostController.PostLandedCostTopUp), PermissionKeys.CanPostLandedCostTopUp)]
    [InlineData(nameof(LandedCostController.CancelLandedCost), PermissionKeys.CanCancelLandedCost)]
    [InlineData(nameof(LandedCostController.GetMaterialBatchCosts), PermissionKeys.CanViewMaterialBatchCosts)]
    [InlineData(nameof(LandedCostController.GetMaterialCostSchedule), PermissionKeys.CanViewMaterialCostSchedule)]
    [InlineData(nameof(LandedCostController.GetProductCostingSchedule), PermissionKeys.CanViewProductCostingSchedule)]
    [InlineData(nameof(LandedCostController.SetFreeZonesRate), PermissionKeys.CanSetFreeZonesRate)]
    public void Every_endpoint_names_its_key(string action, string key)
    {
        var method = typeof(LandedCostController).GetMethod(action)!;
        Assert.Equal(key, method.GetCustomAttribute<AuthorizeAttribute>()!.Policy);
        Assert.Null(method.GetCustomAttribute<AllowAnonymousAttribute>());
    }
}
