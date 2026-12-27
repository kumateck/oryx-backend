using System.Reflection;
using API.Controllers;
using APP.Repository;
using APP.Services.FinishedGoods;
using APP.Tests.Repository;
using APP.Utils;
using AutoMapper;
using DOMAIN.Entities.Attachments;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Customers;
using DOMAIN.Entities.Currencies;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.FinishedGoods;
using DOMAIN.Entities.Invoices;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.Permissions;
using DOMAIN.Entities.ProductionOrders;
using DOMAIN.Entities.ProductionSchedules;
using DOMAIN.Entities.ProductionSchedules.Packing;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.Products.Production;
using DOMAIN.Entities.ProformaInvoices;
using DOMAIN.Entities.Roles;
using DOMAIN.Entities.Users;
using DOMAIN.Entities.Warehouses;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SHARED;
using SHARED.Services.Identity;
using Xunit;

namespace APP.Tests.FinishedGoods;

public sealed class FinishedGoodsWorkflowTests
{
    private sealed class Actor : ICurrentUserService {
        public Guid? UserId { get; set; } = Guid.NewGuid(); public Guid? DepartmentId { get; set; }
        public string DepartmentType => string.Empty;
    }
    private readonly Actor actor = new();
    private readonly ApplicationDbContext db;
    private readonly IMapper mapper = new MapperConfiguration(c => {
        c.CreateMap<CreateInvoice, Invoice>(); c.CreateMap<CreateInvoiceAmount, InvoiceAmount>();
        c.CreateMap<CreateFinishedGoodsTransferNoteRequest, FinishedGoodsTransferNote>();
        c.CreateMap<ProformaInvoice, ProformaInvoiceDto>()
            .ForMember(dto => dto.CreatedBy, options => options.Ignore())
            .ForMember(dto => dto.Products, options => options.Ignore())
            .ForMember(dto => dto.AllocateProductionOrder, options => options.Ignore());
    }).CreateMapper();
    private FinishedGoodsWorkflow Flow => new(db);
    private sealed class OnHold : APP.Services.FinanceLedger.IDeliveryCredit
    {
        public Task<Error> Refused(DOMAIN.Entities.FinanceLedger.FinanceDeliveryKind kind, Guid id) => Task.FromResult(kind == DOMAIN.Entities.FinanceLedger.FinanceDeliveryKind.PackingList ? Error.Conflict("FinanceLedger.CreditHold", "On hold.") : null);
    }
    private ProductionOrderRepository Orders => new(db, mapper, FinishedGoodsYieldTests.NoApprovals.Create());
    private ProductionScheduleRepository Schedules => new(db, mapper, null!, null!, null!, FinishedGoodsYieldTests.NoApprovals.Create(), new NoOpProductionActivityStepEventPublisher());
    public FinishedGoodsWorkflowTests() => db = new(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, actor);

    private async Task<(FinishedGoodsTransferNote Note, AllocateProductionOrder Allocation, ProformaInvoice Proforma, Guid Currency, Guid Attachment)> Seed(params string[] keys)
    {
        var role = new Role { Id = Guid.NewGuid(), Name = "FG officer" };
        var dept = new Department { Id = Guid.NewGuid(), Name = "Production", Type = DepartmentType.Production, Division = (Division)1 };
        actor.DepartmentId = dept.Id;
        db.AddRange(dept, role, new User { Id = actor.UserId!.Value, UserName = "operator", DepartmentId = dept.Id });
        db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = actor.UserId.Value, RoleId = role.Id });
        var count = 0;
        foreach (var key in keys) { var claim = new IdentityRoleClaim<Guid> { Id = ++count, RoleId = role.Id, ClaimType = AppConstants.Permission, ClaimValue = key }; db.RoleClaims.Add(claim);
            db.PermissionTypes.Add(new PermissionType { Id = Guid.NewGuid(), RoleClaimId = claim.Id, Key = key, Type = "Edit" }); }
        var unit = new UnitOfMeasure { Id = Guid.NewGuid(), Name = "Tablet", Symbol = "tablet" };
        var product = new Product { Id = Guid.NewGuid(), Name = "Product", Code = "P-1", DepartmentId = dept.Id, Division = dept.Division, BaseUomId = unit.Id };
        var packing = new ProductPacking { Id = Guid.NewGuid(), ProductId = product.Id, Name = "100 tablets", PackPerShipper = 80, BasePackingUomId = unit.Id };
        var scheduled = new ProductionScheduleProduct { Id = Guid.NewGuid(), ProductId = product.Id };
        var bmr = new BatchManufacturingRecord { Id = Guid.NewGuid(), ProductionScheduleProductId = scheduled.Id, BatchNumber = "B-1", Status = BatchManufacturingStatus.Approved, ExpiryDate = DateTime.UtcNow.AddYears(1) };
        var source = new Warehouse { Id = Guid.NewGuid(), Name = "Production", DepartmentId = dept.Id, Type = WarehouseType.Production, Division = dept.Division };
        var store = new Warehouse { Id = Guid.NewGuid(), Name = "FG", Type = WarehouseType.FinishedGoodsStorage, Division = dept.Division };
        var note = new FinishedGoodsTransferNote { Id = Guid.NewGuid(), BatchManufacturingRecordId = bmr.Id, TotalQuantity = 10000, QuantityReceived = 9800,
            QuantityPerPack = 100, ProductPackingId = packing.Id, UoMId = unit.Id, IsApproved = true, Approved = true,
            AllocatedQuantity = 6000, TransferNoteNumber = "FGTN-1", FromWarehouseId = source.Id, ToWarehouseId = store.Id, PackingStyleSnapshot = packing.Name };
        var customer = new Customer { Id = Guid.NewGuid(), Name = "Hospital", Email = "customer@example.test" };
        var order = new ProductionOrder { Id = Guid.NewGuid(), Approved = true, CustomerId = customer.Id,
            Products = [new() { ProductId = product.Id, ProductPackingId = packing.Id, TotalOrderQuantity = 100 }] };
        var allocation = new AllocateProductionOrder { Id = Guid.NewGuid(), ProductionOrderId = order.Id, Approved = true,
            Products = [new() { ProductId = product.Id, ProductPackingId = packing.Id, FulfilledQuantities = [new() { FinishedGoodsTransferNoteId = note.Id, Quantity = 60, UnitsPerPack = 100, YieldQuantity = 6000 }] }] };
        var currency = new Currency { Id = Guid.NewGuid(), Name = "Cedi", Symbol = "GHS", IsBaseCurrency = true };
        var proforma = new ProformaInvoice { Id = Guid.NewGuid(), Code = "PF-1", AllocateProductionOrderId = allocation.Id, Approved = true, Status = ProformaInvoiceStatus.SentToCustomer,
            Products = [new() { Id = Guid.NewGuid(), ProductId = product.Id, ProductPackingId = packing.Id, Quantity = 60, UnitPrice = 12, PriceCurrencyId = currency.Id }] };
        var attachment = new Attachment { Id = Guid.NewGuid(), ModelId = proforma.Id, ModelType = nameof(ProformaInvoice), Name = "Customer PO" };
        db.AddRange(unit, product, packing, scheduled, bmr, source, store, note, customer, order, allocation, currency, proforma, attachment);
        await db.SaveChangesAsync();
        return (note, allocation, proforma, currency.Id, attachment.Id);
    }
    private static string[] All => [PermissionKeys.CanApproveFgtn, PermissionKeys.CanCreateFgtn, PermissionKeys.CanVerifyFinishedGoodsCustomerPo,
        PermissionKeys.CanCreateInvoice, PermissionKeys.CanLoadFinishedGoods, PermissionKeys.CanCreateWaybillForFgw, PermissionKeys.CanClearFinishedGoodsDispatch,
        PermissionKeys.CanConfirmFinishedGoodsCosting, PermissionKeys.CanDispatchFinishedGoods, PermissionKeys.CanDeliverFinishedGoods, PermissionKeys.CanCreateProductRecall,
        PermissionKeys.CanNotifyProductRecall, PermissionKeys.CanRecordProductRecallRecovery, PermissionKeys.CanDisposeProductRecallRecovery, PermissionKeys.CanCloseProductRecall];

    [Fact]
    public void Every_endpoint_requires_one_specific_registered_permission()
    {
        var catalog = PermissionUtils.GeneratePermissions().Select(p => p.Key).ToList();
        foreach (var action in typeof(FinishedGoodsController).GetMethods().Where(m => m.DeclaringType == typeof(FinishedGoodsController))) {
            Assert.Empty(action.GetCustomAttributes<AllowAnonymousAttribute>());
            var key = Assert.Single(action.GetCustomAttributes<AuthorizeAttribute>()).Policy;
            Assert.NotNull(key); Assert.Single(catalog, key);
        }
    }
    [Fact]
    public async Task Proforma_detail_lists_active_purchase_orders_with_the_evidence_id_for_verification()
    {
        var fixture = await Seed(PermissionKeys.CanVerifyFinishedGoodsCustomerPo);
        var id = fixture.Proforma.Id;
        var file = await db.Attachments.FindAsync(fixture.Attachment);
        Assert.NotNull(file);
        file.Reference = "customer-po";
        db.Attachments.AddRange(
            new Attachment { ModelType = nameof(ProformaInvoice), ModelId = id, Name = "Deleted", DeletedAt = DateTime.UtcNow },
            new Attachment { ModelType = nameof(ProductionOrder), ModelId = id, Name = "Wrong type" },
            new Attachment { ModelType = nameof(ProformaInvoice), ModelId = Guid.NewGuid(), Name = "Wrong proforma" });
        await db.SaveChangesAsync();

        Assert.Empty((await Orders.GetProformaInvoice(id)).Value.Attachments);
        await SharedDensityTransferTests.Grant(db, actor.UserId!.Value, PermissionKeys.CanViewProformaInvoice);
        var result = await Orders.GetProformaInvoice(id);
        Assert.True(result.IsSuccess);
        var attachment = Assert.Single(result.Value.Attachments);
        Assert.Equal(file.Id, attachment.Id);
        Assert.Equal(file.Name, attachment.Name);
        Assert.Equal($"/api/v1/file/proformainvoice/{id}/customer-po", attachment.Link);
        Assert.Null(result.Value.CustomerPoVerifiedAt);
    }

    [Fact]
    public async Task Missing_or_revoked_permission_cannot_change_loading_or_stock()
    {
        var f = await Seed();
        Assert.Equal(ErrorType.Forbidden, (await Flow.Load(f.Allocation.Id, Loading())).Error.Type);
        Assert.Null(f.Allocation.LoadedAt); Assert.Equal(9800, f.Note.PhysicalQuantity);
    }
    [Fact]
    public async Task Loading_is_allowed_before_the_waybill_but_departure_is_gated()
    {
        var f = await Seed(All);
        Assert.True((await Flow.Load(f.Allocation.Id, Loading())).IsSuccess);
        Assert.Equal(9800, f.Note.PhysicalQuantity); Assert.Equal(6000, f.Note.ReservedQuantity); Assert.Equal(3800, f.Note.AvailableQuantity);
        Assert.True((await Flow.Dispatch(f.Allocation.Id, new() { ExitReference = "GATE-1", VehicleInspected = true, ConditionsConfirmed = true })).IsFailure);
        Assert.Equal(0, f.Note.DispatchedQuantity);
    }
    [Fact]
    public async Task Loading_without_a_location_is_recorded_at_entrance()
    {
        var f = await Seed(All);
        var request = Loading(); request.LoadingLocation = " ";
        Assert.True((await Flow.Load(f.Allocation.Id, request)).IsSuccess);
        Assert.Equal(FinishedGoodsWorkflow.DefaultLoadingLocation, f.Allocation.LoadingLocation);
    }
    [Fact]
    public async Task Waybill_needs_no_transporter_storage_conditions_or_seal()
    {
        var f = await Seed(All);
        Assert.True((await Flow.VerifyPo(f.Proforma.Id, Po(f.Proforma, f.Currency, f.Attachment))).IsSuccess);
        var issued = await Orders.CreateInvoice(new() { Code = "INV-1", ProformaInvoiceId = f.Proforma.Id, CustomerId = f.Allocation.ProductionOrder.CustomerId });
        Assert.True(issued.IsSuccess, issued.IsFailure ? issued.Error.Description : null);
        var result = await Flow.Waybill(f.Allocation.Id, new() { InvoiceId = issued.Value, Code = "WB-1", VehicleRegistration = "GR-1", DriverName = "Driver", DriverPhone = "123", Transporter = " ", DeliveryAddress = "Hospital receiving" });
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Description : null);
        var waybill = await db.ProductionOrderWaybills.SingleAsync();
        Assert.Null(waybill.Transporter); Assert.Null(waybill.StorageConditions); Assert.Null(waybill.SealNumber);
    }
    [Fact]
    public async Task Verified_po_invoice_clearance_waybill_dispatch_and_delivery_reconcile_once()
    {
        var f = await Seed(All);
        Assert.True((await Flow.VerifyPo(f.Proforma.Id, Po(f.Proforma, f.Currency, f.Attachment))).IsSuccess);
        var issued = await Orders.CreateInvoice(new() { Code = "INV-1", ProformaInvoiceId = f.Proforma.Id, CustomerId = f.Allocation.ProductionOrder.CustomerId });
        Assert.True(issued.IsSuccess, issued.IsFailure ? issued.Error.Description : null);
        var invoice = await db.Invoices.Include(i => i.Amounts).SingleAsync(); Assert.Equal(720, invoice.Amounts.Single().Amount);
        Assert.True((await Flow.Load(f.Allocation.Id, Loading())).IsSuccess);
        Assert.True((await Flow.Clear(f.Allocation.Id, new() { Reason = "Approved credit terms", PaymentOrCreditConfirmed = true, CustomerAuthorisationReference = "LIC-1", MinimumRemainingShelfLifeDays = 30 })).IsSuccess);
        Assert.True((await Flow.Waybill(f.Allocation.Id, new() { InvoiceId = issued.Value, Code = "WB-1", VehicleRegistration = "GR-1", DriverName = "Driver", DriverPhone = "123", Transporter = "Carrier", DeliveryAddress = "Hospital receiving", StorageConditions = "Below 30 C" })).IsSuccess);
        Assert.True((await Flow.ConfirmCosting(f.Allocation.Id, new() { ApprovedBasisConfirmed = true, Lines = [new() {
            ProductId = f.Allocation.Products[0].ProductId, ProductPackingId = f.Allocation.Products[0].ProductPackingId.Value,
            ManufacturingCostPerPack = 8, CurrencyId = f.Currency, ApprovedCostBasisReference = "Approved batch cost BC-1" }] })).IsSuccess);
        var departure = new DispatchFinishedGoodsRequest { ExitReference = "EXIT-1", VehicleInspected = true, ConditionsConfirmed = true };
        // A customer on hold in finance stops it before anything changes. Without that answer it goes as always.
        Assert.Equal("FinanceLedger.CreditHold", (await new FinishedGoodsWorkflow(db, null, new OnHold()).Dispatch(f.Allocation.Id, departure)).Error.Code);
        Assert.Equal((0m, (DateTime?)null), (f.Note.DispatchedQuantity, (await db.AllocateProductionOrders.AsNoTracking().SingleAsync(item => item.Id == f.Allocation.Id)).DispatchedAt));
        var dispatch = await Flow.Dispatch(f.Allocation.Id, departure); Assert.True(dispatch.IsSuccess, dispatch.IsFailure ? dispatch.Error.Description : null);
        Assert.Equal(3800, f.Note.PhysicalQuantity); Assert.Equal(0, f.Note.ReservedQuantity); Assert.Equal(3800, f.Note.AvailableQuantity);
        Assert.Equal(6000, f.Note.DispatchedQuantity);
        Assert.Single(await db.InventoryLedgers.Where(l => l.TransactionType == "FgDispatch").ToListAsync());
        Assert.True((await Flow.Dispatch(f.Allocation.Id, departure)).IsFailure);
        Assert.Single(await db.InventoryLedgers.Where(l => l.TransactionType == "FgDispatch").ToListAsync());
        var delivery = await Flow.Deliver(f.Allocation.Id, new() { ReceiverName = "Receiver", EvidenceReference = "Signed POD-1", ConditionNotes = "100 tablets damaged", Lines = [new() { FinishedGoodsTransferNoteId = f.Note.Id, AcceptedYield = 5900, DamagedYield = 100 }] });
        Assert.True(delivery.IsSuccess, delivery.IsFailure ? delivery.Error.Description : null);
    }
    [Fact]
    public async Task Receipt_posts_actual_count_and_preserves_sent_count()
    {
        var f = await Seed(All); f.Note.IsApproved = false; f.Note.QuantityReceived = 0; f.Note.AllocatedQuantity = 0; await db.SaveChangesAsync();
        var result = await Schedules.ApproveTransferNote(f.Note.Id, new() { QuantityReceived = 9000, Notes = "Ten packs short" });
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Description : null);
        Assert.Equal(10000, f.Note.TotalQuantity); Assert.Equal(9000, f.Note.PhysicalQuantity);
        Assert.Equal(9000, (await db.ProductBinCardInformation.SingleAsync()).QuantityReceived);
        Assert.Equal(9000, (await db.FinishedProductBatchMovements.SingleAsync()).Quantity);
        Assert.Equal(actor.UserId, f.Note.AcceptedById);
    }
    [Fact]
    public async Task Receipt_sends_damaged_and_unlabelled_packs_back_and_the_department_resends_only_those()
    {
        var f = await Seed([.. All, PermissionKeys.CanAdjustFgtnReceipt, PermissionKeys.CanReturnFgtn]); f.Note.IsApproved = false; f.Note.QuantityReceived = 0; f.Note.AllocatedQuantity = 0;
        await db.SaveChangesAsync();
        var result = await Schedules.ApproveTransferNote(f.Note.Id, new() { PhysicalCount = 9500, Damaged = 200, NoLabel = 100, QuantityReceived = 9200, Notes = "Five packs short; two crushed; one without a label" });
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Description : null);
        var note = await db.FinishedGoodsTransferNotes.SingleAsync();
        Assert.True(note.IsApproved);
        Assert.Equal((9500m, 9200m, 200m, 100m, 0m), (note.PhysicalCount ?? 0, note.QuantityReceived, note.DamagedAtReceipt, note.NoLabelAtReceipt, note.QuarantinedAtReceipt));
        Assert.Equal(9200, (await db.InventoryLedgers.SingleAsync()).ChangeAmount);
        var record = await db.FinishedGoodsRepackagings.SingleAsync();
        Assert.Equal((200m, 100m, actor.DepartmentId, FinishedGoodsRepackagingSource.Receipt), (record.DamagedQuantity, record.NoLabelQuantity, record.DepartmentId, record.Source));
        Assert.StartsWith("RPK-", record.Code);

        async Task<Result<FinishedGoodsRepackaging>> Resend(decimal quantity) => await FinishedGoodsRepackagings.ForResend(db, record.Id, note.BatchManufacturingRecordId, quantity);
        Assert.Equal("Repackaging.Quantity", (await Resend(400)).Error.Code);
        Assert.Equal("Repackaging.Quantity", (await Resend(150)).Error.Code);
        Assert.Equal("Repackaging.Batch", (await FinishedGoodsRepackagings.ForResend(db, record.Id, Guid.NewGuid(), 100)).Error.Code);
        Assert.True((await Resend(200)).IsSuccess);
        var again = new FinishedGoodsTransferNote { Id = Guid.NewGuid(), BatchManufacturingRecordId = note.BatchManufacturingRecordId, RepackagingId = record.Id, TotalQuantity = 200, QuantityPerPack = 100,
            ProductPackingId = note.ProductPackingId, UoMId = note.UoMId, TransferNoteNumber = "FGTN-2", Approved = true, ToWarehouseId = note.ToWarehouseId };
        db.Add(again); await db.SaveChangesAsync();
        Assert.Equal("Repackaging.Quantity", (await Resend(200)).Error.Code);
        var row = Assert.Single((await new FinishedGoodsRepackagings(db).List(true, null, null, 1, 20, null)).Data);
        Assert.Equal((200m, 100m, "FGTN-2"), (row.ResentQuantity, row.RemainingQuantity, Assert.Single(row.ResentNotes).TransferNoteNumber));
        // The receipt cannot be corrected to fewer packs than were already sent again.
        Assert.Equal("Repackaging.Resent", (await Schedules.AdjustTransferNoteReceipt(note.Id, new() { PhysicalCount = 9500, Damaged = 100, QuantityReceived = 9400, Notes = "Recount", SeenQuantityReceived = 9200 })).Error.Code);
        db.ChangeTracker.Clear();
        // A returned resend is owed again.
        Assert.True((await Schedules.ReturnTransferNote(again.Id, new() { Reason = "Wrong cartons" })).IsSuccess);
        Assert.Equal(300, Assert.Single((await new FinishedGoodsRepackagings(db).List(true, null, null, 1, 20, null)).Data).RemainingQuantity);
    }
    [Fact]
    public async Task A_transfer_sent_by_mistake_is_returned_before_receipt_with_a_reason_and_no_stock_moves()
    {
        var f = await Seed([.. All, PermissionKeys.CanReturnFgtn]);
        Assert.Equal("TransferNote.Approved", (await Schedules.ReturnTransferNote(f.Note.Id, new() { Reason = "Wrong batch" })).Error.Code);
        db.ChangeTracker.Clear();
        var waiting = await db.FinishedGoodsTransferNotes.SingleAsync();
        waiting.IsApproved = false; waiting.QuantityReceived = 0; waiting.AllocatedQuantity = 0; await db.SaveChangesAsync();
        Assert.Equal("TransferNote.ReturnReason", (await Schedules.ReturnTransferNote(f.Note.Id, new() { Reason = " " })).Error.Code);
        var returned = await Schedules.ReturnTransferNote(f.Note.Id, new() { Reason = "Wrong batch" });
        Assert.True(returned.IsSuccess, returned.IsFailure ? returned.Error.Description : null);
        var note = await db.FinishedGoodsTransferNotes.AsNoTracking().SingleAsync();
        Assert.Equal(("Wrong batch", actor.UserId), (note.ReturnReason, note.ReturnedById)); Assert.NotNull(note.ReturnedAt);
        Assert.Equal("TransferNote.Returned", (await Schedules.ApproveTransferNote(f.Note.Id, new() { QuantityReceived = 10000 })).Error.Code);
        Assert.Equal("TransferNote.Returned", (await Schedules.ReturnTransferNote(f.Note.Id, new() { Reason = "Again" })).Error.Code);
        Assert.Empty(await db.InventoryLedgers.ToListAsync()); Assert.Empty(await db.FinishedGoodsRepackagings.ToListAsync());
    }
    [Fact]
    public async Task Returning_a_transfer_needs_its_own_key()
    {
        var f = await Seed(All); f.Note.IsApproved = false; await db.SaveChangesAsync();
        Assert.Equal(ErrorType.Forbidden, (await Schedules.ReturnTransferNote(f.Note.Id, new() { Reason = "Wrong batch" })).Error.Type);
        Assert.Null((await db.FinishedGoodsTransferNotes.AsNoTracking().SingleAsync()).ReturnedAt);
    }
    [Fact]
    public async Task A_production_department_sees_only_its_own_repackaging_records()
    {
        var f = await Seed(All); var other = Guid.NewGuid();
        db.AddRange(new Department { Id = other, Name = "Syrup", Type = DepartmentType.Production });
        foreach (var (code, department) in new[] { ("RPK-1", actor.DepartmentId!.Value), ("RPK-2", other) })
            db.Add(new FinishedGoodsRepackaging { Id = Guid.NewGuid(), Code = code, FinishedGoodsTransferNoteId = f.Note.Id, Source = FinishedGoodsRepackagingSource.Loading,
                BatchManufacturingRecordId = f.Note.BatchManufacturingRecordId, DepartmentId = department, DamagedQuantity = 100, UnitsPerPack = 100 });
        await db.SaveChangesAsync();
        Assert.Equal("RPK-1", Assert.Single((await new FinishedGoodsRepackagings(db).List(null, null, null, 1, 20, null)).Data).Code);
        (await db.Departments.SingleAsync(department => department.Id == actor.DepartmentId)).Type = DepartmentType.NonProduction;
        await db.SaveChangesAsync();
        Assert.Equal(2, (await new FinishedGoodsRepackagings(db).List(null, null, null, 1, 20, null)).Data.Count());
    }
    [Theory]
    [InlineData(typeof(ProductionScheduleController), "ReturnTransferNote", PermissionKeys.CanReturnFgtn)]
    [InlineData(typeof(FinishedGoodsRepackagingController), "GetFinishedGoodsRepackagings", PermissionKeys.CanViewFinishedGoodsRepackaging)]
    [InlineData(typeof(FinishedGoodsRepackagingController), "GetFinishedGoodsRepackaging", PermissionKeys.CanViewFinishedGoodsRepackaging)]
    [InlineData(typeof(FinishedGoodsRepackagingController), "CompleteReturnRepackaging", PermissionKeys.CanCompleteReturnRepackaging)]
    public void Return_and_repackaging_endpoints_name_their_keys(Type controller, string? action, string key)
    {
        var methods = controller.GetMethods().Where(method => method.DeclaringType == controller && (action is null || method.Name == action)).ToList();
        Assert.NotEmpty(methods);
        Assert.All(methods, method => Assert.Equal(key, Assert.Single(method.GetCustomAttributes<AuthorizeAttribute>()).Policy));
        Assert.Single(PermissionUtils.GeneratePermissions(), permission => permission.Key == key);
    }
    [Fact]
    public async Task Receipt_with_a_discrepancy_needs_notes_and_whole_packs_that_reconcile()
    {
        var f = await Seed(All); f.Note.IsApproved = false; f.Note.QuantityReceived = 0; f.Note.AllocatedQuantity = 0; await db.SaveChangesAsync();
        Assert.Equal("TransferNote.Discrepancy", (await Schedules.ApproveTransferNote(f.Note.Id, new() { PhysicalCount = 10000, Damaged = 100, QuantityReceived = 9900 })).Error.Code);
        Assert.Equal("TransferNote.Reconcile", (await Schedules.ApproveTransferNote(f.Note.Id, new() { PhysicalCount = 10000, Damaged = 100, QuantityReceived = 10000, Notes = "Crushed" })).Error.Code);
        Assert.Equal("TransferNote.Disposition", (await Schedules.ApproveTransferNote(f.Note.Id, new() { PhysicalCount = 10000, Damaged = 50, QuantityReceived = 9950, Notes = "Crushed" })).Error.Code);
        Assert.Empty(await db.InventoryLedgers.ToListAsync());
    }
    private static string[] WithAdjust => [.. All, PermissionKeys.CanAdjustFgtnReceipt];
    [Fact]
    public async Task Adjust_keeps_the_previous_figures_and_posts_only_the_difference()
    {
        var f = await Seed(WithAdjust);
        var result = await Schedules.AdjustTransferNoteReceipt(f.Note.Id, new() { PhysicalCount = 10000, QuantityReceived = 9900, Damaged = 100, Notes = "Recount: two packs found, one damaged", SeenQuantityReceived = 9800 });
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Description : null);
        var adjustment = await db.FinishedGoodsReceiptAdjustments.SingleAsync();
        Assert.Equal((9800m, 9900m, 100m), (adjustment.PreviousReceived, adjustment.Received, adjustment.Damaged));
        Assert.Equal(actor.UserId, adjustment.AdjustedById);
        Assert.Equal(100, (await db.InventoryLedgers.SingleAsync(l => l.TransactionType == "FgReceiptAdjustment")).ChangeAmount);
        Assert.Equal(9900, (await db.FinishedGoodsTransferNotes.SingleAsync()).QuantityReceived);
    }
    [Fact]
    public async Task Adjust_refuses_below_the_allocation_a_stale_view_and_no_notes()
    {
        var f = await Seed(WithAdjust);
        Assert.Equal("TransferNote.Allocated", (await Schedules.AdjustTransferNoteReceipt(f.Note.Id, new() { PhysicalCount = 5000, QuantityReceived = 5000, Notes = "Recount", SeenQuantityReceived = 9800 })).Error.Code);
        Assert.Equal("TransferNote.Changed", (await Schedules.AdjustTransferNoteReceipt(f.Note.Id, new() { PhysicalCount = 9900, QuantityReceived = 9900, Notes = "Recount", SeenQuantityReceived = 9000 })).Error.Code);
        Assert.Equal("TransferNote.Discrepancy", (await Schedules.AdjustTransferNoteReceipt(f.Note.Id, new() { PhysicalCount = 9900, QuantityReceived = 9900, SeenQuantityReceived = 9800 })).Error.Code);
        Assert.Empty(await db.FinishedGoodsReceiptAdjustments.ToListAsync());
        Assert.Empty(await db.InventoryLedgers.ToListAsync());
    }
    [Fact]
    public async Task Adjust_needs_its_own_key()
    {
        var f = await Seed(All);
        var result = await Schedules.AdjustTransferNoteReceipt(f.Note.Id, new() { PhysicalCount = 9900, QuantityReceived = 9900, Notes = "Recount", SeenQuantityReceived = 9800 });
        Assert.True(result.IsFailure);
        Assert.Empty(await db.FinishedGoodsReceiptAdjustments.ToListAsync());
        Assert.Equal(9800, (await db.FinishedGoodsTransferNotes.SingleAsync()).QuantityReceived);
    }
    [Fact]
    public async Task The_store_receives_goods_made_by_another_production_department()
    {
        var f = await Seed(All); var productId = await MoveStoreUserToAnotherDepartment(f.Note);
        var result = await Schedules.ApproveTransferNote(f.Note.Id, new() { QuantityReceived = 9000, Notes = "Ten packs short" });
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Description : null);
        Assert.Equal(9000, (await db.FinishedGoodsTransferNotes.SingleAsync()).PhysicalQuantity);
        Assert.Equal(productId, (await db.FinishedProductBatchMovements.SingleAsync()).ProductId);
        Assert.Empty(await db.Products.ToListAsync());
    }
    [Fact]
    public async Task Receiving_another_departments_goods_still_checks_whole_packs_of_the_current_style()
    {
        var f = await Seed(All);
        var shipper = new UnitOfMeasure { Id = Guid.NewGuid(), Name = "Shipper", Symbol = "shipper" };
        var box = new UnitOfMeasure { Id = Guid.NewGuid(), Name = "Box", Symbol = "box" };
        db.AddRange(shipper, box);
        f.Note.ProductPacking.PackingLists = [new() { UomId = shipper.Id, Quantity = 80 }, new() { UomId = box.Id, Quantity = 100 }];
        f.Note.QuantityPerPack = 1;
        await MoveStoreUserToAnotherDepartment(f.Note);
        var result = await Schedules.ApproveTransferNote(f.Note.Id, new() { QuantityReceived = 9050, Notes = "Short" });
        Assert.Equal("TransferNote.Received", result.Error.Code);
        Assert.Empty(await db.InventoryLedgers.ToListAsync());
    }
    [Fact]
    public async Task Any_stock_movement_posts_for_a_product_of_another_department()
    {
        var f = await Seed(All); var productId = await MoveStoreUserToAnotherDepartment(f.Note);
        var note = await db.FinishedGoodsTransferNotes.SingleAsync();
        await APP.Services.Production.FinishedGoodsStock.Post(db, note, -100, "FgDispatch", "D-1", actor.UserId!.Value, "Dispatch");
        await db.SaveChangesAsync();
        Assert.Equal(productId, (await db.FinishedProductBatchMovements.SingleAsync()).ProductId);
    }
    [Fact]
    public async Task A_packing_list_takes_batches_made_by_another_department()
    {
        var f = await Seed([.. All, PermissionKeys.CanGeneratePackingList]);
        var orderId = f.Allocation.ProductionOrderId; var packingId = f.Note.ProductPackingId;
        var productId = await MoveStoreUserToAnotherDepartment(f.Note, received: true);
        var request = new AllocateProductionOrderRequest { ProductionOrderId = orderId, Products = [new() {
            ProductId = productId, ProductPackingId = packingId, FulfilledQuantities = [new() { FinishedGoodsTransferNoteId = f.Note.Id, Quantity = 10 }] }] };
        var valid = await Orders.ValidateProductAllocation(request);
        Assert.True(valid.IsSuccess, valid.IsFailure ? valid.Error.Description : null);
        db.ChangeTracker.Clear();
        var created = await Orders.CreateProductOrderAllocation(request);
        Assert.True(created.IsSuccess, created.IsFailure ? created.Error.Description : null);
        db.ChangeTracker.Clear();
        Assert.Equal(7000, (await db.FinishedGoodsTransferNotes.SingleAsync()).AllocatedQuantity);
        Assert.Empty(await db.Products.ToListAsync());
    }
    [Fact]
    public async Task Another_departments_goods_go_from_customer_po_to_delivery_and_print()
    {
        var f = await Seed(All); var customerId = f.Allocation.ProductionOrder.CustomerId; var packingId = f.Note.ProductPackingId!.Value;
        var productId = await MoveStoreUserToAnotherDepartment(f.Note, received: true);
        void Ok(Result result) { Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Description : null); db.ChangeTracker.Clear(); }
        Ok(await Flow.VerifyPo(f.Proforma.Id, Po(f.Proforma, f.Currency, f.Attachment)));
        var issued = await Orders.CreateInvoice(new() { Code = "INV-1", ProformaInvoiceId = f.Proforma.Id, CustomerId = customerId }); Ok(issued);
        Assert.Equal(720, (await db.Invoices.Include(i => i.Amounts).SingleAsync()).Amounts.Single().Amount);
        Ok(await Flow.Load(f.Allocation.Id, Loading()));
        Ok(await Flow.Clear(f.Allocation.Id, new() { Reason = "Approved credit terms", PaymentOrCreditConfirmed = true, CustomerAuthorisationReference = "LIC-1", MinimumRemainingShelfLifeDays = 30 }));
        Ok(await Flow.Waybill(f.Allocation.Id, new() { InvoiceId = issued.Value, Code = "WB-1", VehicleRegistration = "GR-1", DriverName = "Driver", DriverPhone = "123", DeliveryAddress = "Hospital receiving" }));
        Ok(await Flow.ConfirmCosting(f.Allocation.Id, new() { ApprovedBasisConfirmed = true, Lines = [new() {
            ProductId = productId, ProductPackingId = packingId, ManufacturingCostPerPack = 8, CurrencyId = f.Currency, ApprovedCostBasisReference = "Approved batch cost BC-1" }] }));
        Ok(await Flow.Dispatch(f.Allocation.Id, new() { ExitReference = "EXIT-1", VehicleInspected = true, ConditionsConfirmed = true }));
        Assert.Equal(6000, (await db.FinishedGoodsTransferNotes.SingleAsync()).DispatchedQuantity);
        Ok(await Flow.Deliver(f.Allocation.Id, new() { ReceiverName = "Receiver", EvidenceReference = "Signed POD-1", ConditionNotes = "Good", Lines = [new() { FinishedGoodsTransferNoteId = f.Note.Id, AcceptedYield = 6000 }] }));

        var line = Assert.Single((await Flow.WaybillPrint(f.Allocation.Id)).Value.Lines);
        Assert.Equal("Product", line.Product); Assert.Equal("B-1", line.Batch); Assert.Equal(60, line.Packs);
        Assert.Equal("Product", Assert.Single(await Flow.RecallBatches("Product")).ProductName);
        Ok(await Flow.Recall(new() { BatchManufacturingRecordId = f.Note.BatchManufacturingRecordId, Code = "RC-1", Reason = "Quality defect", RegulatoryClassification = "Pending authority classification", AuthorityReference = "FDA notification reference" }));
        var recall = Assert.Single((await Flow.Recalls(null)).Data); Assert.Equal("Product", recall.ProductName);
        Assert.Single(await Flow.SettlementOptions(recall.Id));
        Assert.Single(await Flow.ReplacementOrders(recall.Id, issued.Value, null));
        Assert.Empty(await db.Products.ToListAsync());
    }
    [Fact]
    public async Task A_department_cannot_create_a_transfer_note_for_another_departments_batch()
    {
        var f = await Seed(All); var batchId = f.Note.BatchManufacturingRecordId;
        db.Add(new FinalPacking { Id = Guid.NewGuid(), ProductionScheduleProductId = f.Note.BatchManufacturingRecord.ProductionScheduleProductId, ProductPackingId = f.Note.ProductPackingId, TotalQuantityPacked = 15000 });
        await MoveStoreUserToAnotherDepartment(f.Note, received: true);
        var result = await Schedules.CreateFinishedGoodsTransferNote(new() { TransferNoteNumber = "FGTN-2", BatchManufacturingRecordId = batchId, TotalQuantity = 5000 }, actor.UserId!.Value);
        Assert.Equal(ErrorType.NotFound, result.Error.Type);
        Assert.Single(await db.FinishedGoodsTransferNotes.ToListAsync());
    }
    /// <summary>A store user whose department did not make the product; the note is unreceived unless asked otherwise.</summary>
    private async Task<Guid> MoveStoreUserToAnotherDepartment(FinishedGoodsTransferNote note, bool received = false)
    {
        var productId = note.BatchManufacturingRecord.ProductionScheduleProduct.ProductId;
        if (!received) { note.IsApproved = false; note.QuantityReceived = 0; note.AllocatedQuantity = 0; }
        var other = new Department { Id = Guid.NewGuid(), Name = "Oral Liquid", Type = DepartmentType.Production, Division = (Division)2 };
        db.Departments.Add(other);
        (await db.Users.SingleAsync()).DepartmentId = other.Id;
        await db.SaveChangesAsync();
        actor.DepartmentId = other.Id;
        db.ChangeTracker.Clear();
        return productId;
    }
    [Fact]
    public async Task Recall_blocks_loading_and_dispatch_and_returns_stay_quarantined()
    {
        var f = await Seed(All);
        f.Note.DispatchedQuantity = 6000; f.Allocation.DispatchedAt = DateTime.UtcNow; await db.SaveChangesAsync();
        var opened = await Flow.Recall(new() { BatchManufacturingRecordId = f.Note.BatchManufacturingRecordId, Code = "RC-1", Reason = "Quality defect", RegulatoryClassification = "Pending authority classification", AuthorityReference = "FDA notification reference" });
        Assert.True(opened.IsSuccess); Assert.True(f.Note.IsOnHold); Assert.Equal(0, f.Note.AvailableQuantity);
        Assert.True((await Flow.Load(f.Allocation.Id, Loading())).IsFailure);
        var recall = await db.FinishedGoodsRecalls.SingleAsync();
        Assert.True((await Flow.Recover(recall.Id, new() { AllocationId = f.Allocation.Id, FinishedGoodsTransferNoteId = f.Note.Id, Quantity = 200, Condition = "Sealed packs", Evidence = "Return receipt RR-1" })).IsSuccess);
        var recoveredNote = await db.FinishedGoodsTransferNotes.Include(n => n.BatchManufacturingRecord).SingleAsync();
        Assert.Equal(4000, recoveredNote.PhysicalQuantity); Assert.Equal(200, recoveredNote.QuarantinedReturnQuantity); Assert.Equal(0, recoveredNote.AvailableQuantity);
        Assert.True((await Flow.CloseRecall(recall.Id, new() { Evidence = "Report" })).IsFailure);
    }
    [Theory]
    [InlineData(BatchManufacturingStatus.Testing, false)]
    [InlineData(BatchManufacturingStatus.Quarantine, false)]
    [InlineData(BatchManufacturingStatus.Approved, true)]
    [InlineData(BatchManufacturingStatus.Available, true)]
    public async Task Only_quality_released_unexpired_batches_can_load(BatchManufacturingStatus status, bool allowed)
    {
        var f = await Seed(All); f.Note.BatchManufacturingRecord.Status = status; await db.SaveChangesAsync();
        Assert.Equal(allowed, (await Flow.Load(f.Allocation.Id, Loading())).IsSuccess);
    }
    private static VerifyFinishedGoodsCustomerPoRequest Po(ProformaInvoice proforma, Guid currency, Guid attachment) => new() {
        CustomerPoNumber = "CPO-1", CustomerPoDate = DateTime.UtcNow.Date, AttachmentId = attachment,
        Lines = proforma.Products.Select(p => new VerifyFinishedGoodsCustomerPoLine { ProformaInvoiceProductId = p.Id, Quantity = p.Quantity, UnitPrice = p.UnitPrice!.Value, CurrencyId = currency }).ToList() };

    [Fact]
    public async Task Every_changed_endpoint_policy_allows_its_current_grant_and_refuses_missing_or_revoked_grants()
    {
        await Seed();
        var methods = typeof(FinishedGoodsController).GetMethods().Where(m => m.DeclaringType == typeof(FinishedGoodsController)).ToList();
        foreach (var name in new[] { "GetApprovedProducts", "GetApprovedProduct", "GetApprovedProductDetails", "CreateFinishedGoodsTransferNote", "ApproveTransferNote", "CreateFinishedGoodsTransferNoteQuantity" })
            methods.Add(typeof(ProductionScheduleController).GetMethod(name)!);
        foreach (var name in new[] { "UpdateProformaInvoice", "DeleteProformaInvoice", "SendWaybillToCustomer", "GetInvoice", "GetInvoices" }) methods.Add(typeof(ProductionOrderController).GetMethod(name)!);
        var keys = methods.Select(m => Assert.Single(m.GetCustomAttributes<AuthorizeAttribute>()).Policy!).Distinct().ToList();
        var role = await db.UserRoles.Select(r => r.RoleId).SingleAsync(); var index = 100;
        async Task<bool> Granted(string key) {
            var policy = new AuthorizationHandlerContext([new APP.Claims.PermissionRequirement(key)],
                new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity([
                    new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.NameIdentifier, actor.UserId.ToString()!)], "test")), null);
            await new APP.Claims.PermissionAuthorizationHandler(db).HandleAsync(policy); return policy.HasSucceeded;
        }
        foreach (var key in keys) {
            Assert.False(await Granted(key));
            var claim = new IdentityRoleClaim<Guid> { Id = ++index, RoleId = role, ClaimType = AppConstants.Permission, ClaimValue = key };
            var access = new PermissionType { Id = Guid.NewGuid(), RoleClaimId = claim.Id, Key = key, Type = "Edit" };
            db.AddRange(claim, access); await db.SaveChangesAsync(); Assert.True(await Granted(key));
            db.RemoveRange(claim, access); await db.SaveChangesAsync(); Assert.False(await Granted(key));
        }
    }

    [Fact]
    public async Task Generation_posts_no_receipt_and_uses_cumulative_final_packing_capacity()
    {
        var f = await Seed(All);
        var bmr = f.Note.BatchManufacturingRecord; bmr.BatchQuantity = 50000;
        var shipper = new UnitOfMeasure { Id = Guid.NewGuid(), Name = "Shipper", Symbol = "shipper" };
        var box = new UnitOfMeasure { Id = Guid.NewGuid(), Name = "Box", Symbol = "box" };
        f.Note.ProductPacking.PackingLists = [new() { UomId = shipper.Id, Quantity = 80, Order = 1 }, new() { UomId = box.Id, Quantity = 100, Order = 2 }];
        var activity = new ProductionActivity { Id = Guid.NewGuid(), ProductionScheduleProductId = bmr.ProductionScheduleProductId };
        var operation = new Operation { Id = Guid.NewGuid(), Name = "FG transfer" };
        var step = new ProductionActivityStep { Id = Guid.NewGuid(), ProductionActivityId = activity.Id, OperationId = operation.Id };
        db.AddRange(shipper, box, operation, activity, step, new FinalPacking { Id = Guid.NewGuid(), ProductionScheduleProductId = bmr.ProductionScheduleProductId,
            ProductPackingId = f.Note.ProductPackingId, TotalQuantityPacked = 15000 });
        await db.SaveChangesAsync();
        var customerId = f.Allocation.ProductionOrder.CustomerId;
        CreateFinishedGoodsTransferNoteRequest Request(decimal quantity, Guid? customer = null, bool general = false) => new() { TransferNoteNumber = "FGTN-2", BatchManufacturingRecordId = bmr.Id,
            ProductPackingId = f.Note.ProductPackingId, ProductionActivityStepId = step.Id, IsPartial = true, TotalQuantity = quantity,
            CustomerId = general ? null : customer ?? customerId, ForGeneralStock = general };
        // A transfer names a customer or is general stock, never both.
        var both = Request(100); both.ForGeneralStock = true;
        Assert.Equal("TransferNote.Customer", (await Schedules.CreateFinishedGoodsTransferNote(both, actor.UserId!.Value)).Error.Code);
        Assert.True((await Schedules.CreateFinishedGoodsTransferNote(Request(6000), actor.UserId!.Value)).IsFailure);
        Assert.Equal("TransferNote.Customer", (await Schedules.CreateFinishedGoodsTransferNote(Request(5000, Guid.NewGuid()), actor.UserId!.Value)).Error.Code);
        // One batch goes in parts: here 1,000 as general stock first, then the customer's 4,000.
        // Naming nobody means general stock.
        var surplusRequest = Request(1000, general: true); surplusRequest.TransferNoteNumber = "FGTN-3"; surplusRequest.ForGeneralStock = false;
        var surplus = await Schedules.CreateFinishedGoodsTransferNote(surplusRequest, actor.UserId!.Value);
        Assert.True(surplus.IsSuccess, surplus.IsFailure ? surplus.Error.Description : null);
        Assert.Null((await db.FinishedGoodsTransferNotes.SingleAsync(n => n.TransferNoteNumber == "FGTN-3")).CustomerId);
        var result = await Schedules.CreateFinishedGoodsTransferNote(Request(4000), actor.UserId!.Value);
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Description : null);
        var created = await db.FinishedGoodsTransferNotes.SingleAsync(n => n.TransferNoteNumber == "FGTN-2");
        Assert.Equal(100, created.QuantityPerPack); Assert.Equal(80, created.PacksPerShipperSnapshot);
        Assert.Equal(customerId, created.CustomerId);
        Assert.Equal(0, created.StockQuantity); Assert.Equal(0, created.PhysicalQuantity);
        Assert.Empty(db.ProductBinCardInformation); Assert.Empty(db.FinishedProductBatchMovements); Assert.Empty(db.DistributedFinishedProducts);
    }

    [Fact]
    public async Task A_zero_receipt_requires_discrepancy_evidence_and_never_uses_the_sent_count_as_stock()
    {
        var f = await Seed(All); f.Note.IsApproved = false; f.Note.QuantityReceived = 0; f.Note.AllocatedQuantity = 0; await db.SaveChangesAsync();
        Assert.True((await Schedules.ApproveTransferNote(f.Note.Id, new() { QuantityReceived = 0 })).IsFailure);
        var result = await Schedules.ApproveTransferNote(f.Note.Id, new() { QuantityReceived = 0, Notes = "No goods received. Discrepancy report DR-1 raised for QA investigation." });
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Description : null);
        var note = await db.FinishedGoodsTransferNotes.SingleAsync();
        Assert.Equal(10000, note.TotalQuantity); Assert.Equal(0, note.StockQuantity); Assert.Equal(0, note.RemainingQuantity);
    }

    [Fact]
    public async Task A_QA_hold_is_batch_wide_and_never_released_by_a_finance_permission()
    {
        var f = await Seed(PermissionKeys.CanHoldFinishedGoods, PermissionKeys.CanReleaseFinishedGoodsHold);
        Assert.True((await Flow.Hold(f.Note.Id, new() { Hold = true, Reason = "QA investigation Q-1" })).IsSuccess);
        Assert.Equal(0, f.Note.AvailableQuantity);
        Assert.True((await Flow.Hold(f.Note.Id, new() { Hold = false, Reason = "QA release Q-1" })).IsSuccess);
        Assert.Equal(3800, f.Note.AvailableQuantity);
        db.RoleClaims.RemoveRange(db.RoleClaims); await db.SaveChangesAsync();
        Assert.Equal(ErrorType.Forbidden, (await Flow.Hold(f.Note.Id, new() { Hold = true, Reason = "Denied" })).Error.Type);
    }

    [Fact]
    public async Task Cancelling_an_undeparted_list_releases_reservations_without_issuing_stock()
    {
        var f = await Seed(PermissionKeys.CanCancelFinishedGoodsAllocation);
        var result = await Flow.Cancel(f.Allocation.Id, new() { Evidence = "Truck unloaded and all 60 packs counted back into batch B-1, bay A." });
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Description : null);
        Assert.Equal(9800, f.Note.PhysicalQuantity); Assert.Equal(0, f.Note.AllocatedQuantity);
        Assert.Equal(9800, f.Note.AvailableQuantity); Assert.Equal(AllocateProductionOrderStatus.Cancelled, f.Allocation.Status);
        Assert.Equal(100, f.Allocation.ProductionOrder.Products.Single().RemainingQuantity);
        Assert.Empty(db.FinishedProductBatchMovements);
    }

    [Fact]
    public async Task Reconciliation_pins_the_verified_pack_and_preserves_the_original_sent_quantity()
    {
        var f = await Seed(PermissionKeys.CanReconcileFinishedGoodsStock);
        f.Note.RequiresStockReconciliation = true; await db.SaveChangesAsync();
        var result = await Flow.Reconcile(f.Note.Id, new() { CountedPhysicalYield = 3800, VerifiedUnitsPerPack = 100, VerifiedPacksPerShipper = 80,
            VerifiedPackingStyleName = "100 tablets", Evidence = "Signed physical count SC-1 and gate exit EX-1 reconciled.",
            Departures = [new() { AllocationId = f.Allocation.Id, DepartedAt = DateTime.UtcNow.AddHours(-1), Evidence = "Gate exit EX-1" }] });
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Description : null);
        Assert.Equal(10000, f.Note.TotalQuantity); Assert.Equal(3800, f.Note.PhysicalQuantity); Assert.Equal(3800, f.Note.AvailableQuantity);
        Assert.Equal(6000, f.Note.DispatchedQuantity); Assert.False(f.Note.RequiresStockReconciliation);
        Assert.Equal(60, f.Allocation.ProductionOrder.Products.Single().FulfilledQuantities.Single().Quantity);
        Assert.Equal(3800, (await db.ProductBinCardInformation.SingleAsync()).BalanceQuantity);
    }

    [Fact]
    public async Task The_complete_recall_cycle_retains_closure_history_and_keeps_stock_blocked()
    {
        var f = await Seed([..All, PermissionKeys.CanReopenProductRecall, PermissionKeys.CanDisposeRecalledFinishedGoodsStock]);
        f.Note.DispatchedQuantity = 6000; f.Allocation.DispatchedAt = DateTime.UtcNow; await db.SaveChangesAsync();
        Assert.True((await Flow.Recall(new() { BatchManufacturingRecordId = f.Note.BatchManufacturingRecordId, Code = "RC-FULL", Reason = "Confirmed defect",
            RegulatoryClassification = "Class II (authority assigned)", AuthorityReference = "FDA reference R-1" })).IsSuccess);
        var recall = await db.FinishedGoodsRecalls.SingleAsync();
        Assert.True((await Flow.Contact(recall.Id, new() { AllocationId = f.Allocation.Id, Acknowledged = true, Evidence = "Customer acknowledged notice N-1" })).IsSuccess);
        Assert.True((await Flow.Recover(recall.Id, new() { AllocationId = f.Allocation.Id, FinishedGoodsTransferNoteId = f.Note.Id, Quantity = 6000, Evidence = "Return receipt RR-1", Condition = "Sealed and quarantined in Q1" })).IsSuccess);
        var recovery = await db.FinishedGoodsRecallRecoveries.SingleAsync();
        Assert.True((await Flow.DisposeRecovery(recall.Id, recovery.Id, new() { Evidence = "QA-authorised destruction certificate DC-1" })).IsSuccess);
        Assert.True((await Flow.DisposeOnSite(recall.Id, new() { TransferNoteId = f.Note.Id, Quantity = 3800, Evidence = "On-site destruction certificate DC-2" })).IsSuccess);
        Assert.True((await Flow.CloseRecall(recall.Id, new() { Evidence = "Final reconciliation and effectiveness report FR-1" })).IsSuccess);
        Assert.True(recall.Closed); Assert.Equal(0, f.Note.PhysicalQuantity); Assert.Equal(0, f.Note.AvailableQuantity); Assert.True(f.Note.IsOnHold);
        Assert.True((await Flow.ReopenRecall(recall.Id, new() { Evidence = "Late investigation evidence QA-2" })).IsSuccess);
        Assert.True((await Flow.CloseRecall(recall.Id, new() { Evidence = "Supplementary final report FR-2" })).IsSuccess);
        var history = (await Flow.RecallDetail(recall.Id)).Value.History;
        Assert.Equal(3, history.Count); Assert.Contains(history, row => row.Evidence.Contains("FR-1")); Assert.Contains(history, row => row.Evidence.Contains("FR-2"));
    }

    [Fact]
    public async Task An_expired_batch_cannot_load_even_with_all_task_permissions()
    {
        var f = await Seed(All); f.Note.BatchManufacturingRecord.ExpiryDate = DateTime.UtcNow.Date; await db.SaveChangesAsync();
        var result = await Flow.Load(f.Allocation.Id, Loading()); Assert.Equal("FinishedGoods.Expiry", result.Error.Code);
    }


    [Fact]
    public async Task Voiding_preserves_history_invalidates_waybill_and_refuses_payment_until_reissue()
    {
        var f = await Seed([..All, PermissionKeys.CanVoidFinishedGoodsInvoice]);
        Assert.True((await Flow.VerifyPo(f.Proforma.Id, Po(f.Proforma, f.Currency, f.Attachment))).IsSuccess);
        var first = await Orders.CreateInvoice(new() { Code = "INV-OLD", ProformaInvoiceId = f.Proforma.Id, CustomerId = f.Allocation.ProductionOrder.CustomerId });
        Assert.True(first.IsSuccess);
        Assert.True((await Flow.Waybill(f.Allocation.Id, new() { InvoiceId = first.Value, Code = "WB-OLD", VehicleRegistration = "GR-1", DriverName = "Driver", DriverPhone = "123", Transporter = "Carrier", DeliveryAddress = "Hospital", StorageConditions = "Below 30 C" })).IsSuccess);
        Assert.True((await Flow.VoidInvoice(first.Value, new() { Evidence = "Finance cancellation approval FC-1" })).IsSuccess);
        Assert.True((await db.Invoices.SingleAsync(i => i.Id == first.Value)).Voided);
        Assert.True((await db.ProductionOrderWaybills.SingleAsync()).Voided);
        var payment = await new PaymentRepository(db, mapper).RecordPayment(new() { PayableType = DOMAIN.Entities.Payments.PayableType.CustomerInvoice,
            PayableId = first.Value, CurrencyId = f.Currency, Amount = 1, Reference = "PAY-DENIED" }, actor.UserId!.Value);
        Assert.True(payment.IsFailure); Assert.Empty(db.Payments);
        var second = await Orders.CreateInvoice(new() { Code = "INV-NEW", ProformaInvoiceId = f.Proforma.Id, CustomerId = f.Allocation.ProductionOrder.CustomerId });
        Assert.True(second.IsSuccess);
        Assert.True((await Flow.Waybill(f.Allocation.Id, new() { InvoiceId = second.Value, Code = "WB-NEW", VehicleRegistration = "GR-1", DriverName = "Driver", DriverPhone = "123", Transporter = "Carrier", DeliveryAddress = "Hospital", StorageConditions = "Below 30 C" })).IsSuccess);
        var documents = (await Flow.Documents(f.Allocation.Id)).Value;
        Assert.Equal("INV-NEW", documents.InvoiceCode); Assert.Equal("WB-NEW", documents.WaybillCode);
        Assert.Equal(2, documents.InvoiceHistory.Count); Assert.Single(documents.InvoiceHistory.Where(i => i.Voided));
        Assert.Equal(9800, (await db.FinishedGoodsTransferNotes.SingleAsync()).PhysicalQuantity);
    }


    [Fact]
    public async Task Approved_stock_counts_post_a_delta_once_and_preserve_transfer_and_dispatch_evidence()
    {
        var f = await Seed(PermissionKeys.CanApplyFinishedGoodsStockAdjustment);
        var adjustment = new DOMAIN.Entities.StockAdjustments.StockAdjustment { Id = Guid.NewGuid(), AdjustmentNumber = "SC-1", Approved = true,
            TargetType = DOMAIN.Entities.StockAdjustments.StockAdjustmentTarget.Product, Lines = [new() { FinishedGoodsTransferNoteId = f.Note.Id,
                SystemQuantitySnapshot = 9800, PhysicalCount = 9700, Variance = -100, ReasonCode = "PhysicalCount", Notes = "Signed count SC-1" }] };
        db.Add(adjustment); await db.SaveChangesAsync();
        var repository = new StockAdjustmentRepository(db, FinishedGoodsYieldTests.NoApprovals.Create(), mapper);
        Assert.True((await repository.ApplyStockAdjustment(adjustment.Id, actor.UserId!.Value)).IsSuccess);
        Assert.Equal(10000, f.Note.TotalQuantity); Assert.Equal(9800, f.Note.QuantityReceived); Assert.Equal(-100, f.Note.AdjustmentQuantity);
        Assert.Equal(9700, f.Note.PhysicalQuantity); Assert.Equal(3700, f.Note.AvailableQuantity);
        Assert.True((await repository.ApplyStockAdjustment(adjustment.Id, actor.UserId.Value)).IsFailure);
        Assert.Single(db.InventoryLedgers); Assert.Single(db.ProductBinCardInformation);
    }

    [Fact]
    public async Task Stock_adjustments_cannot_consume_reserved_customer_stock()
    {
        var f = await Seed(PermissionKeys.CanApplyFinishedGoodsStockAdjustment);
        var adjustment = new DOMAIN.Entities.StockAdjustments.StockAdjustment { Id = Guid.NewGuid(), AdjustmentNumber = "SC-2", Approved = true,
            TargetType = DOMAIN.Entities.StockAdjustments.StockAdjustmentTarget.Product, Lines = [new() { FinishedGoodsTransferNoteId = f.Note.Id,
                SystemQuantitySnapshot = 9800, PhysicalCount = 5800, Variance = -4000, ReasonCode = "PhysicalCount" }] };
        db.Add(adjustment); await db.SaveChangesAsync();
        var result = await new StockAdjustmentRepository(db, FinishedGoodsYieldTests.NoApprovals.Create(), mapper).ApplyStockAdjustment(adjustment.Id, actor.UserId!.Value);
        Assert.Equal("StockAdjustment.Reserved", result.Error.Code); Assert.Empty(db.InventoryLedgers);
        Assert.Equal(9800, (await db.FinishedGoodsTransferNotes.SingleAsync()).PhysicalQuantity);
    }

    [Fact]
    public async Task Invoiced_product_reports_include_only_actual_live_invoices_with_the_issued_number_and_date()
    {
        var f = await Seed([..All, PermissionKeys.CanVoidFinishedGoodsInvoice]);
        var reports = new ReportRepository(db, mapper, null!, Microsoft.Extensions.Logging.Abstractions.NullLogger<ReportRepository>.Instance);
        Assert.Empty((await reports.GetInvoicedProductsSummary(new())).Value);
        Assert.True((await Flow.VerifyPo(f.Proforma.Id, Po(f.Proforma, f.Currency, f.Attachment))).IsSuccess);
        var issued = await Orders.CreateInvoice(new() { Code = "INV-REPORT", ProformaInvoiceId = f.Proforma.Id, CustomerId = f.Allocation.ProductionOrder.CustomerId });
        Assert.True(issued.IsSuccess);
        var row = Assert.Single((await reports.GetInvoicedProductsSummary(new())).Value);
        Assert.Equal("INV-REPORT", row.InvoiceNo); Assert.Equal(12, row.UnitPrice);
        Assert.True((await Flow.VoidInvoice(issued.Value, new() { Evidence = "Finance cancellation approval FC-2" })).IsSuccess);
        Assert.Empty((await reports.GetInvoicedProductsSummary(new())).Value);
    }


    [Fact]
    public async Task Authority_decisions_update_an_open_recall_with_retained_evidence_and_their_own_permission()
    {
        var f = await Seed(PermissionKeys.CanCreateProductRecall, PermissionKeys.CanUpdateProductRecallDecision);
        Assert.True((await Flow.Recall(new() { Code = "RC-AUTH", BatchManufacturingRecordId = f.Note.BatchManufacturingRecordId, Reason = "Defect",
            RegulatoryClassification = "Pending authority classification", AuthorityReference = "Notification pending" })).IsSuccess);
        var recall = await db.FinishedGoodsRecalls.SingleAsync();
        Assert.True((await Flow.UpdateRecallDecision(recall.Id, new() { RegulatoryClassification = "Class II (authority assigned)", AuthorityReference = "FDA ACK-1", Evidence = "Signed authority notification and QA decision QA-1" })).IsSuccess);
        var detail = (await Flow.RecallDetail(recall.Id)).Value;
        Assert.Equal("FDA ACK-1", detail.AuthorityReference); Assert.Contains(detail.History, row => row.Event == "FgRecallDecision" && row.Evidence.Contains("Notification pending"));
        Assert.True(f.Note.IsOnHold); Assert.Equal(0, f.Note.AvailableQuantity);
    }

    private static LoadFinishedGoodsRequest Loading() => new() { VehicleRegistration = "GR-1", DriverName = "Driver", DriverPhone = "123", LoadingLocation = "Bay 1", InspectionReference = "Inspection 1", ConditionsConfirmed = true };

    [Fact]
    public async Task A_received_note_for_a_customer_fills_that_customers_open_order()
    {
        var f = await Seed(PermissionKeys.CanGeneratePackingList);
        var order = f.Allocation.ProductionOrder;
        f.Note.CustomerId = order.CustomerId; await db.SaveChangesAsync();
        var result = await Orders.GeneratePackingListsFromTransferNote(f.Note.Id, new());
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Description : null);
        var list = await db.AllocateProductionOrders.Include(item => item.Products).ThenInclude(line => line.FulfilledQuantities)
            .SingleAsync(item => item.Id == Assert.Single(result.Value));
        Assert.Equal(order.Id, list.ProductionOrderId);
        // 3,800 tablets left make 38 whole packs; the order still needs 100.
        Assert.Equal(38, list.Products.Single().FulfilledQuantities.Single().Quantity);
        Assert.Equal(9800, f.Note.AllocatedQuantity);
        // Short: the order keeps the 62 packs open for a later production; nothing was left over to release.
        Assert.Equal(62, order.Products.Single().RemainingQuantity);
        Assert.Null(f.Note.CustomerHoldReleasedAt);
    }

    [Fact]
    public async Task Packs_the_customer_did_not_order_become_general_stock_and_short_orders_stay_open()
    {
        var f = await Seed(PermissionKeys.CanGeneratePackingList);
        var order = f.Allocation.ProductionOrder;
        order.Products.Single().TotalOrderQuantity = 10;
        f.Note.CustomerId = order.CustomerId; await db.SaveChangesAsync();
        var result = await Orders.GeneratePackingListsFromTransferNote(f.Note.Id, new());
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Description : null);
        Assert.Equal(7000, f.Note.AllocatedQuantity);
        Assert.Equal(2800, f.Note.AvailableQuantity);
        // The 28 packs over are no longer held for the customer: any customer's order may use them.
        Assert.NotNull(f.Note.CustomerHoldReleasedAt);
        Assert.Null(f.Note.HeldForCustomerId);
        Assert.Equal(order.CustomerId, f.Note.CustomerId);
        Assert.Equal("FinishedGoodsTransferNote.NoCustomer", (await Orders.GeneratePackingListsFromTransferNote(f.Note.Id, new())).Error.Code);
    }

    [Fact]
    public async Task Generating_needs_a_customer_on_the_note_and_the_packing_list_key()
    {
        var f = await Seed(PermissionKeys.CanGeneratePackingList);
        Assert.Equal("FinishedGoodsTransferNote.NoCustomer", (await Orders.GeneratePackingListsFromTransferNote(f.Note.Id, new())).Error.Code);
        f.Note.CustomerId = f.Allocation.ProductionOrder.CustomerId;
        db.RoleClaims.RemoveRange(db.RoleClaims); await db.SaveChangesAsync();
        Assert.Equal(ErrorType.Forbidden, (await Orders.GeneratePackingListsFromTransferNote(f.Note.Id, new())).Error.Type);
        Assert.Equal(1, await db.AllocateProductionOrders.CountAsync());
    }

    [Fact]
    public async Task Goods_held_for_one_customer_cannot_go_on_another_customers_packing_list()
    {
        var f = await Seed(PermissionKeys.CanGeneratePackingList);
        var other = new Customer { Id = Guid.NewGuid(), Name = "Pharmacy", Email = "other@example.test" };
        db.Add(other); f.Note.CustomerId = other.Id; await db.SaveChangesAsync();
        var line = f.Allocation.ProductionOrder.Products.Single();
        var result = await Orders.CreateProductOrderAllocation(new() { ProductionOrderId = f.Allocation.ProductionOrderId,
            Products = [new() { ProductId = line.ProductId, ProductPackingId = line.ProductPackingId,
                FulfilledQuantities = [new() { FinishedGoodsTransferNoteId = f.Note.Id, Quantity = 10 }] }] });
        Assert.Equal("FinishedGoodsTransferNote.OtherCustomer", result.Error.Code);
    }

    [Fact]
    public void Generating_from_a_note_requires_the_packing_list_key()
    {
        var action = typeof(ProductionOrderController).GetMethod(nameof(ProductionOrderController.GeneratePackingListsFromTransferNote))!;
        Assert.Empty(action.GetCustomAttributes<AllowAnonymousAttribute>());
        Assert.Equal(PermissionKeys.CanGeneratePackingList, Assert.Single(action.GetCustomAttributes<AuthorizeAttribute>()).Policy);
        Assert.Single(PermissionUtils.GeneratePermissions(), permission => permission.Key == PermissionKeys.CanGeneratePackingList);
    }

    [Fact]
    public async Task Batch_plan_suggests_full_batches_and_a_half_batch_and_explains_missing_figures()
    {
        var f = await Seed();
        var packing = f.Note.ProductPacking; packing.ExpectedYield = 50000;
        var shipper = new UnitOfMeasure { Id = Guid.NewGuid(), Name = "Shipper", Symbol = "shipper" };
        var box = new UnitOfMeasure { Id = Guid.NewGuid(), Name = "Box", Symbol = "box" };
        db.AddRange(shipper, box);
        packing.PackingLists = [new() { UomId = shipper.Id, Quantity = 80, Order = 1 }, new() { UomId = box.Id, Quantity = 100, Order = 2 }];
        await db.SaveChangesAsync();
        var product = f.Allocation.ProductionOrder.Products.Single().ProductId;
        async Task<DOMAIN.Entities.ProductionSchedules.ScheduleBatchPlanLineDto> Plan(decimal packs) =>
            Assert.Single((await Schedules.PlanScheduleBatches(new() { Lines = [new() { ProductId = product, ProductPackingId = packing.Id, Packs = packs }] })).Value);
        // 1,200 packs of 100 tablets = 120,000 tablets, 2.4 batches of 50,000: 2 full and a half batch, about 1,250 packs.
        var line = await Plan(1200);
        Assert.Null(line.Problem); Assert.Equal(100, line.UnitsPerPack); Assert.Equal(2, line.FullBatches); Assert.True(line.HalfBatch); Assert.Equal(1250, line.ExpectedPacks);
        // 1,400 packs is 2.8 batches: more than half is left, so a third full batch, giving 1,500 packs.
        var more = await Plan(1400);
        Assert.Equal(3, more.FullBatches); Assert.False(more.HalfBatch); Assert.Equal(1500, more.ExpectedPacks);
        // Exactly 2 batches need no half batch; 200 packs need only a half batch.
        var exact = await Plan(1000);
        Assert.Equal(2, exact.FullBatches); Assert.False(exact.HalfBatch);
        var small = await Plan(200);
        Assert.Equal(0, small.FullBatches); Assert.True(small.HalfBatch); Assert.Equal(250, small.ExpectedPacks);
        packing.ExpectedYield = 0; await db.SaveChangesAsync();
        var missing = Assert.Single((await Schedules.PlanScheduleBatches(new() { Lines = [new() { ProductId = product, ProductPackingId = packing.Id, Packs = 1200 }] })).Value);
        Assert.Null(missing.FullBatches); Assert.Contains("expected yield", missing.Problem);
        var action = typeof(ProductionScheduleController).GetMethod(nameof(ProductionScheduleController.PlanScheduleBatches))!;
        Assert.Equal(PermissionKeys.CanCreateProductSchedule, Assert.Single(action.GetCustomAttributes<AuthorizeAttribute>()).Policy);
    }
}
