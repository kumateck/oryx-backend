using APP.Mapper;
using APP.Repository;
using APP.Services.Costing;
using APP.Services.FinanceLedger;
using APP.Services.FinishedGoods;
using APP.Tests.ApprovedVendorLists;
using APP.Tests.Repository;
using APP.Utils;
using AutoMapper;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Charges;
using DOMAIN.Entities.Checklists;
using DOMAIN.Entities.Costing;
using DOMAIN.Entities.Currencies;
using DOMAIN.Entities.Customers;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.Grns;
using DOMAIN.Entities.InventoryLedgers;
using DOMAIN.Entities.Invoices;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.Payments;
using DOMAIN.Entities.Procurement.Manufacturers;
using DOMAIN.Entities.Procurement.Suppliers;
using DOMAIN.Entities.ProductionOrders;
using DOMAIN.Entities.ProductionSchedules;
using DOMAIN.Entities.ProductionSchedules.Packing;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.Products.Production;
using DOMAIN.Entities.ProformaInvoices;
using DOMAIN.Entities.PurchaseOrders;
using DOMAIN.Entities.Shipments;
using DOMAIN.Entities.Warehouses;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SHARED;
using Xunit;

namespace APP.Tests.FinanceLedger;

/// <summary>
/// An invented factory doing the daily work of the sample story with the ordinary services: nothing here knows about finance.
/// What the services answer and what they leave behind is written down, so two runs can be compared.
/// </summary>
internal sealed class FinanceDailyFactory(DbContextOptions<ApplicationDbContext> options, FinanceLedgerFixture books)
{
    public readonly Guid Invoice = Guid.NewGuid(), Good900 = Guid.NewGuid(), Bad100 = Guid.NewGuid(), Run = Guid.NewGuid(), Note = Guid.NewGuid(), List = Guid.NewGuid(), Sheet = Guid.NewGuid(), Sale = Guid.NewGuid(), Customer = Guid.NewGuid();
    private readonly Guid charge = Guid.NewGuid(), kg = Guid.NewGuid(), tablet = Guid.NewGuid(), purchase = Guid.NewGuid(), material = Guid.NewGuid(), supplier = Guid.NewGuid(), maker = Guid.NewGuid();
    public Guid Operator, LandedCost;
    public Guid Material => material;
    /// <summary>What each step answered.</summary>
    public readonly List<string> Answers = [];

    public ApplicationDbContext Open() => new(options, new AvlActor { Current = Operator == Guid.Empty ? null : Operator });

    private void Good(string step, Result result) { Assert.True(result.IsSuccess, result.IsFailure ? $"{step}: {result.Errors[0].Description}" : null); Answers.Add(step); }

    /// <summary>A change a screen makes through the ordinary save. How many rows it saved is part of the answer.</summary>
    public async Task<int> Save(string step, Func<ApplicationDbContext, Task> change)
    {
        await using var db = Open();
        await change(db);
        var rows = await db.SaveChangesAsync();
        Answers.Add($"{step}: {rows}");
        return rows;
    }

    private static readonly Type[] Own =
    [
        typeof(ExchangeRate), typeof(UnitOfMeasure), typeof(Material), typeof(Supplier), typeof(Manufacturer), typeof(Charge), typeof(DistributedRequisitionMaterial), typeof(Checklist), typeof(MaterialBatch), typeof(MaterialBatchEvent), typeof(Grn),
        typeof(PurchaseOrder), typeof(ShipmentInvoice), typeof(ShipmentInvoiceItem), typeof(ShipmentDocument), typeof(BillingSheet), typeof(BillingSheetCharge), typeof(LandedCostTopUpBatch), typeof(LandedCostTopUp), typeof(LandedCostCharge), typeof(LandedCostLine), typeof(LandedCost),
        typeof(Department), typeof(Product), typeof(ProductPacking), typeof(ProductionScheduleProduct), typeof(BatchManufacturingRecord), typeof(Warehouse), typeof(Customer), typeof(ProductionOrder), typeof(ProductionOrderProducts), typeof(ProformaInvoice), typeof(ProformaInvoiceProduct),
        typeof(FinishedGoodsTransferNote), typeof(InventoryLedger), typeof(AllocateProductionOrder), typeof(Invoice), typeof(InvoiceAmount), typeof(DOMAIN.Entities.FinishedGoods.FinishedGoodsException), typeof(Payment), typeof(CreditNote),
    ];

    public async Task Seed()
    {
        await using var db = Open();
        // Only the records these steps read are made, so their unrelated parents are not asked for.
        if (db.Database.IsRelational())
        {
            await db.Database.OpenConnectionAsync(); await db.Database.ExecuteSqlRawAsync("SET session_replication_role = replica");
            // The tests share one database, so the factory of the test before goes first.
            foreach (var type in Own)
#pragma warning disable EF1002
                await db.Database.ExecuteSqlRawAsync($"""DELETE FROM "{db.Model.FindEntityType(type)!.GetTableName()}" """);
#pragma warning restore EF1002
        }
        // Costs are kept in the one US dollar, so the dollars of earlier tests get another name.
        foreach (var old in await db.Currencies.Where(item => item.Id != books.Cedi && item.Id != books.Dollar).ToListAsync()) (old.Name, old.Symbol, old.IsBaseCurrency) = ("Old money", "-", false);
        (await db.Currencies.SingleAsync(item => item.Id == books.Cedi)).IsBaseCurrency = true;
        db.ExchangeRates.Add(new ExchangeRate { Id = Guid.NewGuid(), CurrencyId = books.Dollar, RateToBase = 12, EffectiveDate = DateTime.UtcNow.Date.AddDays(-60) });
        db.AddRange(new UnitOfMeasure { Id = kg, Name = "Kilogram", Symbol = "kg" }, new UnitOfMeasure { Id = tablet, Name = "Tablet", Symbol = "tablet" }, new Material { Id = material, Name = "Active ingredient", Code = "RM-1", Kind = MaterialKind.Raw },
            new Supplier { Id = supplier, Name = "Example Chemicals Ltd" }, new Manufacturer { Id = maker, Name = "Example Maker" }, new Charge { Id = charge, Name = "Clearing" }, new PurchaseOrder { Id = purchase, Code = "PO-1", SupplierId = supplier });
        foreach (var (id, number, quantity) in new[] { (Good900, "RM-A", 900m), (Bad100, "RM-B", 100m) })
        {
            var distributed = new DistributedRequisitionMaterial { Id = Guid.NewGuid(), MaterialId = material, UoMId = kg, Quantity = quantity, Status = DistributedRequisitionMaterialStatus.Checked };
            var checklist = new Checklist { Id = Guid.NewGuid(), MaterialId = material, DistributedRequisitionMaterialId = distributed.Id, ShipmentInvoiceId = Invoice, SupplierId = supplier, ManufacturerId = maker };
            db.AddRange(distributed, checklist, new MaterialBatch { Id = id, MaterialId = material, ChecklistId = checklist.Id, UoMId = kg, BatchNumber = number, TotalQuantity = quantity, Status = BatchStatus.Received, DateReceived = DateTime.UtcNow });
        }
        db.Add(new ShipmentDocument { Id = Guid.NewGuid(), ShipmentInvoiceId = Invoice, Type = DocType.Shipment, ClearedAt = DateTime.UtcNow.AddDays(-1) });
        db.Add(new BillingSheet { Id = Sheet, Code = "BS-1", InvoiceId = Invoice, Approved = true, Charges = [new() { Id = Guid.NewGuid(), ChargeId = charge, CurrencyId = books.Cedi, Amount = 10_800 }] });

        var department = new Department { Id = Guid.NewGuid(), Name = "Production", Type = DepartmentType.Production, Division = (Division)1 };
        var product = new Product { Id = Guid.NewGuid(), Name = "Example tablets", Code = "P-1", DepartmentId = department.Id, Division = department.Division, BaseUomId = tablet };
        var packing = new ProductPacking { Id = Guid.NewGuid(), ProductId = product.Id, Name = "10 tablets", PackPerShipper = 80, BasePackingUomId = tablet };
        var record = new BatchManufacturingRecord { Id = Guid.NewGuid(), ProductionScheduleProductId = Run, BatchNumber = "TB-1", Status = BatchManufacturingStatus.Approved, ExpiryDate = DateTime.UtcNow.AddYears(1) };
        var source = new Warehouse { Id = Guid.NewGuid(), Name = "Production", DepartmentId = department.Id, Type = WarehouseType.Production, Division = department.Division };
        var store = new Warehouse { Id = Guid.NewGuid(), Name = "FG", Type = WarehouseType.FinishedGoodsStorage, Division = department.Division };
        var order = new ProductionOrder { Id = Guid.NewGuid(), Approved = true, CustomerId = Customer, Products = [new() { ProductId = product.Id, ProductPackingId = packing.Id, TotalOrderQuantity = 6_000 }] };
        var proforma = new ProformaInvoice { Id = Guid.NewGuid(), Code = "PF-1", AllocateProductionOrderId = List, Approved = true, Status = ProformaInvoiceStatus.Invoice,
            Products = [new() { Id = Guid.NewGuid(), ProductId = product.Id, ProductPackingId = packing.Id, Quantity = 6_000, UnitPrice = 1.5m, PriceCurrencyId = books.Dollar }] };
        db.AddRange(department, product, packing, new ProductionScheduleProduct { Id = Run, ProductId = product.Id }, record, source, store, new Customer { Id = Customer, Name = "Example Pharmacy Group" }, order, proforma,
            new FinishedGoodsTransferNote { Id = Note, BatchManufacturingRecordId = record.Id, TransferNoteNumber = "FGTN-1", TotalQuantity = 90_000, QuantityPerPack = 10, ProductPackingId = packing.Id, UoMId = tablet, Approved = true, IsFulfilled = true,
                FromWarehouseId = source.Id, ToWarehouseId = store.Id, PackingStyleSnapshot = packing.Name },
            new AllocateProductionOrder { Id = List, Code = "PL-1", ProductionOrderId = order.Id, Approved = true, DispatchedAt = DateTime.UtcNow,
                Products = [new() { ProductId = product.Id, ProductPackingId = packing.Id, FulfilledQuantities = [new() { FinishedGoodsTransferNoteId = Note, Quantity = 6_000, UnitsPerPack = 10, YieldQuantity = 60_000 }] }] },
            new Invoice { Id = Sale, Code = "INV-1", ProformaInvoiceId = proforma.Id, CustomerId = Customer, Amounts = [new() { Id = Guid.NewGuid(), CurrencyId = books.Dollar, Amount = 9_000 }] });
        await db.SaveChangesAsync();
        if (db.Database.IsRelational()) await db.Database.ExecuteSqlRawAsync("SET session_replication_role = DEFAULT");
        Operator = await books.Person(PermissionKeys.CanPostLandedCost, PermissionKeys.CanPostLandedCostTopUp, PermissionKeys.CanCancelLandedCost, PermissionKeys.CanApproveFgtn, PermissionKeys.CanDeliverFinishedGoods, PermissionKeys.CanLogFinishedGoodsException,
            PermissionKeys.CanDestroyExceptionGoods);
    }

    public async Task<Guid> Receive(params Guid[] batches)
    {
        await using var db = Open();
        var services = new ServiceCollection();
        services.AddLogging(); services.AddSingleton(db); services.AddAutoMapper(_ => { }, typeof(OryxMapper));
        await using var provider = services.BuildServiceProvider();
        var made = await new WarehouseRepository(db, provider.GetRequiredService<IMapper>(), null!, NullLogger<WarehouseRepository>.Instance).CreateGrn(new() { GrnNumber = "GRN-1", MaterialBatchIds = [.. batches] }, [.. batches]);
        Good("receive", made);
        return made.Value;
    }

    public Task Bill() => Save("supplier invoice", db =>
    {
        db.ShipmentInvoices.Add(new ShipmentInvoice { Id = Invoice, Code = "SUP-1", SupplierId = supplier, CurrencyId = books.Dollar, TotalCost = 10_000,
            Items = [new() { Id = Guid.NewGuid(), MaterialId = material, UoMId = kg, ManufacturerId = maker, PurchaseOrderId = purchase, ReceivedQuantity = 1_000, Price = 10, PriceUoM = "kg", CurrencyId = books.Dollar }] });
        return Task.CompletedTask;
    });

    public Task Decide(Guid batch, BatchStatus status) => Save($"quality {status}", async db => (await db.MaterialBatches.SingleAsync(item => item.Id == batch)).Status = status);

    public async Task Cost()
    {
        await using var db = Open();
        var made = await new LandedCostService(db).Post(new() { ShipmentInvoiceId = Invoice, Mode = ConsignmentMode.Air }, Operator);
        Good("landed cost", made); LandedCost = made.Value;
    }

    public async Task CancelCost()
    {
        await using var db = Open();
        Good("cancel cost", await new LandedCostService(db).Cancel(LandedCost, new() { Version = 1, Reason = "Wrong charge" }, Operator));
    }

    public async Task TopUp()
    {
        await Save("late charge", db => { db.BillingSheetCharges.Add(new() { Id = Guid.NewGuid(), BillingSheetId = Sheet, ChargeId = charge, CurrencyId = books.Dollar, Amount = 180, IsTopUp = true }); return Task.CompletedTask; });
        await using var db = Open();
        Good("top-up", await new LandedCostService(db).PostTopUp(LandedCost, new() { Version = 1 }, Operator));
    }

    public Task Use(decimal quantity) => Save("use material", async db =>
    {
        (await db.MaterialBatches.SingleAsync(item => item.Id == Good900)).ConsumedQuantity += quantity;
        db.MaterialBatchEvents.Add(new() { Id = Guid.NewGuid(), BatchId = Good900, ProductionScheduleProductId = Run, Quantity = quantity, UserId = Operator, Type = EventType.Consumed, ConsumedAt = DateTime.UtcNow });
    });

    public async Task ReceiveGoods()
    {
        await using (var db = Open()) Good("finished goods", await new ProductionScheduleRepository(db, null!, null!, null!, null!, FinishedGoodsYieldTests.NoApprovals.Create(), new NoOpProductionActivityStepEventPublisher()).ApproveTransferNote(Note, new() { QuantityReceived = 90_000 }));
        // The packing list reserves its packs, and they leave.
        await Save("dispatch", async db => { var note = await db.FinishedGoodsTransferNotes.SingleAsync(item => item.Id == Note); (note.AllocatedQuantity, note.DispatchedQuantity) = (60_000, 60_000); });
    }

    public async Task Destroy(decimal packs)
    {
        Result<Guid> logged;
        await using (var db = Open()) logged = await new FinishedGoodsExceptions(db).Log(new() { Type = DOMAIN.Entities.FinishedGoods.FinishedGoodsExceptionType.Destruction, FinishedGoodsTransferNoteId = Note, Packs = packs, Reason = "Broken seals" });
        Good("set aside", logged);
        await using (var db = Open()) Good("destroy", await new FinishedGoodsExceptions(db).Destroy(logged.Value, new() { Packs = packs, Evidence = "Certificate 1" }));
    }

    public async Task Deliver(decimal accepted = 60_000, decimal damaged = 0)
    {
        await using var db = Open();
        Good("deliver", await new FinishedGoodsWorkflow(db).Deliver(List, new() { ReceiverName = "Receiver", EvidenceReference = "POD-1", ConditionNotes = "Good", Lines = [new() { FinishedGoodsTransferNoteId = Note, AcceptedYield = accepted, DamagedYield = damaged }] }));
    }

    public async Task<Guid> Pay(PayableType type, Guid document, decimal amount, Guid currency, string reference)
    {
        await using var db = Open();
        var made = await new PaymentRepository(db, null!).RecordPayment(new() { Amount = amount, CurrencyId = currency, PaymentDate = DateTime.UtcNow.Date, Method = PaymentMethod.BankTransfer, Reference = reference, PayableType = type, PayableId = document }, Operator);
        Good($"pay {reference}", made);
        return made.Value;
    }

    /// <summary>All that daily work left behind, without its random numbers and times. Finance on or off must give the same.</summary>
    public async Task<List<string>> LeftBehind()
    {
        await using var db = Open();
        FormattableString[] rows =
        [
            .. (await db.MaterialBatches.IgnoreAutoIncludes().OrderBy(item => item.BatchNumber).ToListAsync()).Select(item => (FormattableString)$"batch {item.BatchNumber} {item.Status} {item.TotalQuantity:0.####} {item.ConsumedQuantity:0.####} {item.GrnId != null}"),
            .. (await db.LandedCosts.Include(item => item.Lines).Include(item => item.Charges).OrderBy(item => item.CreatedAt).ToListAsync()).Select(item => (FormattableString)
                $"cost {item.FobUsd:0.######} {item.OtherChargesUsd:0.######} {item.BillingUsd:0.######} {item.DollarRate:0.######} v{item.Version} {string.Join(",", item.Lines.Select(line => FormattableString.Invariant($"{line.UnitCostUsd:0.######}")))} {string.Join(",", item.Charges.Select(line => line.AmountUsd).Order().Select(line => FormattableString.Invariant($"{line:0.######}")))}"),
            .. (await db.LandedCostTopUps.Include(item => item.Batches).ToListAsync()).Select(item => (FormattableString)$"top-up {item.AmountUsd:0.######} {string.Join(",", item.Batches.OrderBy(batch => batch.BatchNumber).Select(batch => FormattableString.Invariant($"{batch.BatchNumber}:{batch.OnHandUsd:0.######}:{batch.UsedUsd:0.######}")))}"),
            .. (await db.FinishedGoodsTransferNotes.IgnoreAutoIncludes().ToListAsync()).Select(item => (FormattableString)$"note {item.QuantityReceived:0.####} {item.AdjustmentQuantity:0.####} {item.AllocatedQuantity:0.####} {item.QuarantinedReturnQuantity:0.####} {item.IsApproved}"),
            .. (await db.InventoryLedgers.IgnoreAutoIncludes().OrderBy(item => item.TransactionType).ThenBy(item => item.ChangeAmount).ToListAsync()).Select(item => (FormattableString)$"move {item.TransactionType} {item.ChangeAmount:0.####}"),
            .. (await db.AllocateProductionOrders.IgnoreAutoIncludes().ToListAsync()).Select(item => (FormattableString)$"list {item.Status} {item.DeliveredAt != null} {string.Join(",", item.DeliveryLines.Select(line => FormattableString.Invariant($"{line.AcceptedYield:0.####}/{line.DamagedYield:0.####}")))}"),
            .. (await db.FinishedGoodsExceptions.IgnoreAutoIncludes().ToListAsync()).Select(item => (FormattableString)$"exception {item.Packs:0.####} {item.DestroyedPacks:0.####}"),
            .. (await db.Payments.IgnoreAutoIncludes().OrderBy(item => item.Reference).ToListAsync()).Select(item => (FormattableString)$"payment {item.Reference} {item.Amount:0.####} {item.Status} {item.Approved}"),
        ];
        return [.. Answers, .. rows.Select(FormattableString.Invariant)];
    }
}
