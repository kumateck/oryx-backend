using System.Reflection;
using API.Controllers;
using APP.Services.Costing;
using APP.Services.Inventory;
using APP.Tests.ApprovedVendorLists;
using APP.Tests.Costing;
using APP.Utils;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Checklists;
using DOMAIN.Entities.Costing;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.InventoryLedgers;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.Permissions;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.Products.Production;
using DOMAIN.Entities.ProductionSchedules;
using DOMAIN.Entities.Reports;
using DOMAIN.Entities.Roles;
using DOMAIN.Entities.Shipments;
using DOMAIN.Entities.Users;
using DOMAIN.Entities.Warehouses;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;
using DepartmentType = SHARED.DepartmentType;

namespace APP.Tests.Inventory;

/// <summary>Every expected figure here was worked out by hand first; the sums are in the comments.</summary>
public sealed class ExpiryRiskTests
{
    private static readonly DateTime Today = DateTime.UtcNow.Date;
    private readonly AvlActor actor = new();
    private ApplicationDbContext db;
    private int claim;
    private readonly Department tablets = new() { Id = Guid.NewGuid(), Name = "Tablets", Type = DepartmentType.Production }, liquids = new() { Id = Guid.NewGuid(), Name = "Liquids", Type = DepartmentType.Production };
    private readonly UnitOfMeasure kg = new() { Id = Guid.NewGuid(), Name = "Kilogram", Symbol = "kg" }, gram = new() { Id = Guid.NewGuid(), Name = "Gram", Symbol = "g" }, piece = new() { Id = Guid.NewGuid(), Name = "Piece", Symbol = "pcs" },
        shipper = new() { Id = Guid.NewGuid(), Name = "Shipper", Symbol = "shp" }, box = new() { Id = Guid.NewGuid(), Name = "Box", Symbol = "box" };
    private readonly Material starch = new() { Id = Guid.NewGuid(), Name = "Starch", Code = "RM-1" }, foil = new() { Id = Guid.NewGuid(), Name = "Foil", Code = "PM-1", Kind = MaterialKind.Package };
    private readonly Guid invoice = Guid.NewGuid(), maker = Guid.NewGuid();
    private readonly Warehouse store, floor, liquidStore, goods;

    public ExpiryRiskTests()
    {
        db = new(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, actor);
        store = new() { Id = Guid.NewGuid(), Name = "Tablet store", DepartmentId = tablets.Id, Type = WarehouseType.RawMaterialStorage };
        floor = new() { Id = Guid.NewGuid(), Name = "Tablet floor", DepartmentId = tablets.Id, Type = WarehouseType.Production };
        liquidStore = new() { Id = Guid.NewGuid(), Name = "Liquid store", DepartmentId = liquids.Id, Type = WarehouseType.RawMaterialStorage };
        goods = new() { Id = Guid.NewGuid(), Name = "Goods store", DepartmentId = tablets.Id, Type = WarehouseType.FinishedGoodsStorage };
    }

    private ExpiryRisk Report() => new(db, new LandedCostService(db));

    /// <summary>Two departments, and an invoice that cost 100 kg of starch 1,000 + 250 = 1,250 dollars: 12.50 a kg.</summary>
    private async Task Base()
    {
        db.Departments.AddRange(tablets, liquids);
        db.UnitOfMeasures.AddRange(kg, gram, piece, shipper, box);
        db.Materials.AddRange(starch, foil);
        db.Warehouses.AddRange(store, floor, liquidStore, goods);
        db.ShipmentInvoices.Add(new ShipmentInvoice { Id = invoice, Code = "SUP-1" });
        db.LandedCosts.Add(new LandedCost
        {
            Id = Guid.NewGuid(), ShipmentInvoiceId = invoice, InvoiceCode = "SUP-1",
            Lines = [new() { Id = Guid.NewGuid(), MaterialId = starch.Id, ManufacturerId = maker, MaterialName = "Starch", Quantity = 100, Unit = "kg", RateUsd = 10, AmountUsd = 1000, AllocationUsd = 250, UnitCostUsd = 12.5m }],
        });
        await db.SaveChangesAsync();
    }

    private async Task<Guid> Person(Guid? department, params string[] keys)
    {
        var id = Guid.NewGuid(); var role = Guid.NewGuid();
        db.Users.Add(new User { Id = id, UserName = id.ToString(), FirstName = "Stock", LastName = "Reader", DepartmentId = department });
        db.Roles.Add(new Role { Id = role, Name = role.ToString() });
        db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = id, RoleId = role });
        foreach (var key in keys)
        {
            var number = ++claim;
            db.RoleClaims.Add(new IdentityRoleClaim<Guid> { Id = number, RoleId = role, ClaimType = AppConstants.Permission, ClaimValue = key });
            db.PermissionTypes.Add(new PermissionType { Id = Guid.NewGuid(), RoleClaimId = number, Key = key, Type = "View" });
        }
        await db.SaveChangesAsync();
        return id;
    }

    private Task<Guid> Reader() => Person(tablets.Id, PermissionKeys.CanViewExpiryRiskReport);

    private async Task<Guid> Batch(Material material, string number, decimal quantity, DateTime? expiry, Warehouse where = null, bool costed = false, BatchStatus status = BatchStatus.Available, UnitOfMeasure unit = null, DateTime? retest = null)
    {
        var id = Guid.NewGuid();
        Guid? checklist = null;
        if (costed)
        {
            checklist = Guid.NewGuid();
            db.Checklists.Add(new Checklist { Id = checklist.Value, MaterialId = material.Id, ShipmentInvoiceId = invoice, ManufacturerId = maker });
        }
        db.MaterialBatches.Add(new MaterialBatch { Id = id, MaterialId = material.Id, BatchNumber = number, UoMId = (unit ?? kg).Id, TotalQuantity = quantity, ExpiryDate = expiry, RetestDate = retest, Status = status, ChecklistId = checklist });
        await db.SaveChangesAsync();
        if (quantity > 0) await Shelf(id, quantity, where ?? store, unit);
        return id;
    }

    private async Task Shelf(Guid batch, decimal quantity, Warehouse where, UnitOfMeasure unit = null)
    {
        var location = new WarehouseLocation { Id = Guid.NewGuid(), Name = "A", WarehouseId = where.Id };
        var rack = new WarehouseLocationRack { Id = Guid.NewGuid(), Name = "1", WarehouseLocationId = location.Id };
        var shelf = new WarehouseLocationShelf { Id = Guid.NewGuid(), Name = "1", WarehouseLocationRackId = rack.Id };
        db.AddRange(location, rack, shelf, new ShelfMaterialBatch { Id = Guid.NewGuid(), MaterialBatchId = batch, WarehouseLocationShelfId = shelf.Id, Quantity = quantity, UoMId = (unit ?? kg).Id });
        await db.SaveChangesAsync();
    }

    private async Task Use(Guid batch, decimal quantity, int daysAgo, Warehouse where, Guid? run = null)
    {
        db.MaterialBatchEvents.Add(new MaterialBatchEvent { Id = Guid.NewGuid(), BatchId = batch, Quantity = quantity, Type = EventType.Consumed, ConsumptionWarehouseId = where.Id, ProductionScheduleProductId = run, ConsumedAt = Today.AddDays(-daysAgo).AddHours(9), UserId = Guid.NewGuid() });
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Records start 100 days ago. Used since: 70 kg in production, 40 kg by R&amp;D from the store, less 10 kg of leftovers sent back = 100 kg,
    /// so 1 kg a day.
    /// </summary>
    private async Task OneKilogramADay()
    {
        var spent = await Batch(starch, "USED-UP", 0, Today.AddDays(400));
        var run = Guid.NewGuid();
        await Use(spent, 70, 100, floor, run);
        await Use(spent, 45, 50, store);
        await Use(spent, -5, 49, store);
        // The leftover is taken off once, from its return note; the shelving entry with the production batch is not counted again.
        await Use(spent, -10, 40, floor, run);
        db.MaterialReturnNotes.Add(new MaterialReturnNote { Id = Guid.NewGuid(), ProductionScheduleProductId = run, ReturnDate = Today.AddDays(-41),
            PartialReturns = [new() { Id = Guid.NewGuid(), MaterialId = starch.Id, MaterialBatchId = spent, Quantity = 10_000, UoMId = gram.Id, DestinationWarehouseId = store.Id }] });
        await db.SaveChangesAsync();
    }

    private async Task<ExpiryRiskReportDto> Read(Guid reader, ExpiryRiskFilter filter = null)
    {
        db.ChangeTracker.Clear();
        var result = await Report().Get(filter ?? new(), reader);
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Description : "");
        return result.Value;
    }

    private static ExpiryRiskRowDto Row(ExpiryRiskReportDto report, string number) => Assert.Single(report.Rows, row => row.BatchNumber == number);
    private static ExpiryRiskTotalDto Total(ExpiryRiskReportDto report, ExpiryRiskGroup group) => Assert.Single(report.Groups, item => item.Group == group);

    private async Task Starch()
    {
        await Base();
        await OneKilogramADay();
        await Batch(starch, "OLD", 5, Today.AddDays(-10), costed: true);
        await Batch(starch, "FIRST", 100, Today.AddDays(60), costed: true);
        await Batch(starch, "SECOND", 200, Today.AddDays(150));
        await Batch(starch, "THIRD", 500, Today.AddDays(300), costed: true);
        await Batch(starch, "LATER", 50, Today.AddDays(500), costed: true);
        await Batch(starch, "WAITING", 1000, Today.AddDays(20), costed: true, status: BatchStatus.Quarantine);
        await Batch(foil, "UNUSED", 20, Today.AddDays(30), unit: piece);
        await Batch(foil, "UNDATED", 7, null, unit: piece);
    }

    private static void CheckStarch(ExpiryRiskReportDto report)
    {
        // 60 days × 1 kg = 60 used, 40 left. Then 90 days: 90 used, 110 left. Then 150 days: 150 used, 350 left.
        var first = Row(report, "FIRST");
        Assert.Equal((ExpiryRiskGroup.WithinThreeMonths, ExpiryRiskBasis.Estimated, 60, 100m, "kg"), (first.Group, first.Basis, first.DaysLeft, first.Quantity, first.Unit));
        Assert.Equal((100m, 100, 30m, 40m), (first.UsedInPeriod, first.UseDays, first.UsePer30Days, first.LeftQuantity));
        Assert.Equal((12.5m, 1250m, 500m), (first.UnitCost, first.Value, first.LeftValue));
        var second = Row(report, "SECOND");
        Assert.Equal((ExpiryRiskGroup.ThreeToSixMonths, 110m), (second.Group, second.LeftQuantity));
        Assert.Equal((null, null, null, "No supplier invoice is linked to this batch."), (second.UnitCost, second.Value, second.LeftValue, second.NotCosted));
        var third = Row(report, "THIRD");
        Assert.Equal((ExpiryRiskGroup.SixToTwelveMonths, 350m, 6250m, 4375m), (third.Group, third.LeftQuantity, third.Value, third.LeftValue));
        var old = Row(report, "OLD");
        Assert.Equal((ExpiryRiskGroup.Expired, ExpiryRiskBasis.Expired, 5m, 62.5m, 62.5m), (old.Group, old.Basis, old.LeftQuantity, old.Value, old.LeftValue));

        var unused = Row(report, "UNUSED");
        Assert.Equal((ExpiryRiskKind.PackagingMaterial, ExpiryRiskBasis.NoUse, null, 0m), (unused.Kind, unused.Basis, unused.LeftQuantity, unused.UsedInPeriod));
        Assert.Equal((ExpiryRiskGroup.NoDate, ExpiryRiskBasis.NoDate, null, null), (Row(report, "UNDATED").Group, Row(report, "UNDATED").Basis, Row(report, "UNDATED").LeftQuantity, Row(report, "UNDATED").DaysLeft));
        Assert.Equal(1, report.LaterBatches);
        var waiting = Assert.Single(report.NotReleased);
        Assert.Equal(("WAITING", "Not released by quality control yet", 12_500m), (waiting.BatchNumber, waiting.Reason, waiting.Value));

        var soon = Total(report, ExpiryRiskGroup.WithinThreeMonths);
        Assert.Equal((2, 1250m, 1, 500m, 0), (soon.Batches, soon.Value, soon.NotCosted, soon.LeftValue, soon.LeftNotCosted));
        Assert.Equal((1, null), (soon.NotEstimated, soon.NotEstimatedValue));
        // Nothing here has a cost, so the value is not known. It is not zero.
        var middle = Total(report, ExpiryRiskGroup.ThreeToSixMonths);
        Assert.Equal((1, null, 1, null, 1), (middle.Batches, middle.Value, middle.NotCosted, middle.LeftValue, middle.LeftNotCosted));
        var period = Assert.Single(report.UsePeriods);
        Assert.Equal((DateOnly.FromDateTime(Today.AddDays(-100)), 100, true, false), (period.From, period.Days, period.Shortened, period.TooShort));
    }

    [Fact]
    public async Task What_is_left_is_worked_out_first_expiry_first_with_its_landed_cost()
    {
        await Starch();
        CheckStarch(await Read(await Reader()));
    }

    [Fact]
    public async Task Fewer_months_leave_later_batches_out_without_changing_an_estimate()
    {
        await Starch();
        var report = await Read(await Reader(), new() { Months = 3 });
        Assert.Equal([ExpiryRiskGroup.Expired, ExpiryRiskGroup.WithinThreeMonths, ExpiryRiskGroup.NoDate], report.Groups.Select(item => item.Group));
        Assert.Equal((40m, 3), (Row(report, "FIRST").LeftQuantity, report.LaterBatches));
    }

    [Fact]
    public async Task Fast_use_leaves_nothing_and_that_is_worth_nothing()
    {
        await Base();
        await OneKilogramADay();
        await Batch(starch, "SMALL", 30, Today.AddDays(60));
        var report = await Read(await Reader());
        Assert.Equal(0m, Row(report, "SMALL").LeftQuantity);
        Assert.Equal((null, 0m, 0), (Total(report, ExpiryRiskGroup.WithinThreeMonths).Value, Total(report, ExpiryRiskGroup.WithinThreeMonths).LeftValue, Total(report, ExpiryRiskGroup.WithinThreeMonths).LeftNotCosted));
    }

    [Fact]
    public async Task A_batch_in_two_places_is_used_as_one_and_shares_what_is_left()
    {
        await Base();
        await OneKilogramADay();
        // 60 kg on the shelf and 40 kg issued to production: 100 kg less 60 days = 40 left, shared 24 and 16.
        var batch = await Batch(starch, "SPLIT", 60, Today.AddDays(60), costed: true);
        db.MaterialBatchReservedQuantities.Add(new MaterialBatchReservedQuantity { Id = Guid.NewGuid(), MaterialBatchId = batch, WarehouseId = floor.Id, UoMId = kg.Id, Quantity = 40, ProductionScheduleProductId = await Issued(starch) });
        await db.SaveChangesAsync();
        var report = await Read(await Reader());
        Assert.Equal([(false, 60m, 24m, 300m), (true, 40m, 16m, 200m)], report.Rows.OrderBy(row => row.IssuedToProduction).Select(row => (row.IssuedToProduction, row.Quantity, row.LeftQuantity!.Value, row.LeftValue!.Value)));
        Assert.Equal((1, 1250m, 500m), (report.Groups[1].Batches, report.Groups[1].Value, report.Groups[1].LeftValue));
        // One store alone shows its part of the same estimate.
        Assert.Equal(24m, Assert.Single((await Read(await Reader(), new() { WarehouseId = store.Id })).Rows).LeftQuantity);
    }

    /// <summary>A production batch whose stock request the store has completed, so its material is on the production floor.</summary>
    private async Task<Guid> Issued(Material material)
    {
        var run = Guid.NewGuid();
        db.Add(new DOMAIN.Entities.Requisitions.Requisition { Id = Guid.NewGuid(), ProductionScheduleProductId = run, RequisitionType = DOMAIN.Entities.Requisitions.RequisitionType.Stock, Status = DOMAIN.Entities.Requisitions.RequestStatus.Completed,
            Items = [new() { Id = Guid.NewGuid(), MaterialId = material.Id, UoMId = kg.Id, Status = DOMAIN.Entities.Requisitions.RequestStatus.Completed }] });
        await db.SaveChangesAsync();
        return run;
    }

    [Fact]
    public async Task Units_are_converted_and_units_that_cannot_be_give_no_estimate()
    {
        await Base();
        await OneKilogramADay();
        db.MaterialDepartments.Add(new MaterialDepartment { Id = Guid.NewGuid(), MaterialId = starch.Id, DepartmentId = tablets.Id, UoMId = gram.Id });
        await Batch(starch, "FIRST", 100, Today.AddDays(60), costed: true);
        var row = Row(await Read(await Reader()), "FIRST");
        Assert.Equal((100_000m, "g", 40_000m, 0.0125m, 1250m, 500m), (row.Quantity, row.Unit, row.LeftQuantity, row.UnitCost, row.Value, row.LeftValue));

        await Batch(starch, "PIECES", 3, Today.AddDays(90), unit: piece, costed: true);
        var report = await Read(await Reader());
        Assert.Equal((ExpiryRiskBasis.Units, null, 100m, "kg", 1250m), (Row(report, "FIRST").Basis, Row(report, "FIRST").LeftQuantity, Row(report, "FIRST").Quantity, Row(report, "FIRST").Unit, Row(report, "FIRST").Value));
        Assert.Equal((null, "Counted in pcs but costed per kg."), (Row(report, "PIECES").Value, Row(report, "PIECES").NotCosted));
    }

    [Fact]
    public async Task Too_few_days_of_records_give_no_estimate()
    {
        await Base();
        await Use(await Batch(starch, "NEW", 100, Today.AddDays(60)), 20, 12, floor);
        var report = await Read(await Reader());
        Assert.Equal((ExpiryRiskBasis.ShortRecords, null, 20m, null), (Row(report, "NEW").Basis, Row(report, "NEW").LeftQuantity, Row(report, "NEW").UsedInPeriod, Row(report, "NEW").UsePer30Days));
        Assert.True(Assert.Single(report.UsePeriods).TooShort);
    }

    [Fact]
    public async Task A_retest_date_counts_and_is_named_when_there_is_no_later_expiry_date()
    {
        await Base();
        await Batch(starch, "RETESTED", 1, Today.AddDays(-5), retest: Today.AddDays(80));
        await Batch(starch, "PLAIN", 1, Today.AddDays(70), retest: Today.AddDays(10));
        var report = await Read(await Reader());
        Assert.Equal((true, 80), (Row(report, "RETESTED").Retest, Row(report, "RETESTED").DaysLeft));
        Assert.Equal((false, 70), (Row(report, "PLAIN").Retest, Row(report, "PLAIN").DaysLeft));
    }

    [Fact]
    public async Task A_department_sees_its_own_stock_and_the_wider_key_shows_all_with_the_same_estimates()
    {
        await Base();
        await OneKilogramADay();
        await Batch(starch, "FIRST", 100, Today.AddDays(60), costed: true);
        await Batch(starch, "ELSEWHERE", 10, Today.AddDays(40), liquidStore, costed: true);
        var reader = await Reader();
        var own = await Read(reader);
        Assert.Equal(("FIRST", 40m, "Tablets"), (Assert.Single(own.Rows).BatchNumber, own.Rows[0].LeftQuantity, own.DepartmentName));
        Assert.Equal("Tablets", Assert.Single(own.Departments).Name);
        Assert.Equal("ExpiryRisk.Department", (await Report().Get(new() { DepartmentId = liquids.Id }, reader)).Error.Code);

        var wide = await Person(liquids.Id, PermissionKeys.CanViewExpiryRiskReport, PermissionKeys.CanViewExpiryAcrossDepartments);
        var all = await Read(wide);
        Assert.Equal((40m, ExpiryRiskBasis.ShortRecords), (Row(all, "FIRST").LeftQuantity, Row(all, "ELSEWHERE").Basis));
        Assert.Equal("ELSEWHERE", Assert.Single((await Read(wide, new() { DepartmentId = liquids.Id })).Rows).BatchNumber);
        Assert.Empty((await Read(wide, new() { Kind = ExpiryRiskKind.PackagingMaterial })).Rows);
    }

    [Fact]
    public async Task Nobody_reads_it_without_the_key_and_the_months_are_checked()
    {
        await Base();
        Assert.Equal("ExpiryRisk.Permission", (await Report().Get(new(), await Person(tablets.Id, PermissionKeys.CanViewExpiredStockReport))).Error.Code);
        Assert.Equal("ExpiryRisk.Permission", (await Report().Get(new(), Guid.NewGuid())).Error.Code);
        Assert.Equal("ExpiryRisk.Filter", (await Report().Get(new() { Months = 4 }, await Reader())).Error.Code);
        Assert.Equal("ExpiryRisk.Filter", (await Report().Get(new() { UseMonths = 0 }, await Reader())).Error.Code);
    }

    /// <summary>1,000 tablets in boxes of 10 received, 400 dispatched 100 days ago: 40 boxes in 100 days. 60 boxes stay, of which 5 are returned goods.</summary>
    private async Task Goods()
    {
        var product = new Product { Id = Guid.NewGuid(), Code = "FG-1", Name = "Painkiller", DepartmentId = tablets.Id };
        var packing = new ProductPacking { Id = Guid.NewGuid(), Name = "100 × 10", ProductId = product.Id, PackPerShipper = 100, PackingLists = [new() { UomId = shipper.Id, Quantity = 100, Order = 1 }, new() { UomId = box.Id, Quantity = 10, Order = 2 }] };
        var schedule = new ProductionSchedule { Id = Guid.NewGuid(), Code = "PLAN", ScheduledStartTime = Today, ScheduledEndTime = Today };
        var run = new ProductionScheduleProduct { Id = Guid.NewGuid(), ProductId = product.Id, ProductionScheduleId = schedule.Id, BatchNumber = "PK-1" };
        var record = new BatchManufacturingRecord { Id = Guid.NewGuid(), ProductionScheduleProductId = run.Id, ProductionActivityStepId = Guid.NewGuid(), BatchNumber = "PK-1", Status = BatchManufacturingStatus.Approved, ExpiryDate = Today.AddDays(50) };
        var note = new FinishedGoodsTransferNote { Id = Guid.NewGuid(), TransferNoteNumber = "T-1", BatchManufacturingRecordId = record.Id, ProductPackingId = packing.Id, ToWarehouseId = goods.Id, IsApproved = true, Approved = true, TotalQuantity = 1000, QuantityReceived = 1000, DispatchedQuantity = 400, AllocatedQuantity = 400, QuarantinedReturnQuantity = 50 };
        var sent = new DOMAIN.Entities.InventoryLedgers.InventoryLedger { Id = Guid.NewGuid(), TransactionType = "FgDispatch", ReferenceId = "W-1", FinishedGoodsTransferNoteId = note.Id, ChangeAmount = -400 };
        db.AddRange(product, packing, schedule, run, record, note, sent);
        await db.SaveChangesAsync();
        sent.CreatedAt = Today.AddDays(-100).AddHours(9);
        await db.SaveChangesAsync();
    }

    private static void CheckGoods(ExpiryRiskReportDto report)
    {
        // 0.4 boxes a day for 50 days = 20 sent, 40 left.
        var row = Row(report, "PK-1");
        Assert.Equal((ExpiryRiskKind.FinishedGoods, 60m, "packs", 40m, 12m, 40m), (row.Kind, row.Quantity, row.Unit, row.UsedInPeriod, row.UsePer30Days, row.LeftQuantity));
        Assert.Equal((null, null, "ORYX has no recorded cost for a finished batch."), (row.Value, row.LeftValue, row.NotCosted));
        Assert.Equal((5m, "Returned or set aside, waiting for a decision"), (Assert.Single(report.NotReleased, held => held.BatchNumber == "PK-1").Quantity, report.NotReleased.Single(held => held.BatchNumber == "PK-1").Reason));
    }

    [Fact]
    public async Task Finished_goods_are_counted_in_packs_against_what_was_dispatched_and_have_no_cost()
    {
        await Base();
        await Goods();
        CheckGoods(await Read(await Reader()));
    }

    /// <summary>The in-memory tests above do not prove the queries run on the real database.</summary>
    [CostingPostgresFact]
    public async Task The_same_figures_come_from_PostgreSQL()
    {
        var name = "oryx_expiry_" + Guid.NewGuid().ToString("N");
        await using var admin = new NpgsqlConnection(Environment.GetEnvironmentVariable("ORYX_COSTING_TEST_CONNECTION"));
        await admin.OpenAsync();
        await new NpgsqlCommand($"CREATE DATABASE {name}", admin).ExecuteNonQueryAsync();
        try
        {
            var connection = new NpgsqlConnectionStringBuilder(admin.ConnectionString) { Database = name, Pooling = false }.ConnectionString;
            db = new(new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(connection).Options, actor);
            await db.Database.EnsureCreatedAsync();
            await db.Database.OpenConnectionAsync();
            // Only the records this report reads are seeded, so their unrelated parents are not enforced.
            await db.Database.ExecuteSqlRawAsync("SET session_replication_role = replica");
            await Starch();
            var materials = await Read(await Reader(), new() { Kind = ExpiryRiskKind.RawMaterial });
            Assert.Equal(4, materials.Rows.Count);
            var batch = await Batch(foil, "ISSUED", 0, Today.AddDays(45), unit: piece);
            db.MaterialBatchReservedQuantities.Add(new MaterialBatchReservedQuantity { Id = Guid.NewGuid(), MaterialBatchId = batch, WarehouseId = floor.Id, UoMId = piece.Id, Quantity = 9, ProductionScheduleProductId = await Issued(foil) });
            await db.SaveChangesAsync();
            Assert.Equal((true, 9m), (Row(await Read(await Reader(), new() { WarehouseId = floor.Id }), "ISSUED").IssuedToProduction, Row(await Read(await Reader()), "ISSUED").Quantity));
            await db.MaterialBatchReservedQuantities.IgnoreQueryFilters().ExecuteDeleteAsync();
            CheckStarch(await Read(await Reader()));
            await Goods();
            CheckGoods(await Read(await Person(liquids.Id, PermissionKeys.CanViewExpiryRiskReport, PermissionKeys.CanViewExpiryAcrossDepartments)));
        }
        finally
        {
            await db.DisposeAsync();
            await new NpgsqlCommand($"DROP DATABASE IF EXISTS {name} WITH (FORCE)", admin).ExecuteNonQueryAsync();
        }
    }

    [Fact]
    public void The_address_asks_for_its_own_key_which_is_registered_once_and_opens_nothing_else()
    {
        var method = typeof(ExpiryRiskReportController).GetMethod(nameof(ExpiryRiskReportController.GetExpiryRiskReport))!;
        Assert.Equal(PermissionKeys.CanViewExpiryRiskReport, Assert.Single(method.GetCustomAttributes<AuthorizeAttribute>()).Policy);
        Assert.Null(method.GetCustomAttribute<AllowAnonymousAttribute>());
        Assert.Equal(PermissionModules.Reports, Assert.Single(PermissionUtils.GeneratePermissions(), item => item.Key == PermissionKeys.CanViewExpiryRiskReport).Module);
        Assert.DoesNotContain(PermissionKeys.CanViewExpiryRiskReport, ReportPermissions.Hub);
    }

    [Fact]
    public void Use_never_comes_from_a_batch_after_it_expired()
    {
        // 2 a day. The first lasts 5 days of its 10: all used. The second then has 20 - 5 = 15 days: 30 of 40 used. The third has 1 day left: 2 used.
        Assert.Equal([0m, 10m, 98m], ExpiryRiskEstimate.Left([(10, 10), (40, 20), (100, 21)], 2));
        // An expired batch gives nothing; an undated one is used last.
        Assert.Equal([5m, 0m], ExpiryRiskEstimate.Left([(5, 0), (7, null)], 1));
        Assert.Equal([5m], ExpiryRiskEstimate.Left([(5, 30)], 0));
    }
}
