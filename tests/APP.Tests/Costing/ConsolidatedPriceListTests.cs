using APP.Repository;
using APP.Services.Costing;
using APP.Tests.ApprovedVendorLists;
using APP.Tests.Repository;
using APP.Utils;
using DOMAIN.Entities.Costing;
using DOMAIN.Entities.Currencies;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.Permissions;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.Roles;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SHARED;
using Xunit;

namespace APP.Tests.Costing;

/// <summary>One Price List Master prices every product; the earlier Beta and Non-Beta lists remain as history.</summary>
public class ConsolidatedPriceListTests
{
    private readonly AvlActor actor = new();
    private readonly ApplicationDbContext db;
    private int claim;
    private static readonly DateTime Today = DateTime.UtcNow.Date;

    public ConsolidatedPriceListTests() => db = new(new DbContextOptionsBuilder<ApplicationDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, actor);

    private CostingPriceListService Lists() => new(db, new ApprovalRepository(db, null!, null!, null!,
        NullLogger<ApprovalRepository>.Instance, null!, new NoOpProductionActivityStepEventPublisher()));

    private async Task<Guid> Author()
    {
        var id = Guid.NewGuid(); var role = Guid.NewGuid();
        db.Users.Add(new User { Id = id, UserName = id.ToString(), FirstName = "Price", LastName = "Officer" });
        db.Roles.Add(new Role { Id = role, Name = role.ToString() });
        db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = id, RoleId = role });
        foreach (var key in new[] { PermissionKeys.CanCreateCostingPriceList, PermissionKeys.CanReviseCostingPriceList,
                     PermissionKeys.CanEditCostingPriceList, PermissionKeys.CanCorrectCostingPriceList })
        {
            var cid = ++claim;
            db.RoleClaims.Add(new IdentityRoleClaim<Guid> { Id = cid, RoleId = role, ClaimType = AppConstants.Permission, ClaimValue = key });
            db.PermissionTypes.Add(new PermissionType { Id = Guid.NewGuid(), RoleClaimId = cid, Key = key, Type = "View" });
        }
        await db.SaveChangesAsync(); actor.Current = id; return id;
    }

    private sealed record Fixture(Product Beta, ProductPacking BetaPack, Product Syrup, ProductPacking SyrupPack,
        Product Tablet, ProductPacking TabletPack, Department SyrupDepartment, Guid Currency);

    private async Task<Fixture> Masters()
    {
        var currency = new Currency { Id = Guid.NewGuid(), Name = "Cedi", Symbol = "GHS", IsBaseCurrency = true };
        var betaDept = new Department { Id = Guid.NewGuid(), Name = "Beta", Type = DepartmentType.Production, Division = Division.BetaLactam };
        var syrupDept = new Department { Id = Guid.NewGuid(), Name = "Syrup", Type = DepartmentType.Production, Division = Division.NonBetaLactam };
        var tabletDept = new Department { Id = Guid.NewGuid(), Name = "Tablet", Type = DepartmentType.Production, Division = Division.NonBetaLactam };
        var beta = new Product { Id = Guid.NewGuid(), Code = "BET001", Name = "Amoxicillin", Division = Division.BetaLactam, DepartmentId = betaDept.Id };
        var syrup = new Product { Id = Guid.NewGuid(), Code = "SYR001", Name = "Multivitamin", Division = Division.NonBetaLactam, DepartmentId = syrupDept.Id };
        var tablet = new Product { Id = Guid.NewGuid(), Code = "TAB001", Name = "Paracetamol", Division = Division.NonBetaLactam, DepartmentId = tabletDept.Id };
        var betaPack = new ProductPacking { Id = Guid.NewGuid(), ProductId = beta.Id, Name = "50 x 100s" };
        var syrupPack = new ProductPacking { Id = Guid.NewGuid(), ProductId = syrup.Id, Name = "24 x 200 ml" };
        var tabletPack = new ProductPacking { Id = Guid.NewGuid(), ProductId = tablet.Id, Name = "40 x 100s" };
        db.AddRange(currency, betaDept, syrupDept, tabletDept, beta, syrup, tablet, betaPack, syrupPack, tabletPack);
        await db.SaveChangesAsync();
        return new(beta, betaPack, syrup, syrupPack, tablet, tabletPack, syrupDept, currency.Id);
    }

    private CostingPriceList DivisionList(Division division, int number, DateTime effective, params (Product Product, ProductPacking Pack, decimal Price)[] prices)
    {
        var list = new CostingPriceList
        {
            Id = Guid.NewGuid(), Division = division, DocumentNumber = $"FIN/{division}", RevisionNumber = number, RevisionReason = "Earlier list",
            EffectiveFrom = effective, ApprovedAt = effective.AddDays(-1), Status = CostingPriceListStatus.Approved, Version = 1,
            Lines = prices.Select(item => new CostingPriceListLine
            {
                Id = Guid.NewGuid(), ProductId = item.Product.Id, ProductPackingId = item.Pack.Id, ProductCode = item.Product.Code,
                ProductName = item.Product.Name, PackingStyle = item.Pack.Name, DepartmentId = item.Product.DepartmentId,
                Price = item.Price, PriceUoM = "pack", CurrencySymbol = "GHS",
            }).ToList(),
        };
        db.CostingPriceLists.Add(list);
        return list;
    }

    private static PrepareCostingPriceListRequest Header(int revision, DateTime effective, Guid? previous = null, Division? division = null) => new()
    {
        Division = division, DocumentNumber = "FIN/PLM/001", RevisionNumber = revision, EffectiveFrom = effective,
        RevisionReason = "Consolidated Price List Master", PreviousRevisionId = previous,
    };

    private async Task<Fixture> WithDivisionHistory()
    {
        var f = await Masters();
        var beta = DivisionList(Division.BetaLactam, 2, Today.AddDays(-10), (f.Beta, f.BetaPack, 98m));
        beta.Lines[0].CurrencyId = f.Currency;
        var nonBeta = DivisionList(Division.NonBetaLactam, 1, Today.AddDays(-5), (f.Syrup, f.SyrupPack, 26.5m));
        nonBeta.Lines[0].CurrencyId = f.Currency;
        await db.SaveChangesAsync();
        return f;
    }

    [Fact]
    public async Task A_division_price_list_cannot_be_started_any_more()
    {
        await Masters();
        var author = await Author();
        var result = await Lists().Prepare(Header(0, Today, division: Division.BetaLactam), author, false);
        Assert.Equal("CostingPriceList.Consolidated", result.Errors[0].Code);
        Assert.Empty(await db.CostingPriceLists.ToListAsync());
    }

    [Fact]
    public async Task The_first_master_carries_both_division_lists_and_every_other_style()
    {
        var f = await WithDivisionHistory();
        var author = await Author();
        var page = await Lists().List(null, 1, 20, null);
        Assert.Empty(page.Data);
        Assert.True(page.HasDivisionHistory);
        Assert.Equal(3, page.NextRevisionNumber);

        var id = (await Lists().Prepare(Header(page.NextRevisionNumber, Today.AddDays(1)), author, false)).Value;
        var stored = await db.CostingPriceLists.AsNoTracking().SingleAsync(list => list.Id == id);
        Assert.Null(stored.Division);
        var lines = (await Lists().Lines(id, 1, 30, null)).Value.Data.ToList();
        Assert.Equal(3, lines.Count);
        Assert.Equal(98m, lines.Single(line => line.ProductPackingId == f.BetaPack.Id).Price);
        Assert.Equal(26.5m, lines.Single(line => line.ProductPackingId == f.SyrupPack.Id).Price);
        Assert.Null(lines.Single(line => line.ProductPackingId == f.TabletPack.Id).Price);
        Assert.Equal(Division.NonBetaLactam, lines.Single(line => line.ProductPackingId == f.TabletPack.Id).ProductDivision);

        // Department and division only filter what is shown.
        var syrup = Assert.Single((await Lists().Lines(id, 1, 30, null, new(f.SyrupDepartment.Id, null))).Value.Data);
        Assert.Equal("Syrup", syrup.DepartmentName);
        Assert.Equal(2, (await Lists().Lines(id, 1, 30, null, new(null, Division.NonBetaLactam))).Value.Data.Count());
        Assert.Equal(3, (await Lists().Options(null, null, 1, 20, null)).Data.Count());
        Assert.Single((await Lists().Options(Division.BetaLactam, null, 1, 20, null)).Data);

        // A product of either division can be priced on the master.
        Assert.True((await Lists().SaveLine(id, new() { Version = 1, ProductId = f.Tablet.Id, ProductPackingId = f.TabletPack.Id,
            Price = 38m, CurrencyId = f.Currency }, author)).IsSuccess);
        Assert.True((await Lists().SaveLine(id, new() { Version = 2, ProductId = f.Beta.Id, ProductPackingId = f.BetaPack.Id,
            Price = 99m, CurrencyId = f.Currency }, author)).IsSuccess);
        Assert.Equal(id, (await Lists().List(null, 1, 20, null)).OpenRevisionId);
    }

    [Fact]
    public async Task The_first_master_takes_effect_after_the_division_lists_and_waits_for_open_ones()
    {
        await WithDivisionHistory();
        var author = await Author();
        DivisionList(Division.BetaLactam, 3, Today.AddDays(4));
        await db.SaveChangesAsync();
        Assert.Equal("CostingPriceList.Revision", (await Lists().Prepare(Header(4, Today.AddDays(4)), author, false)).Errors[0].Code);

        var open = DivisionList(Division.NonBetaLactam, 2, Today.AddDays(6));
        open.Status = CostingPriceListStatus.Draft; open.ApprovedAt = null;
        await db.SaveChangesAsync();
        Assert.Equal(open.Id, (await Lists().List(null, 1, 20, null)).OpenDivisionRevisionId);
        Assert.Equal("CostingPriceList.Open", (await Lists().Prepare(Header(4, Today.AddDays(8)), author, false)).Errors[0].Code);
    }

    [Fact]
    public async Task The_master_prices_every_product_once_effective_and_division_lists_price_earlier_dates()
    {
        var f = await WithDivisionHistory();
        var author = await Author();
        var id = (await Lists().Prepare(Header(3, Today.AddDays(2)), author, false)).Value;
        Assert.True((await Lists().SaveLine(id, new() { Version = 1, ProductId = f.Beta.Id, ProductPackingId = f.BetaPack.Id,
            Price = 105m, CurrencyId = f.Currency }, author)).IsSuccess);
        var master = await db.CostingPriceLists.SingleAsync(list => list.Id == id);
        // Remove the syrup line: an unpriced or absent style on the master never borrows an earlier division price.
        db.CostingPriceListLines.Remove(await db.CostingPriceListLines.SingleAsync(line => line.CostingPriceListId == id && line.ProductPackingId == f.SyrupPack.Id));
        (master.Status, master.ApprovedAt) = (CostingPriceListStatus.Approved, Today);
        await db.SaveChangesAsync();

        var before = Today.AddDays(1);
        var after = Today.AddDays(2);
        Assert.Equal(98m, (await EffectiveCostingPrice.Resolve(db, f.Beta.Id, f.BetaPack.Id, before)).Price);
        Assert.Equal(26.5m, (await EffectiveCostingPrice.Resolve(db, f.Syrup.Id, f.SyrupPack.Id, before)).Price);
        var beta = await EffectiveCostingPrice.Resolve(db, f.Beta.Id, f.BetaPack.Id, after);
        Assert.Equal((105m, id), (beta.Price, beta.RevisionId));
        var syrup = await EffectiveCostingPrice.Resolve(db, f.Syrup.Id, f.SyrupPack.Id, after);
        Assert.Equal((0m, id, true), (syrup.Price, syrup.RevisionId, syrup.HasRevision));

        var history = await EffectiveCostingPrice.Load(db, [f.Beta.Id, f.Syrup.Id], after);
        Assert.Equal(98m, history(f.Beta.Id, f.BetaPack.Id, before).Price);
        Assert.Equal(105m, history(f.Beta.Id, f.BetaPack.Id, after).Price);
        Assert.Equal(0m, history(f.Syrup.Id, f.SyrupPack.Id, after).Price);

        // The earlier lists read as superseded once the master is in force; a division list is not corrected any more.
        var oldBeta = await db.CostingPriceLists.AsNoTracking().SingleAsync(list => list.Division == Division.BetaLactam);
        var service = new CostingPriceListService(db, null!, new FixedClock(after.AddHours(1)));
        Assert.Equal("Superseded", (await service.Get(oldBeta.Id)).Value.Stage);
        Assert.Equal("Current", (await service.Get(id)).Value.Stage);
        Assert.Equal("CostingPriceList.Consolidated", (await Lists().Correct(oldBeta.Id, oldBeta.Version, author)).Errors[0].Code);

        // The next master revision follows the master, not a division.
        Assert.Equal("CostingPriceList.Consolidated", (await Lists().Prepare(Header(4, Today.AddDays(5), id, Division.BetaLactam), author, true)).Errors[0].Code);
        var next = (await Lists().Prepare(Header(4, Today.AddDays(5), id), author, true)).Value;
        Assert.Equal(105m, (await Lists().Lines(next, 1, 30, null)).Value.Data.Single(line => line.ProductPackingId == f.BetaPack.Id).PreviousPrice);
    }

    [Fact]
    public async Task Direct_list_prices_are_refused_once_the_master_exists()
    {
        var f = await Masters();
        var author = await Author();
        Assert.True((await Lists().Prepare(Header(0, Today), author, false)).IsSuccess);
        // A product of a division that never had a division list is still priced only through the master.
        var unscoped = new Product { Id = Guid.NewGuid(), Code = "OIN001", Name = "Blopen Gel", Division = Division.NonBetaLactam };
        db.Products.Add(unscoped); await db.SaveChangesAsync();
        var result = await new CostingRepository(db).SetListPrice(unscoped.Id, new() { Price = 10m, CurrencyId = f.Currency }, author);
        Assert.Equal("ListPrice.Versioned", result.Errors[0].Code);
    }

    private sealed class FixedClock(DateTime at) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(DateTime.SpecifyKind(at, DateTimeKind.Utc));
    }
}
