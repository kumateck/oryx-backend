using DOMAIN.Entities.Base;
using DOMAIN.Entities.Currencies;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Procurement.Manufacturers;
using DOMAIN.Entities.Procurement.Suppliers;
using INFRASTRUCTURE.Context;
using Xunit;

namespace APP.Tests.Repository;

/// <summary>A standing price needs the supplier to supply the material, in a unit that can be reconciled with the quotation's.</summary>
public class SupplierPricingAssociationTests
{
    private sealed record Seeded(Guid Supplier, Guid Material, Guid Kilogram, Guid Milligram, Guid Litre, Guid Currency);

    private static async Task<Seeded> Seed(ApplicationDbContext context, string linkedUnit, bool linked = true)
    {
        var ids = new Seeded(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var manufacturer = Guid.NewGuid();
        context.AddRange(
            new Supplier { Id = ids.Supplier, Name = "Supplier" },
            new Manufacturer { Id = manufacturer, Name = "Manufacturer" },
            new Material { Id = ids.Material, Name = "Material" },
            new UnitOfMeasure { Id = ids.Kilogram, Name = "Kilogram", Symbol = "kg" },
            new UnitOfMeasure { Id = ids.Milligram, Name = "Milligram", Symbol = "mg" },
            new UnitOfMeasure { Id = ids.Litre, Name = "Litre", Symbol = "L" },
            new Currency { Id = ids.Currency, Name = "US Dollar", Symbol = "$" });
        if (linked)
            context.Add(new SupplierManufacturer { Id = Guid.NewGuid(), SupplierId = ids.Supplier, ManufacturerId = manufacturer, MaterialId = ids.Material,
                UoMId = linkedUnit switch { "kg" => ids.Kilogram, "L" => ids.Litre, _ => null } });
        await context.SaveChangesAsync();
        return ids;
    }

    private static SupplierPricingAgreementRequest Request(Seeded ids, Guid unit) => new()
    {
        MaterialId = ids.Material, UoMId = unit, CurrencyId = ids.Currency, AgreedPrice = 2m, PriceUoM = "kg",
        EffectiveFrom = new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc),
    };

    /// <summary>The quotation counts in mg; the supplier's record says kg, or the approved vendor list linked it with no unit.</summary>
    [Theory]
    [InlineData("kg")]
    [InlineData(null)]
    public async Task NewAgreement_AcceptsAQuotationUnitThatConvertsToTheSuppliersOwn(string linkedUnit)
    {
        await using var context = SupplierRelationshipTestContext.Create();
        var ids = await Seed(context, linkedUnit);

        var result = await SupplierRelationshipTestContext.CreateRepository(context)
            .CreatePricingAgreement(ids.Supplier, Request(ids, ids.Milligram), Guid.NewGuid());

        Assert.True(result.IsSuccess);
        // No approval stages are set up, so it is approved at once, which checks the association a second time.
        Assert.Equal(SupplierPricingAgreementStatus.Approved, Assert.Single(context.SupplierPricingAgreements).Status);
    }

    [Theory]
    [InlineData("L", true)]
    [InlineData("kg", false)]
    public async Task NewAgreement_RejectsAUnitThatDoesNotConvertOrAMaterialNotSupplied(string linkedUnit, bool linked)
    {
        await using var context = SupplierRelationshipTestContext.Create();
        var ids = await Seed(context, linkedUnit, linked);

        var result = await SupplierRelationshipTestContext.CreateRepository(context)
            .CreatePricingAgreement(ids.Supplier, Request(ids, ids.Milligram), Guid.NewGuid());

        Assert.Equal("SupplierPricingAgreement.Association", result.Error.Code);
        Assert.Empty(context.SupplierPricingAgreements);
    }

    [Fact]
    public async Task ASecondStandingPriceInAnotherUnitOfTheSameFamilyIsAnOverlap()
    {
        await using var context = SupplierRelationshipTestContext.Create();
        var ids = await Seed(context, "kg");
        var repository = SupplierRelationshipTestContext.CreateRepository(context);
        Assert.True((await repository.CreatePricingAgreement(ids.Supplier, Request(ids, ids.Kilogram), Guid.NewGuid())).IsSuccess);

        var second = await repository.CreatePricingAgreement(ids.Supplier, Request(ids, ids.Milligram), Guid.NewGuid());

        Assert.Equal("SupplierPricingAgreement.Overlap", second.Error.Code);
        Assert.Single(context.SupplierPricingAgreements);
    }
}
