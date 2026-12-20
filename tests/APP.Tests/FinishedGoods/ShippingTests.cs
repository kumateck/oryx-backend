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
        PermissionKeys.CanRequestBatchSubstitution,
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
        Assert.Equal([(world.Early.Id, 20m), (world.Late.Id, 10m)], (await db.LoadingRecordLines.ToListAsync()).Select(line => (line.FinishedGoodsTransferNoteId, line.LoadedPacks)).OrderBy(line => line.LoadedPacks == 10).ToList());
        Assert.Equal(2, await db.ShipmentWaybillLines.CountAsync());
        Assert.Equal(BatchSubstitutionStatus.Approved, (await db.BatchSubstitutions.SingleAsync()).Status);
    }

    [Fact]
    public async Task Each_step_needs_its_own_key()
    {
        var world = await Seed();
        Assert.Equal(ErrorType.Forbidden, (await Shipping.CreateLoadingRecord(Load(world, 30))).Error.Type);
        Assert.Equal(ErrorType.Forbidden, (await Shipping.IssueWaybill(new IssueWaybillRequest { LoadingRecordId = Guid.NewGuid() })).Error.Type);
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
