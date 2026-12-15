using System.Reflection;
using API.Controllers;
using APP.Mapper;
using APP.Utils;
using Microsoft.AspNetCore.Authorization;
using APP.Repository;
using AutoMapper;
using DOMAIN.Entities.Customers;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.ProductionOrders;
using DOMAIN.Entities.Permissions;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.Roles;
using Microsoft.AspNetCore.Identity;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;
using SHARED.Services.Identity;
using Xunit;

namespace APP.Tests.Repository;

/// <summary>
/// Management chooses approved quotations; each production department gets one order with every customer's demand
/// for its products, while each customer's demand stays a customer order with its own prices.
/// </summary>
public sealed class DepartmentProductionOrderTests
{
    private static readonly Guid Tablets = Guid.NewGuid();
    private static readonly Guid Liquids = Guid.NewGuid();
    private static readonly Guid Warehouse = Guid.NewGuid();
    private static readonly IMapper Mapper = new MapperConfiguration(c => c.AddProfile<OryxMapper>()).CreateMapper();
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly Guid Refused = Guid.NewGuid();

    private static void Grant(ApplicationDbContext context, Guid actor, string key)
    {
        var role = new Role { Id = Guid.NewGuid(), Name = $"Role {key}" };
        var claim = context.RoleClaims.Local.Count + 1;
        context.Users.Add(new DOMAIN.Entities.Users.User { Id = actor, UserName = $"user-{actor}" });
        context.Roles.Add(role);
        context.UserRoles.Add(new IdentityUserRole<Guid> { UserId = actor, RoleId = role.Id });
        context.RoleClaims.Add(new IdentityRoleClaim<Guid> { Id = claim, RoleId = role.Id, ClaimType = AppConstants.Permission, ClaimValue = key });
        context.PermissionTypes.Add(new PermissionType { Id = Guid.NewGuid(), RoleClaimId = claim, Key = key, Type = "View" });
    }

    private sealed class User(Guid? department) : ICurrentUserService
    {
        public Guid? UserId => null;
        public Guid? DepartmentId => department;
        public string DepartmentType => null;
    }

    private sealed record World(ApplicationDbContext Context, string Database, Guid QuoteA, Guid QuoteB, Guid OldOrder, Guid Orphan);

    private static ApplicationDbContext Open(string database, Guid? department) =>
        new(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(database).Options, new User(department));

    /// <summary>Seeds a fresh database; the returned context belongs to a finished goods warehouse user.</summary>
    private static World Seed()
    {
        var database = Guid.NewGuid().ToString();
        var context = Open(database, Warehouse);
        var a = new Customer { Id = Guid.NewGuid(), Name = "Asante Pharmacy", Address = "Kumasi" };
        var b = new Customer { Id = Guid.NewGuid(), Name = "Coastal Stores", Address = "Takoradi" };
        var para = new Product { Id = Guid.NewGuid(), Name = "Paracetamol", Code = "FP-1", DepartmentId = Tablets, BaseQuantity = 1 };
        var syrup = new Product { Id = Guid.NewGuid(), Name = "Cough Syrup", Code = "FP-2", DepartmentId = Liquids, BaseQuantity = 1 };
        var orphan = new Product { Id = Guid.NewGuid(), Name = "Unassigned", Code = "FP-9", BaseQuantity = 1 };
        var paraBox = new ProductPacking { Id = Guid.NewGuid(), ProductId = para.Id, Name = "10 x 10", PackPerShipper = 50 };
        var syrupBottle = new ProductPacking { Id = Guid.NewGuid(), ProductId = syrup.Id, Name = "1 x 100 ml", PackPerShipper = 40 };
        var orphanBox = new ProductPacking { Id = Guid.NewGuid(), ProductId = orphan.Id, Name = "Box", PackPerShipper = 10 };
        CustomerQuotation Quote(string code, Customer customer, params (Product product, ProductPacking packing, int packs)[] items) => new()
        {
            Id = Guid.NewGuid(), Code = code, CustomerId = customer.Id, CurrencyId = Guid.NewGuid(), Status = CustomerQuotationStatus.Accepted, Approved = true,
            ValidUntil = DateTime.UtcNow.AddDays(30),
            Items = [.. items.Select(item => new CustomerQuotationItem { Id = Guid.NewGuid(), ProductId = item.product.Id, ProductPackingId = item.packing.Id, Quantity = item.packs, UnitPrice = 2 })],
        };
        var quoteA = Quote("Q-1", a, (para, paraBox, 15000), (syrup, syrupBottle, 400));
        var quoteB = Quote("Q-2", b, (para, paraBox, 10000));
        var orphanQuote = Quote("Q-3", b, (orphan, orphanBox, 10));
        var oldOrder = new ProductionOrder { Id = Guid.NewGuid(), Code = "PO-OLD", CustomerId = b.Id, Approved = true,
            Products = [new ProductionOrderProducts { ProductId = syrup.Id, ProductPackingId = syrupBottle.Id, TotalOrderQuantity = 200, Shippers = 5 }] };
        context.AddRange(
            new Department { Id = Tablets, Code = "TAB", Name = "Tablets", Type = DepartmentType.Production },
            new Department { Id = Liquids, Code = "LIQ", Name = "Liquids", Type = DepartmentType.Production },
            new Department { Id = Warehouse, Code = "FGW", Name = "FG Warehouse", Type = DepartmentType.NonProduction },
            a, b, para, syrup, orphan, paraBox, syrupBottle, orphanBox, quoteA, quoteB, orphanQuote, oldOrder);
        Grant(context, UserId, PermissionKeys.CanConvertCustomerQuotation);
        Grant(context, Refused, PermissionKeys.CanViewOrder);
        context.SaveChanges();
        context.ChangeTracker.Clear();
        return new World(context, database, quoteA.Id, quoteB.Id, oldOrder.Id, orphanQuote.Id);
    }

    private static ProductionOrderRepository Orders(ApplicationDbContext context) => new(context, Mapper, FinishedGoodsYieldTests.NoApprovals.Create());
    private static GenerateDepartmentProductionOrdersRequest From(IEnumerable<Guid> quotations, IEnumerable<Guid> orders = null) =>
        new() { QuotationIds = [.. quotations], CustomerOrderIds = [.. orders ?? []] };

    [Fact]
    public async Task Generating_rereads_the_convert_grant_and_writes_nothing_without_it()
    {
        var world = Seed();
        var refused = await Orders(world.Context).GenerateDepartmentOrders(From([world.QuoteA]), Refused);
        Assert.Equal("DepartmentProductionOrder.Permission", refused.Error.Code);
        await using var check = Open(world.Database, Warehouse);
        Assert.Empty(check.DepartmentProductionOrders);
        Assert.Empty(check.ProductionOrders.Where(order => order.Code != "PO-OLD"));
    }

    [Fact]
    public async Task Quotations_from_two_customers_make_one_order_per_department_with_each_customer_underneath()
    {
        var world = Seed();
        await using var _ = world.Context;
        var generated = await Orders(world.Context).GenerateDepartmentOrders(From([world.QuoteA, world.QuoteB], [world.OldOrder]), UserId);
        Assert.True(generated.IsSuccess, string.Join("; ", generated.Errors.Select(error => error.Description)));
        Assert.Matches(@"^PRD-\d{6}-001$", generated.Value.GenerationCode);
        Assert.Equal(["Liquids", "Tablets"], generated.Value.Orders.Select(order => order.Department.Name));
        Assert.All(generated.Value.Orders, order => Assert.Equal(generated.Value.GenerationId, order.GenerationId));

        var tablets = (await Orders(world.Context).GetDepartmentOrder(generated.Value.Orders.Single(order => order.Department.Name == "Tablets").Id)).Value;
        var line = Assert.Single(tablets.Lines);
        Assert.Equal(25000, line.Ordered);
        Assert.Equal(["Asante Pharmacy 15000 PO-Q-1 Q-1", "Coastal Stores 10000 PO-Q-2 Q-2"],
            line.Customers.Select(item => $"{item.Customer.Name} {item.Ordered} {item.CustomerOrderCode} {item.QuotationCode}"));
        Assert.Equal(300, line.Customers[0].Shippers);

        var liquids = (await Orders(world.Context).GetDepartmentOrder(generated.Value.Orders.Single(order => order.Department.Name == "Liquids").Id)).Value;
        Assert.Equal(["Asante Pharmacy 400", "Coastal Stores 200"], liquids.Lines.Single().Customers.Select(item => $"{item.Customer.Name} {item.Ordered}"));

        // Each customer still has their own customer order, at their quotation's prices, and the quotations are ordered.
        var customerOrders = await world.Context.ProductionOrders.AsNoTracking().Where(order => order.SourceCustomerQuotationId != null).ToListAsync();
        Assert.Equal(["PO-Q-1", "PO-Q-2"], customerOrders.Select(order => order.Code).Order());
        Assert.All(await world.Context.CustomerQuotations.Where(item => item.Id == world.QuoteA || item.Id == world.QuoteB).ToListAsync(),
            quotation => Assert.Equal(CustomerQuotationStatus.ConvertedToOrder, quotation.Status));
    }

    [Fact]
    public async Task The_same_customer_demand_is_never_ordered_twice()
    {
        var world = Seed();
        await using var _ = world.Context;
        Assert.True((await Orders(world.Context).GenerateDepartmentOrders(From([world.QuoteA], [world.OldOrder]), UserId)).IsSuccess);
        var again = await Orders(world.Context).GenerateDepartmentOrders(From([world.QuoteA]), UserId);
        Assert.Equal("CustomerQuotation.Status", again.Error.Code);
        var orderAgain = await Orders(world.Context).GenerateDepartmentOrders(From([], [world.OldOrder]), UserId);
        Assert.Equal("DepartmentProductionOrder.Taken", orderAgain.Error.Code);

        var sources = (await Orders(world.Context).GetDepartmentOrderSources()).Value;
        Assert.Equal(["Q-2", "Q-3"], sources.Quotations.Select(item => item.Code));
        Assert.DoesNotContain(sources.CustomerOrders, item => item.Code is "PO-OLD" or "PO-Q-1");
    }

    [Fact]
    public async Task A_preview_saves_nothing_and_a_product_without_a_department_is_refused()
    {
        var world = Seed();
        await using var _ = world.Context;
        var preview = await Orders(world.Context).PreviewDepartmentOrders(From([world.QuoteA, world.QuoteB]));
        Assert.Equal(["Liquids", "Tablets"], preview.Value.Select(order => order.Department.Name));
        Assert.Null(preview.Value.Single(order => order.Department.Name == "Tablets").Lines.Single().Customers[0].CustomerOrderId);
        Assert.Empty(await world.Context.DepartmentProductionOrders.ToListAsync());
        Assert.Equal(1, await world.Context.ProductionOrders.CountAsync());

        var orphan = await Orders(world.Context).GenerateDepartmentOrders(From([world.Orphan]), UserId);
        Assert.Equal("DepartmentProductionOrder.Department", orphan.Error.Code);
        Assert.Equal(ErrorType.Validation, orphan.Error.Type);
        Assert.Equal("DepartmentProductionOrder.Sources", (await Orders(world.Context).PreviewDepartmentOrders(From([]))).Error.Code);
    }

    [Fact]
    public async Task The_warehouse_sees_every_department_and_may_choose_one()
    {
        var world = Seed();
        await using var _ = world.Context;
        var generated = (await Orders(world.Context).GenerateDepartmentOrders(From([world.QuoteA, world.QuoteB]), UserId)).Value;
        var tablets = generated.Orders.Single(order => order.Department.Name == "Tablets").Id;
        var liquids = generated.Orders.Single(order => order.Department.Name == "Liquids").Id;
        Assert.Equal(2, (await Orders(world.Context).GetDepartmentOrders(1, 20, null, null, null)).Value.Data.Count());
        Assert.Equal([liquids], (await Orders(world.Context).GetDepartmentOrders(1, 20, null, Liquids, null)).Value.Data.Select(order => order.Id));
        Assert.Equal([tablets], (await Orders(world.Context).GetDepartmentOrders(1, 20, "coastal paracetamol", null, null)).Value.Data.Select(order => order.Id));
        // Nothing is packed yet, so none is fulfilled.
        Assert.Empty((await Orders(world.Context).GetDepartmentOrders(1, 20, null, null, true)).Value.Data);
        Assert.Equal(2, (await Orders(world.Context).GetDepartmentOrders(1, 20, null, null, false)).Value.Data.Count());
    }

    [Fact]
    public async Task Production_users_are_kept_to_their_department_by_the_server()
    {
        var world = Seed();
        await using var _ = world.Context;
        var generated = (await Orders(world.Context).GenerateDepartmentOrders(From([world.QuoteA, world.QuoteB]), UserId)).Value;
        var liquids = generated.Orders.Single(order => order.Department.Name == "Liquids").Id;
        await using var tablets = Open(world.Database, Tablets);
        // Asking for another department still gives only its own.
        var page = (await Orders(tablets).GetDepartmentOrders(1, 20, null, Liquids, null)).Value.Data.ToList();
        Assert.Equal(["Tablets"], page.Select(order => order.Department.Name));
        Assert.Equal("DepartmentProductionOrder.NotFound", (await Orders(tablets).GetDepartmentOrder(liquids)).Error.Code);
        Assert.True((await Orders(tablets).GetDepartmentOrder(page[0].Id)).IsSuccess);
    }

    [Theory]
    [InlineData(nameof(DepartmentProductionOrderController.GetDepartmentOrderSources), PermissionKeys.CanConvertCustomerQuotation)]
    [InlineData(nameof(DepartmentProductionOrderController.PreviewDepartmentOrders), PermissionKeys.CanConvertCustomerQuotation)]
    [InlineData(nameof(DepartmentProductionOrderController.GenerateDepartmentOrders), PermissionKeys.CanConvertCustomerQuotation)]
    [InlineData(nameof(DepartmentProductionOrderController.GetDepartmentOrders), PermissionKeys.CanViewOrder)]
    [InlineData(nameof(DepartmentProductionOrderController.GetDepartmentOrder), PermissionKeys.CanViewOrder)]
    public void Each_endpoint_names_its_one_permission(string action, string key)
    {
        var method = typeof(DepartmentProductionOrderController).GetMethod(action)!;
        Assert.Equal([key], method.GetCustomAttributes<AuthorizeAttribute>().Select(attribute => attribute.Policy));
        Assert.Null(method.GetCustomAttribute<AllowAnonymousAttribute>());
    }
}
