using APP.Mapper;
using APP.Repository;
using AutoMapper;
using DOMAIN.Entities.Customers;
using DOMAIN.Entities.ProductionOrders;
using DOMAIN.Entities.Products;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED.Services.Identity;
using Xunit;

namespace APP.Tests.Repository;

/// <summary>CRM sees every order and product; production planning sees only its own department's orders and lines.</summary>
public sealed class ProductionOrderDepartmentViewTests
{
    private static readonly Guid Tablets = Guid.NewGuid();
    private static readonly Guid Liquids = Guid.NewGuid();
    private static readonly IMapper Mapper = new MapperConfiguration(c => c.AddProfile<OryxMapper>()).CreateMapper();

    private sealed class User(Guid? department, string type) : ICurrentUserService
    {
        public Guid? UserId => null;
        public Guid? DepartmentId => department;
        public string DepartmentType => type;
    }

    private static (ApplicationDbContext Context, Guid Mixed, Guid LiquidOnly) Seed(ICurrentUserService user)
    {
        var context = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, user);
        var customer = new Customer { Id = Guid.NewGuid(), Name = "Hospital" };
        var tablet = new Product { Id = Guid.NewGuid(), Name = "Dicnac", Code = "DIC", DepartmentId = Tablets };
        var liquid = new Product { Id = Guid.NewGuid(), Name = "Wormee", Code = "WOR", DepartmentId = Liquids };
        ProductionOrderProducts Line(Product product) => new() { ProductId = product.Id, TotalOrderQuantity = 10 };
        var mixed = new ProductionOrder { Id = Guid.NewGuid(), Code = "PO-1", CustomerId = customer.Id, Products = [Line(tablet), Line(liquid)] };
        var liquidOnly = new ProductionOrder { Id = Guid.NewGuid(), Code = "PO-2", CustomerId = customer.Id, Products = [Line(liquid)] };
        context.AddRange(customer, tablet, liquid, mixed, liquidOnly);
        context.SaveChanges();
        context.ChangeTracker.Clear();
        return (context, mixed.Id, liquidOnly.Id);
    }

    private static ProductionOrderRepository Orders(ApplicationDbContext context) => new(context, Mapper, FinishedGoodsYieldTests.NoApprovals.Create());

    [Fact]
    public async Task Production_planning_lists_only_its_departments_orders_and_lines()
    {
        var (context, mixed, _) = Seed(new User(Tablets, "Production"));
        await using var _ = context;
        var page = await Orders(context).GetProductionOrders(1, 50, null, null, ownDepartment: true);
        var order = Assert.Single(page.Value.Data);
        Assert.Equal(mixed, order.Id);
        Assert.Equal(["Dicnac"], order.Products.Select(line => line.Product.Name));

        var detail = await Orders(context).GetProductionOrder(mixed, ownDepartment: true);
        Assert.Equal(["Dicnac"], detail.Value.Products.Select(line => line.Product.Name));
    }

    [Fact]
    public async Task Production_planning_cannot_open_an_order_with_nothing_for_its_department()
    {
        var (context, _, liquidOnly) = Seed(new User(Tablets, "Production"));
        await using var _ = context;
        var detail = await Orders(context).GetProductionOrder(liquidOnly, ownDepartment: true);
        Assert.Equal("ProductionOrder.NotFound", detail.Error.Code);
    }

    [Fact]
    public async Task A_user_without_a_department_sees_no_department_orders()
    {
        var (context, mixed, _) = Seed(new User(null, "Production"));
        await using var _ = context;
        Assert.Empty((await Orders(context).GetProductionOrders(1, 50, null, null, ownDepartment: true)).Value.Data);
        Assert.Equal("ProductionOrder.NotFound", (await Orders(context).GetProductionOrder(mixed, ownDepartment: true)).Error.Code);
    }

    [Fact]
    public async Task Crm_sees_every_order_and_product_even_from_a_production_department()
    {
        var (context, mixed, _) = Seed(new User(Tablets, "Production"));
        await using var _ = context;
        var page = await Orders(context).GetProductionOrders(1, 50, null, null);
        Assert.Equal(2, page.Value.Data.Count());
        var detail = await Orders(context).GetProductionOrder(mixed);
        Assert.Equal(["Dicnac", "Wormee"], detail.Value.Products.Select(line => line.Product.Name).Order());
    }
}
