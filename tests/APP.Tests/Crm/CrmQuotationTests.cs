using APP.Services.Crm;
using APP.Utils;
using DOMAIN.Entities.Currencies;
using DOMAIN.Entities.Customers;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.Permissions;
using DOMAIN.Entities.ProductionOrders;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.Roles;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SHARED.Services.Identity;
using Xunit;

namespace APP.Tests.Crm;

/// <summary>CRM quotations and production orders as the Final Finished Goods Processes document lays them out.</summary>
public class CrmQuotationTests
{
    private static readonly Guid ActorId = Guid.Parse("00000000-0000-0000-0000-000000000789");
    private static readonly string[] AllKeys =
    [
        PermissionKeys.CanViewCustomerQuotations, PermissionKeys.CanCreateCustomerQuotation, PermissionKeys.CanConvertCustomerQuotation,
        PermissionKeys.CanAmendCustomerQuotation, PermissionKeys.CanDeleteCustomerQuotation, PermissionKeys.CanHoldCustomerQuotation,
    ];

    [Fact]
    public async Task Submitting_makes_one_customer_order_and_one_production_order_per_department()
    {
        await using var context = Context(); var data = Seed(context);
        var service = new CrmQuotationService(context);
        var created = await service.Create(Request(data, submit: true, (data.BetaA, 2, 5), (data.BetaB, 0, 30), (data.Syrup, 1, 0)));
        Assert.True(created.IsSuccess, created.IsFailure ? created.Error.Description : null);
        Assert.Equal(("QT-0001", CrmQuotationStatus.Submitted, 3, 2 * 10 + 5 + 30 + 12), (created.Value.Code, created.Value.Status, created.Value.Products, created.Value.TotalPacks));

        var order = await context.ProductionOrders.Include(item => item.Products).SingleAsync();
        Assert.True(order.Approved); Assert.Equal("PO-QT-0001", order.Code); Assert.Equal(3, order.Products.Count);
        var cpos = await context.DepartmentProductionOrders.Include(item => item.Demands).OrderBy(item => item.Code).ToListAsync();
        Assert.Equal(["CPO-001", "CPO-002"], cpos.Select(item => item.Code));
        Assert.Equal(2, cpos.Single(item => item.DepartmentId == data.Beta).Demands.Count);
        Assert.Single(cpos.Single(item => item.DepartmentId == data.SyrupDepartment).Demands);

        var detail = (await service.Get(created.Value.Id)).Value;
        Assert.Equal(2, detail.ProductionOrders.Count);
        var line = detail.Lines.Single(item => item.ProductPackingId == data.BetaA.Packing);
        Assert.Equal((2, 5, 25, 10), (line.Shippers, line.Loose, line.TotalPacks, line.PackPerShipper));

        // A second quotation's departments get the next numbers.
        var second = await service.Create(Request(data, submit: true, (data.Syrup, 0, 4)));
        Assert.Equal("QT-0002", second.Value.Code);
        Assert.Contains(await context.DepartmentProductionOrders.Select(item => item.Code).ToListAsync(), code => code == "CPO-003");
    }

    [Fact]
    public async Task Editing_a_submitted_quotation_grows_and_shrinks_its_production_orders_but_not_below_what_is_packed()
    {
        await using var context = Context(); var data = Seed(context);
        var service = new CrmQuotationService(context);
        var id = (await service.Create(Request(data, submit: true, (data.BetaA, 0, 10)))).Value.Id;

        var grown = await service.Update(id, Request(data, submit: false, (data.BetaA, 0, 20), (data.Syrup, 0, 6)));
        Assert.True(grown.IsSuccess, grown.IsFailure ? grown.Error.Description : null);
        var order = await context.ProductionOrders.Include(item => item.Products).SingleAsync();
        Assert.Equal(20, order.Products.Single(item => item.ProductPackingId == data.BetaA.Packing).TotalOrderQuantity);
        Assert.Equal(["CPO-001", "CPO-002"], await context.DepartmentProductionOrders.OrderBy(item => item.Code).Select(item => item.Code).ToListAsync());

        // Eight packs go on a packing list: the line cannot go below that, and the syrup line can be removed.
        var line = order.Products.Single(item => item.ProductPackingId == data.BetaA.Packing);
        line.FulfilledQuantities.Add(new ProductionOrderProductQuantity { FinishedGoodsTransferNoteId = Guid.NewGuid(), Quantity = 8 });
        await context.SaveChangesAsync();
        Assert.Equal("CustomerQuotation.Packed", (await service.Update(id, Request(data, submit: false, (data.BetaA, 0, 5)))).Error.Code);
        var shrunk = await service.Update(id, Request(data, submit: false, (data.BetaA, 0, 12)));
        Assert.True(shrunk.IsSuccess, shrunk.IsFailure ? shrunk.Error.Description : null);
        Assert.Equal(CrmQuotationStatus.PartialFulfillment, shrunk.Value.Status);
        Assert.Empty(await context.DepartmentProductionOrderDemands.Where(item => item.ProductPackingId == data.Syrup.Packing).ToListAsync());

        // The customer agreed to more packs than were ordered: the rest of the quotation can still change.
        order = await context.ProductionOrders.Include(item => item.Products).ThenInclude(item => item.FulfilledQuantities).SingleAsync();
        line = order.Products.Single(item => item.ProductPackingId == data.BetaA.Packing);
        var extra = new ProductionOrderProductQuantity { FinishedGoodsTransferNoteId = Guid.NewGuid(), Quantity = 7 };
        line.FulfilledQuantities.Add(extra);
        await context.SaveChangesAsync();
        var other = await service.Update(id, Request(data, submit: false, (data.BetaA, 0, 12), (data.Syrup, 0, 6)));
        Assert.True(other.IsSuccess, other.IsFailure ? other.Error.Description : null);
        Assert.Equal("CustomerQuotation.Packed", (await service.Update(id, Request(data, submit: false, (data.BetaA, 0, 11), (data.Syrup, 0, 6)))).Error.Code);
        order = await context.ProductionOrders.Include(item => item.Products).ThenInclude(item => item.FulfilledQuantities).SingleAsync();
        line = order.Products.Single(item => item.ProductPackingId == data.BetaA.Packing);
        line.FulfilledQuantities.Remove(line.FulfilledQuantities.Single(taken => taken.FinishedGoodsTransferNoteId == extra.FinishedGoodsTransferNoteId));
        await context.SaveChangesAsync();
        Assert.True((await service.Update(id, Request(data, submit: false, (data.BetaA, 0, 12)))).IsSuccess);

        // Packing lists cover everything: fully fulfilled, and no more changes.
        order = await context.ProductionOrders.Include(item => item.Products).ThenInclude(item => item.FulfilledQuantities).SingleAsync();
        line = order.Products.Single(item => item.ProductPackingId == data.BetaA.Packing);
        line.FulfilledQuantities.Add(new ProductionOrderProductQuantity { FinishedGoodsTransferNoteId = Guid.NewGuid(), Quantity = 4 });
        line.Fulfilled = true; order.Status = ProductionOrderStatus.FullPackingReady;
        await context.SaveChangesAsync();
        Assert.Equal(CrmQuotationStatus.FullyFulfillment, (await service.Get(id)).Value.Status);
        Assert.Equal("CustomerQuotation.Fulfilled", (await service.Update(id, Request(data, submit: false, (data.BetaA, 0, 13)))).Error.Code);
    }

    [Fact]
    public async Task Hold_and_release_need_a_note_and_a_held_quotation_allows_nothing_else()
    {
        await using var context = Context(); var data = Seed(context);
        var service = new CrmQuotationService(context);
        var id = (await service.Create(Request(data, submit: false, (data.BetaA, 1, 0)))).Value.Id;
        Assert.Equal("CustomerQuotation.HoldNote", (await service.Hold(id, new() { Note = " " })).Error.Code);
        Assert.True((await service.Hold(id, new() { Note = "Customer credit check" })).IsSuccess);
        var held = (await service.Get(id)).Value;
        Assert.Equal((CrmQuotationStatus.Hold, "Customer credit check"), (held.Status, held.HoldNote));
        Assert.Equal("CustomerQuotation.OnHold", (await service.Update(id, Request(data, submit: true, (data.BetaA, 1, 0)))).Error.Code);
        Assert.Equal("CustomerQuotation.OnHold", (await service.Copy(id)).Error.Code);
        Assert.Equal("CustomerQuotation.OnHold", (await service.Delete(id)).Error.Code);
        Assert.Equal("CustomerQuotation.Hold", (await service.Hold(id, new() { Note = "Again" })).Error.Code);
        Assert.Equal("CustomerQuotation.HoldNote", (await service.Release(id, new())).Error.Code);
        Assert.True((await service.Release(id, new() { Note = "Credit cleared" })).IsSuccess);
        var released = (await service.Get(id)).Value;
        Assert.Equal(CrmQuotationStatus.Draft, released.Status);
        Assert.Equal([false, true], released.Holds.Select(hold => hold.Held));
        Assert.True((await service.Update(id, Request(data, submit: true, (data.BetaA, 1, 0)))).IsSuccess);
    }

    [Fact]
    public async Task Without_a_base_currency_saving_says_where_to_set_it_and_saves_nothing()
    {
        await using var context = Context(); var data = Seed(context);
        foreach (var currency in context.Currencies) currency.IsBaseCurrency = false;
        await context.SaveChangesAsync();
        var refused = await new CrmQuotationService(context).Create(Request(data, submit: false, (data.BetaA, 1, 0)));
        Assert.Equal("CustomerQuotation.Currency", refused.Error.Code);
        Assert.Contains("Finance > Cashflow > Currency setup", refused.Error.Description);
        Assert.Empty(context.CustomerQuotations);
    }

    [Fact]
    public async Task Copy_makes_a_dated_draft_and_only_drafts_can_be_deleted()
    {
        await using var context = Context(); var data = Seed(context);
        var service = new CrmQuotationService(context);
        var submitted = (await service.Create(Request(data, submit: true, (data.BetaA, 1, 3)))).Value.Id;
        var copy = await service.Copy(submitted);
        Assert.Equal(("QT-0002", CrmQuotationStatus.Draft, 13), (copy.Value.Code, copy.Value.Status, copy.Value.TotalPacks));
        Assert.Equal("CustomerQuotation.Submitted", (await service.Delete(submitted)).Error.Code);
        Assert.True((await service.Delete(copy.Value.Id)).IsSuccess);
        Assert.Single((await service.List(null, 1, 20, null)).Data);
        Assert.Single((await service.List(data.Customer, 1, 20, null)).Data);
        Assert.Empty((await service.List(Guid.NewGuid(), 1, 20, null)).Data);
    }

    [Fact]
    public async Task Each_action_needs_its_own_key_and_saves_nothing_without_it()
    {
        await using var context = Context();
        var data = Seed(context, PermissionKeys.CanViewCustomerQuotations, PermissionKeys.CanCreateCustomerQuotation);
        var service = new CrmQuotationService(context);
        Assert.Equal("FinishedGoods.Permission", (await service.Create(Request(data, submit: true, (data.BetaA, 1, 0)))).Error.Code);
        Assert.Empty(context.CustomerQuotations);
        var id = (await service.Create(Request(data, submit: false, (data.BetaA, 1, 0)))).Value.Id;
        Assert.Equal("FinishedGoods.Permission", (await service.Update(id, Request(data, submit: true, (data.BetaA, 1, 0)))).Error.Code);
        Assert.Equal("FinishedGoods.Permission", (await service.Delete(id)).Error.Code);
        Assert.Equal("FinishedGoods.Permission", (await service.Hold(id, new() { Note = "Wait" })).Error.Code);
        Assert.Empty(context.ProductionOrders);
        Assert.Equal(CrmQuotationStatus.Draft, (await service.Get(id)).Value.Status);
    }

    [Fact]
    public async Task Production_orders_list_each_product_with_every_customers_request_and_the_suggested_batches()
    {
        await using var context = Context(); var data = Seed(context);
        var service = new CrmQuotationService(context);
        await service.Create(Request(data, submit: true, (data.BetaA, 0, 1500), (data.Syrup, 0, 10)));
        var other = new Customer { Id = Guid.NewGuid(), Name = "Ernest Chemists" };
        context.Customers.Add(other); await context.SaveChangesAsync();
        var held = (await service.Create(Request(data, submit: true, (data.BetaA, 0, 700)))).Value.Id;
        await service.Hold(held, new() { Note = "Awaiting deposit" });

        var orders = new CrmProductionOrders(context);
        var all = await orders.ForCompany(null);
        Assert.Equal(2, all.Count);
        var beta = all.Single(row => row.ProductPackingId == data.BetaA.Packing);
        Assert.Equal(("Beta", 2200, 1000m, 2, true), (beta.DepartmentName, beta.TotalRequestedPacks, beta.StandardYieldPerBatch, beta.FullBatches, beta.HalfBatch));
        Assert.Contains(beta.Customers, request => request.Status == CrmQuotationStatus.Hold && request.Packs == 700);
        Assert.Equal("CPO-001", beta.Customers.Single(request => request.Packs == 1500).ProductionOrderCode);
        var syrup = Assert.Single(await orders.ForCompany(data.SyrupDepartment));
        Assert.Equal("No standard yield is set on the packing style 100 ml.", syrup.Problem);
        Assert.Equal("ProductionOrders.Department", (await orders.ForOwnDepartment()).Error.Code);
    }

    private sealed record Pack(Guid Product, Guid Packing);
    private sealed record Data(Guid Customer, Guid Beta, Guid SyrupDepartment, Pack BetaA, Pack BetaB, Pack Syrup);

    private static SaveCrmQuotationRequest Request(Data data, bool submit, params (Pack Pack, int Shippers, int Loose)[] lines) => new()
    {
        CustomerId = data.Customer, QuotationDate = new DateTime(2026, 12, 20), RequiredDeliveryDate = new DateTime(2027, 1, 15), Submit = submit,
        Lines = lines.Select(line => new SaveCrmQuotationLineRequest { ProductId = line.Pack.Product, ProductPackingId = line.Pack.Packing, Shippers = line.Shippers, Loose = line.Loose }).ToList(),
    };

    private static Data Seed(ApplicationDbContext context, params string[] keys)
    {
        var cedi = new Currency { Id = Guid.NewGuid(), Name = "Cedi", Symbol = "GH₵", IsBaseCurrency = true };
        var tobinco = new Customer { Id = Guid.NewGuid(), Name = "Tobinco" };
        var beta = new Department { Id = Guid.NewGuid(), Name = "Beta", Code = "BETA" };
        var syrup = new Department { Id = Guid.NewGuid(), Name = "Syrup", Code = "SYR" };
        Pack Make(string name, Department department, string style, int perShipper, decimal yield)
        {
            var product = new Product { Id = Guid.NewGuid(), Name = name, Code = name[..3].ToUpper(), DepartmentId = department.Id };
            var packing = new ProductPacking { Id = Guid.NewGuid(), ProductId = product.Id, Name = style, PackPerShipper = perShipper, ExpectedYield = yield };
            context.AddRange(product, packing);
            return new Pack(product.Id, packing.Id);
        }
        var betaA = Make("Amoxicillin 250mg", beta, "10 x 10", 10, 1000m);
        var betaB = Make("Ampicillin 500mg", beta, "20 x 10", 20, 500m);
        var syrupPack = Make("Cough Syrup", syrup, "100 ml", 12, 0m);
        var actor = new User { Id = ActorId, UserName = "crm", FirstName = "Sales", LastName = "Officer" };
        var role = new Role { Id = Guid.NewGuid(), Name = "Sales" };
        context.AddRange(cedi, tobinco, beta, syrup, actor, role);
        context.UserRoles.Add(new IdentityUserRole<Guid> { UserId = actor.Id, RoleId = role.Id });
        var index = 0;
        foreach (var key in keys.Length > 0 ? keys : AllKeys)
        {
            context.RoleClaims.Add(new IdentityRoleClaim<Guid> { Id = ++index, RoleId = role.Id, ClaimType = AppConstants.Permission, ClaimValue = key });
            context.PermissionTypes.Add(new PermissionType { Id = Guid.NewGuid(), RoleClaimId = index, Key = key, Type = "Edit" });
        }
        context.SaveChanges();
        return new Data(tobinco.Id, beta.Id, syrup.Id, betaA, betaB, syrupPack);
    }

    private static ApplicationDbContext Context() =>
        new(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, new CurrentUser());

    private sealed class CurrentUser : ICurrentUserService
    {
        public Guid? UserId => ActorId;
        public Guid? DepartmentId => null;
        public string DepartmentType => string.Empty;
    }
}
