using APP.Mapper;
using APP.Repository;
using AutoMapper;
using DOMAIN.Entities.Customers;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.ProductionOrders;
using DOMAIN.Entities.Products;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED.Services.Identity;
using Xunit;

namespace APP.Tests.Repository;

/// <summary>CRM's customer orders show every product, whatever the reader's department; departments read department production orders.</summary>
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
        context.AddRange(new Department { Id = Tablets, Code = "TAB", Name = "Tablets" }, new Department { Id = Liquids, Code = "LIQ", Name = "Liquids" },
            customer, tablet, liquid, mixed, liquidOnly);
        context.SaveChanges();
        context.ChangeTracker.Clear();
        return (context, mixed.Id, liquidOnly.Id);
    }

    private static ProductionOrderRepository Orders(ApplicationDbContext context) => new(context, Mapper, FinishedGoodsYieldTests.NoApprovals.Create());

    [Fact]
    public async Task Crm_sees_every_order_and_product_even_from_a_production_department()
    {
        var (context, mixed, _) = Seed(new User(Tablets, "Production"));
        await using var _ = context;
        var page = await Orders(context).GetProductionOrders(1, 50, null, null);
        Assert.Equal(2, page.Value.Data.Count());
        // Each line carries its product's department.
        Assert.Equal(["Liquids", "Liquids", "Tablets"], page.Value.Data.SelectMany(order => order.Products).Select(line => line.Product.Department.Name).Order());
        var detail = await Orders(context).GetProductionOrder(mixed);
        Assert.Equal(["Dicnac", "Wormee"], detail.Value.Products.Select(line => line.Product.Name).Order());
    }
}
