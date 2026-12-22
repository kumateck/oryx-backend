using DOMAIN.Entities.BinCards;
using AutoMapper;
using APP.Repository;
using APP.Utils;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.CommercialTransactions;
using DOMAIN.Entities.Customers;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.FinishedGoods;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.Permissions;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.Products.Production;
using DOMAIN.Entities.ProductionSchedules;
using DOMAIN.Entities.Reports.FinishedGoodsTransferNotes;
using DOMAIN.Entities.InventoryLedgers;
using DOMAIN.Entities.Roles;
using DOMAIN.Entities.Shipping;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SHARED;
using SHARED.Services.Identity;
using Xunit;

namespace APP.Tests.Reporting;

/// <summary>The monthly report by department and the finished goods dashboard.</summary>
public class FinishedGoodsActivityTests
{
    private sealed class Actor : ICurrentUserService
    {
        public Guid? UserId => null;
        public Guid? DepartmentId => null;
        public string DepartmentType => "NonProduction";
    }
    private static ApplicationDbContext Memory() => new(new DbContextOptionsBuilder<ApplicationDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, new Actor());
    private static ReportRepository Repository(ApplicationDbContext db) => new(db, null!, null!, NullLogger<ReportRepository>.Instance);
    private static DateTime Utc(int month, int day) => new(2026, month, day, 9, 0, 0, DateTimeKind.Utc);
    private static FinishedGoodsTransfersByDepartmentFilter November(Guid? department = null) => new() { Year = 2026, Month = 11, DepartmentId = department };

    private static async Task<(User Actor, Department Tablets, Department Liquids)> Seed(ApplicationDbContext db, bool granted = true, bool production = false)
    {
        var tablets = new Department { Id = Guid.NewGuid(), Name = "Tablets", Type = DepartmentType.Production };
        var liquids = new Department { Id = Guid.NewGuid(), Name = "Liquids", Type = DepartmentType.Production };
        var store = new Department { Id = Guid.NewGuid(), Name = "Finished goods", Type = DepartmentType.NonProduction };
        db.Departments.AddRange(tablets, liquids, store);
        var actor = new User { Id = Guid.NewGuid(), UserName = "store", FirstName = "Store", LastName = "Keeper", DepartmentId = production ? tablets.Id : store.Id };
        db.Users.Add(actor);
        if (granted)
        {
            const string key = PermissionKeys.CanViewFinishedGoodsTransferByDepartmentReport;
            var role = new Role { Id = Guid.NewGuid(), Name = "Reports" }; db.Roles.Add(role);
            db.UserRoles.Add(new IdentityUserRole<Guid> { RoleId = role.Id, UserId = actor.Id });
            var claim = new IdentityRoleClaim<Guid> { RoleId = role.Id, ClaimType = AppConstants.Permission, ClaimValue = key };
            db.RoleClaims.Add(claim); await db.SaveChangesAsync();
            db.PermissionTypes.Add(new PermissionType { Id = Guid.NewGuid(), RoleClaimId = claim.Id, Key = key, Type = "View" });
        }
        await db.SaveChangesAsync();
        return (actor, tablets, liquids);
    }

    private static readonly UnitOfMeasure Shipper = new() { Id = Guid.NewGuid(), Name = "Shipper", Symbol = "shp" };
    private static readonly UnitOfMeasure Box = new() { Id = Guid.NewGuid(), Name = "Box", Symbol = "box" };

    /// <summary>A batch of a product packed 100 boxes to a shipper, 10 units to a box.</summary>
    private static BatchManufacturingRecord Batch(ApplicationDbContext db, Department department, string name, out ProductPacking packing)
    {
        if (db.Entry(Shipper).State == EntityState.Detached && !db.UnitOfMeasures.Any(unit => unit.Id == Shipper.Id)) { db.UnitOfMeasures.AddRange(Shipper, Box); db.SaveChanges(); }
        var product = new Product { Id = Guid.NewGuid(), Code = name[..2], Name = name, DepartmentId = department.Id };
        packing = new ProductPacking { Id = Guid.NewGuid(), Name = "100 × 10", Product = product, PackPerShipper = 100,
            PackingLists = [new() { UomId = Shipper.Id, Quantity = 100, Order = 1 }, new() { UomId = Box.Id, Quantity = 10, Order = 2 }] };
        db.ProductPackings.Add(packing);
        var run = new ProductionScheduleProduct { Id = Guid.NewGuid(), Product = product, BatchNumber = name,
            ProductionSchedule = new ProductionSchedule { Id = Guid.NewGuid(), Code = "PLAN", ScheduledStartTime = Utc(11, 1), ScheduledEndTime = Utc(11, 5) } };
        var record = new BatchManufacturingRecord { Id = Guid.NewGuid(), ProductionScheduleProduct = run, BatchNumber = name, Status = BatchManufacturingStatus.Approved, ExpiryDate = DateTime.UtcNow.AddYears(2),
            ProductionActivityStep = new ProductionActivityStep { Id = Guid.NewGuid(), Operation = new Operation { Id = Guid.NewGuid(), Name = "BMR issue" },
                ProductionActivity = new ProductionActivity { Id = Guid.NewGuid(), ProductionScheduleProduct = run } } };
        db.BatchManufacturingRecords.Add(record);
        return record;
    }

    private static FinishedGoodsTransferNote Transfer(ApplicationDbContext db, BatchManufacturingRecord batch, ProductPacking packing, DateTime sent, decimal packs, decimal? received = null,
        decimal damaged = 0, decimal noLabel = 0)
    {
        var note = new FinishedGoodsTransferNote { Id = Guid.NewGuid(), BatchManufacturingRecord = batch, ProductPacking = packing, CreatedAt = sent, TotalQuantity = packs * 10,
            IsApproved = received.HasValue, Approved = received.HasValue, QuantityReceived = (received ?? 0) * 10, DamagedAtReceipt = damaged * 10, NoLabelAtReceipt = noLabel * 10 };
        db.FinishedGoodsTransferNotes.Add(note);
        return note;
    }

    /// <summary>Saving stamps a new record with the current time, so the day each transfer was sent is put back.</summary>
    private static async Task Save(ApplicationDbContext db)
    {
        var sent = db.ChangeTracker.Entries<FinishedGoodsTransferNote>().Select(entry => (entry.Entity, entry.Entity.CreatedAt)).ToList();
        await db.SaveChangesAsync();
        foreach (var (note, date) in sent) note.CreatedAt = date;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
    }

    [Fact]
    public async Task Each_departments_month_is_counted_in_packs_and_every_pack_sent_is_accounted_for()
    {
        await using var db = Memory();
        var (_, tablets, liquids) = await Seed(db);
        var batch = Batch(db, tablets, "T001", out var packing);
        var syrup = Batch(db, liquids, "L001", out var bottle);
        // 1,000 sent: 850 into stock, 100 damaged, 30 without a label, 20 short.
        var original = Transfer(db, batch, packing, Utc(11, 1), 1000, 850, 100, 30);
        Transfer(db, batch, packing, Utc(11, 30), 250);
        Transfer(db, syrup, bottle, Utc(11, 12), 500, 500);
        // Outside the month, or sent by mistake and returned.
        Transfer(db, batch, packing, Utc(10, 31), 70, 70);
        Transfer(db, batch, packing, Utc(12, 1), 80);
        Transfer(db, batch, packing, Utc(11, 8), 90).ReturnedAt = Utc(11, 9);
        // The damaged shipper is sent again: not counted as made twice.
        var back = new FinishedGoodsRepackaging { Id = Guid.NewGuid(), Code = "RPK-1", FinishedGoodsTransferNote = original, BatchManufacturingRecord = batch, DepartmentId = tablets.Id,
            DamagedQuantity = 1000, NoLabelQuantity = 300, UnitsPerPack = 10 };
        db.FinishedGoodsRepackagings.Add(back);
        Transfer(db, batch, packing, Utc(11, 20), 100, 100).Repackaging = back;
        await Save(db);

        var rows = (await Repository(db).GetFinishedGoodsDashboard(new() { StartDate = Utc(11, 1), EndDate = Utc(11, 30) })).Value.Transfers;
        Assert.Equal(["Liquids", "Tablets"], rows.Select(item => item.DepartmentName));
        var row = rows[1];
        Assert.Equal((1250m, 850m, 130m, 20m, 250m, 100m), (row.Transferred, row.Received, row.SentBack, row.NotReceived, row.AwaitingReceipt, row.Resent));
        Assert.Equal((1, 3, 100m), (row.Batches, row.Transfers, row.PacksPerShipper));
        Assert.All(rows, item => Assert.Equal(item.Transferred, item.Received + item.SentBack + item.NotReceived + item.AwaitingReceipt));
    }

    private static void Load(ApplicationDbContext db, FinishedGoodsTransferNote note, Customer customer, DateTime loaded, decimal packs, bool unloaded = false) =>
        db.LoadingRecords.Add(new LoadingRecord { Id = Guid.NewGuid(), Code = "LD-" + Guid.NewGuid().ToString("N")[..6], Customer = customer, CompletedAt = loaded,
            CommercialTransaction = new CommercialTransaction { Id = Guid.NewGuid(), Code = "CT-" + Guid.NewGuid().ToString("N")[..6], Customer = customer }, DeletedAt = unloaded ? loaded : null,
            LoadingSupervisorId = db.Users.Local.First().Id, Lines = [new LoadingRecordLine { Id = Guid.NewGuid(), FinishedGoodsTransferNote = note, ProductId = note.ProductPacking.ProductId, ProductPackingId = note.ProductPackingId,
                AllocateProductionOrder = new DOMAIN.Entities.ProductionOrders.AllocateProductionOrder { Id = Guid.NewGuid(), Code = "PL-" + Guid.NewGuid().ToString("N")[..6] }, PlannedPacks = packs, LoadedPacks = packs, UnitsPerPack = 10 }] });

    private static void Change(ApplicationDbContext db, FinishedGoodsTransferNote note, string type, decimal packs, string reference = "ref") =>
        db.InventoryLedgers.Add(new InventoryLedger { Id = Guid.NewGuid(), TransactionType = type, ReferenceId = reference, FinishedGoodsTransferNoteId = note.Id, ChangeAmount = packs * 10 });

    [Fact]
    public async Task The_month_shows_what_was_received_which_customer_it_went_to_and_what_stayed()
    {
        await using var db = Memory();
        var (actor, tablets, liquids) = await Seed(db);
        await db.Users.LoadAsync();
        var tpl = new Customer { Id = Guid.NewGuid(), Name = "Tobinco" }; var export = new Customer { Id = Guid.NewGuid(), Name = "Export" };
        var batch = Batch(db, tablets, "T001", out var packing);
        var second = Batch(db, liquids, "L001", out var bottle);
        var november = Transfer(db, batch, packing, Utc(11, 3), 1250, 1250);
        // Sent in October but received in November: the month it was received counts.
        var late = Transfer(db, batch, packing, Utc(10, 31), 200, 200); late.AcceptedAt = Utc(11, 28);
        var october = Transfer(db, second, bottle, Utc(10, 5), 900, 900);
        var back = new FinishedGoodsRepackaging { Id = Guid.NewGuid(), Code = "RPK-1", FinishedGoodsTransferNote = november, BatchManufacturingRecord = batch, DepartmentId = tablets.Id, DamagedQuantity = 500, UnitsPerPack = 10 };
        db.FinishedGoodsRepackagings.Add(back);
        var again = Transfer(db, batch, packing, Utc(11, 20), 50, 50); again.Repackaging = back;
        Load(db, november, tpl, Utc(11, 6), 700); Load(db, november, export, Utc(11, 9), 300); Load(db, november, tpl, Utc(12, 1), 100); Load(db, november, export, Utc(11, 10), 99, unloaded: true);
        Load(db, october, export, Utc(10, 20), 400); Load(db, october, export, Utc(11, 2), 230); Load(db, again, export, Utc(11, 25), 50);
        Change(db, november, "FgReceipt", 1250); Change(db, november, "FgLoadingDamage", -20); november.AdjustmentQuantity = -200;
        // Used up before November, so not listed.
        Transfer(db, second, bottle, Utc(9, 5), 60, 60).DispatchedQuantity = 600;
        await Save(db);
        // Saving stamps the day; the damage happened in the month.
        foreach (var entry in db.InventoryLedgers) entry.CreatedAt = Utc(11, 6);
        await db.SaveChangesAsync(); db.ChangeTracker.Clear();

        var report = (await Repository(db).GetFinishedGoodsTransfersByDepartment(November(), actor.Id)).Value;
        Assert.Equal(["Export", "Tobinco"], report.Customers.Select(customer => customer.Name));
        Assert.Equal(["Liquids", "Tablets"], report.Departments.Select(department => department.DepartmentName));
        decimal To(FinishedGoodsMonthRowDto row, Customer customer) => row.Loaded.Where(load => load.CustomerId == customer.Id).Sum(load => load.Packs);
        var earlier = Assert.Single(report.Departments[0].Rows);
        // 900 received in October and 400 loaded then: 500 brought in, 230 loaded, 270 still in stock.
        Assert.Equal((FinishedGoodsMonthSection.EarlierStock, 500m, 0m, 230m, 0m, 270m), (earlier.Section, earlier.Packs, To(earlier, tpl), To(earlier, export), earlier.OtherChanges, earlier.Warehouse));
        Assert.Null(report.Departments[0].FirstReceivedAt);
        var month = report.Departments[1];
        Assert.Equal([FinishedGoodsMonthSection.Received, FinishedGoodsMonthSection.Reworked], month.Rows.Select(row => row.Section));
        var row = month.Rows[0];
        // 1,450 received; 700 to TPL, 300 to export, 20 damaged at loading, so 430 stayed. December's loading is next month's.
        Assert.Equal((1, 1450m, 700m, 300m, -20m, 430m), (row.Batches, row.Packs, To(row, tpl), To(row, export), row.OtherChanges, row.Warehouse));
        Assert.Equal((50m, 50m, 0m), (month.Rows[1].Packs, To(month.Rows[1], export), month.Rows[1].Warehouse));
        Assert.Equal((Utc(11, 3), Utc(11, 28)), (month.FirstReceivedAt, month.LastReceivedAt));
        Assert.Equal((Utc(11, 9), Utc(11, 25)), month.Loadings.Where(load => load.CustomerId == export.Id).Select(load => (load.FirstLoadedAt, load.LastLoadedAt)).Single());

        var december = (await Repository(db).GetFinishedGoodsTransfersByDepartment(new() { Year = 2026, Month = 12, DepartmentId = tablets.Id }, actor.Id)).Value;
        // The 430 left in November opens December: 100 loaded, and the rest is today's stock.
        var carried = Assert.Single(Assert.Single(december.Departments).Rows);
        Assert.Equal((FinishedGoodsMonthSection.EarlierStock, 430m, 100m, 330m), (carried.Section, carried.Packs, To(carried, tpl), carried.Warehouse));
    }

    [Fact]
    public async Task The_report_needs_its_key_and_a_month_and_production_sees_only_its_own_department()
    {
        await using (var db = Memory())
        {
            var (actor, _, _) = await Seed(db, granted: false);
            Assert.Equal(ErrorType.Forbidden, Assert.Single((await Repository(db).GetFinishedGoodsTransfersByDepartment(November(), actor.Id)).Errors).Type);
        }
        await using (var db = Memory())
        {
            var (actor, tablets, liquids) = await Seed(db, production: true);
            Transfer(db, Batch(db, tablets, "T001", out var packing), packing, Utc(11, 2), 10, 10);
            Transfer(db, Batch(db, liquids, "L001", out var bottle), bottle, Utc(11, 2), 10, 10);
            await Save(db);
            Assert.Equal("Tablets", Assert.Single((await Repository(db).GetFinishedGoodsTransfersByDepartment(November(), actor.Id)).Value.Departments).DepartmentName);
            Assert.Equal(ErrorType.Forbidden, Assert.Single((await Repository(db).GetFinishedGoodsTransfersByDepartment(November(liquids.Id), actor.Id)).Errors).Type);
            Assert.Equal(ErrorType.Validation, Assert.Single((await Repository(db).GetFinishedGoodsTransfersByDepartment(new() { Year = 2026 }, actor.Id)).Errors).Type);
        }
    }

    [Fact]
    public async Task The_dashboard_counts_what_waits_now_and_what_was_sent_in_the_period()
    {
        await using var db = Memory();
        var (_, tablets, _) = await Seed(db);
        var batch = Batch(db, tablets, "T001", out var packing);
        var received = Transfer(db, batch, packing, Utc(11, 3), 1000, 850, 100, 30);
        received.AllocatedQuantity = 2000; received.DispatchedQuantity = 500;
        Transfer(db, batch, packing, Utc(10, 3), 250);
        db.FinishedGoodsRepackagings.Add(new FinishedGoodsRepackaging { Id = Guid.NewGuid(), Code = "RPK-1", FinishedGoodsTransferNote = received, BatchManufacturingRecord = batch,
            DepartmentId = tablets.Id, DamagedQuantity = 1000, NoLabelQuantity = 300, UnitsPerPack = 10 });
        var customer = new Customer { Id = Guid.NewGuid(), Name = "Tobinco" };
        foreach (var status in new[] { CommercialTransactionStatus.AwaitingApproval, CommercialTransactionStatus.Rejected, CommercialTransactionStatus.RecostRequired, CommercialTransactionStatus.Cancelled })
            db.CommercialTransactions.Add(new CommercialTransaction { Id = Guid.NewGuid(), Code = status.ToString(), Customer = customer, Status = status });
        await Save(db);

        var board = (await Repository(db).GetFinishedGoodsDashboard(new() { StartDate = Utc(11, 1), EndDate = Utc(11, 30) })).Value;
        Assert.Equal((1, 250m), (board.TransfersAwaitingReceipt, board.PacksAwaitingReceipt));
        Assert.Equal((1, 130m), (board.RepackagingOpen, board.PacksToRepackage));
        Assert.Equal((1, 2, 0), (board.OrdersAwaitingApproval, board.OrdersToCostAgain, board.OrdersReadyToLoad));
        Assert.Equal(1000m, Assert.Single(board.Transfers).Transferred);
        // 850 received less 50 dispatched: 800 on hand, 150 still promised to packing lists.
        var stock = Assert.Single(board.Stock);
        Assert.Equal((800m, 150m, 650m, 8m, 0m), (stock.OnHand, stock.Reserved, stock.Available, stock.Shippers, stock.Loose));
        Assert.Equal(1250m, Assert.Single((await Repository(db).GetFinishedGoodsDashboard(new())).Value.Transfers).Transferred);
    }

    /// <summary>The in-memory tests above do not prove the queries run on the real database.</summary>
    [FinishedGoods.FinishedGoodsPostgresFact]
    public async Task The_queries_run_on_PostgreSQL()
    {
        var server = Environment.GetEnvironmentVariable("ORYX_FG_TEST_CONNECTION")!;
        var connection = new Npgsql.NpgsqlConnectionStringBuilder(server) { Database = "oryx_fg_activity_" + Guid.NewGuid().ToString("N"), Pooling = false }.ConnectionString;
        await using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(connection).Options, new Actor());
        try
        {
            await db.Database.EnsureCreatedAsync();
            var (actor, tablets, _) = await Seed(db);
            Assert.Empty((await Repository(db).GetFinishedGoodsTransfersByDepartment(November(tablets.Id), actor.Id)).Value.Departments);
            var board = (await Repository(db).GetFinishedGoodsDashboard(new() { StartDate = new DateTime(2026, 11, 1), EndDate = new DateTime(2026, 11, 30) })).Value;
            Assert.Equal((0, 0, 0m), (board.PackingListsToCost, board.RepackagingOpen, board.DispatchedPacks));
            // The bin card: newest movement first, for one batch, and found by its batch number.
            var one = Batch(db, tablets, "Paracetamol", out _); var other = Batch(db, tablets, "Ibuprofen", out _);
            one.BatchNumber = "PC-001"; other.BatchNumber = "IB-002";
            other.ProductionScheduleProductId = one.ProductionScheduleProductId; other.ProductionScheduleProduct = one.ProductionScheduleProduct;
            // Saving stamps the time, so each movement is saved on its own.
            foreach (var (batch, day) in new[] { (one, 1), (other, 2), (one, 3) })
            {
                db.ProductBinCardInformation.Add(new() { BatchId = batch.Id, Description = $"Day {day}", QuantityReceived = day });
                await db.SaveChangesAsync();
            }
            var mapper = new MapperConfiguration(config => config.CreateMap<ProductBinCardInformation, ProductBinCardInformationDto>().ForMember(card => card.Batch, map => map.Ignore()).ForMember(card => card.UoM, map => map.Ignore())).CreateMapper();
            var store = new WarehouseRepository(db, mapper, null!, NullLogger<WarehouseRepository>.Instance);
            async Task<string> Card(string search, Guid? batchId) => string.Join(",", (await store.GetProductBinCardInformation(1, 10, search, one.ProductionScheduleProduct.ProductId, batchId)).Value.Data.Select(entry => entry.Description));
            Assert.Equal(("Day 3,Day 2,Day 1", "Day 3,Day 1", "Day 2"), (await Card(null!, null), await Card(null!, one.Id), await Card("IB-002", null)));
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }
}
