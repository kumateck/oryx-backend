using APP.Repository;
using APP.Services.CommercialTransactions;
using APP.Utils;
using AutoMapper;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.CommercialTransactions;
using DOMAIN.Entities.Costing;
using DOMAIN.Entities.Currencies;
using DOMAIN.Entities.Customers;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.Permissions;
using DOMAIN.Entities.ProductionOrders;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.Products.Production;
using DOMAIN.Entities.ProformaInvoices;
using DOMAIN.Entities.Roles;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SHARED.Services.Identity;
using Xunit;

namespace APP.Tests.CommercialTransactions;

/// <summary>Costing's Pending Packing Lists and Commercial Transactions (Doc D10, D11).</summary>
public class CommercialTransactionTests
{
    private static readonly Guid ActorId = Guid.Parse("00000000-0000-0000-0000-000000000456");

    [Fact]
    public async Task Pending_lists_are_approved_open_lists_without_a_proforma_or_transaction_and_show_batches_and_prices()
    {
        await using var context = Context(); var data = Seed(context);
        Allocation(context, data, "PL-OPEN-UNAPPROVED", approved: false);
        Allocation(context, data, "PL-CANCELLED").CancelledAt = DateTime.UtcNow;
        Allocation(context, data, "PL-REVISE").RevisionRequiredAt = DateTime.UtcNow;
        var withProforma = Allocation(context, data, "PL-PROFORMA");
        context.ProformaInvoices.Add(new ProformaInvoice { Id = Guid.NewGuid(), Code = "PI-1", AllocateProductionOrderId = withProforma.Id });
        await context.SaveChangesAsync();

        var page = await Service(context).PendingPackingLists(data.Tobinco, null, 1, 20, null);
        var rows = page.Data.ToList();
        Assert.Equal(["PL-BETA", "PL-SYRUP"], rows.Select(row => row.Reference).OrderBy(code => code));
        var beta = rows.Single(row => row.Reference == "PL-BETA");
        Assert.Equal(["Beta"], beta.Departments); Assert.Equal(30, beta.TotalPacks);
        var line = Assert.Single(beta.Lines);
        Assert.Equal(["B-001", "B-002"], line.Batches.Select(batch => batch.BatchNumber));
        Assert.Equal(CommercialPriceSource.Agreement, line.PriceSource); Assert.Equal(12m, line.UnitPrice); Assert.Equal(360m, line.Amount);
        var syrup = Assert.Single(rows.Single(row => row.Reference == "PL-SYRUP").Lines);
        Assert.Equal(CommercialPriceSource.PriceList, syrup.PriceSource); Assert.Equal(5m, syrup.UnitPrice); Assert.Equal("FIN/PL/001 rev. 1", syrup.PriceSourceReference);

        var customers = await Service(context).PendingCustomers();
        Assert.Equal(2, Assert.Single(customers).PackingLists);
    }

    [Fact]
    public async Task Consolidation_prices_and_keeps_both_divisions_lists_and_takes_them_off_the_pending_list()
    {
        await using var context = Context(); var data = Seed(context);
        var service = Service(context);
        var preview = await service.Preview([data.BetaList, data.SyrupList]);
        Assert.True(preview.Value.CanConsolidate); Assert.Equal(48, preview.Value.TotalPacks);
        Assert.Equal(2, preview.Value.Totals.Count);

        var created = await service.Create(new CreateCommercialTransactionRequest { PackingListIds = [data.BetaList, data.SyrupList], Notes = " Annual tender " });
        Assert.True(created.IsSuccess, created.IsFailure ? created.Error.Description : null);
        Assert.Matches(@"^CT-\d{6}-001$", created.Value.Code);
        var saved = await context.CommercialTransactions.Include(item => item.Lines).Include(item => item.PackingLists).SingleAsync();
        Assert.Equal("Annual tender", saved.Notes); Assert.Equal(2, saved.PackingLists.Count);
        var agreement = saved.Lines.Single(line => line.AllocateProductionOrderId == data.BetaList);
        Assert.Equal((CommercialPriceSource.Agreement, 12m, data.Dollar, data.Agreement), (agreement.PriceSource, agreement.UnitPrice, agreement.CurrencyId, agreement.CustomerPricingAgreementId));
        var listed = saved.Lines.Single(line => line.AllocateProductionOrderId == data.SyrupList);
        Assert.Equal((CommercialPriceSource.PriceList, 5m, 90m, data.Cedi, data.Revision), (listed.PriceSource, listed.UnitPrice, listed.Amount, listed.CurrencyId, listed.PriceListRevisionId));
        Assert.Empty((await service.PendingPackingLists(null, null, 1, 20, null)).Data);

        var detail = (await service.Get(saved.Id)).Value;
        Assert.Equal(2, detail.Totals.Count); Assert.Equal(360m, detail.Totals.Single(total => total.CurrencyId == data.Dollar).Amount);
        Assert.Equal(["B-001", "B-002"], detail.Lines.Single(line => line.PackingListId == data.BetaList).Batches.Select(batch => batch.BatchNumber));

        var again = await service.Create(new CreateCommercialTransactionRequest { PackingListIds = [data.BetaList] });
        Assert.Equal("CommercialTransaction.NotPending", again.Error.Code);
    }

    [Fact]
    public async Task One_customer_per_transaction_and_an_unpriced_line_blocks_without_saving()
    {
        await using var context = Context(); var data = Seed(context);
        var other = new Customer { Id = Guid.NewGuid(), Name = "International Trade" };
        context.Customers.Add(other);
        var order = new ProductionOrder { Id = Guid.NewGuid(), Code = "CO-2", CustomerId = other.Id };
        context.ProductionOrders.Add(order);
        var foreign = Allocation(context, data, "PL-OTHER"); foreign.ProductionOrderId = order.Id;
        await context.SaveChangesAsync();
        var service = Service(context);
        Assert.Equal("CommercialTransaction.Customer", (await service.Create(new CreateCommercialTransactionRequest { PackingListIds = [data.BetaList, foreign.Id] })).Error.Code);

        (await context.CostingPriceListLines.SingleAsync(line => line.ProductPackingId == data.SyrupPack)).Price = null;
        await context.SaveChangesAsync();
        var preview = await service.Preview([data.SyrupList]);
        Assert.False(preview.Value.CanConsolidate); Assert.Contains("No price", Assert.Single(preview.Value.Problems));
        var blocked = await service.Create(new CreateCommercialTransactionRequest { PackingListIds = [data.SyrupList] });
        Assert.Equal("CommercialTransaction.Price", blocked.Error.Code);
        Assert.Empty(context.CommercialTransactions);
    }

    [Fact]
    public async Task Cancelling_needs_a_reason_and_the_current_version_and_returns_the_lists_to_pending()
    {
        await using var context = Context(); var data = Seed(context);
        var service = Service(context);
        var created = await service.Create(new CreateCommercialTransactionRequest { PackingListIds = [data.BetaList] });
        Assert.Equal("CommercialTransaction.Reason", (await service.Cancel(created.Value.Id, new CancelCommercialTransactionRequest { Version = 0 })).Error.Code);
        Assert.Equal("FinishedGoods.Changed", (await service.Cancel(created.Value.Id, new CancelCommercialTransactionRequest { Version = 5, Reason = "Wrong lists" })).Error.Code);
        Assert.True((await service.Cancel(created.Value.Id, new CancelCommercialTransactionRequest { Version = 0, Reason = "Wrong lists" })).IsSuccess);
        Assert.Contains((await service.PendingPackingLists(null, null, 1, 20, null)).Data, row => row.Id == data.BetaList);
        Assert.Equal(CommercialTransactionStatus.Cancelled, (await service.Get(created.Value.Id)).Value.Status);
        var again = await service.Create(new CreateCommercialTransactionRequest { PackingListIds = [data.BetaList] });
        Assert.True(again.IsSuccess); Assert.EndsWith("-002", again.Value.Code);
    }

    [Fact]
    public async Task Writes_need_their_own_keys_and_send_nothing_without_them()
    {
        await using var context = Context(); var data = Seed(context, PermissionKeys.CanViewCommercialTransactions);
        var service = Service(context);
        Assert.Equal("FinishedGoods.Permission", (await service.Create(new CreateCommercialTransactionRequest { PackingListIds = [data.BetaList] })).Error.Code);
        Assert.Empty(context.CommercialTransactions);
        Assert.True((await service.Preview([data.BetaList])).IsSuccess);
    }

    [Fact]
    public async Task A_packing_list_in_a_transaction_gets_no_proforma_of_its_own()
    {
        await using var context = Context(); var data = Seed(context, PermissionKeys.CanCreateCommercialTransaction, PermissionKeys.CanGenerateProformaInvoice);
        Assert.True((await Service(context).Create(new CreateCommercialTransactionRequest { PackingListIds = [data.BetaList] })).IsSuccess);
        var repository = new ProductionOrderRepository(context, new MapperConfiguration(_ => { }).CreateMapper(), null!);
        var proforma = await repository.CreateProformaInvoice(new CreateProformaInvoice
        {
            Code = "PI-9", AllocateProductionOrderId = data.BetaList,
            Products = [new CreateProformaInvoiceProduct { ProductId = data.BetaProduct, ProductPackingId = data.BetaPack, Quantity = 30 }],
        });
        Assert.Equal("ProformaInvoice.CommercialTransaction", proforma.Error.Code);
    }

    private sealed record Data(Guid Tobinco, Guid Cedi, Guid Dollar, Guid BetaProduct, Guid BetaPack, Guid SyrupPack,
        Guid BetaList, Guid SyrupList, Guid Agreement, Guid Revision, Guid Order);

    private static Data Seed(ApplicationDbContext context, params string[] keys)
    {
        var cedi = new Currency { Id = Guid.NewGuid(), Name = "Cedi", Symbol = "GH₵", IsBaseCurrency = true };
        var dollar = new Currency { Id = Guid.NewGuid(), Name = "US Dollar", Symbol = "$" };
        var tobinco = new Customer { Id = Guid.NewGuid(), Name = "Tobinco" };
        var beta = new Department { Id = Guid.NewGuid(), Name = "Beta", Code = "BETA" };
        var syrup = new Department { Id = Guid.NewGuid(), Name = "Syrup", Code = "SYR" };
        var betaProduct = new Product { Id = Guid.NewGuid(), Name = "Amoxicillin 250mg", Code = "AMX", DepartmentId = beta.Id, Division = Division.BetaLactam,
            Prices = [new ProductPrices { Price = 1m, Date = DateTime.UtcNow.AddDays(-30) }] };
        var syrupProduct = new Product { Id = Guid.NewGuid(), Name = "Cough Syrup", Code = "CSY", DepartmentId = syrup.Id, Division = Division.NonBetaLactam,
            Prices = [new ProductPrices { Price = 1m, Date = DateTime.UtcNow.AddDays(-30) }] };
        var betaPack = new ProductPacking { Id = Guid.NewGuid(), ProductId = betaProduct.Id, Name = "10 x 10" };
        var syrupPack = new ProductPacking { Id = Guid.NewGuid(), ProductId = syrupProduct.Id, Name = "100 ml" };
        var order = new ProductionOrder { Id = Guid.NewGuid(), Code = "CO-1", CustomerId = tobinco.Id };
        var agreement = new CustomerPricingAgreement { Id = Guid.NewGuid(), CustomerId = tobinco.Id, ProductId = betaProduct.Id, ProductPackingId = betaPack.Id,
            AgreedPrice = 12m, CurrencyId = dollar.Id, EffectiveFrom = DateTime.UtcNow.AddDays(-10) };
        var revision = new CostingPriceList { Id = Guid.NewGuid(), Division = null, RevisionNumber = 1, DocumentNumber = "FIN/PL/001",
            EffectiveFrom = DateTime.UtcNow.AddDays(-5), ApprovedAt = DateTime.UtcNow.AddDays(-5), Status = CostingPriceListStatus.Approved,
            Lines = [new CostingPriceListLine { Id = Guid.NewGuid(), ProductId = syrupProduct.Id, ProductPackingId = syrupPack.Id, Price = 5m, CurrencyId = cedi.Id, PriceUoM = "pack" },
                new CostingPriceListLine { Id = Guid.NewGuid(), ProductId = betaProduct.Id, ProductPackingId = betaPack.Id, Price = 9m, CurrencyId = cedi.Id, PriceUoM = "pack" }] };
        context.AddRange(cedi, dollar, tobinco, beta, syrup, betaProduct, syrupProduct, betaPack, syrupPack, order, agreement, revision);
        var data = new Data(tobinco.Id, cedi.Id, dollar.Id, betaProduct.Id, betaPack.Id, syrupPack.Id, Guid.Empty, Guid.Empty, agreement.Id, revision.Id, order.Id);
        var betaList = Allocation(context, data, "PL-BETA", product: betaProduct.Id, pack: betaPack.Id, batches: [("B-002", 20, 60), ("B-001", 10, 30)]);
        var syrupList = Allocation(context, data, "PL-SYRUP", product: syrupProduct.Id, pack: syrupPack.Id, batches: [("S-001", 18, 90)]);
        var actor = new User { Id = ActorId, UserName = "costing", FirstName = "Costing", LastName = "Officer" };
        var role = new Role { Id = Guid.NewGuid(), Name = "Costing" };
        context.AddRange(actor, role); context.UserRoles.Add(new IdentityUserRole<Guid> { UserId = actor.Id, RoleId = role.Id });
        var index = 0;
        foreach (var key in keys.Length > 0 ? keys : [PermissionKeys.CanViewCommercialTransactions, PermissionKeys.CanCreateCommercialTransaction, PermissionKeys.CanCancelCommercialTransaction])
        {
            context.RoleClaims.Add(new IdentityRoleClaim<Guid> { Id = ++index, RoleId = role.Id, ClaimType = AppConstants.Permission, ClaimValue = key });
            context.PermissionTypes.Add(new PermissionType { Id = Guid.NewGuid(), RoleClaimId = index, Key = key, Type = "Edit" });
        }
        context.SaveChanges();
        return data with { BetaList = betaList.Id, SyrupList = syrupList.Id };
    }

    private static AllocateProductionOrder Allocation(ApplicationDbContext context, Data data, string code, bool approved = true,
        Guid? product = null, Guid? pack = null, (string Batch, decimal Packs, int Days)[] batches = null)
    {
        product ??= data.BetaProduct; pack ??= data.BetaPack;
        var list = new AllocateProductionOrder
        {
            Id = Guid.NewGuid(), Code = code, ProductionOrderId = data.Order, Approved = approved, CreatedAt = DateTime.UtcNow,
            Products = [new AllocateProductionOrderProduct
            {
                ProductId = product.Value, ProductPackingId = pack,
                FulfilledQuantities = (batches ?? [("B-009", 5, 40)]).Select(batch =>
                {
                    var record = new BatchManufacturingRecord { Id = Guid.NewGuid(), BatchNumber = batch.Batch,
                        ManufacturingDate = DateTime.UtcNow.AddDays(-10), ExpiryDate = DateTime.UtcNow.AddDays(batch.Days) };
                    var note = new FinishedGoodsTransferNote { Id = Guid.NewGuid(), BatchManufacturingRecordId = record.Id, BatchManufacturingRecord = record };
                    context.AddRange(record, note);
                    return new AllocateProductQuantity { FinishedGoodsTransferNoteId = note.Id, Quantity = batch.Packs };
                }).ToList(),
            }],
        };
        context.AllocateProductionOrders.Add(list);
        return list;
    }

    private static CommercialTransactionService Service(ApplicationDbContext context) => new(context);

    private static ApplicationDbContext Context() =>
        new(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, new CurrentUser());

    private sealed class CurrentUser : ICurrentUserService
    {
        public Guid? UserId => ActorId;
        public Guid? DepartmentId => null;
        public string DepartmentType => string.Empty;
    }
}
