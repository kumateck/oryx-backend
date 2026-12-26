using System.Reflection;
using API.Controllers;
using APP.IRepository;
using APP.Mapper;
using APP.Repository;
using APP.Services.CommercialTransactions;
using APP.Services.FinishedGoods;
using APP.Utils;
using AutoMapper;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Customers;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.Permissions;
using DOMAIN.Entities.ProductionOrders;
using DOMAIN.Entities.ProductionSchedules;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.Products.Production;
using DOMAIN.Entities.Roles;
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
/// The New Customer Packing List (Per Department): a list is per customer and department and fulfils one customer
/// request (CPO). Save as Draft keeps it editable without review; Submit to Costing starts its approval, and only
/// submitted lists reach Costing's Pending Packing Lists.
/// </summary>
public sealed class CustomerPackingListTests
{
    private sealed class Actor : ICurrentUserService
    {
        public Guid? UserId { get; set; } = Guid.NewGuid();
        public Guid? DepartmentId { get; set; }
        public string DepartmentType => string.Empty;
    }

    /// <summary>Records which approval calls were made.</summary>
    public class Recording : DispatchProxy
    {
        public static readonly List<(string Method, Guid Id)> Calls = [];
        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            if (method!.Name == nameof(IApprovalRepository.CreateInitialApprovalsAsync)) lock (Calls) Calls.Add((method.Name, (Guid)args![1]!));
            return method.ReturnType == typeof(Task) ? Task.CompletedTask : null;
        }
    }

    private readonly Actor actor = new();
    private readonly ApplicationDbContext db;
    private readonly IMapper mapper = new MapperConfiguration(c => c.AddProfile<OryxMapper>()).CreateMapper();
    private readonly IApprovalRepository approvals = DispatchProxy.Create<IApprovalRepository, Recording>();
    public CustomerPackingListTests() => db = new(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, actor);

    private ProductionOrderRepository Lists => new(db, mapper, approvals);

    private sealed record World(Department Tablets, Department Syrup, Customer Customer, ProductionOrder Order, DepartmentProductionOrder TabletRequest,
        DepartmentProductionOrder SyrupRequest, Product Tablet, Product SyrupProduct, ProductPacking Packing, FinishedGoodsTransferNote Early, FinishedGoodsTransferNote Late);

    /// <summary>
    /// Order PO-QT-1 asks for 100 packs of a tablet (CPO-001, Tablets) and 10 of a syrup (CPO-002, Syrup). The store
    /// holds two released tablet batches of 50 packs: B-1 expiring next year and B-2 the year after.
    /// </summary>
    private async Task<World> Seed(params string[] keys)
    {
        var role = new Role { Id = Guid.NewGuid(), Name = "Store" };
        var tablets = new Department { Id = Guid.NewGuid(), Name = "Tablet", Type = DepartmentType.Production };
        var syrup = new Department { Id = Guid.NewGuid(), Name = "Syrup", Type = DepartmentType.Production };
        actor.DepartmentId = tablets.Id;
        db.AddRange(tablets, syrup, role, new User { Id = actor.UserId!.Value, UserName = "store", DepartmentId = tablets.Id });
        db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = actor.UserId.Value, RoleId = role.Id });
        var claim = 0;
        foreach (var key in keys)
        {
            db.RoleClaims.Add(new IdentityRoleClaim<Guid> { Id = ++claim, RoleId = role.Id, ClaimType = AppConstants.Permission, ClaimValue = key });
            db.PermissionTypes.Add(new PermissionType { Id = Guid.NewGuid(), RoleClaimId = claim, Key = key, Type = "Edit" });
        }
        var unit = new UnitOfMeasure { Id = Guid.NewGuid(), Name = "Tablet", Symbol = "tablet" };
        var tablet = new Product { Id = Guid.NewGuid(), Name = "Paracetamol", Code = "P-1", DepartmentId = tablets.Id, BaseUomId = unit.Id, BaseQuantity = 1 };
        var syrupProduct = new Product { Id = Guid.NewGuid(), Name = "Cough syrup", Code = "S-1", DepartmentId = syrup.Id, BaseUomId = unit.Id, BaseQuantity = 1 };
        var packing = new ProductPacking { Id = Guid.NewGuid(), ProductId = tablet.Id, Name = "100 tablets", PackPerShipper = 20, BasePackingUomId = unit.Id };
        var syrupPacking = new ProductPacking { Id = Guid.NewGuid(), ProductId = syrupProduct.Id, Name = "100 ml", PackPerShipper = 24, BasePackingUomId = unit.Id };
        var scheduled = new ProductionScheduleProduct { Id = Guid.NewGuid(), ProductId = tablet.Id };
        FinishedGoodsTransferNote Batch(string number, int years)
        {
            var bmr = new BatchManufacturingRecord { Id = Guid.NewGuid(), ProductionScheduleProductId = scheduled.Id, BatchNumber = number, Status = BatchManufacturingStatus.Approved,
                ManufacturingDate = DateTime.UtcNow.AddMonths(-1), ExpiryDate = DateTime.UtcNow.AddYears(years) };
            db.Add(bmr);
            return new FinishedGoodsTransferNote { Id = Guid.NewGuid(), BatchManufacturingRecordId = bmr.Id, TotalQuantity = 5000, QuantityReceived = 5000, QuantityPerPack = 100,
                ProductPackingId = packing.Id, UoMId = unit.Id, IsApproved = true, Approved = true, TransferNoteNumber = $"FGTN-{number}" };
        }
        var early = Batch("B-1", 1);
        var late = Batch("B-2", 2);
        var customer = new Customer { Id = Guid.NewGuid(), Name = "Tobinco", Email = "customer@example.test" };
        var order = new ProductionOrder { Id = Guid.NewGuid(), Code = "PO-QT-1", Approved = true, CustomerId = customer.Id,
            Products = [new() { ProductId = tablet.Id, ProductPackingId = packing.Id, TotalOrderQuantity = 100 }, new() { ProductId = syrupProduct.Id, ProductPackingId = syrupPacking.Id, TotalOrderQuantity = 10 }] };
        var tabletRequest = new DepartmentProductionOrder { Id = Guid.NewGuid(), Code = "CPO-001", DepartmentId = tablets.Id,
            Demands = [new() { Id = Guid.NewGuid(), ProductionOrderId = order.Id, ProductId = tablet.Id, ProductPackingId = packing.Id }] };
        var syrupRequest = new DepartmentProductionOrder { Id = Guid.NewGuid(), Code = "CPO-002", DepartmentId = syrup.Id,
            Demands = [new() { Id = Guid.NewGuid(), ProductionOrderId = order.Id, ProductId = syrupProduct.Id, ProductPackingId = syrupPacking.Id }] };
        db.AddRange(unit, tablet, syrupProduct, packing, syrupPacking, scheduled, early, late, customer, order, tabletRequest, syrupRequest);
        await db.SaveChangesAsync();
        return new World(tablets, syrup, customer, order, tabletRequest, syrupRequest, tablet, syrupProduct, packing, early, late);
    }

    private static AllocateProductionOrderRequest List(World world, bool submit, int packs = 30, Guid? department = null, Guid? request = null, Guid? product = null) => new()
    {
        ProductionOrderId = world.Order.Id, DepartmentId = department ?? world.Tablets.Id, DepartmentProductionOrderId = request ?? world.TabletRequest.Id,
        PackingDate = new DateTime(2026, 12, 20), Notes = " Pack in shrink wrap ", Submit = submit,
        Products = [new() { ProductId = product ?? world.Tablet.Id, ProductPackingId = world.Packing.Id, FulfilledQuantities = [new() { FinishedGoodsTransferNoteId = world.Early.Id, Quantity = packs }] }],
    };

    private bool Started(Guid id) { lock (Recording.Calls) return Recording.Calls.Contains((nameof(IApprovalRepository.CreateInitialApprovalsAsync), id)); }

    [Fact]
    public async Task A_draft_holds_its_department_request_date_and_notes_and_reserves_stock_without_review()
    {
        var world = await Seed(PermissionKeys.CanGeneratePackingList);
        var made = await Lists.CreateProductOrderAllocation(List(world, submit: false));
        Assert.True(made.IsSuccess, made.IsFailure ? made.Error.Description : null);
        var list = await db.AllocateProductionOrders.SingleAsync();
        Assert.Equal((world.Tablets.Id, world.TabletRequest.Id, new DateTime(2026, 12, 20), "Pack in shrink wrap"), (list.DepartmentId, list.DepartmentProductionOrderId, list.PackingDate, list.Notes));
        // The desktop sends a plain day; Postgres only takes UTC timestamps, so the day must be stored as UTC.
        Assert.Equal(DateTimeKind.Utc, list.PackingDate?.Kind);
        Assert.Null(list.SubmittedAt);
        Assert.False(Started(list.Id));
        Assert.Equal(3000, (await db.FinishedGoodsTransferNotes.SingleAsync(note => note.Id == world.Early.Id)).AllocatedQuantity);
        Assert.Empty(await new CommercialTransactionService(db).PendingCustomers());
    }

    [Fact]
    public async Task Submit_to_Costing_starts_approval_and_puts_the_list_on_Costing_once_approved()
    {
        var world = await Seed(PermissionKeys.CanGeneratePackingList, PermissionKeys.CanEditPackingList);
        var draft = (await Lists.CreateProductOrderAllocation(List(world, submit: false))).Value;
        var edited = await Lists.UpdateProductOrderAllocation(draft, List(world, submit: true, packs: 40), actor.UserId);
        Assert.True(edited.IsSuccess, edited.IsFailure ? edited.Error.Description : null);
        var list = await db.AllocateProductionOrders.SingleAsync();
        Assert.NotNull(list.SubmittedAt);
        Assert.Equal(actor.UserId, list.SubmittedById);
        Assert.True(Started(list.Id));
        Assert.Equal(4000, (await db.FinishedGoodsTransferNotes.SingleAsync(note => note.Id == world.Early.Id)).AllocatedQuantity);

        list.Approved = true;
        await db.SaveChangesAsync();
        Assert.Equal("Tobinco", Assert.Single(await new CommercialTransactionService(db).PendingCustomers()).CustomerName);

        var submitted = (await Lists.CreateProductOrderAllocation(List(world, submit: true, packs: 10))).Value;
        Assert.True(Started(submitted));
    }

    [Fact]
    public async Task A_list_holds_only_its_departments_products_and_the_customer_requests_for_that_department()
    {
        var world = await Seed(PermissionKeys.CanGeneratePackingList);
        Assert.Equal("AllocateProductionOrder.Department", (await Lists.CreateProductOrderAllocation(List(world, false, department: world.Syrup.Id, request: world.SyrupRequest.Id))).Error.Code);
        Assert.Equal("AllocateProductionOrder.Request", (await Lists.CreateProductOrderAllocation(List(world, false, request: world.SyrupRequest.Id))).Error.Code);
        Assert.Empty(db.AllocateProductionOrders);
    }

    [Fact]
    public async Task Editing_needs_its_own_key_and_a_list_is_editable_until_the_customers_PO_is_matched()
    {
        var world = await Seed(PermissionKeys.CanGeneratePackingList);
        var draft = (await Lists.CreateProductOrderAllocation(List(world, submit: false))).Value;
        Assert.Equal(ErrorType.Forbidden, (await Lists.UpdateProductOrderAllocation(draft, List(world, true), actor.UserId)).Error.Type);
        Assert.Null((await db.AllocateProductionOrders.SingleAsync()).SubmittedAt);

        var editor = new CustomerPackingListTests();
        var other = await editor.Seed(PermissionKeys.CanGeneratePackingList, PermissionKeys.CanEditPackingList);
        var id = (await editor.Lists.CreateProductOrderAllocation(List(other, submit: true))).Value;
        (await editor.db.AllocateProductionOrders.SingleAsync()).Approved = true;
        await editor.db.SaveChangesAsync();
        // Approved but not yet costed: editing sends it for approval again.
        Assert.True((await editor.Lists.UpdateProductOrderAllocation(id, List(other, true, packs: 20), editor.actor.UserId)).IsSuccess);
        Assert.False((await editor.db.AllocateProductionOrders.SingleAsync()).Approved);
        var transaction = new DOMAIN.Entities.CommercialTransactions.CommercialTransaction { Id = Guid.NewGuid(), Code = "CT-1", CustomerId = other.Customer.Id,
            Status = DOMAIN.Entities.CommercialTransactions.CommercialTransactionStatus.PfiSent, PackingLists = [new() { Id = Guid.NewGuid(), AllocateProductionOrderId = id }] };
        editor.db.Add(transaction);
        await editor.db.SaveChangesAsync();
        // Costed: it can still be edited, and its transaction must then be costed again.
        Assert.True((await editor.Lists.UpdateProductOrderAllocation(id, List(other, true, packs: 15), editor.actor.UserId)).IsSuccess);
        Assert.Equal((DOMAIN.Entities.CommercialTransactions.CommercialTransactionStatus.RecostRequired, 1), (transaction.Status, transaction.Version));
        var row = new AllocateProductionOrderDto { Id = id };
        await editor.Lists.AddTransactionCodes([row]);
        Assert.Equal(("CT-1", false), (row.CommercialTransactionCode, row.CustomerPoMatched));
        transaction.Status = DOMAIN.Entities.CommercialTransactions.CommercialTransactionStatus.Approved;
        await editor.db.SaveChangesAsync();
        await editor.Lists.AddTransactionCodes([row]);
        Assert.True(row.CustomerPoMatched);
        Assert.Equal("AllocateProductionOrder.Locked", (await editor.Lists.UpdateProductOrderAllocation(id, List(other, true, packs: 10), editor.actor.UserId)).Error.Code);
    }

    [Fact]
    public async Task The_dialog_lists_the_customers_requests_for_a_department_with_batches_earliest_expiry_first()
    {
        var world = await Seed(PermissionKeys.CanGeneratePackingList);
        var made = (await Lists.CreateProductOrderAllocation(List(world, submit: false, packs: 20))).Value;
        var request = Assert.Single(await new PackingListRequests(db).For(world.Customer.Id, world.Tablets.Id));
        Assert.Equal(("CPO-001", world.Order.Id, "PO-QT-1"), (request.Code, request.ProductionOrderId, request.OrderCode));
        var product = Assert.Single(request.Products);
        // 100 ordered, 20 already on a list; 80 of 100 packs left in the store.
        Assert.Equal(("Paracetamol", "100 tablets", 20m, 80m, 80m), (product.ProductName, product.PackingStyle, product.PacksPerShipper, product.Requested, product.Available));
        Assert.Equal([("B-1", 30m), ("B-2", 50m)], product.Batches.Select(batch => (batch.BatchNumber, batch.AvailablePacks)));
        Assert.Equal("CPO-002", Assert.Single(await new PackingListRequests(db).For(world.Customer.Id, world.Syrup.Id)).Code);
        Assert.Empty(await new PackingListRequests(db).For(Guid.NewGuid(), world.Tablets.Id));
        // Editing that list counts its own 20 packs of B-1 back in.
        var editing = Assert.Single(Assert.Single(await new PackingListRequests(db).For(world.Customer.Id, world.Tablets.Id, made)).Products);
        Assert.Equal((100m, 100m), (editing.Requested, editing.Available));
        Assert.Equal([("B-1", 50m), ("B-2", 50m)], editing.Batches.Select(batch => (batch.BatchNumber, batch.AvailablePacks)));
    }

    [Fact]
    public async Task Goods_held_for_a_customer_are_proposed_and_counted_only_for_that_customer()
    {
        var world = await Seed(PermissionKeys.CanGeneratePackingList);
        var other = new Customer { Id = Guid.NewGuid(), Name = "Pharmacy", Email = "other@example.test" };
        db.Add(other);
        var late = await db.FinishedGoodsTransferNotes.Include(note => note.BatchManufacturingRecord).SingleAsync(note => note.BatchManufacturingRecord.BatchNumber == "B-2");
        late.CustomerId = other.Id;
        await db.SaveChangesAsync();
        var packing = late.ProductPackingId!.Value;

        var product = Assert.Single(Assert.Single(await new PackingListRequests(db).For(world.Customer.Id, world.Tablets.Id)).Products);
        Assert.Equal(["B-1"], product.Batches.Select(batch => batch.BatchNumber));
        Assert.Equal((50m, 100m), (await QuotationAmendments.FreePacks(db, world.Tablet.Id, packing, world.Customer.Id),
            await QuotationAmendments.FreePacks(db, world.Tablet.Id, packing, other.Id)));

        late.CustomerId = world.Customer.Id;
        await db.SaveChangesAsync();
        product = Assert.Single(Assert.Single(await new PackingListRequests(db).For(world.Customer.Id, world.Tablets.Id)).Products);
        Assert.Equal(["B-1", "B-2"], product.Batches.Select(batch => batch.BatchNumber));

        // The note's goods go to the customer's request, on a list of the product's department that is with Costing.
        var made = await Lists.GeneratePackingListsFromTransferNote(late.Id, new() { FefoExceptionReason = "Made for this customer" });
        Assert.True(made.IsSuccess, made.IsFailure ? made.Error.Description : null);
        var id = Assert.Single(made.Value);
        var list = await db.AllocateProductionOrders.AsNoTracking().SingleAsync(item => item.Id == id);
        Assert.Equal(world.Tablets.Id, list.DepartmentId);
        Assert.NotNull(list.DepartmentProductionOrderId);
        Assert.NotNull(list.SubmittedAt);
    }

    /// <summary>The customer ordered 25 and agreed to 45, then to 50; the order keeps 25 and only the stock limits the list.</summary>
    [Fact]
    public async Task A_list_can_go_above_the_order_when_made_edited_or_topped_up_and_only_stock_limits_it()
    {
        var world = await Seed(PermissionKeys.CanGeneratePackingList, PermissionKeys.CanEditPackingList, PermissionKeys.CanCancelFinishedGoodsAllocation);
        world.Order.Products.Single(line => line.ProductId == world.Tablet.Id).TotalOrderQuantity = 25;
        await db.SaveChangesAsync();

        var made = await Lists.CreateProductOrderAllocation(List(world, submit: false, packs: 45));
        Assert.True(made.IsSuccess, made.IsFailure ? made.Error.Description : null);
        // Read as saved each time: a refused write drops what was tracked.
        async Task<ProductionOrderProducts> Saved() => (await db.ProductionOrders.AsNoTracking().Include(item => item.Products).ThenInclude(line => line.FulfilledQuantities).SingleAsync())
            .Products.Single(line => line.ProductId == world.Tablet.Id);
        var ordered = await Saved();
        Assert.Equal((25, true), (ordered.TotalOrderQuantity, ordered.Fulfilled));

        // Fully packed: the request is still offered, asking for nothing, so more can be added.
        var request = Assert.Single(await new PackingListRequests(db).For(world.Customer.Id, world.Tablets.Id));
        Assert.Equal((0m, 55m), (request.Products.Single().Requested, request.Products.Single().Available));

        var edited = await Lists.UpdateProductOrderAllocation(made.Value, List(world, submit: false, packs: 40), actor.UserId);
        Assert.True(edited.IsSuccess, edited.IsFailure ? edited.Error.Description : null);
        var topUp = await Lists.CreateProductOrderAllocation(List(world, submit: false, packs: 10));
        Assert.True(topUp.IsSuccess, topUp.IsFailure ? topUp.Error.Description : null);
        Assert.Equal(50m, (await Saved()).FulfilledQuantities.Sum(taken => taken.Quantity));
        Assert.Equal("FinishedGoodsTransferNote.OverAllocate", (await Lists.CreateProductOrderAllocation(List(world, submit: false, packs: 1))).Error.Code);

        // Taking the top-up off again leaves the order fully packed by the first list.
        var cancelled = await new FinishedGoodsWorkflow(db).Cancel(topUp.Value, new DOMAIN.Entities.FinishedGoods.RecallEvidenceRequest { Evidence = "Customer kept to 40" });
        Assert.True(cancelled.IsSuccess, cancelled.IsFailure ? cancelled.Error.Description : null);
        ordered = await Saved();
        Assert.Equal((40m, true), (ordered.FulfilledQuantities.Sum(taken => taken.Quantity), ordered.Fulfilled));
    }

    /// <summary>What the customer is charged follows the packs on the list, not the packs ordered.</summary>
    [Fact]
    public async Task Costing_prices_every_pack_on_a_list_above_the_order()
    {
        var world = await Seed(PermissionKeys.CanGeneratePackingList);
        world.Order.Products.Single(line => line.ProductId == world.Tablet.Id).TotalOrderQuantity = 25;
        var made = await Lists.CreateProductOrderAllocation(List(world, submit: true, packs: 45));
        Assert.True(made.IsSuccess, made.IsFailure ? made.Error.Description : null);
        (await db.AllocateProductionOrders.SingleAsync()).Approved = true;
        await db.SaveChangesAsync();
        Assert.Equal(45, Assert.Single((await new CommercialTransactionService(db).PendingPackingLists(null, null, 1, 20, null)).Data).TotalPacks);
    }

    [Theory]
    [InlineData("UpdateProductionOrderAllocation", PermissionKeys.CanEditPackingList)]
    [InlineData("GetPackingListRequests", PermissionKeys.CanGeneratePackingList)]
    public void Each_packing_list_task_names_its_key(string action, string key)
    {
        var method = Assert.Single(typeof(ProductionOrderController).GetMethods(), item => item.Name == action);
        Assert.Equal(key, Assert.Single(method.GetCustomAttributes<AuthorizeAttribute>()).Policy);
        Assert.Null(method.GetCustomAttribute<AllowAnonymousAttribute>());
        Assert.Single(PermissionUtils.GeneratePermissions(), permission => permission.Key == key);
    }
}
