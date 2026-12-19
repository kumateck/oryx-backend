using APP.Repository;
using AutoMapper;
using DOMAIN.Entities.Currencies;
using DOMAIN.Entities.Customers;
using DOMAIN.Entities.Products;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SHARED.Services.Identity;
using Xunit;

namespace APP.Tests.Repository;

public class CustomerQuotationPricingTests
{
    private static readonly DateTime AsOf = new(2026, 9, 8, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task ResolveQuotationUnitPrice_UsesAgreedPrice_WhenOneAgreementIsActive()
    {
        await using var context = CreateContext();
        var ids = Seed(context, listPrice: 10m);
        context.CustomerPricingAgreements.Add(new CustomerPricingAgreement
        {
            Id = Guid.NewGuid(), CustomerId = ids.CustomerId, ProductId = ids.ProductId,
            ProductPackingId = ids.ProductPackingId, AgreedPrice = 42m, CurrencyId = ids.CurrencyId,
            EffectiveFrom = AsOf.AddDays(-1), EffectiveTo = AsOf.AddDays(1),
        });
        await context.SaveChangesAsync();

        var result = await CreateRepository(context)
            .ResolveQuotationUnitPrice(ids.CustomerId, ids.ProductId, ids.ProductPackingId, AsOf);

        Assert.True(result.IsSuccess);
        Assert.Equal(42m, result.Value.UnitPrice);
        Assert.True(result.Value.FromAgreement);
    }

    [Fact]
    public async Task ResolveQuotationUnitPrice_UsesAgreement_WhenCustomerHasNoPreferredCurrency()
    {
        await using var context = CreateContext();
        var ids = Seed(context, listPrice: 10m);
        context.Customers.Local.Single().CurrencyId = null;
        context.CustomerPricingAgreements.Add(new CustomerPricingAgreement
        {
            Id = Guid.NewGuid(), CustomerId = ids.CustomerId, ProductId = ids.ProductId,
            ProductPackingId = ids.ProductPackingId, AgreedPrice = 42m, CurrencyId = ids.CurrencyId,
            EffectiveFrom = AsOf.AddDays(-1), EffectiveTo = AsOf.AddDays(1),
        });
        await context.SaveChangesAsync();

        var result = await CreateRepository(context)
            .ResolveQuotationUnitPrice(ids.CustomerId, ids.ProductId, ids.ProductPackingId, AsOf);

        Assert.True(result.IsSuccess);
        Assert.Equal(42m, result.Value.UnitPrice);
        Assert.True(result.Value.FromAgreement);
    }

    [Fact]
    public async Task CreateQuotation_InfersCurrencyFromActivePricingAgreement()
    {
        await using var context = CreateContext();
        var ids = Seed(context, listPrice: 10m);
        context.Customers.Local.Single().CurrencyId = null;
        context.CustomerPricingAgreements.Add(new CustomerPricingAgreement
        {
            Id = Guid.NewGuid(), CustomerId = ids.CustomerId, ProductId = ids.ProductId,
            ProductPackingId = ids.ProductPackingId, AgreedPrice = 42m, CurrencyId = ids.CurrencyId,
            EffectiveFrom = DateTime.UtcNow.AddDays(-1), EffectiveTo = DateTime.UtcNow.AddDays(1),
        });
        await context.SaveChangesAsync();

        var result = await CreateRepository(context).CreateQuotation(
            ids.CustomerId,
            new CreateCustomerQuotationRequest
            {
                Code = "Q-AGREEMENT-CURRENCY",
                ValidUntil = DateTime.UtcNow.AddDays(7),
                Items =
                [
                    new CreateCustomerQuotationItemRequest
                    {
                        ProductId = ids.ProductId,
                        ProductPackingId = ids.ProductPackingId,
                        Quantity = 165,
                    },
                ],
            },
            Guid.NewGuid());

        Assert.True(result.IsSuccess);
        var quotation = await context.CustomerQuotations.Include(item => item.Items)
            .SingleAsync(item => item.Id == result.Value);
        Assert.Equal(ids.CurrencyId, quotation.CurrencyId);
        Assert.Equal(42m, quotation.Items.Single().UnitPrice);
    }

    [Fact]
    public async Task ResolveQuotationUnitPrice_FallsBackToListPrice_WhenNoAgreementIsActive()
    {
        await using var context = CreateContext();
        var ids = Seed(context, listPrice: 10m);
        await context.SaveChangesAsync();

        var result = await CreateRepository(context)
            .ResolveQuotationUnitPrice(ids.CustomerId, ids.ProductId, ids.ProductPackingId, AsOf);

        Assert.True(result.IsSuccess);
        Assert.Equal(10m, result.Value.UnitPrice);
        Assert.False(result.Value.FromAgreement);
    }

    [Fact]
    public async Task ResolveQuotationUnitPrice_IsAmbiguous_WhenTwoAgreementsOverlap()
    {
        await using var context = CreateContext();
        var ids = Seed(context, listPrice: 10m);
        context.CustomerPricingAgreements.AddRange(
            new CustomerPricingAgreement
            {
                Id = Guid.NewGuid(), CustomerId = ids.CustomerId, ProductId = ids.ProductId,
                ProductPackingId = ids.ProductPackingId, AgreedPrice = 42m, CurrencyId = ids.CurrencyId,
                EffectiveFrom = AsOf.AddDays(-1), EffectiveTo = AsOf.AddDays(1),
            },
            new CustomerPricingAgreement
            {
                Id = Guid.NewGuid(), CustomerId = ids.CustomerId, ProductId = ids.ProductId,
                ProductPackingId = ids.ProductPackingId, AgreedPrice = 45m, CurrencyId = ids.CurrencyId,
                EffectiveFrom = AsOf.AddDays(-2), EffectiveTo = AsOf.AddDays(2),
            });
        await context.SaveChangesAsync();

        var result = await CreateRepository(context)
            .ResolveQuotationUnitPrice(ids.CustomerId, ids.ProductId, ids.ProductPackingId, AsOf);

        Assert.True(result.IsFailure);
        Assert.Equal("CustomerPricing.Ambiguous", result.Error.Code);
    }

    [Fact]
    public async Task ResolveQuotationUnitPrice_Conflicts_WhenAgreementCurrencyDiffersFromCustomer()
    {
        await using var context = CreateContext();
        var ids = Seed(context, listPrice: 10m);
        var otherCurrencyId = Guid.NewGuid();
        context.Currencies.Add(new Currency { Id = otherCurrencyId, Name = "Dollar", Symbol = "$" });
        context.CustomerPricingAgreements.Add(new CustomerPricingAgreement
        {
            Id = Guid.NewGuid(), CustomerId = ids.CustomerId, ProductId = ids.ProductId,
            ProductPackingId = ids.ProductPackingId, AgreedPrice = 42m, CurrencyId = otherCurrencyId,
            EffectiveFrom = AsOf.AddDays(-1), EffectiveTo = AsOf.AddDays(1),
        });
        await context.SaveChangesAsync();

        var result = await CreateRepository(context)
            .ResolveQuotationUnitPrice(ids.CustomerId, ids.ProductId, ids.ProductPackingId, AsOf);

        Assert.True(result.IsFailure);
        Assert.Equal("CustomerPricing.Currency", result.Error.Code);
    }

    [Fact]
    public async Task ResolveQuotationUnitPrice_ReturnsTheListPriceCurrency()
    {
        await using var context = CreateContext();
        var ids = Seed(context, listPrice: 10m);
        await context.SaveChangesAsync();

        var result = await CreateRepository(context)
            .ResolveQuotationUnitPrice(ids.CustomerId, ids.ProductId, ids.ProductPackingId, AsOf);

        Assert.True(result.IsSuccess);
        Assert.Equal(ids.CurrencyId, result.Value.CurrencyId);
    }

    [Fact]
    public async Task ResolveQuotationUnitPrice_Conflicts_WhenListPriceCurrencyDiffersFromCustomer()
    {
        await using var context = CreateContext();
        var ids = Seed(context, listPrice: 10m);
        var dollarId = Guid.NewGuid();
        context.Currencies.Add(new Currency { Id = dollarId, Name = "Dollar", Symbol = "$" });
        context.Products.Local.Single().Prices.Single().CurrencyId = dollarId;
        await context.SaveChangesAsync();

        var result = await CreateRepository(context)
            .ResolveQuotationUnitPrice(ids.CustomerId, ids.ProductId, ids.ProductPackingId, AsOf);

        Assert.True(result.IsFailure);
        Assert.Equal("CustomerPricing.Currency", result.Error.Code);
    }

    [Fact]
    public async Task CreateQuotation_UsesListPriceCurrency_WhenCustomerHasNoPreferredCurrency()
    {
        await using var context = CreateContext();
        var ids = Seed(context, listPrice: 10m);
        var dollarId = Guid.NewGuid();
        context.Currencies.Add(new Currency { Id = dollarId, Name = "Dollar", Symbol = "$" });
        context.Customers.Local.Single().CurrencyId = null;
        context.Products.Local.Single().Prices.Single().CurrencyId = dollarId;
        await context.SaveChangesAsync();

        var result = await CreateRepository(context).CreateQuotation(ids.CustomerId, new CreateCustomerQuotationRequest
        {
            Code = "Q-LIST-CURRENCY", ValidUntil = DateTime.UtcNow.AddDays(7),
            Items = [new CreateCustomerQuotationItemRequest { ProductId = ids.ProductId, ProductPackingId = ids.ProductPackingId, Quantity = 2 }],
        }, Guid.NewGuid());

        Assert.True(result.IsSuccess);
        var quotation = await context.CustomerQuotations.Include(item => item.Items).SingleAsync();
        Assert.Equal(dollarId, quotation.CurrencyId);
        Assert.Equal(10m, quotation.Items.Single().UnitPrice);
    }

    [Fact]
    public async Task ResolveQuotationUnitPrice_RefusesAProductWithNoListPrice()
    {
        await using var context = CreateContext();
        var ids = Seed(context, listPrice: 10m);
        context.Products.Local.Single().Prices.Clear();
        await context.SaveChangesAsync();

        var result = await CreateRepository(context)
            .ResolveQuotationUnitPrice(ids.CustomerId, ids.ProductId, ids.ProductPackingId, AsOf);

        Assert.True(result.IsFailure);
        Assert.Equal("CustomerQuotation.PriceRequired", result.Error.Code);
    }

    [Fact]
    public async Task A_production_department_user_quotes_and_reads_products_of_every_department()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var context = new ApplicationDbContext(options, new ProductionUser());
        var ids = Seed(context, listPrice: 10m);
        context.Products.Local.Single().DepartmentId = Guid.NewGuid(); // another department's product
        await context.SaveChangesAsync();
        Assert.Empty(await context.Products.ToListAsync()); // the department limit still applies elsewhere

        var created = await CreateRepository(context).CreateQuotation(ids.CustomerId, new CreateCustomerQuotationRequest
        {
            Code = "Q-ALL-DEPARTMENTS", ValidUntil = DateTime.UtcNow.AddDays(7),
            Items = [new CreateCustomerQuotationItemRequest { ProductId = ids.ProductId, ProductPackingId = ids.ProductPackingId, Quantity = 10 }],
        }, Guid.NewGuid());
        Assert.True(created.IsSuccess, created.IsFailure ? created.Error.Description : null);
        var read = await CreateRepository(context).GetQuotation(created.Value);
        Assert.Equal("Wormee 4 Suspension", read.Value.Items.Single().ProductName);
        Assert.Equal("150 X 20ml", read.Value.Items.Single().ProductPackingName);
        Assert.Empty(await context.Products.ToListAsync());
    }

    [Fact]
    public async Task A_quotation_line_refuses_another_products_packing_style()
    {
        await using var context = CreateContext();
        var ids = Seed(context, listPrice: 10m);
        var other = new Product { Id = Guid.NewGuid(), Name = "Other", Code = "OTH", Prices = [new ProductPrices { Price = 5m, Date = AsOf.AddDays(-30) }] };
        context.Add(other);
        await context.SaveChangesAsync();
        var result = await CreateRepository(context).CreateQuotation(ids.CustomerId, new CreateCustomerQuotationRequest
        {
            Code = "Q-WRONG-PACKING", ValidUntil = DateTime.UtcNow.AddDays(7),
            Items = [new CreateCustomerQuotationItemRequest { ProductId = other.Id, ProductPackingId = ids.ProductPackingId, Quantity = 10 }],
        }, Guid.NewGuid());
        Assert.Equal("CustomerQuotation.Packing", result.Error.Code);
    }

    [Fact]
    public async Task A_pricing_agreement_covers_products_of_any_department()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        TestIds ids;
        await using (var seed = new ApplicationDbContext(options, new TestCurrentUser()))
        {
            ids = Seed(seed, listPrice: 10m);
            await seed.SaveChangesAsync();
        }
        await using var context = new ApplicationDbContext(options, new ProductionUser());
        Assert.Empty(await context.Products.ToListAsync());
        var repository = CreateRepository(context);
        var request = new CustomerPricingAgreementRequest
        {
            ProductId = ids.ProductId, ProductPackingId = ids.ProductPackingId, AgreedPrice = 3m,
            CurrencyId = ids.CurrencyId, EffectiveFrom = AsOf.AddDays(-1), EffectiveTo = AsOf.AddDays(1),
        };

        var created = await repository.CreatePricingAgreement(ids.CustomerId, request, Guid.NewGuid());
        Assert.True(created.IsSuccess, created.IsFailure ? created.Error.Description : null);
        request.AgreedPrice = 4m;
        var updated = await repository.UpdatePricingAgreement(ids.CustomerId, created.Value, request, Guid.NewGuid());
        Assert.True(updated.IsSuccess, updated.IsFailure ? updated.Error.Description : null);
        context.ChangeTracker.Clear();

        // Every reader shows the agreement with its product and packing style.
        var costing = new CostingRepository(context);
        CustomerPricingAgreementDto[] reads =
        [
            (await repository.GetPricingAgreements(ids.CustomerId)).Value.Single(),
            (await repository.GetActivePricingAgreement(ids.CustomerId, ids.ProductId, ids.ProductPackingId, AsOf)).Value,
            (await costing.GetPricingAgreements(1, 10, null, ids.CustomerId, null, null)).Value.Data.Single(),
            (await costing.GetPricingAgreement(created.Value)).Value,
        ];
        Assert.All(reads, read =>
        {
            Assert.Equal(4m, read.AgreedPrice);
            Assert.Equal("WOR-4", read.ProductCode);
            Assert.Equal("150 X 20ml", read.ProductPackingName);
        });
        Assert.Empty(await context.Products.ToListAsync());
    }

    private sealed class ProductionUser : ICurrentUserService
    {
        public Guid? UserId => null;
        public Guid? DepartmentId { get; } = Guid.NewGuid();
        public string DepartmentType => "Production";
    }

    private sealed class TestIds
    {
        public Guid CustomerId { get; init; } = Guid.NewGuid();
        public Guid ProductId { get; init; } = Guid.NewGuid();
        public Guid ProductPackingId { get; init; } = Guid.NewGuid();
        public Guid CurrencyId { get; init; } = Guid.NewGuid();
    }

    private static TestIds Seed(ApplicationDbContext context, decimal listPrice)
    {
        var ids = new TestIds();
        context.AddRange(
            new Currency { Id = ids.CurrencyId, Name = "Cedi", Symbol = "GHS", IsBaseCurrency = true },
            new Customer { Id = ids.CustomerId, Name = "Hospital", CurrencyId = ids.CurrencyId },
            new Product
            {
                Id = ids.ProductId, Name = "Wormee 4 Suspension", Code = "WOR-4",
                Prices = [new ProductPrices { Price = listPrice, Date = AsOf.AddDays(-30) }],
            },
            new ProductPacking { Id = ids.ProductPackingId, ProductId = ids.ProductId, Name = "150 X 20ml" });
        return ids;
    }

    private static CustomerRepository CreateRepository(ApplicationDbContext context)
    {
        var config = new MapperConfiguration(
            cfg => cfg.CreateMap<CreateCustomerRequest, Customer>());
        var approvalRepository = new ApprovalRepository(
            context, null!, null!, null!,
            NullLogger<ApprovalRepository>.Instance, null!,
            new NoOpProductionActivityStepEventPublisher());
        return new CustomerRepository(context, config.CreateMapper(), approvalRepository);
    }

    private static ApplicationDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        return new ApplicationDbContext(options, new TestCurrentUser());
    }

    private sealed class TestCurrentUser : ICurrentUserService
    {
        public Guid? UserId => null;
        public Guid? DepartmentId => null;
        public string DepartmentType => string.Empty;
    }
}
