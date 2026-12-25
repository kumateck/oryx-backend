using System.Reflection;
using API.Controllers;
using APP.Services.Costing;
using APP.Tests.ApprovedVendorLists;
using APP.Utils;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.CommercialTransactions;
using DOMAIN.Entities.Costing;
using DOMAIN.Entities.Currencies;
using DOMAIN.Entities.Customers;
using DOMAIN.Entities.Invoices;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.Permissions;
using DOMAIN.Entities.ProductionOrders;
using DOMAIN.Entities.ProductionSchedules;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.Products.Production;
using DOMAIN.Entities.ProformaInvoices;
using DOMAIN.Entities.Reviews;
using DOMAIN.Entities.Roles;
using DOMAIN.Entities.Shipping;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace APP.Tests.Costing;

public class CreditNoteTests
{
    private static readonly DateTime Invoiced = new(2026, 3, 4, 9, 0, 0, DateTimeKind.Utc), InvoicedEarlier = new(2026, 1, 9, 9, 0, 0, DateTimeKind.Utc);
    private readonly AvlActor actor = new();
    private ApplicationDbContext db;
    private int claim;
    private readonly Guid dollar = Guid.NewGuid(), cedi = Guid.NewGuid(), customer = Guid.NewGuid(), other = Guid.NewGuid(), tablet = Guid.NewGuid(), style = Guid.NewGuid(),
        firstBatch = Guid.NewGuid(), secondBatch = Guid.NewGuid(), list = Guid.NewGuid(), oldList = Guid.NewGuid(), waybill = Guid.NewGuid(), proforma = Guid.NewGuid();

    public CreditNoteTests() => db = new(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, actor);

    private CreditNoteService Notes() => new(db);

    private async Task<Guid> Person(params string[] keys)
    {
        var id = Guid.NewGuid(); var role = Guid.NewGuid();
        db.Users.Add(new User { Id = id, UserName = id.ToString(), FirstName = "Cost", LastName = "Officer", Signature = "saved-signature" });
        db.Roles.Add(new Role { Id = role, Name = role.ToString() });
        db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = id, RoleId = role });
        foreach (var key in keys)
        {
            var number = ++claim;
            db.RoleClaims.Add(new IdentityRoleClaim<Guid> { Id = number, RoleId = role, ClaimType = AppConstants.Permission, ClaimValue = key });
            db.PermissionTypes.Add(new PermissionType { Id = Guid.NewGuid(), RoleClaimId = number, Key = key, Type = "View" });
        }
        await db.SaveChangesAsync();
        actor.Current = id;
        return id;
    }

    /// <summary>
    /// Batch A-1: 30 packs loaded on a waybill, 28 of them received, invoiced at $10 less 20%.
    /// Batch A-2: 50 packs dispatched on an older packing list, invoiced at $6.50 through a proforma.
    /// </summary>
    private async Task Sales(ShipmentWaybillStatus status = ShipmentWaybillStatus.Delivered, Guid? oldCurrency = null)
    {
        db.Currencies.AddRange(new Currency { Id = dollar, Name = "US Dollar", Symbol = "$" }, new Currency { Id = cedi, Name = "Ghanaian Cedi", Symbol = "GH₵" });
        db.Customers.AddRange(new Customer { Id = customer, Name = "Example Distributor", Address = "Old street", BillingAddress = "P O Box 1, Accra" }, new Customer { Id = other, Name = "Someone else" });
        db.Products.Add(new Product { Id = tablet, Name = "Example tablets", Code = "P-1" });
        db.Set<ProductPacking>().Add(new ProductPacking { Id = style, ProductId = tablet, Name = "100 x 10" });
        var scheduled = new ProductionScheduleProduct { Id = Guid.NewGuid(), ProductId = tablet };
        db.Add(scheduled);
        foreach (var (note, number) in new[] { (firstBatch, "A-1"), (secondBatch, "A-2") })
        {
            var record = new BatchManufacturingRecord { Id = Guid.NewGuid(), ProductionScheduleProductId = scheduled.Id, BatchNumber = number };
            db.AddRange(record, new FinishedGoodsTransferNote { Id = note, BatchManufacturingRecordId = record.Id, ProductPackingId = style, QuantityPerPack = 1, TransferNoteNumber = number });
        }
        var order = new ProductionOrder { Id = Guid.NewGuid(), Code = "PO-1", CustomerId = customer };
        AllocateProductionOrder Packing(Guid id, Guid note, decimal packs, DateTime? dispatched) => new()
        {
            Id = id, Code = id.ToString(), ProductionOrderId = order.Id, DispatchedAt = dispatched,
            Products = [new() { ProductId = tablet, ProductPackingId = style, FulfilledQuantities = [new() { FinishedGoodsTransferNoteId = note, Quantity = packs, YieldQuantity = packs, UnitsPerPack = 1 }] }],
        };
        var transaction = new CommercialTransaction
        {
            Id = Guid.NewGuid(), Code = "CT-1", CustomerId = customer, Status = CommercialTransactionStatus.Approved, InvoiceCode = "ENT/NT/0070326", InvoiceGeneratedAt = Invoiced,
            Lines = [new() { Id = Guid.NewGuid(), AllocateProductionOrderId = list, ProductId = tablet, ProductPackingId = style, Quantity = 30, UnitPrice = 10, DiscountPercent = 20, Amount = 240, CurrencyId = dollar }],
        };
        var loaded = new LoadingRecordLine { Id = Guid.NewGuid(), AllocateProductionOrderId = list, ProductId = tablet, ProductPackingId = style, FinishedGoodsTransferNoteId = firstBatch, PlannedPacks = 30, LoadedPacks = 30, UnitsPerPack = 1 };
        var loading = new LoadingRecord { Id = Guid.NewGuid(), Code = "LD-1", CommercialTransactionId = transaction.Id, CustomerId = customer, LoadingSupervisorId = Guid.NewGuid(), Lines = [loaded] };
        db.AddRange(order, Packing(list, firstBatch, 30, null), Packing(oldList, secondBatch, 50, InvoicedEarlier), transaction, loading,
            new ShipmentWaybill
            {
                Id = waybill, Code = "WB-1", LoadingRecordId = loading.Id, Status = status,
                Lines = [new() { Id = Guid.NewGuid(), LoadingRecordLineId = loaded.Id, LoadedPacks = 30, DeliveredPacks = status == ShipmentWaybillStatus.Delivered ? 28 : 0 }],
            },
            new ProformaInvoice
            {
                Id = proforma, Code = "PFI-1", AllocateProductionOrderId = oldList,
                Products = [new() { Id = Guid.NewGuid(), ProductId = tablet, ProductPackingId = style, Quantity = 50, UnitPrice = 6.5m, PriceCurrencyId = oldCurrency ?? dollar }],
            });
        db.Invoices.Add(new Invoice { Id = Guid.NewGuid(), Code = "INV-OLD", ProformaInvoiceId = proforma, CustomerId = customer, CreatedAt = InvoicedEarlier });
        await db.SaveChangesAsync();
        await db.Invoices.Where(item => item.Code == "INV-OLD").ForEachAsync(item => item.CreatedAt = InvoicedEarlier);
        await db.SaveChangesAsync();
    }

    private CreateCreditNoteLineRequest First(decimal packs, CreditNoteType type = CreditNoteType.SalesReturn) => new() { PackingListId = list, TransferNoteId = firstBatch, Quantity = packs, Type = type };
    private CreateCreditNoteLineRequest Second(decimal packs, CreditNoteType type = CreditNoteType.SalesReturn) => new() { PackingListId = oldList, TransferNoteId = secondBatch, Quantity = packs, Type = type };
    private CreateCreditNoteRequest Returned(params CreateCreditNoteLineRequest[] lines) => new() { CustomerId = customer, WaybillNumbers = " 501, 502 ", Lines = [.. lines] };

    [Fact]
    public async Task Sold_batches_carry_the_packs_received_and_the_price_of_their_own_invoice()
    {
        await Sales();
        var rows = (await Notes().SoldBatches(customer, 1, 20, null)).Data.ToList();
        Assert.Equal(["A-1", "A-2"], rows.Select(row => row.BatchNumber));
        Assert.Equal((28m, 8m, "ENT/NT/0070326", (DateTime?)Invoiced, "$"), (rows[0].SoldPacks, rows[0].UnitPrice, rows[0].InvoiceNumber, rows[0].InvoicedAt, rows[0].Currency));
        Assert.Equal((50m, 6.5m, "INV-OLD", (DateTime?)InvoicedEarlier), (rows[1].SoldPacks, rows[1].UnitPrice, rows[1].InvoiceNumber, rows[1].InvoicedAt));
        Assert.Equal("A-2", Assert.Single((await Notes().SoldBatches(customer, 1, 20, "a-2")).Data).BatchNumber);
        Assert.Empty((await Notes().SoldBatches(other, 1, 20, null)).Data);
    }

    [Theory]
    [InlineData(ShipmentWaybillStatus.ReadyForDispatch, 0)]
    [InlineData(ShipmentWaybillStatus.Dispatched, 30)]
    public async Task Goods_not_sent_cannot_be_returned_and_goods_on_the_way_count_as_loaded(ShipmentWaybillStatus status, decimal packs)
    {
        await Sales(status);
        Assert.Equal(packs, (await Notes().SoldBatches(customer, 1, 20, "A-1")).Data.Sum(row => row.SoldPacks));
    }

    [Fact]
    public async Task Sales_returns_credit_the_invoice_price_and_rework_credits_nothing()
    {
        await Sales();
        var user = await Person(PermissionKeys.CanCreateCreditNote);
        var made = await Notes().Create(Returned(First(10), First(3, CreditNoteType.Rework), Second(4)), user);
        Assert.True(made.IsSuccess, made.IsFailure ? made.Error.Description : "");
        db.ChangeTracker.Clear();
        var note = (await Notes().Get(made.Value)).Value;
        Assert.Equal((null, "501, 502", "P O Box 1, Accra", 17m, 106m, "$"), (note.Number, note.WaybillNumbers, note.CustomerAddress, note.TotalQuantity, note.TotalAmount, note.Currency));
        Assert.Equal([(8m, 80m), (0m, 0m), (6.5m, 26m)], note.Lines.Select(line => (line.UnitPrice, line.Amount)));
        Assert.Equal(DocumentSignerRole.Prepared, Assert.Single(note.Signers).Role);
        // 10 of the 28 are now taken; goods for re-work are sent back, so they are not.
        Assert.Equal(10m, (await Notes().SoldBatches(customer, 1, 20, "A-1")).Data.Single().CreditedPacks);
        Assert.Equal("CreditNote.Quantity", (await Notes().Create(Returned(First(19)), user)).Error.Code);
        Assert.True((await Notes().Create(Returned(First(18)), user)).IsSuccess);
    }

    [Fact]
    public async Task What_is_entered_is_checked()
    {
        await Sales(oldCurrency: cedi);
        var user = await Person(PermissionKeys.CanCreateCreditNote);
        async Task<string> Refused(CreateCreditNoteRequest request) => (await Notes().Create(request, user)).Error.Code;
        var noWaybill = Returned(First(1)); noWaybill.WaybillNumbers = " ";
        Assert.Equal("CreditNote.Waybill", await Refused(noWaybill));
        Assert.Equal("CreditNote.Lines", await Refused(Returned()));
        Assert.Equal("CreditNote.Quantity", await Refused(Returned(First(0))));
        Assert.Equal("CreditNote.Quantity", await Refused(Returned(First(1.5m))));
        Assert.Equal("CreditNote.Quantity", await Refused(Returned(First(20), First(9, CreditNoteType.Rework))));
        Assert.Equal("CreditNote.Repeated", await Refused(Returned(First(1), First(1))));
        Assert.Equal("CreditNote.Currency", await Refused(Returned(First(1), Second(1))));
        var stranger = Returned(First(1)); stranger.CustomerId = other;
        Assert.Equal("CreditNote.Batch", await Refused(stranger));
        // The invoice was voided, so there is no price to credit; the goods can still come back for re-work.
        (await db.Invoices.SingleAsync()).Voided = true; await db.SaveChangesAsync();
        Assert.Equal("CreditNote.Price", await Refused(Returned(Second(1))));
        Assert.True((await Notes().Create(Returned(Second(1, CreditNoteType.Rework)), user)).IsSuccess);
    }

    [Fact]
    public async Task Approval_signs_and_numbers_the_note_and_a_rejected_one_uses_no_number()
    {
        await Sales();
        var maker = await Person(PermissionKeys.CanCreateCreditNote, PermissionKeys.CanApproveCreditNote, PermissionKeys.CanCancelCreditNote);
        var first = (await Notes().Create(Returned(First(10)), maker)).Value;
        var second = (await Notes().Create(Returned(Second(50)), maker)).Value;
        Assert.True((await Notes().Approve(first, new() { Version = 0 }, maker)).IsFailure);
        var manager = await Person(PermissionKeys.CanApproveCreditNote, PermissionKeys.CanRejectCreditNote);
        // Last year's count does not carry over.
        db.CreditNotes.Add(new CreditNote { Id = Guid.NewGuid(), CustomerId = customer, Serial = 40, SerialYear = DateTime.UtcNow.Year - 1, Status = CreditNoteStatus.Approved });
        await db.SaveChangesAsync();
        Assert.Equal("CreditNote.Reason", (await Notes().Reject(second, new() { Version = 0 }, manager)).Error.Code);
        Assert.True((await Notes().Reject(second, new() { Version = 0, Comments = "Wrong batch" }, manager)).IsSuccess);
        Assert.Null((await Notes().Get(second)).Value.Number);
        Assert.Equal("FinishedGoods.Changed", (await Notes().Approve(first, new() { Version = 9 }, manager)).Error.Code);
        var approved = await Notes().Approve(first, new() { Version = 0 }, manager);
        Assert.True(approved.IsSuccess, approved.IsFailure ? approved.Error.Description : "");
        var note = (await Notes().Get(first)).Value;
        Assert.Equal($"001/{DateTime.UtcNow:MM}/{DateTime.UtcNow:yy}", note.Number);
        Assert.Equal(("Cost Officer", "saved-signature"), note.Signers.Where(row => row.Role == DocumentSignerRole.Approved).Select(row => (row.Name, row.Signature)).Single());
        Assert.Equal("CreditNote.Approval", (await Notes().Reject(first, new() { Version = 1, Comments = "Late" }, manager)).Error.Code);

        // The rejected note gave its 50 packs back, and the next approval is 002.
        actor.Current = maker;
        var third = (await Notes().Create(Returned(Second(50)), maker)).Value;
        actor.Current = manager;
        Assert.True((await Notes().Approve(third, new() { Version = 0 }, manager)).IsSuccess);
        Assert.StartsWith("002/", (await Notes().Get(third)).Value.Number);
        Assert.Equal("CreditNote.Reason", (await Notes().Cancel(third, new() { Version = 1 }, maker)).Error.Code);
        Assert.True((await Notes().Cancel(third, new() { Version = 1, Reason = "Wrong customer" }, maker)).IsSuccess);
        Assert.StartsWith("002/", (await Notes().Get(third)).Value.Number);
        Assert.Equal(0m, (await Notes().SoldBatches(customer, 1, 20, "A-2")).Data.Single().CreditedPacks);
        Assert.Equal("CreditNote.Cancel", (await Notes().Cancel(third, new() { Version = 2, Reason = "Again" }, maker)).Error.Code);
    }

    [Fact]
    public async Task Nothing_changes_without_the_exact_key()
    {
        await Sales();
        var maker = await Person(PermissionKeys.CanCreateCreditNote);
        var id = (await Notes().Create(Returned(First(1)), maker)).Value;
        var viewer = await Person(PermissionKeys.CanViewCreditNotes, PermissionKeys.CanManageCosting, PermissionKeys.CanApproveCommercialTransaction);
        Assert.Equal("FinishedGoods.Permission", (await Notes().Create(Returned(First(1)), viewer)).Error.Code);
        Assert.Equal("FinishedGoods.Permission", (await Notes().Approve(id, new(), viewer)).Error.Code);
        Assert.Equal("FinishedGoods.Permission", (await Notes().Reject(id, new() { Comments = "No" }, viewer)).Error.Code);
        Assert.Equal("FinishedGoods.Permission", (await Notes().Cancel(id, new() { Reason = "No" }, viewer)).Error.Code);
    }

    [CostingPostgresFact]
    public async Task The_whole_run_works_on_postgres()
    {
        var name = "oryx_credit_" + Guid.NewGuid().ToString("N");
        await using var admin = new NpgsqlConnection(Environment.GetEnvironmentVariable("ORYX_COSTING_TEST_CONNECTION"));
        await admin.OpenAsync();
        await new NpgsqlCommand($"CREATE DATABASE {name}", admin).ExecuteNonQueryAsync();
        try
        {
            var connection = new NpgsqlConnectionStringBuilder(admin.ConnectionString) { Database = name, Pooling = false }.ConnectionString;
            db = new(new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(connection).Options, actor);
            await db.Database.EnsureCreatedAsync();
            await db.Database.OpenConnectionAsync();
            // Only the records this feature reads are seeded, so their unrelated parents are not enforced.
            await db.Database.ExecuteSqlRawAsync("SET session_replication_role = replica");
            await Sales();
            var maker = await Person(PermissionKeys.CanCreateCreditNote, PermissionKeys.CanCancelCreditNote);
            db.ChangeTracker.Clear();
            Assert.Equal([28m, 50m], (await Notes().SoldBatches(customer, 1, 20, null)).Data.Select(row => row.SoldPacks));
            var made = await Notes().Create(Returned(First(10), Second(4)), maker);
            Assert.True(made.IsSuccess, made.IsFailure ? made.Error.Description : "");
            var next = (await Notes().Create(Returned(First(2)), maker)).Value;
            var manager = await Person(PermissionKeys.CanApproveCreditNote);
            db.ChangeTracker.Clear();
            var approved = await Notes().Approve(made.Value, new() { Version = 0 }, manager);
            Assert.True(approved.IsSuccess, approved.IsFailure ? approved.Error.Description : "");
            Assert.True((await Notes().Approve(next, new() { Version = 0 }, manager)).IsSuccess);
            db.ChangeTracker.Clear();
            Assert.StartsWith("001/", (await Notes().Get(made.Value)).Value.Number);
            Assert.StartsWith("002/", Assert.Single((await Notes().List(CreditNoteStatus.Approved, customer, 1, 20, "002/")).Data).Number);
            Assert.Equal(2, (await Notes().List(null, null, 1, 20, "a-1")).TotalRecordCount);
            Assert.True((await Notes().Cancel(next, new() { Version = 1, Reason = "Wrong" }, maker)).IsSuccess);

            // Each commercial transaction key brings only its credit note key. Running the grant twice adds nothing.
            var viewer = await Person(PermissionKeys.CanViewCommercialTransactions);
            var grant = string.Concat(new INFRASTRUCTURE.Migrations.GrantCreditNoteKeys().UpOperations
                .OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.SqlOperation>().Select(operation => operation.Sql));
            await db.Database.ExecuteSqlRawAsync("SELECT setval(pg_get_serial_sequence('roleclaims', 'Id'), 1000)");
            await db.Database.ExecuteSqlRawAsync(grant);
            await db.Database.ExecuteSqlRawAsync(grant);
            Assert.Equal(new[] { PermissionKeys.CanViewCommercialTransactions, PermissionKeys.CanViewCreditNotes }.Order(),
                (await APP.Services.Authorization.CurrentPermissionSet.Load(db, viewer)).Order());
            Assert.Equal(1, await db.RoleClaims.CountAsync(item => item.ClaimValue == PermissionKeys.CanViewCreditNotes));
        }
        finally
        {
            await db.DisposeAsync();
            await new NpgsqlCommand($"DROP DATABASE IF EXISTS {name} WITH (FORCE)", admin).ExecuteNonQueryAsync();
        }
    }

    [Theory]
    [InlineData(nameof(CreditNoteController.GetCreditNotes), PermissionKeys.CanViewCreditNotes)]
    [InlineData(nameof(CreditNoteController.GetCreditNote), PermissionKeys.CanViewCreditNotes)]
    [InlineData(nameof(CreditNoteController.GetSoldBatches), PermissionKeys.CanCreateCreditNote)]
    [InlineData(nameof(CreditNoteController.CreateCreditNote), PermissionKeys.CanCreateCreditNote)]
    [InlineData(nameof(CreditNoteController.ApproveCreditNote), PermissionKeys.CanApproveCreditNote)]
    [InlineData(nameof(CreditNoteController.RejectCreditNote), PermissionKeys.CanRejectCreditNote)]
    [InlineData(nameof(CreditNoteController.CancelCreditNote), PermissionKeys.CanCancelCreditNote)]
    public void Every_endpoint_names_its_key(string action, string key)
    {
        var method = typeof(CreditNoteController).GetMethod(action)!;
        Assert.Equal(key, method.GetCustomAttribute<AuthorizeAttribute>()!.Policy);
        Assert.Null(method.GetCustomAttribute<AllowAnonymousAttribute>());
    }
}
