using System.Reflection;
using API.Controllers;
using APP.Mapper;
using APP.Repository;
using APP.Services.FinishedGoods;
using APP.Tests.Repository;
using APP.Utils;
using AutoMapper;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Warehouses;
using DOMAIN.Entities.Customers;
using DOMAIN.Entities.Currencies;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.Invoices;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.Permissions;
using DOMAIN.Entities.ProductionOrders;
using DOMAIN.Entities.ProductionSchedules;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.Products.Production;
using DOMAIN.Entities.ProformaInvoices;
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
/// After fulfilment starts, a customer changes their order only by amending the quotation: increases must be in
/// stock, approval changes the order and flags packing lists on site, and revising one retires it, voiding its
/// unpaid invoice and releasing its stock, so fulfilment starts again from a new packing list.
/// </summary>
public sealed class PackingListRevisionTests
{
    private sealed class Actor : ICurrentUserService
    {
        public Guid? UserId { get; set; } = Guid.NewGuid();
        public Guid? DepartmentId { get; set; }
        public string DepartmentType => string.Empty;
    }

    private readonly Actor actor = new();
    private readonly ApplicationDbContext db;
    private readonly IMapper mapper = new MapperConfiguration(c => c.AddProfile<OryxMapper>()).CreateMapper();
    public PackingListRevisionTests() => db = new(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, actor);

    private FinishedGoodsWorkflow Flow => new(db);
    private CustomerRepository Customers => new(db, mapper, FinishedGoodsYieldTests.NoApprovals.Create());

    private sealed record World(CustomerQuotation Root, ProductionOrder Order, AllocateProductionOrder List, FinishedGoodsTransferNote Note, Product Product, ProductPacking Packing, ProformaInvoice Proforma);

    /// <summary>
    /// Quotation Q-7 for 100 packs at 12, ordered; 60 packs are on a packing list still on site. The batch holds
    /// 98 packs, 60 of them on the list, so 38 are free.
    /// </summary>
    private async Task<World> Seed(params string[] keys)
    {
        var role = new Role { Id = Guid.NewGuid(), Name = "Officer" };
        var dept = new Department { Id = Guid.NewGuid(), Name = "Tablets", Type = DepartmentType.Production };
        actor.DepartmentId = dept.Id;
        db.AddRange(dept, role, new User { Id = actor.UserId!.Value, UserName = "officer", DepartmentId = dept.Id });
        db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = actor.UserId.Value, RoleId = role.Id });
        var claim = 0;
        foreach (var key in keys)
        {
            db.RoleClaims.Add(new IdentityRoleClaim<Guid> { Id = ++claim, RoleId = role.Id, ClaimType = AppConstants.Permission, ClaimValue = key });
            db.PermissionTypes.Add(new PermissionType { Id = Guid.NewGuid(), RoleClaimId = claim, Key = key, Type = "Edit" });
        }
        var unit = new UnitOfMeasure { Id = Guid.NewGuid(), Name = "Tablet", Symbol = "tablet" };
        var product = new Product { Id = Guid.NewGuid(), Name = "Paracetamol", Code = "P-1", DepartmentId = dept.Id, BaseUomId = unit.Id, BaseQuantity = 1 };
        var packing = new ProductPacking { Id = Guid.NewGuid(), ProductId = product.Id, Name = "100 tablets", PackPerShipper = 20, BasePackingUomId = unit.Id };
        var scheduled = new ProductionScheduleProduct { Id = Guid.NewGuid(), ProductId = product.Id };
        var bmr = new BatchManufacturingRecord { Id = Guid.NewGuid(), ProductionScheduleProductId = scheduled.Id, BatchNumber = "B-1", Status = BatchManufacturingStatus.Approved, ExpiryDate = DateTime.UtcNow.AddYears(1) };
        var note = new FinishedGoodsTransferNote { Id = Guid.NewGuid(), BatchManufacturingRecordId = bmr.Id, TotalQuantity = 9800, QuantityReceived = 9800, QuantityPerPack = 100,
            ProductPackingId = packing.Id, UoMId = unit.Id, IsApproved = true, Approved = true, AllocatedQuantity = 6000, TransferNoteNumber = "FGTN-1" };
        var currency = new Currency { Id = Guid.NewGuid(), Name = "Cedi", Symbol = "GHS", IsBaseCurrency = true };
        var customer = new Customer { Id = Guid.NewGuid(), Name = "Hospital", Email = "customer@example.test" };
        var root = new CustomerQuotation { Id = Guid.NewGuid(), Code = "Q-7", CustomerId = customer.Id, CurrencyId = currency.Id, Status = CustomerQuotationStatus.ConvertedToOrder,
            Approved = true, ValidUntil = DateTime.UtcNow.AddDays(-1),
            Items = [new() { Id = Guid.NewGuid(), ProductId = product.Id, ProductPackingId = packing.Id, Quantity = 100, UnitPrice = 12 }] };
        var order = new ProductionOrder { Id = Guid.NewGuid(), Code = "PO-Q-7", Approved = true, CustomerId = customer.Id, SourceCustomerQuotationId = root.Id,
            Status = ProductionOrderStatus.PartialPackingReady,
            Products = [new() { ProductId = product.Id, ProductPackingId = packing.Id, TotalOrderQuantity = 100, UnitPrice = 12, PriceCurrencyId = currency.Id, Shippers = 5,
                FulfilledQuantities = [new() { FinishedGoodsTransferNoteId = note.Id, Quantity = 60, YieldQuantity = 6000, UnitsPerPack = 100 }] }] };
        var list = new AllocateProductionOrder { Id = Guid.NewGuid(), ProductionOrderId = order.Id, Approved = true,
            Products = [new() { ProductId = product.Id, ProductPackingId = packing.Id, FulfilledQuantities = [new() { FinishedGoodsTransferNoteId = note.Id, Quantity = 60, UnitsPerPack = 100, YieldQuantity = 6000 }] }] };
        var proforma = new ProformaInvoice { Id = Guid.NewGuid(), Code = "PF-1", AllocateProductionOrderId = list.Id, Approved = true, Status = ProformaInvoiceStatus.SentToCustomer };
        db.AddRange(unit, product, packing, scheduled, bmr, note, currency, customer, root, order, list, proforma);
        await db.SaveChangesAsync();
        return new World(root, order, list, note, product, packing, proforma);
    }

    private static AmendCustomerQuotationRequest Change(World world, int packs, decimal? price = null) => new()
    {
        Reason = "Customer PO revision 2", ValidUntil = DateTime.UtcNow.AddDays(30),
        Items = [new() { ProductId = world.Product.Id, ProductPackingId = world.Packing.Id, Quantity = packs, UnitPrice = price }],
    };

    private async Task<CustomerQuotation> Approve(Guid amendmentId)
    {
        var amendment = await db.CustomerQuotations.SingleAsync(item => item.Id == amendmentId);
        amendment.Approved = true; amendment.Status = CustomerQuotationStatus.Accepted;
        var applied = await QuotationAmendments.Apply(db, amendment, actor.UserId);
        Assert.True(applied.IsSuccess, applied.IsFailure ? applied.Error.Description : null);
        await db.SaveChangesAsync();
        return amendment;
    }

    [Fact]
    public async Task A_top_up_beyond_free_stock_cannot_be_made_and_one_within_it_is_sent_for_approval()
    {
        var world = await Seed(PermissionKeys.CanAmendCustomerQuotation);
        // 100 ordered, 60 packed, 38 free: 140 would need 80 from stock.
        var refused = await Customers.AmendQuotation(world.Root.Id, Change(world, 140), actor.UserId!.Value);
        Assert.Equal("CustomerQuotation.Stock", refused.Error.Code);
        Assert.Single(db.CustomerQuotations);

        var made = await Customers.AmendQuotation(world.Root.Id, Change(world, 98), actor.UserId!.Value);
        Assert.True(made.IsSuccess, made.IsFailure ? made.Error.Description : null);
        var amendment = await db.CustomerQuotations.Include(item => item.Items).SingleAsync(item => item.Id == made.Value);
        Assert.Equal(("Q-7-R1", 1, CustomerQuotationStatus.Sent, world.Root.Id), (amendment.Code, amendment.Revision, amendment.Status, amendment.AmendsQuotationId));
        // The price was left empty, so the order line's price is kept.
        Assert.Equal((98, 12m), (amendment.Items.Single().Quantity, amendment.Items.Single().UnitPrice));
        // Only one amendment waits for approval at a time.
        Assert.Equal("CustomerQuotation.AmendmentPending", (await Customers.AmendQuotation(world.Root.Id, Change(world, 90), actor.UserId!.Value)).Error.Code);
    }

    [Fact]
    public async Task Amending_needs_the_key_a_change_and_an_ordered_quotation()
    {
        var world = await Seed();
        Assert.Equal("CustomerQuotation.Permission", (await Customers.AmendQuotation(world.Root.Id, Change(world, 80), actor.UserId!.Value)).Error.Code);
        var granted = new PackingListRevisionTests();
        var other = await granted.Seed(PermissionKeys.CanAmendCustomerQuotation);
        Assert.Equal("CustomerQuotation.Unchanged", (await granted.Customers.AmendQuotation(other.Root.Id, Change(other, 100), granted.actor.UserId!.Value)).Error.Code);
    }

    [Fact]
    public async Task Approval_changes_the_order_flags_the_list_on_site_and_holds_it_until_revised()
    {
        var world = await Seed(PermissionKeys.CanAmendCustomerQuotation, PermissionKeys.CanLoadFinishedGoods);
        var made = await Customers.AmendQuotation(world.Root.Id, Change(world, 80, 11), actor.UserId!.Value);
        await Approve(made.Value);

        var order = await db.ProductionOrders.Include(item => item.Products).SingleAsync();
        Assert.Equal((80, 11m, 4m, 0m), (order.Products.Single().TotalOrderQuantity, order.Products.Single().UnitPrice!.Value, order.Products.Single().Shippers, order.Products.Single().Loose));
        var list = await db.AllocateProductionOrders.SingleAsync();
        Assert.NotNull(list.RevisionRequiredAt);
        Assert.Equal(made.Value, list.RevisionRequiredByQuotationId);
        Assert.NotNull((await db.CustomerQuotations.SingleAsync(item => item.Id == world.Root.Id)).SupersededAt);
        Assert.Equal(CustomerQuotationStatus.ConvertedToOrder, (await db.CustomerQuotations.SingleAsync(item => item.Id == made.Value)).Status);

        var load = await Flow.Load(list.Id, new() { VehicleRegistration = "GR-1", DriverName = "Driver", DriverPhone = "123", InspectionReference = "I-1", ConditionsConfirmed = true });
        Assert.Equal("FinishedGoods.RevisionRequired", load.Error.Code);
    }

    [Fact]
    public async Task The_approval_engine_applies_an_amendment_when_it_approves_it()
    {
        var world = await Seed(PermissionKeys.CanAmendCustomerQuotation);
        var made = await Customers.AmendQuotation(world.Root.Id, Change(world, 70), actor.UserId!.Value);
        var document = await ApprovalDocument.Load(db, nameof(CustomerQuotation), made.Value, actor.UserId!.Value, "ok", ApprovalStatus.Approved);
        Assert.Null(await document.Value.Approved());
        await db.SaveChangesAsync();
        Assert.Equal(70, (await db.ProductionOrders.Include(item => item.Products).SingleAsync()).Products.Single().TotalOrderQuantity);
    }

    [Fact]
    public async Task Revising_voids_the_unpaid_invoice_releases_stock_and_the_next_list_is_its_revision()
    {
        var world = await Seed(PermissionKeys.CanAmendCustomerQuotation, PermissionKeys.CanReviseFinishedGoodsPackingList, PermissionKeys.CanGeneratePackingList);
        var invoice = new Invoice { Id = Guid.NewGuid(), Code = "INV-1", ProformaInvoiceId = world.Proforma.Id, CustomerId = world.Order.CustomerId };
        db.Add(invoice);
        world.Proforma.IssuedInvoiceId = invoice.Id; world.Proforma.IssuedInvoiceCode = "INV-1"; world.Proforma.InvoiceIssuedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        var made = await Customers.AmendQuotation(world.Root.Id, Change(world, 90), actor.UserId!.Value);
        await Approve(made.Value);

        var revised = await Flow.Revise(world.List.Id, new() { Evidence = "Truck unloaded, 60 packs counted back into B-1." });
        Assert.True(revised.IsSuccess, revised.IsFailure ? revised.Error.Description : null);
        var list = await db.AllocateProductionOrders.SingleAsync();
        Assert.NotNull(list.RevisedAt); Assert.NotNull(list.CancelledAt);
        Assert.Equal(AllocateProductionOrderStatus.Cancelled, list.Status);
        Assert.True((await db.Invoices.SingleAsync()).Voided);
        Assert.Null((await db.ProformaInvoices.SingleAsync()).IssuedInvoiceId);
        Assert.Equal(0, (await db.FinishedGoodsTransferNotes.SingleAsync()).AllocatedQuantity);
        var line = (await db.ProductionOrders.Include(item => item.Products).ThenInclude(p => p.FulfilledQuantities).SingleAsync()).Products.Single();
        Assert.Equal((90, 90m), (line.TotalOrderQuantity, line.RemainingQuantity));

        var next = await new ProductionOrderRepository(db, mapper, FinishedGoodsYieldTests.NoApprovals.Create()).CreateProductOrderAllocation(new()
        {
            ProductionOrderId = world.Order.Id, FefoExceptionReason = "Only batch",
            Products = [new() { ProductId = world.Product.Id, ProductPackingId = world.Packing.Id, FulfilledQuantities = [new() { FinishedGoodsTransferNoteId = world.Note.Id, Quantity = 90 }] }],
        });
        Assert.True(next.IsSuccess, next.IsFailure ? next.Error.Description : null);
        var replacement = await db.AllocateProductionOrders.SingleAsync(item => item.Id == next.Value);
        Assert.Equal((world.List.Id, 1), (replacement.RevisionOfId!.Value, replacement.RevisionNumber));
    }

    [Fact]
    public async Task Revising_needs_its_key_a_flag_and_no_paid_invoice()
    {
        var world = await Seed(PermissionKeys.CanAmendCustomerQuotation);
        Assert.Equal("FinishedGoods.Permission", (await Flow.Revise(world.List.Id, new() { Evidence = "Counted back." })).Error.Code);

        var granted = new PackingListRevisionTests();
        var other = await granted.Seed(PermissionKeys.CanReviseFinishedGoodsPackingList, PermissionKeys.CanAmendCustomerQuotation);
        Assert.Equal("FinishedGoods.ReviseNotRequired", (await granted.Flow.Revise(other.List.Id, new() { Evidence = "Counted back." })).Error.Code);
        var made = await granted.Customers.AmendQuotation(other.Root.Id, Change(other, 90), granted.actor.UserId!.Value);
        await granted.Approve(made.Value);
        var invoice = new Invoice { Id = Guid.NewGuid(), Code = "INV-1", ProformaInvoiceId = other.Proforma.Id, CustomerId = other.Order.CustomerId };
        granted.db.Add(invoice);
        granted.db.Payments.Add(new DOMAIN.Entities.Payments.Payment { Id = Guid.NewGuid(), PayableType = DOMAIN.Entities.Payments.PayableType.CustomerInvoice, PayableId = invoice.Id, Amount = 1, Reference = "PAY-1" });
        await granted.db.SaveChangesAsync();
        Assert.Equal("FinishedGoods.InvoiceLocked", (await granted.Flow.Revise(other.List.Id, new() { Evidence = "Counted back." })).Error.Code);
        Assert.Null((await granted.db.AllocateProductionOrders.SingleAsync()).CancelledAt);
    }

    [Fact]
    public async Task A_reduction_below_what_has_left_the_premises_is_refused()
    {
        var world = await Seed(PermissionKeys.CanAmendCustomerQuotation);
        world.List.DispatchedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        Assert.Equal("CustomerQuotation.Departed", (await Customers.AmendQuotation(world.Root.Id, Change(world, 50), actor.UserId!.Value)).Error.Code);
    }

    [Fact]
    public async Task More_than_was_ordered_can_have_left_and_the_order_can_still_be_amended_upwards()
    {
        var world = await Seed(PermissionKeys.CanAmendCustomerQuotation);
        world.Order.Products.Single().TotalOrderQuantity = 50;
        world.List.DispatchedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        var raised = await Customers.AmendQuotation(world.Root.Id, Change(world, 55), actor.UserId!.Value);
        Assert.True(raised.IsSuccess, raised.IsFailure ? raised.Error.Description : null);
    }

    [Theory]
    [InlineData(typeof(CustomerController), nameof(CustomerController.AmendQuotation), PermissionKeys.CanAmendCustomerQuotation)]
    [InlineData(typeof(FinishedGoodsController), nameof(FinishedGoodsController.Revise), PermissionKeys.CanReviseFinishedGoodsPackingList)]
    public void Each_endpoint_names_its_own_registered_key(Type controller, string action, string key)
    {
        var method = controller.GetMethod(action)!;
        Assert.Empty(method.GetCustomAttributes<AllowAnonymousAttribute>());
        Assert.Equal(key, Assert.Single(method.GetCustomAttributes<AuthorizeAttribute>()).Policy);
        Assert.Single(PermissionUtils.GeneratePermissions(), permission => permission.Key == key);
    }
}
