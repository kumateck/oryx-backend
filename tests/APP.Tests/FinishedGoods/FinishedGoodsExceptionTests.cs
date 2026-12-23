using System.Reflection;
using API.Controllers;
using APP.Services.Authorization;
using APP.Services.FinishedGoods;
using APP.Tests.ApprovedVendorLists;
using APP.Utils;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.CommercialTransactions;
using DOMAIN.Entities.Customers;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.FinishedGoods;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.Permissions;
using DOMAIN.Entities.ProductionOrders;
using DOMAIN.Entities.ProductionSchedules;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.Products.Production;
using DOMAIN.Entities.Roles;
using DOMAIN.Entities.Shipping;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SHARED;
using Xunit;

namespace APP.Tests.FinishedGoods;

/// <summary>
/// Returns, rework and customer transfers. B-1 has 30 packs of 100 tablets dispatched to First (28 confirmed on its waybill) and
/// 20 free in the store; an older packing list sent Second 10 packs of the same batch.
/// </summary>
public sealed class FinishedGoodsExceptionTests
{
    private readonly AvlActor actor = new();
    private ApplicationDbContext db;
    private int claim;
    private readonly Guid first = Guid.NewGuid(), second = Guid.NewGuid(), third = Guid.NewGuid(), note = Guid.NewGuid(), batch = Guid.NewGuid(), list = Guid.NewGuid(), oldList = Guid.NewGuid(),
        tablets = Guid.NewGuid(), liquids = Guid.NewGuid(), supervisor = Guid.NewGuid();
    private static readonly string[] Everything = [PermissionKeys.CanLogFinishedGoodsException, PermissionKeys.CanCancelFinishedGoodsException, PermissionKeys.CanSendExceptionForRepackaging, PermissionKeys.CanAuthorizeExceptionRework,
        PermissionKeys.CanDestroyExceptionGoods, PermissionKeys.CanCompleteReturnRepackaging, PermissionKeys.CanLogCustomerStockTransfer, PermissionKeys.CanLoadFinishedGoods, PermissionKeys.CanUnloadFinishedGoods,
        PermissionKeys.CanDispatchFinishedGoods, PermissionKeys.CanDeliverFinishedGoods, PermissionKeys.CanCreateProductRecall, PermissionKeys.CanDisposeProductRecallRecovery];

    public FinishedGoodsExceptionTests() => db = new(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, actor);

    private FinishedGoodsExceptions Exceptions => new(db);
    private CustomerStockTransfers Transfers => new(db);

    private async Task<Guid> Person(Guid? department, params string[] keys)
    {
        var id = Guid.NewGuid(); var role = Guid.NewGuid();
        db.Users.Add(new User { Id = id, UserName = id.ToString(), FirstName = "Ama", LastName = "Mensah", DepartmentId = department });
        db.Roles.Add(new Role { Id = role, Name = role.ToString() });
        db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = id, RoleId = role });
        foreach (var key in keys)
        {
            var number = ++claim;
            db.RoleClaims.Add(new IdentityRoleClaim<Guid> { Id = number, RoleId = role, ClaimType = AppConstants.Permission, ClaimValue = key });
            db.PermissionTypes.Add(new PermissionType { Id = Guid.NewGuid(), RoleClaimId = number, Key = key, Type = "Edit" });
        }
        await db.SaveChangesAsync();
        actor.Current = id;
        return id;
    }

    private async Task Seed(params string[] keys)
    {
        var unit = new UnitOfMeasure { Id = Guid.NewGuid(), Name = "Tablet", Symbol = "tablet" };
        var product = new Product { Id = Guid.NewGuid(), Name = "Example tablets", Code = "P-1", DepartmentId = tablets, BaseUomId = unit.Id, BaseQuantity = 1 };
        var packing = new ProductPacking { Id = Guid.NewGuid(), ProductId = product.Id, Name = "100 tablets", PackPerShipper = 20, BasePackingUomId = unit.Id };
        var scheduled = new ProductionScheduleProduct { Id = Guid.NewGuid(), ProductId = product.Id };
        var order = new ProductionOrder { Id = Guid.NewGuid(), Code = "PO-1", CustomerId = first };
        var oldOrder = new ProductionOrder { Id = Guid.NewGuid(), Code = "PO-2", CustomerId = second };
        AllocateProductionOrder Packing(Guid id, string code, Guid orderId, decimal packs) => new()
        {
            Id = id, Code = code, ProductionOrderId = orderId, DispatchedAt = DateTime.UtcNow.AddDays(-9),
            Products = [new() { ProductId = product.Id, ProductPackingId = packing.Id, FulfilledQuantities = [new() { FinishedGoodsTransferNoteId = note, Quantity = packs, YieldQuantity = packs * 100, UnitsPerPack = 100 }] }],
        };
        var transaction = new CommercialTransaction { Id = Guid.NewGuid(), Code = "CT-1", CustomerId = first, Status = CommercialTransactionStatus.Approved, InvoiceCode = "NT/0011226", InvoiceGeneratedAt = DateTime.UtcNow,
            Lines = [new() { Id = Guid.NewGuid(), AllocateProductionOrderId = list, ProductId = product.Id, ProductPackingId = packing.Id, Quantity = 30, UnitPrice = 10, Amount = 300 }] };
        var loaded = new LoadingRecordLine { Id = Guid.NewGuid(), AllocateProductionOrderId = list, ProductId = product.Id, ProductPackingId = packing.Id, FinishedGoodsTransferNoteId = note, PlannedPacks = 30, LoadedPacks = 30, UnitsPerPack = 100 };
        var loading = new LoadingRecord { Id = Guid.NewGuid(), Code = "LD-1", CommercialTransactionId = transaction.Id, CustomerId = first, LoadingSupervisorId = supervisor, Lines = [loaded] };
        db.AddRange(unit, new Department { Id = tablets, Name = "Tablet", Type = DepartmentType.Production }, new Department { Id = liquids, Name = "Liquid", Type = DepartmentType.Production }, product, packing, scheduled,
            new Customer { Id = first, Name = "First Customer", Phone = "0200" }, new Customer { Id = second, Name = "Second Customer" }, new Customer { Id = third, Name = "Third Customer", Phone = "0300" }, order, oldOrder,
            new BatchManufacturingRecord { Id = batch, ProductionScheduleProductId = scheduled.Id, BatchNumber = "B-1", Status = BatchManufacturingStatus.Approved, ExpiryDate = DateTime.UtcNow.AddYears(1) },
            new FinishedGoodsTransferNote { Id = note, BatchManufacturingRecordId = batch, TransferNoteNumber = "FGTN-1", TotalQuantity = 6000, QuantityReceived = 6000, QuantityPerPack = 100, ProductPackingId = packing.Id,
                UoMId = unit.Id, IsApproved = true, Approved = true, AllocatedQuantity = 4000, DispatchedQuantity = 4000 },
            Packing(list, "PL-1", order.Id, 30), Packing(oldList, "PL-2", oldOrder.Id, 10), transaction, loading,
            new ShipmentWaybill { Id = Guid.NewGuid(), Code = "WB-1", LoadingRecordId = loading.Id, Status = ShipmentWaybillStatus.Delivered, DispatchedAt = DateTime.UtcNow.AddDays(-9), PodRecordedAt = DateTime.UtcNow.AddDays(-8),
                Lines = [new() { Id = Guid.NewGuid(), LoadingRecordLineId = loaded.Id, LoadedPacks = 30, DeliveredPacks = 28 }] },
            new ProductionOrderWaybill { Id = Guid.NewGuid(), Code = "WB-OLD", AllocateProductionOrderId = oldList },
            new User { Id = supervisor, UserName = "supervisor", FirstName = "Kofi", LastName = "Owusu" });
        await db.SaveChangesAsync();
        await Person(null, keys.Length == 0 ? Everything : keys);
        db.ChangeTracker.Clear();
    }

    private Task<Result<Guid>> Log(decimal packs, FinishedGoodsExceptionType type = FinishedGoodsExceptionType.CustomerReturn, Guid? customer = null, bool stock = false, Guid? from = null) => Exceptions.Log(new()
    {
        Type = type, FinishedGoodsTransferNoteId = note, CustomerId = stock ? null : customer ?? first, PackingListId = from, Packs = packs, Reason = " Torn cartons ", Notes = "Seen at the gate",
    });
    private async Task<Guid> Logged(decimal packs, FinishedGoodsExceptionType type = FinishedGoodsExceptionType.CustomerReturn, Guid? customer = null, bool stock = false, Guid? from = null)
    {
        var result = await Log(packs, type, customer, stock, from);
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Description : "");
        db.ChangeTracker.Clear();
        return result.Value;
    }
    private async Task Done(Task<Result> task) { var result = await task; Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Description : ""); db.ChangeTracker.Clear(); }
    private Task<FinishedGoodsTransferNote> Stock() => db.FinishedGoodsTransferNotes.IgnoreAutoIncludes().AsNoTracking().SingleAsync(item => item.Id == note);
    private async Task<FinishedGoodsExceptionDto> Read(Guid id) => (await Exceptions.Get(id)).Value;
    private async Task<CustomerHoldingDto> Has(Guid customer) => (await Exceptions.History(batch)).Value.Holdings.SingleOrDefault(item => item.CustomerId == customer);
    private Task<Result> Transfer(decimal packs, Guid from, Guid to, DateTime? at = null) => Wrap(Transfers.Log(new() { FinishedGoodsTransferNoteId = note, FromCustomerId = from, ToCustomerId = to, Packs = packs, TransferredAt = at ?? DateTime.UtcNow, Reference = "DOC-7" }));
    private async Task<Result> Wrap(Task<Result<Guid>> task) { var result = await task; db.ChangeTracker.Clear(); return result.IsSuccess ? Result.Success() : Result.Failure(result.Error); }

    [Fact]
    public async Task A_batch_number_finds_the_batch_and_everything_about_it()
    {
        await Seed();
        Assert.Empty(await Exceptions.Batches(" "));
        var found = Assert.Single(await Exceptions.Batches(" b-1 "));
        Assert.Equal((batch, "Example tablets", "Tablet"), (found.BatchManufacturingRecordId, found.ProductName, found.DepartmentName));
        var history = (await Exceptions.History(batch)).Value;
        Assert.Equal((20m, 0m, 0m, 20m), (history.Stocks.Single().FreePacks, history.Stocks.Single().ReservedPacks, history.Stocks.Single().RestrictedPacks, history.Stocks.Single().PacksPerShipper!.Value));
        var mine = history.Consignments.Single(row => row.CustomerId == first);
        Assert.Equal(("First Customer", "PL-1", "LD-1", "WB-1", "NT/0011226", 30m, 28m), (mine.CustomerName, mine.PackingListCode, mine.LoadingCode, mine.WaybillCode, mine.InvoiceNumber, mine.DispatchedPacks, mine.ReceivedPacks));
        Assert.Equal(("PL-2", "WB-OLD", 10m), (history.Consignments.Single(row => row.CustomerId == second).PackingListCode, history.Consignments.Single(row => row.CustomerId == second).WaybillCode, history.Consignments.Single(row => row.CustomerId == second).ReceivedPacks));
        Assert.Equal((28m, 30m), (history.Holdings.Single(row => row.CustomerId == first).HeldPacks, history.Holdings.Single(row => row.CustomerId == first).RefusablePacks));
    }

    private async Task RepackagedAndSentBack()
    {
        var id = await Logged(10, from: list);
        var stock = await Stock();
        Assert.Equal((2000m, 1000m, 3000m), (stock.RemainingQuantity, stock.QuarantinedReturnQuantity, stock.PhysicalQuantity));
        Assert.Equal((FinishedGoodsExceptionStatus.Restricted, "WB-1", "Torn cartons"), ((await Read(id)).Status, (await Read(id)).OriginalWaybill, (await Read(id)).Reason));
        Assert.Equal(18m, (await Has(first)).HeldPacks);

        await Done(Exceptions.Repackage(id, new() { Packs = 8 }));
        var record = await db.FinishedGoodsRepackagings.AsNoTracking().SingleAsync();
        Assert.Equal((FinishedGoodsRepackagingSource.CustomerReturn, 800m, (Guid?)tablets, false), (record.Source, record.Quantity, record.DepartmentId, record.Rework));
        var shown = (await new FinishedGoodsRepackagings(db).List(true, null, null, 1, 20, "b-1")).Data.Single();
        Assert.Equal(("First Customer", 800m), (shown.CustomerName, shown.RemainingQuantity));
        // A customer's packs never return on a transfer note.
        Assert.Equal("Repackaging.Customer", (await FinishedGoodsRepackagings.ForResend(db, record.Id, batch, 800)).Error.Code);
        Assert.Equal("Repackaging.Notes", (await Exceptions.Complete(record.Id, new() { RepackedPacks = 6 })).Error.Code);
        Assert.Equal("Repackaging.Quantity", (await Exceptions.Complete(record.Id, new() { RepackedPacks = 9 })).Error.Code);
        await Done(Exceptions.Complete(record.Id, new() { RepackedPacks = 6, Notes = "Two were wet" }));
        Assert.Equal("Repackaging.Complete", (await Exceptions.Complete(record.Id, new() { RepackedPacks = 6 })).Error.Code);
        Assert.Empty((await new FinishedGoodsRepackagings(db).List(true, null, null, 1, 20, null)).Data);
        Assert.Single((await new FinishedGoodsRepackagings(db).List(false, null, null, 1, 20, null)).Data);
        Assert.Equal((4m, 0m, 6m), ((await Read(id)).RestrictedPacks, (await Read(id)).WithDepartmentPacks, (await Read(id)).ReadyPacks));

        Assert.Equal(id, Assert.Single(await Exceptions.Ready(first)).Id);
        LoadReturnedGoodsRequest Vehicle(Guid customer, decimal packs) => new() { CustomerId = customer, Vehicle = "GT 1", DriverName = "Yaw", DriverPhone = "02", LoadingSupervisorId = supervisor, Lines = [new() { ExceptionId = id, Packs = packs }] };
        Assert.Equal("Loading.Customer", (await Exceptions.Load(Vehicle(second, 6))).Error.Code);
        Assert.Equal("Loading.Packs", (await Exceptions.Load(Vehicle(first, 7))).Error.Code);
        var withdrawn = (await Exceptions.Load(Vehicle(first, 6))).Value; db.ChangeTracker.Clear();
        await Done(Exceptions.Unload(withdrawn, new() { Reason = "Wrong truck" }));
        var shipment = (await Exceptions.Load(Vehicle(first, 6))).Value; db.ChangeTracker.Clear();
        Assert.Equal("Pod.State", (await Exceptions.Deliver(shipment, new() { PodReference = "P", ReceivedBy = "R" })).Error.Code);
        // Loaded packs are still on site.
        Assert.Equal(1000m, (await Stock()).QuarantinedReturnQuantity);
        await Done(Exceptions.Dispatch(shipment));
        Assert.Equal("ReturnShipment.Dispatched", (await Exceptions.Dispatch(shipment)).Error.Code);
        Assert.Equal("Loading.Dispatched", (await Exceptions.Unload(shipment, new() { Reason = "Late" })).Error.Code);
        stock = await Stock();
        Assert.Equal((2000m, 400m, 4000m), (stock.RemainingQuantity, stock.QuarantinedReturnQuantity, stock.DispatchedQuantity));
        Assert.Equal(24m, (await Has(first)).HeldPacks);
        await Done(Exceptions.Deliver(shipment, new() { PodReference = "POD-1", ReceivedBy = "Esi" }));
        var row = Assert.Single((await Exceptions.Shipments(ReturnedGoodsShipmentStatus.Delivered, 1, 20, "b-1")).Data);
        Assert.Equal(("First Customer", "B-1", 6m), (row.CustomerName, row.Lines.Single().BatchNumber, row.Lines.Single().Packs));
        Assert.EndsWith("-002", row.WaybillCode);
        // Nothing was charged.
        Assert.Equal(1, await db.CommercialTransactions.CountAsync());

        Assert.Equal("Exception.Evidence", (await Exceptions.Destroy(id, new() { Packs = 4 })).Error.Code);
        await Done(Exceptions.Destroy(id, new() { Packs = 4, Evidence = "DST-1, QA" }));
        Assert.Equal((FinishedGoodsExceptionStatus.Closed, 0m), ((await Read(id)).Status, (await Stock()).QuarantinedReturnQuantity));
        Assert.Equal((await Stock()).PhysicalQuantity - 2000m, await db.InventoryLedgers.SumAsync(entry => entry.ChangeAmount));
        Assert.Empty((await Exceptions.List(null, true, 1, 20, null)).Data);
        Assert.Single((await Exceptions.List(FinishedGoodsExceptionType.CustomerReturn, false, 1, 20, "first")).Data);
    }

    [Fact]
    public async Task Returned_packs_are_restricted_repackaged_and_loaded_straight_back_to_the_customer() { await Seed(); await RepackagedAndSentBack(); }

    [Fact]
    public async Task Only_what_the_customer_has_can_come_back()
    {
        await Seed();
        Assert.Equal("Exception.Packs", (await Log(29)).Error.Code);
        // Two packs never arrived: they can come back as transport damage or a rejection.
        await Logged(2, FinishedGoodsExceptionType.TransportDamage);
        Assert.Equal(28m, (await Has(first)).HeldPacks);
        await Logged(28);
        Assert.Equal("Exception.Packs", (await Log(1, FinishedGoodsExceptionType.ProductRejection)).Error.Code);
        Assert.Equal("Exception.Packs", (await Log(1, customer: third)).Error.Code);
        Assert.Equal("Exception.Packs", (await Log(1.5m, customer: second)).Error.Code);
        Assert.Equal("Exception.Waybill", (await Log(1, customer: second, from: Guid.NewGuid())).Error.Code);
    }

    [Theory]
    [InlineData(FinishedGoodsExceptionType.CustomerReturn, false)]
    [InlineData(FinishedGoodsExceptionType.TransportDamage, false)]
    [InlineData(FinishedGoodsExceptionType.BatchRecall, false)]
    [InlineData(FinishedGoodsExceptionType.ProductRejection, true)]
    [InlineData(FinishedGoodsExceptionType.Repackaging, true)]
    [InlineData(FinishedGoodsExceptionType.AuthorizedRework, true)]
    [InlineData(FinishedGoodsExceptionType.Destruction, true)]
    public async Task The_stores_own_packs_can_be_set_aside_where_no_customer_is_involved(FinishedGoodsExceptionType type, bool allowed)
    {
        await Seed();
        var result = await Log(5, type, stock: true);
        Assert.Equal(allowed, result.IsSuccess);
        if (!allowed) { Assert.Equal("Exception.Customer", result.Error.Code); return; }
        db.ChangeTracker.Clear();
        var stock = await Stock();
        Assert.Equal((1500m, 500m, 2000m), (stock.RemainingQuantity, stock.QuarantinedReturnQuantity, stock.PhysicalQuantity));
        Assert.Equal("Exception.Packs", (await Log(16, type, stock: true)).Error.Code);
    }

    [Fact]
    public async Task The_stores_own_packs_come_back_from_rework_on_a_transfer_note()
    {
        await Seed();
        var id = await Logged(5, FinishedGoodsExceptionType.AuthorizedRework, stock: true);
        await Done(Exceptions.Rework(id, new() { Packs = 5 }));
        var record = await db.FinishedGoodsRepackagings.AsNoTracking().SingleAsync();
        Assert.Equal((FinishedGoodsRepackagingSource.Warehouse, true), (record.Source, record.Rework));
        Assert.Equal((0m, 1500m), ((await Stock()).QuarantinedReturnQuantity, (await Stock()).PhysicalQuantity));
        Assert.True((await FinishedGoodsRepackagings.ForResend(db, record.Id, batch, 500)).IsSuccess);
        Assert.Equal("Repackaging.Direct", (await Exceptions.Complete(record.Id, new() { RepackedPacks = 5 })).Error.Code);
        Assert.Equal(FinishedGoodsExceptionStatus.Closed, (await Read(id)).Status);
    }

    [Fact]
    public async Task A_mistaken_record_is_cancelled_only_while_nothing_is_decided()
    {
        await Seed();
        var own = await Logged(5, FinishedGoodsExceptionType.Destruction, stock: true);
        await Done(Exceptions.Cancel(own, new() { Reason = "Wrong batch" }));
        Assert.Equal((2000m, 0m), ((await Stock()).RemainingQuantity, (await Stock()).QuarantinedReturnQuantity));
        var returned = await Logged(5);
        await Done(Exceptions.Cancel(returned, new() { Reason = "Wrong customer" }));
        Assert.Equal((28m, FinishedGoodsExceptionStatus.Cancelled), ((await Has(first)).HeldPacks, (await Read(returned)).Status));
        var decided = await Logged(5);
        await Done(Exceptions.Repackage(decided, new() { Packs = 1 }));
        Assert.Equal("Exception.Decided", (await Exceptions.Cancel(decided, new() { Reason = "Late" })).Error.Code);
        Assert.Equal("Exception.Cancelled", (await Exceptions.Destroy(returned, new() { Packs = 1, Evidence = "X" })).Error.Code);
    }

    [Fact]
    public async Task Another_department_cannot_finish_the_packs()
    {
        await Seed();
        var id = await Logged(5);
        await Done(Exceptions.Repackage(id, new() { Packs = 5 }));
        var work = (await db.FinishedGoodsRepackagings.AsNoTracking().SingleAsync()).Id;
        await Person(liquids, PermissionKeys.CanCompleteReturnRepackaging);
        Assert.Equal("Repackaging.Department", (await Exceptions.Complete(work, new() { RepackedPacks = 5 })).Error.Code);
        await Person(tablets, PermissionKeys.CanCompleteReturnRepackaging);
        await Done(Exceptions.Complete(work, new() { RepackedPacks = 5 }));
    }

    private async Task Passed()
    {
        Assert.Equal("CustomerTransfer.Packs", (await Transfer(29, first, third)).Error.Code);
        Assert.Equal("CustomerTransfer.Customers", (await Transfer(1, first, first)).Error.Code);
        Assert.Equal("CustomerTransfer.Date", (await Transfer(1, first, third, DateTime.UtcNow.AddDays(2))).Error.Code);
        await Done(Transfer(12, first, third));
        Assert.Equal((16m, 12m), ((await Has(first)).HeldPacks, (await Has(third)).HeldPacks));
        Assert.Equal((2000m, 4000m, 0), ((await Stock()).RemainingQuantity, (await Stock()).DispatchedQuantity, await db.InventoryLedgers.CountAsync()));
        // The packs come back from whoever has them.
        Assert.Equal("Exception.Packs", (await Log(17)).Error.Code);
        await Logged(4, customer: third);
        Assert.Equal(8m, (await Transfers.Holdings("b-1")).Single(row => row.CustomerId == third).HeldPacks);
        Assert.Equal(third, Assert.Single(await Transfers.Customers(" third")).Id);
        await Done(Transfer(8, third, second));
        Assert.DoesNotContain(await Transfers.Holdings("B-1"), row => row.CustomerId == third);
        Assert.Equal(2, (await Transfers.List(third, 1, 20, "doc-7")).TotalRecordCount);
        Assert.Equal(1, (await Transfers.List(first, 1, 20, null)).TotalRecordCount);
        Assert.Equal(2, (await Exceptions.History(batch)).Value.Transfers.Count);
    }

    [Fact]
    public async Task A_customer_transfer_changes_who_has_the_packs_and_nothing_else() { await Seed(); await Passed(); }

    private async Task Recalled()
    {
        var before = await Logged(3);
        await Done(Transfer(5, first, third));
        Assert.Equal("Exception.NoRecall", (await Log(1, FinishedGoodsExceptionType.BatchRecall, from: list)).Error.Code);
        await Done(new FinishedGoodsWorkflow(db).Recall(new() { BatchManufacturingRecordId = batch, Code = "RC-1", Reason = "Dissolution", RegulatoryClassification = "II", AuthorityReference = "A-1" }));
        Assert.Equal("Exception.Recalled", (await Log(1)).Error.Code);
        Assert.Equal("Exception.Waybill", (await Log(1, FinishedGoodsExceptionType.BatchRecall)).Error.Code);
        var id = await Logged(5, FinishedGoodsExceptionType.BatchRecall, third, from: list);
        var recall = await db.FinishedGoodsRecalls.AsNoTracking().SingleAsync();
        var detail = (await new FinishedGoodsWorkflow(db).RecallDetail(recall.Id)).Value;
        Assert.Equal((500m, 3700m), (detail.RecoveredYield, detail.DispatchedYield));
        Assert.Equal(("Third Customer", "0300", 5m), (detail.CustomerTransfers.Single().ToCustomerName, detail.CustomerTransfers.Single().ToCustomerContact, detail.CustomerTransfers.Single().Packs));
        Assert.Equal("Exception.Recalled", (await Exceptions.Repackage(id, new() { Packs = 5 })).Error.Code);
        Assert.Equal("Exception.Recalled", (await Exceptions.Rework(before, new() { Packs = 3 })).Error.Code);
        Assert.Equal("Exception.Recall", (await Exceptions.Cancel(id, new() { Reason = "x" })).Error.Code);
        Assert.Equal("Exception.Packs", (await Exceptions.Destroy(id, new() { Packs = 2, Evidence = "DST-2" })).Error.Code);
        await Done(Exceptions.Destroy(id, new() { Packs = 5, Evidence = "DST-2" }));
        Assert.True((await db.FinishedGoodsRecallRecoveries.AsNoTracking().SingleAsync()).Disposed);
        // Destroyed on the recall page instead: the exception closes with it.
        var other = await Logged(4, FinishedGoodsExceptionType.BatchRecall, from: list);
        var recovery = (await db.FinishedGoodsRecallRecoveries.AsNoTracking().SingleAsync(item => !item.Disposed)).Id;
        await Done(new FinishedGoodsWorkflow(db).DisposeRecovery(recall.Id, recovery, new() { Evidence = "DST-3" }));
        Assert.Equal((FinishedGoodsExceptionStatus.Closed, 4m), ((await Read(other)).Status, (await Read(other)).DestroyedPacks));
        Assert.Equal(300m, (await Stock()).QuarantinedReturnQuantity);
    }

    [Fact]
    public async Task Recalled_packs_are_recovered_on_the_recall_and_can_only_be_destroyed() { await Seed(); await Recalled(); }

    [Fact]
    public async Task Packs_ready_before_a_recall_cannot_be_sent_back()
    {
        await Seed();
        var id = await Logged(5);
        await Done(Exceptions.Repackage(id, new() { Packs = 5 }));
        await Done(Exceptions.Complete((await db.FinishedGoodsRepackagings.AsNoTracking().SingleAsync()).Id, new() { RepackedPacks = 5 }));
        await Done(new FinishedGoodsWorkflow(db).Recall(new() { BatchManufacturingRecordId = batch, Code = "RC-1", Reason = "Dissolution", RegulatoryClassification = "II", AuthorityReference = "A-1" }));
        Assert.Equal("FinishedGoods.QualityHold", (await Exceptions.Load(new() { CustomerId = first, Vehicle = "GT 1", DriverName = "Yaw", DriverPhone = "02", LoadingSupervisorId = supervisor, Lines = [new() { ExceptionId = id, Packs = 5 }] })).Error.Code);
    }

    [Fact]
    public async Task Every_task_needs_its_own_key()
    {
        await Seed(PermissionKeys.CanViewFinishedGoodsExceptions, PermissionKeys.CanViewCustomerStockTransfers);
        var id = Guid.NewGuid();
        Task<Result>[] refused = [Wrap(Log(1)), Exceptions.Cancel(id, new()), Exceptions.Repackage(id, new()), Exceptions.Rework(id, new()), Exceptions.Destroy(id, new()), Exceptions.Complete(id, new()),
            Wrap(Exceptions.Load(new())), Exceptions.Unload(id, new()), Exceptions.Dispatch(id), Exceptions.Deliver(id, new()), Transfer(1, first, third)];
        foreach (var task in refused) Assert.Equal(ErrorType.Forbidden, (await task).Error.Type);
    }

    [FinishedGoodsPostgresFact]
    public async Task The_same_work_runs_on_PostgreSQL_and_the_grant_gives_each_key_once()
    {
        var name = "oryx_fg_" + Guid.NewGuid().ToString("N");
        await using var admin = new NpgsqlConnection(Environment.GetEnvironmentVariable("ORYX_FG_TEST_CONNECTION")!);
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
            await Seed();
            await Exceptions.Batches("b-1");
            await RepackagedAndSentBack();
            await db.FinishedGoodsRepackagings.ExecuteDeleteAsync(); await db.ReturnedGoodsShipmentLines.ExecuteDeleteAsync(); await db.FinishedGoodsExceptions.ExecuteDeleteAsync();
            await db.InventoryLedgers.ExecuteDeleteAsync();
            await Passed();
            await db.CustomerStockTransfers.ExecuteDeleteAsync(); await db.FinishedGoodsExceptions.ExecuteDeleteAsync();
            await db.FinishedGoodsTransferNotes.ExecuteUpdateAsync(set => set.SetProperty(item => item.QuarantinedReturnQuantity, 0m));
            await Recalled();

            var loader = await Person(null, PermissionKeys.CanLoadFinishedGoods);
            var grant = string.Concat(new INFRASTRUCTURE.Migrations.GrantFinishedGoodsExceptionKeys().UpOperations
                .OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.SqlOperation>().Select(operation => operation.Sql));
            await db.Database.ExecuteSqlRawAsync("SELECT setval(pg_get_serial_sequence('roleclaims', 'Id'), 1000)");
            await db.Database.ExecuteSqlRawAsync(grant);
            await db.Database.ExecuteSqlRawAsync(grant);
            Assert.Equal(new[] { PermissionKeys.CanLoadFinishedGoods, PermissionKeys.CanLogFinishedGoodsException, PermissionKeys.CanLogCustomerStockTransfer }.Order(), (await CurrentPermissionSet.Load(db, loader)).Order());
        }
        finally
        {
            await db.DisposeAsync();
            await new NpgsqlCommand($"DROP DATABASE IF EXISTS {name} WITH (FORCE)", admin).ExecuteNonQueryAsync();
        }
    }

    [Theory]
    [InlineData(typeof(FinishedGoodsExceptionController), nameof(FinishedGoodsExceptionController.GetFinishedGoodsExceptions), PermissionKeys.CanViewFinishedGoodsExceptions)]
    [InlineData(typeof(FinishedGoodsExceptionController), nameof(FinishedGoodsExceptionController.GetFinishedGoodsException), PermissionKeys.CanViewFinishedGoodsExceptions)]
    [InlineData(typeof(FinishedGoodsExceptionController), nameof(FinishedGoodsExceptionController.GetExceptionBatches), PermissionKeys.CanViewFinishedGoodsExceptions)]
    [InlineData(typeof(FinishedGoodsExceptionController), nameof(FinishedGoodsExceptionController.GetExceptionBatch), PermissionKeys.CanViewFinishedGoodsExceptions)]
    [InlineData(typeof(FinishedGoodsExceptionController), nameof(FinishedGoodsExceptionController.LogFinishedGoodsException), PermissionKeys.CanLogFinishedGoodsException)]
    [InlineData(typeof(FinishedGoodsExceptionController), nameof(FinishedGoodsExceptionController.CancelFinishedGoodsException), PermissionKeys.CanCancelFinishedGoodsException)]
    [InlineData(typeof(FinishedGoodsExceptionController), nameof(FinishedGoodsExceptionController.RepackageFinishedGoodsException), PermissionKeys.CanSendExceptionForRepackaging)]
    [InlineData(typeof(FinishedGoodsExceptionController), nameof(FinishedGoodsExceptionController.ReworkFinishedGoodsException), PermissionKeys.CanAuthorizeExceptionRework)]
    [InlineData(typeof(FinishedGoodsExceptionController), nameof(FinishedGoodsExceptionController.DestroyFinishedGoodsException), PermissionKeys.CanDestroyExceptionGoods)]
    [InlineData(typeof(FinishedGoodsExceptionController), nameof(FinishedGoodsExceptionController.GetReadyExceptions), PermissionKeys.CanLoadFinishedGoods)]
    [InlineData(typeof(FinishedGoodsExceptionController), nameof(FinishedGoodsExceptionController.GetReturnedGoodsShipments), PermissionKeys.CanViewFinishedGoodsExceptions)]
    [InlineData(typeof(FinishedGoodsExceptionController), nameof(FinishedGoodsExceptionController.LoadReturnedGoods), PermissionKeys.CanLoadFinishedGoods)]
    [InlineData(typeof(FinishedGoodsExceptionController), nameof(FinishedGoodsExceptionController.UnloadReturnedGoods), PermissionKeys.CanUnloadFinishedGoods)]
    [InlineData(typeof(FinishedGoodsExceptionController), nameof(FinishedGoodsExceptionController.DispatchReturnedGoods), PermissionKeys.CanDispatchFinishedGoods)]
    [InlineData(typeof(FinishedGoodsExceptionController), nameof(FinishedGoodsExceptionController.DeliverReturnedGoods), PermissionKeys.CanDeliverFinishedGoods)]
    [InlineData(typeof(FinishedGoodsRepackagingController), nameof(FinishedGoodsRepackagingController.CompleteReturnRepackaging), PermissionKeys.CanCompleteReturnRepackaging)]
    [InlineData(typeof(CustomerStockTransferController), nameof(CustomerStockTransferController.GetCustomerStockTransfers), PermissionKeys.CanViewCustomerStockTransfers)]
    [InlineData(typeof(CustomerStockTransferController), nameof(CustomerStockTransferController.GetCustomerHoldings), PermissionKeys.CanLogCustomerStockTransfer)]
    [InlineData(typeof(CustomerStockTransferController), nameof(CustomerStockTransferController.GetTransferCustomers), PermissionKeys.CanLogCustomerStockTransfer)]
    [InlineData(typeof(CustomerStockTransferController), nameof(CustomerStockTransferController.LogCustomerStockTransfer), PermissionKeys.CanLogCustomerStockTransfer)]
    public void Every_endpoint_names_its_key(Type controller, string action, string key) =>
        Assert.Equal(key, controller.GetMethod(action)!.GetCustomAttribute<AuthorizeAttribute>()!.Policy);
}
