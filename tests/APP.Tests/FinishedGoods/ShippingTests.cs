using System.Reflection;
using API.Controllers;
using APP.Services.Shipping;
using APP.Utils;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.CommercialTransactions;
using DOMAIN.Entities.Customers;
using DOMAIN.Entities.Departments;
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
using SHARED;
using SHARED.Services.Identity;
using Xunit;

namespace APP.Tests.FinishedGoods;

/// <summary>
/// Loading, Batch Substitution, Waybills and Delivery: an approved transaction is loaded (LD), the loaded packs get a waybill
/// (WB), Dispatch issues the stock once, and the POD records what arrived. A substitution swaps batches only once approved.
/// </summary>
public sealed class ShippingTests
{
    private sealed class Actor : ICurrentUserService
    {
        public Guid? UserId { get; set; } = Guid.NewGuid();
        public Guid? DepartmentId { get; set; }
        public string DepartmentType => string.Empty;
    }

    private readonly Actor actor = new();
    private readonly ApplicationDbContext db;
    public ShippingTests() => db = new(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, actor);
    private ShippingService Shipping => new(db);
    private int claim;

    private sealed record World(CommercialTransaction Transaction, AllocateProductionOrder List, FinishedGoodsTransferNote Early, FinishedGoodsTransferNote Late, Guid Supervisor);

    private void Person(Guid id, params string[] keys)
    {
        var role = new Role { Id = Guid.NewGuid(), Name = $"Role {id}" };
        db.AddRange(role, new User { Id = id, UserName = id.ToString(), FirstName = "Ama", LastName = "Mensah" });
        db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = id, RoleId = role.Id });
        foreach (var key in keys)
        {
            db.RoleClaims.Add(new IdentityRoleClaim<Guid> { Id = ++claim, RoleId = role.Id, ClaimType = AppConstants.Permission, ClaimValue = key });
            db.PermissionTypes.Add(new PermissionType { Id = Guid.NewGuid(), RoleClaimId = claim, Key = key, Type = "Edit" });
        }
    }

    /// <summary>CT-1 is approved for Tobinco with PL-1: 30 packs of B-1 (100 tablets a pack). B-2 holds 50 free packs.</summary>
    private async Task<World> Seed(params string[] keys)
    {
        Person(actor.UserId!.Value, keys);
        var unit = new UnitOfMeasure { Id = Guid.NewGuid(), Name = "Tablet", Symbol = "tablet" };
        var department = new Department { Id = Guid.NewGuid(), Name = "Tablet", Type = DepartmentType.Production };
        var tablet = new Product { Id = Guid.NewGuid(), Name = "Paracetamol", Code = "P-1", DepartmentId = department.Id, BaseUomId = unit.Id, BaseQuantity = 1 };
        var packing = new ProductPacking { Id = Guid.NewGuid(), ProductId = tablet.Id, Name = "100 tablets", PackPerShipper = 20, BasePackingUomId = unit.Id };
        var scheduled = new ProductionScheduleProduct { Id = Guid.NewGuid(), ProductId = tablet.Id };
        FinishedGoodsTransferNote Batch(string number, int years, decimal allocated)
        {
            var bmr = new BatchManufacturingRecord { Id = Guid.NewGuid(), ProductionScheduleProductId = scheduled.Id, BatchNumber = number, Status = BatchManufacturingStatus.Approved,
                ManufacturingDate = DateTime.UtcNow.AddMonths(-1), ExpiryDate = DateTime.UtcNow.AddYears(years) };
            db.Add(bmr);
            return new FinishedGoodsTransferNote { Id = Guid.NewGuid(), BatchManufacturingRecordId = bmr.Id, TotalQuantity = 5000, QuantityReceived = 5000, QuantityPerPack = 100,
                ProductPackingId = packing.Id, UoMId = unit.Id, IsApproved = true, Approved = true, TransferNoteNumber = $"FGTN-{number}", AllocatedQuantity = allocated };
        }
        var early = Batch("B-1", 1, 3000);
        var late = Batch("B-2", 2, 0);
        var customer = new Customer { Id = Guid.NewGuid(), Name = "Tobinco", Email = "customer@example.test", Address = "Accra" };
        var order = new ProductionOrder { Id = Guid.NewGuid(), Code = "PO-1", Approved = true, CustomerId = customer.Id };
        var list = new AllocateProductionOrder { Id = Guid.NewGuid(), Code = "PL-1", ProductionOrderId = order.Id, Approved = true, SubmittedAt = DateTime.UtcNow,
            DepartmentId = department.Id,
            Products = [new() { ProductId = tablet.Id, ProductPackingId = packing.Id,
                FulfilledQuantities = [new() { FinishedGoodsTransferNoteId = early.Id, Quantity = 30, YieldQuantity = 3000, UnitsPerPack = 100 }] }] };
        var transaction = new CommercialTransaction { Id = Guid.NewGuid(), Code = "CT-1", CustomerId = customer.Id, Status = CommercialTransactionStatus.Approved, ApprovedAt = DateTime.UtcNow,
            PackingLists = [new() { Id = Guid.NewGuid(), AllocateProductionOrderId = list.Id }] };
        var supervisor = Guid.NewGuid();
        Person(supervisor);
        db.AddRange(unit, department, tablet, packing, scheduled, early, late, customer, order, list, transaction);
        await db.SaveChangesAsync();
        return new World(transaction, list, early, late, supervisor);
    }

    private static CreateLoadingRecordRequest Load(World world, decimal packs, string? reason = null) => new()
    {
        CommercialTransactionId = world.Transaction.Id, Vehicle = "GT-1234-20", ContainerReference = "CN-9", LoadingSupervisorId = world.Supervisor,
        DriverName = "Kofi", DriverPhone = "0200000000",
        Lines = [new() { AllocateProductionOrderId = world.List.Id, FinishedGoodsTransferNoteId = world.Early.Id, LoadedPacks = packs, ShortageReason = reason }],
    };

    private static readonly string[] Everything =
    [
        PermissionKeys.CanLoadFinishedGoods, PermissionKeys.CanCreateWaybillForFgw, PermissionKeys.CanDispatchFinishedGoods, PermissionKeys.CanDeliverFinishedGoods,
        PermissionKeys.CanRequestBatchSubstitution, PermissionKeys.CanUnloadFinishedGoods,
    ];

    [Fact]
    public async Task Loading_records_the_loaded_packs_needs_a_reason_for_a_shortage_and_leaves_the_rest_ready()
    {
        var world = await Seed(Everything);
        Assert.Single(await Shipping.ReadyForLoading(null));
        Assert.Equal("Loading.Shortage", (await Shipping.CreateLoadingRecord(Load(world, 20))).Error.Code);
        Assert.Equal("Loading.Packs", (await Shipping.CreateLoadingRecord(Load(world, 31))).Error.Code);
        var made = await Shipping.CreateLoadingRecord(Load(world, 20, "Vehicle full"));
        Assert.True(made.IsSuccess, made.IsFailure ? made.Error.Description : null);
        Assert.StartsWith("LD-", made.Value.Code);
        Assert.Equal(AllocateProductionOrderStatus.Loaded, (await db.AllocateProductionOrders.SingleAsync()).Status);
        var ready = Assert.Single(await Shipping.ReadyForLoading(null));
        Assert.Equal(("Partially Loaded", 10m), (ready.Status, Assert.Single(ready.Lines).PlannedPacks));
        Assert.Contains(await Shipping.LoadingSupervisors("ama"), person => person.Id == world.Supervisor);
        var record = Assert.Single((await Shipping.LoadingRecords(null, 1, 20, null)).Data);
        Assert.Equal(("Loaded", 20m, "Ama Mensah"), (record.Status, record.TotalLoaded, record.LoadingSupervisorName));
    }

    [Fact]
    public async Task A_waybill_takes_the_loaded_packs_and_dispatch_issues_them_from_stock_once()
    {
        var world = await Seed(Everything);
        var loading = (await Shipping.CreateLoadingRecord(Load(world, 20, "Vehicle full"))).Value;
        var waybill = await Shipping.IssueWaybill(new IssueWaybillRequest { LoadingRecordId = loading.Id, DeliveryMethod = DeliveryMethod.CompanyTransport });
        Assert.True(waybill.IsSuccess, waybill.IsFailure ? waybill.Error.Description : null);
        Assert.StartsWith("WB-", waybill.Value.Code);
        Assert.Equal("Waybill.Exists", (await Shipping.IssueWaybill(new IssueWaybillRequest { LoadingRecordId = loading.Id })).Error.Code);
        Assert.Equal(0, (await db.FinishedGoodsTransferNotes.SingleAsync(note => note.Id == world.Early.Id)).DispatchedQuantity);

        Assert.True((await Shipping.Dispatch(waybill.Value.Id)).IsSuccess);
        Assert.Equal(2000, (await db.FinishedGoodsTransferNotes.SingleAsync(note => note.Id == world.Early.Id)).DispatchedQuantity);
        Assert.Equal("Waybill.Dispatched", (await Shipping.Dispatch(waybill.Value.Id)).Error.Code);
        // Ten packs are still to load, so the list has not fully left.
        Assert.Null((await db.AllocateProductionOrders.SingleAsync()).DispatchedAt);
        var listed = Assert.Single((await Shipping.Waybills(null, 1, 20, null)).Data);
        Assert.Equal((ShipmentWaybillStatus.Dispatched, ShipmentStatus.InTransit, 20m), (listed.Status, listed.ShipmentStatus, listed.TotalLoaded));
    }

    private sealed class Credit(Error? answer) : APP.Services.FinanceLedger.IDeliveryCredit
    {
        public List<(DOMAIN.Entities.FinanceLedger.FinanceDeliveryKind Kind, Guid Id)> Asked { get; } = [];
        public Task<Error> Refused(DOMAIN.Entities.FinanceLedger.FinanceDeliveryKind kind, Guid id) { Asked.Add((kind, id)); return Task.FromResult(answer!); }
    }

    private sealed class NoScopes : Microsoft.Extensions.DependencyInjection.IServiceScopeFactory
    {
        public int Asked { get; private set; }
        public Microsoft.Extensions.DependencyInjection.IServiceScope CreateScope() { Asked++; throw new InvalidOperationException("Finance is away."); }
    }

    /// <summary>Finance off, finance broken and finance without a hold: dispatch does exactly what it did before finance was asked.</summary>
    [Theory]
    [InlineData("none")]
    [InlineData("off")]
    [InlineData("broken")]
    [InlineData("free")]
    [InlineData("hold")]
    public async Task Only_a_hold_that_finance_reports_stops_a_dispatch(string finance)
    {
        var world = await Seed(Everything);
        var loading = (await Shipping.CreateLoadingRecord(Load(world, 20, "Vehicle full"))).Value;
        var waybill = (await Shipping.IssueWaybill(new IssueWaybillRequest { LoadingRecordId = loading.Id, DeliveryMethod = DeliveryMethod.CompanyTransport })).Value.Id;
        var scopes = new NoScopes();
        APP.Services.FinanceLedger.FinanceDeliveryCredit Real(bool enabled) => new(scopes, Microsoft.Extensions.Options.Options.Create(new APP.Services.FinanceLedger.FinanceLedgerOptions { Enabled = enabled }),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<APP.Services.FinanceLedger.FinanceDeliveryCredit>.Instance);
        var fake = new Credit(finance == "hold" ? Error.Conflict("FinanceLedger.CreditHold", "On hold.") : null);
        APP.Services.FinanceLedger.IDeliveryCredit? credit = finance switch { "none" => null, "off" => Real(false), "broken" => Real(true), _ => fake };

        var result = await new ShippingService(db, null, credit).Dispatch(waybill);

        db.ChangeTracker.Clear();
        var (note, paper) = (await db.FinishedGoodsTransferNotes.SingleAsync(item => item.Id == world.Early.Id), await db.ShipmentWaybills.SingleAsync());
        if (finance == "hold")
        {
            Assert.Equal("FinanceLedger.CreditHold", result.Error.Code);
            Assert.Equal((0m, ShipmentWaybillStatus.ReadyForDispatch), (note.DispatchedQuantity, paper.Status));
        }
        else
        {
            Assert.True(result.IsSuccess);
            Assert.Equal((2000m, ShipmentWaybillStatus.Dispatched, ShipmentStatus.InTransit), (note.DispatchedQuantity, paper.Status, paper.ShipmentStatus));
            Assert.Equal("Waybill.Dispatched", (await new ShippingService(db, null, credit).Dispatch(waybill)).Error.Code);
        }
        Assert.Equal(finance == "broken" ? 2 : 0, scopes.Asked);
        if (finance is "hold" or "free") Assert.All(fake.Asked, asked => Assert.Equal((DOMAIN.Entities.FinanceLedger.FinanceDeliveryKind.Waybill, waybill), asked));
    }

    [Fact]
    public async Task The_POD_must_reconcile_with_its_status_and_a_fully_delivered_list_is_marked_delivered()
    {
        var world = await Seed(Everything);
        var loading = (await Shipping.CreateLoadingRecord(Load(world, 30))).Value;
        var waybill = (await Shipping.IssueWaybill(new IssueWaybillRequest { LoadingRecordId = loading.Id })).Value;
        var line = (await db.ShipmentWaybillLines.SingleAsync()).Id;
        RecordPodRequest Pod(ShipmentStatus status, decimal packs, string? notes = null) => new()
            { ShipmentStatus = status, PodReference = "POD-7", ReceivedBy = "Esi", DeliveryNotes = notes, Lines = [new() { LineId = line, DeliveredPacks = packs }] };
        Assert.Equal("Pod.NotDispatched", (await Shipping.RecordPod(waybill.Id, Pod(ShipmentStatus.Delivered, 30))).Error.Code);
        Assert.True((await Shipping.Dispatch(waybill.Id)).IsSuccess);
        Assert.Equal(AllocateProductionOrderStatus.Dispatched, (await db.AllocateProductionOrders.SingleAsync()).Status);
        Assert.Equal("Pod.Delivered", (await Shipping.RecordPod(waybill.Id, Pod(ShipmentStatus.Delivered, 28))).Error.Code);
        Assert.Equal("Pod.Notes", (await Shipping.RecordPod(waybill.Id, Pod(ShipmentStatus.PartiallyDelivered, 28))).Error.Code);
        Assert.True((await Shipping.RecordPod(waybill.Id, Pod(ShipmentStatus.InTransit, 0))).IsSuccess);
        Assert.Equal(ShipmentWaybillStatus.Dispatched, (await db.ShipmentWaybills.SingleAsync()).Status);
        Assert.True((await Shipping.RecordPod(waybill.Id, Pod(ShipmentStatus.Delivered, 30))).IsSuccess);
        var list = await db.AllocateProductionOrders.SingleAsync();
        Assert.Equal(AllocateProductionOrderStatus.Delivered, list.Status);
        Assert.NotNull(list.DeliveredAt);
    }

    [Fact]
    public async Task A_substitution_changes_nothing_until_approved_then_moves_the_packs_and_the_undispatched_loading()
    {
        var world = await Seed(Everything);
        // An unloaded vehicle's record is history: the substitution must leave it alone.
        var withdrawn = (await Shipping.CreateLoadingRecord(Load(world, 30))).Value;
        Assert.True((await Shipping.Unload(withdrawn.Id, new UnloadRequest { Reason = "Wrong truck" })).IsSuccess);
        var loading = (await Shipping.CreateLoadingRecord(Load(world, 30))).Value;
        await Shipping.IssueWaybill(new IssueWaybillRequest { LoadingRecordId = loading.Id });
        var candidate = Assert.Single(Assert.Single(await Shipping.Substitutable(null)).Batches);
        Assert.Equal((30m, "B-2", 50m), (candidate.Packs, Assert.Single(candidate.Replacements).BatchNumber, candidate.Replacements[0].AvailablePacks));
        var asked = await Shipping.RequestSubstitution(new RequestBatchSubstitution
            { AllocateProductionOrderId = world.List.Id, OriginalNoteId = world.Early.Id, ReplacementNoteId = world.Late.Id, Packs = 10, Reason = "Damaged cartons" });
        Assert.True(asked.IsSuccess, asked.IsFailure ? asked.Error.Description : null);
        Assert.StartsWith("BS-", asked.Value.Code);
        Assert.Equal(0, (await db.FinishedGoodsTransferNotes.SingleAsync(note => note.Id == world.Late.Id)).AllocatedQuantity);

        // The person who asked cannot approve it; someone holding the approve key does.
        var approver = Guid.NewGuid();
        Person(approver, PermissionKeys.CanApproveBatchSubstitution);
        await db.SaveChangesAsync();
        actor.UserId = approver;
        var approved = await new ShippingService(db).ApproveSubstitution(asked.Value.Id, new DecideBatchSubstitutionRequest());
        Assert.True(approved.IsSuccess, approved.IsFailure ? approved.Error.Description : null);
        db.ChangeTracker.Clear();
        Assert.Equal((2000m, 1000m), ((await db.FinishedGoodsTransferNotes.SingleAsync(note => note.Id == world.Early.Id)).AllocatedQuantity,
            (await db.FinishedGoodsTransferNotes.SingleAsync(note => note.Id == world.Late.Id)).AllocatedQuantity));
        var lines = (await db.AllocateProductionOrders.SingleAsync()).Products.Single().FulfilledQuantities;
        Assert.Equal([(world.Early.Id, 20m), (world.Late.Id, 10m)], lines.Select(line => (line.FinishedGoodsTransferNoteId, line.Quantity)).OrderBy(line => line.Quantity == 10).ToList());
        Assert.Equal([(world.Early.Id, 20m), (world.Late.Id, 10m)], (await db.LoadingRecordLines.Where(line => line.LoadingRecordId == loading.Id).ToListAsync()).Select(line => (line.FinishedGoodsTransferNoteId, line.LoadedPacks)).OrderBy(line => line.LoadedPacks == 10).ToList());
        var kept = await db.LoadingRecordLines.IgnoreQueryFilters().SingleAsync(line => line.LoadingRecordId == withdrawn.Id);
        Assert.Equal((world.Early.Id, 30m), (kept.FinishedGoodsTransferNoteId, kept.LoadedPacks));
        Assert.Equal(2, await db.ShipmentWaybillLines.CountAsync());
        Assert.Equal(BatchSubstitutionStatus.Approved, (await db.BatchSubstitutions.SingleAsync()).Status);
    }

    [Fact]
    public async Task Packs_damaged_while_loading_leave_stock_go_back_for_repackaging_and_stay_owed_until_replaced()
    {
        var world = await Seed(Everything);
        var request = Load(world, 25);
        request.Lines[0].DamagedPacks = 6;
        Assert.Equal("Loading.Damaged", (await Shipping.CreateLoadingRecord(request)).Error.Code);
        db.ChangeTracker.Clear();
        request.Lines[0].DamagedPacks = 5; request.Lines[0].DamageNotes = "Crushed by the forklift";
        var made = await Shipping.CreateLoadingRecord(request);
        Assert.True(made.IsSuccess, made.IsFailure ? made.Error.Description : null);
        db.ChangeTracker.Clear();
        var early = await db.FinishedGoodsTransferNotes.SingleAsync(note => note.Id == world.Early.Id);
        Assert.Equal((2500m, -500m, 4500m), (early.AllocatedQuantity, early.AdjustmentQuantity, early.PhysicalQuantity));
        Assert.Equal(-500, (await db.InventoryLedgers.SingleAsync(row => row.TransactionType == "FgLoadingDamage")).ChangeAmount);
        var damage = await db.FinishedGoodsRepackagings.SingleAsync();
        Assert.Equal((500m, world.List.Id, "Crushed by the forklift"), (damage.DamagedQuantity, damage.AllocateProductionOrderId, damage.Notes));
        Assert.Equal(made.Value.Id, damage.LoadingRecordId);

        // The order still wants 30: the 5 packs are owed, and either batch can replace them.
        var ready = Assert.Single(await Shipping.ReadyForLoading(null));
        Assert.Empty(ready.Lines); Assert.Equal(5, Assert.Single(ready.Owed).Packs);
        Assert.Equal([("B-1", 20m), ("B-2", 50m)], ready.Stock.Select(stock => (stock.BatchNumber, stock.AvailablePacks)));
        CreateLoadingRecordRequest Replace(params (Guid Note, decimal Packs)[] items)
        {
            var later = Load(world, 0); later.Lines = [];
            later.Replacements = items.Select(item => new LoadingReplacementRequest { AllocateProductionOrderId = world.List.Id, ProductPackingId = ready.Owed[0].ProductPackingId!.Value,
                FinishedGoodsTransferNoteId = item.Note, Packs = item.Packs }).ToList();
            return later;
        }
        Assert.Equal("Loading.Replacement", (await Shipping.CreateLoadingRecord(Replace((world.Late.Id, 6)))).Error.Code);
        db.ChangeTracker.Clear();
        var replaced = await Shipping.CreateLoadingRecord(Replace((world.Early.Id, 2), (world.Late.Id, 3)));
        Assert.True(replaced.IsSuccess, replaced.IsFailure ? replaced.Error.Description : null);
        db.ChangeTracker.Clear();
        Assert.Equal(5, (await db.FinishedGoodsRepackagings.SingleAsync()).ReplacedPacks);
        Assert.Equal((2700m, 300m), ((await db.FinishedGoodsTransferNotes.SingleAsync(note => note.Id == world.Early.Id)).AllocatedQuantity,
            (await db.FinishedGoodsTransferNotes.SingleAsync(note => note.Id == world.Late.Id)).AllocatedQuantity));
        Assert.Empty(await Shipping.ReadyForLoading(null));
        Assert.Equal(30, (await db.AllocateProductionOrders.SingleAsync()).Products.Single().FulfilledQuantities.Sum(line => line.Quantity));
    }

    [Fact]
    public async Task Goods_held_for_another_customer_are_neither_offered_nor_accepted_as_a_substitute_or_replacement()
    {
        var world = await Seed(Everything);
        var other = new Customer { Id = Guid.NewGuid(), Name = "Pharmacy", Email = "other@example.test" };
        db.Add(other);
        world.Late.CustomerId = other.Id;
        await db.SaveChangesAsync();

        Assert.Empty(Assert.Single(Assert.Single(await Shipping.Substitutable(null)).Batches).Replacements);
        var asked = await Shipping.RequestSubstitution(new RequestBatchSubstitution
            { AllocateProductionOrderId = world.List.Id, OriginalNoteId = world.Early.Id, ReplacementNoteId = world.Late.Id, Packs = 10, Reason = "Damaged cartons" });
        Assert.Equal("Substitution.Replacement", asked.Error.Code);
        Assert.Contains("held for another customer", asked.Error.Description);
        db.ChangeTracker.Clear();

        var damaged = Load(world, 25);
        damaged.Lines[0].DamagedPacks = 5; damaged.Lines[0].DamageNotes = "Crushed";
        Assert.True((await Shipping.CreateLoadingRecord(damaged)).IsSuccess);
        db.ChangeTracker.Clear();
        var ready = Assert.Single(await Shipping.ReadyForLoading(null));
        Assert.Equal(["B-1"], ready.Stock.Select(stock => stock.BatchNumber));
        CreateLoadingRecordRequest Replace()
        {
            var later = Load(world, 0); later.Lines = [];
            later.Replacements = [new() { AllocateProductionOrderId = world.List.Id, ProductPackingId = ready.Owed[0].ProductPackingId!.Value, FinishedGoodsTransferNoteId = world.Late.Id, Packs = 5 }];
            return later;
        }
        Assert.Equal("FinishedGoodsTransferNote.OtherCustomer", (await Shipping.CreateLoadingRecord(Replace())).Error.Code);
        db.ChangeTracker.Clear();

        // Once the hold ends the same goods are general stock again.
        (await db.FinishedGoodsTransferNotes.SingleAsync(note => note.Id == world.Late.Id)).CustomerHoldReleasedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        var replaced = await Shipping.CreateLoadingRecord(Replace());
        Assert.True(replaced.IsSuccess, replaced.IsFailure ? replaced.Error.Description : null);
    }

    [Fact]
    public async Task Damaged_packs_can_be_replaced_in_the_same_loading_and_an_unreplaced_list_is_not_fully_dispatched()
    {
        var world = await Seed(Everything);
        var packing = world.List.Products[0].ProductPackingId!.Value;
        var request = Load(world, 28);
        request.Lines[0].DamagedPacks = 2;
        request.Replacements = [new() { AllocateProductionOrderId = world.List.Id, ProductPackingId = packing, FinishedGoodsTransferNoteId = world.Late.Id, Packs = 1 }];
        var made = await Shipping.CreateLoadingRecord(request);
        Assert.True(made.IsSuccess, made.IsFailure ? made.Error.Description : null);
        var waybill = (await Shipping.IssueWaybill(new IssueWaybillRequest { LoadingRecordId = made.Value.Id })).Value;
        Assert.True((await Shipping.Dispatch(waybill.Id)).IsSuccess);
        db.ChangeTracker.Clear();
        // 29 of 30 have gone: one damaged pack is still to be replaced.
        Assert.Null((await db.AllocateProductionOrders.SingleAsync()).DispatchedAt);
        Assert.Equal(1, Assert.Single(Assert.Single(await Shipping.ReadyForLoading(null)).Owed).Packs);
        Assert.Equal((2800m, 100m), ((await db.FinishedGoodsTransferNotes.SingleAsync(note => note.Id == world.Early.Id)).DispatchedQuantity,
            (await db.FinishedGoodsTransferNotes.SingleAsync(note => note.Id == world.Late.Id)).DispatchedQuantity));
    }

    [Theory]
    [InlineData(CommercialTransactionStatus.Priced)]
    [InlineData(CommercialTransactionStatus.AwaitingApproval)]
    [InlineData(CommercialTransactionStatus.Documented)]
    [InlineData(CommercialTransactionStatus.PfiSent)]
    public async Task Goods_can_be_loaded_before_the_order_is_approved_but_leave_only_after(CommercialTransactionStatus status)
    {
        var world = await Seed(Everything);
        world.Transaction.Status = status; await db.SaveChangesAsync();
        Assert.False(Assert.Single(await Shipping.ReadyForLoading(null)).OrderApproved);
        var loading = await Shipping.CreateLoadingRecord(Load(world, 30));
        Assert.True(loading.IsSuccess, loading.IsFailure ? loading.Error.Description : null);
        var waybill = new IssueWaybillRequest { LoadingRecordId = loading.Value.Id, DeliveryMethod = DeliveryMethod.CompanyTransport };
        Assert.Equal("Shipping.NotApproved", (await Shipping.IssueWaybill(waybill)).Error.Code);
        Assert.False(Assert.Single((await Shipping.LoadingRecords(null, 1, 20, null)).Data).OrderApproved);

        (await db.CommercialTransactions.SingleAsync()).Status = CommercialTransactionStatus.Approved; await db.SaveChangesAsync();
        var issued = await Shipping.IssueWaybill(waybill);
        Assert.True(issued.IsSuccess, issued.IsFailure ? issued.Error.Description : null);
        Assert.True((await Shipping.Dispatch(issued.Value.Id)).IsSuccess);
        Assert.Equal("Loading.Dispatched", (await Shipping.Unload(loading.Value.Id, new UnloadRequest { Reason = "Too late" })).Error.Code);
    }

    [Fact]
    public async Task A_cancelled_transaction_and_an_unsettled_packing_list_are_not_loaded()
    {
        var world = await Seed(Everything);
        world.Transaction.Status = CommercialTransactionStatus.RecostRequired; world.List.Approved = false; await db.SaveChangesAsync();
        Assert.Empty(await Shipping.ReadyForLoading(null));
        Assert.Equal("Loading.Line", (await Shipping.CreateLoadingRecord(Load(world, 30))).Error.Code);
        (await db.CommercialTransactions.SingleAsync()).Status = CommercialTransactionStatus.Cancelled; await db.SaveChangesAsync();
        Assert.Equal("Loading.Cancelled", (await Shipping.CreateLoadingRecord(Load(world, 30))).Error.Code);
    }

    [Fact]
    public async Task Unloading_withdraws_the_record_and_waybill_and_the_packs_can_be_loaded_again()
    {
        var world = await Seed(Everything);
        var loading = (await Shipping.CreateLoadingRecord(Load(world, 30))).Value;
        Assert.True((await Shipping.IssueWaybill(new IssueWaybillRequest { LoadingRecordId = loading.Id })).IsSuccess);
        Assert.Equal("Loading.UnloadReason", (await Shipping.Unload(loading.Id, new UnloadRequest { Reason = " " })).Error.Code);
        var result = await Shipping.Unload(loading.Id, new UnloadRequest { Reason = "Order rejected" });
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Description : null);
        Assert.Empty(await db.LoadingRecords.ToListAsync());
        Assert.Empty(await db.ShipmentWaybills.ToListAsync());
        var kept = await db.LoadingRecords.IgnoreQueryFilters().SingleAsync();
        Assert.Equal(("Order rejected", actor.UserId), (kept.UnloadReason, kept.LastDeletedById));
        var list = await db.AllocateProductionOrders.SingleAsync();
        Assert.Equal((AllocateProductionOrderStatus.Pending, null), (list.Status, list.LoadedAt));
        Assert.Equal(30, Assert.Single(Assert.Single(await Shipping.ReadyForLoading(null)).Lines).PlannedPacks);
        Assert.True((await Shipping.CreateLoadingRecord(Load(world, 30))).IsSuccess);
    }

    [Fact]
    public async Task A_transaction_is_cancelled_only_after_its_goods_are_unloaded()
    {
        var world = await Seed([.. Everything, PermissionKeys.CanCancelCommercialTransaction]);
        world.Transaction.Status = CommercialTransactionStatus.Rejected; await db.SaveChangesAsync();
        var loading = (await Shipping.CreateLoadingRecord(Load(world, 30))).Value;
        var costing = new APP.Services.CommercialTransactions.CommercialTransactionService(db);
        var cancel = new CancelCommercialTransactionRequest { Version = world.Transaction.Version, Reason = "Rejected by the GM" };
        Assert.Equal("CommercialTransaction.Loaded", (await costing.Cancel(world.Transaction.Id, cancel)).Error.Code);
        Assert.True((await Shipping.Unload(loading.Id, new UnloadRequest { Reason = "Order rejected" })).IsSuccess);
        var cancelled = await costing.Cancel(world.Transaction.Id, cancel);
        Assert.True(cancelled.IsSuccess, cancelled.IsFailure ? cancelled.Error.Description : null);
    }

    [Fact]
    public async Task Damaged_packs_stay_owed_after_unloading_and_block_costing_again_until_the_transaction_is_cancelled()
    {
        var world = await Seed([.. Everything, PermissionKeys.CanCancelCommercialTransaction, PermissionKeys.CanCreateCommercialTransaction]);
        world.Transaction.Status = CommercialTransactionStatus.Rejected; await db.SaveChangesAsync();
        var request = Load(world, 25); request.Lines[0].DamagedPacks = 5; request.Lines[0].DamageNotes = "Crushed";
        var loading = await Shipping.CreateLoadingRecord(request);
        Assert.True(loading.IsSuccess, loading.IsFailure ? loading.Error.Description : null);
        Assert.True((await Shipping.Unload(loading.Value.Id, new UnloadRequest { Reason = "Order rejected" })).IsSuccess);
        db.ChangeTracker.Clear();

        Assert.Equal(5, Assert.Single(Assert.Single(await Shipping.ReadyForLoading(null)).Owed).Packs);
        var costing = new APP.Services.CommercialTransactions.CommercialTransactionService(db);
        Assert.Equal("CommercialTransaction.DamagedPacks", (await costing.Recost(world.Transaction.Id, new() { Version = world.Transaction.Version })).Error.Code);
        Assert.Equal("CommercialTransaction.DamagedPacks", (await APP.Services.CommercialTransactions.CommercialTransactionService.EditingProblem(db, world.List.Id)).Code);

        Assert.True((await costing.Cancel(world.Transaction.Id, new CancelCommercialTransactionRequest { Version = world.Transaction.Version, Reason = "Start again" })).IsSuccess);
        var damage = await db.FinishedGoodsRepackagings.SingleAsync();
        Assert.Equal((null, loading.Value.Id, 500m), (damage.AllocateProductionOrderId, damage.LoadingRecordId!.Value, damage.DamagedQuantity));
        Assert.Null(await APP.Services.CommercialTransactions.CommercialTransactionService.EditingProblem(db, world.List.Id));
    }

    [Fact]
    public async Task Each_step_needs_its_own_key()
    {
        var world = await Seed();
        Assert.Equal(ErrorType.Forbidden, (await Shipping.CreateLoadingRecord(Load(world, 30))).Error.Type);
        Assert.Equal(ErrorType.Forbidden, (await Shipping.IssueWaybill(new IssueWaybillRequest { LoadingRecordId = Guid.NewGuid() })).Error.Type);
        Assert.Equal(ErrorType.Forbidden, (await Shipping.Unload(Guid.NewGuid(), new UnloadRequest { Reason = "No" })).Error.Type);
        Assert.Equal(ErrorType.Forbidden, (await Shipping.Dispatch(Guid.NewGuid())).Error.Type);
        Assert.Equal(ErrorType.Forbidden, (await Shipping.RecordPod(Guid.NewGuid(), new RecordPodRequest())).Error.Type);
        Assert.Equal(ErrorType.Forbidden, (await Shipping.RequestSubstitution(new RequestBatchSubstitution())).Error.Type);
        Assert.Equal(ErrorType.Forbidden, (await Shipping.ApproveSubstitution(Guid.NewGuid(), new DecideBatchSubstitutionRequest())).Error.Type);
        Assert.Equal(ErrorType.Forbidden, (await Shipping.RejectSubstitution(Guid.NewGuid(), new DecideBatchSubstitutionRequest { Comments = "No" })).Error.Type);
        Assert.Empty(await db.LoadingRecords.ToListAsync());
    }

    [Theory]
    [InlineData(nameof(ShippingController.GetReadyForLoading), PermissionKeys.CanViewFinishedGoodsShipping)]
    [InlineData(nameof(ShippingController.GetLoadingRecords), PermissionKeys.CanViewFinishedGoodsShipping)]
    [InlineData(nameof(ShippingController.GetShipmentWaybills), PermissionKeys.CanViewFinishedGoodsShipping)]
    [InlineData(nameof(ShippingController.CreateLoadingRecord), PermissionKeys.CanLoadFinishedGoods)]
    [InlineData(nameof(ShippingController.UnloadLoadingRecord), PermissionKeys.CanUnloadFinishedGoods)]
    [InlineData(nameof(ShippingController.GetLoadingSupervisors), PermissionKeys.CanLoadFinishedGoods)]
    [InlineData(nameof(ShippingController.IssueShipmentWaybill), PermissionKeys.CanCreateWaybillForFgw)]
    [InlineData(nameof(ShippingController.DispatchShipmentWaybill), PermissionKeys.CanDispatchFinishedGoods)]
    [InlineData(nameof(ShippingController.RecordShipmentPod), PermissionKeys.CanDeliverFinishedGoods)]
    [InlineData(nameof(ShippingController.GetBatchSubstitutions), PermissionKeys.CanViewBatchSubstitutions)]
    [InlineData(nameof(ShippingController.GetBatchSubstitutionCandidates), PermissionKeys.CanRequestBatchSubstitution)]
    [InlineData(nameof(ShippingController.RequestBatchSubstitution), PermissionKeys.CanRequestBatchSubstitution)]
    [InlineData(nameof(ShippingController.ApproveBatchSubstitution), PermissionKeys.CanApproveBatchSubstitution)]
    [InlineData(nameof(ShippingController.RejectBatchSubstitution), PermissionKeys.CanRejectBatchSubstitution)]
    public void Each_endpoint_names_its_key(string action, string key)
    {
        var method = typeof(ShippingController).GetMethod(action)!;
        Assert.Equal(key, Assert.Single(method.GetCustomAttributes<AuthorizeAttribute>()).Policy);
        Assert.Null(method.GetCustomAttribute<AllowAnonymousAttribute>());
    }

    [Theory]
    [InlineData(PermissionKeys.CanViewFinishedGoodsShipping)]
    [InlineData(PermissionKeys.CanViewBatchSubstitutions)]
    [InlineData(PermissionKeys.CanRequestBatchSubstitution)]
    [InlineData(PermissionKeys.CanApproveBatchSubstitution)]
    [InlineData(PermissionKeys.CanRejectBatchSubstitution)]
    public void Each_new_key_is_registered_once(string key) =>
        Assert.Single(PermissionUtils.GeneratePermissions(), permission => permission.Key == key);
}
