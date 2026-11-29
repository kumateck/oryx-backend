using System.Reflection;
using System.Security.Claims;
using API.Authorization;
using API.Controllers;
using APP.Claims;
using APP.Mapper;
using APP.Repository;
using APP.Services.Authorization;
using APP.Utils;
using AutoMapper;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Permissions;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.Roles;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SHARED.Services.Identity;
using Xunit;

namespace APP.Tests.Repository;

public class ProductPackingHistoryTests
{
    [Theory]
    [InlineData(nameof(ProductController.GetProductionPackingStyleHistory),
        PermissionKeys.CanViewProductionProductPackingStyleHistory, PermissionKeys.CanViewQaProductPackingStyleHistory)]
    [InlineData(nameof(ProductController.GetQaPackingStyleHistory),
        PermissionKeys.CanViewQaProductPackingStyleHistory, PermissionKeys.CanViewProductionProductPackingStyleHistory)]
    public async Task History_endpoint_requires_its_variant_permission(string endpoint, string key, string otherKey)
    {
        var action = typeof(ProductController).GetMethod(endpoint)!;
        Assert.Equal(key, Assert.Single(action.GetCustomAttributes<AuthorizeAttribute>()).Policy);
        Assert.Empty(action.GetCustomAttributes<AllowAnonymousAttribute>());
        Assert.Single(PermissionUtils.GeneratePermissions(), permission => permission.Key == key);

        await using var db = CreateContext();
        var allowed = GrantActor(db, key);
        var wrongVariant = GrantActor(db, otherKey);
        var noGrants = GrantActor(db);
        await db.SaveChangesAsync();

        Assert.True(await HasPolicy(db, allowed, key));
        Assert.False(await HasPolicy(db, wrongVariant, key));
        Assert.False(await HasPolicy(db, noGrants, key));
    }

    [Fact]
    public void Save_endpoints_keep_their_task_policies()
    {
        var productSave = typeof(ProductController).GetMethod(nameof(ProductController.CreateProductPacking))!;
        var bulk = Assert.Single(productSave.GetCustomAttributes<ProductPermissionAttribute>());
        Assert.Equal((ProductSection.PackingStyles, ProductVerb.Save), (bulk.Section, bulk.Verb));
        Assert.Empty(productSave.GetCustomAttributes<AllowAnonymousAttribute>());

        var approvedSave = typeof(ProductController).GetMethod(nameof(ProductController.SaveApprovedProductPacking))!;
        Assert.Equal(PermissionKeys.CanEditApprovedProductPackingStyle,
            Assert.Single(approvedSave.GetCustomAttributes<AuthorizeAttribute>()).Policy);
        Assert.Empty(approvedSave.GetCustomAttributes<AllowAnonymousAttribute>());
    }

    [Fact]
    public async Task Create_edit_reject_and_delete_keep_complete_history()
    {
        await using var db = CreateContext();
        var fixture = await SeedPacking(db);
        var repo = Repository(db);
        var create = Layout(fixture);
        Assert.True((await repo.CreateProductPacking([create], fixture.ProductId, fixture.ActorId)).IsSuccess);
        var style = await db.ProductPackings.SingleAsync();
        var initial = (await repo.GetProductPackingHistory(fixture.ProductId)).Value.Single();
        Assert.Equal((1, 1m, "Created"), (initial.RevisionNumber, initial.UnitsPerPack!.Value, initial.Reason));
        Assert.Equal(fixture.ActorId, initial.ChangedById);
        Assert.Equal("Packing Editor", initial.ChangedByName);

        var edit = Layout(fixture, style.Id, 1, 18);
        var missingReason = await repo.CreateProductPacking([edit], fixture.ProductId, fixture.ActorId);
        Assert.Equal("ProductPacking.ChangeReason", missingReason.Error.Code);
        Assert.Equal(1, await db.ProductPackingRevisions.CountAsync());

        edit.ChangeReason = "  Price per outer carton  ";
        Assert.True((await repo.CreateProductPacking([edit], fixture.ProductId, fixture.ActorId)).IsSuccess);
        var stale = await repo.CreateProductPacking([edit], fixture.ProductId, fixture.ActorId);
        Assert.Equal("ProductPacking.Stale", stale.Error.Code);
        edit.ExpectedRevisionNumber = 2;
        Assert.True((await repo.CreateProductPacking([edit], fixture.ProductId, fixture.ActorId)).IsSuccess);
        var revisions = (await repo.GetProductPackingHistory(fixture.ProductId)).Value.ToList();
        Assert.Equal(2, revisions.Count);
        Assert.Equal((2, 20m, "Price per outer carton"),
            (revisions[0].RevisionNumber, revisions[0].UnitsPerPack!.Value, revisions[0].Reason));
        Assert.Equal(new[] { "Shipper", "Outer carton", "Grams" }, revisions[0].Units.Select(unit => unit.Name));
        Assert.Equal(new[] { 18m, 20m, 30m }, revisions[0].Units.Select(unit => unit.Quantity));
        Assert.Equal(360, revisions[1].PackPerShipper);

        Assert.True((await repo.CreateProductPacking([], fixture.ProductId, fixture.ActorId)).IsSuccess);
        Assert.Empty(db.ProductPackings);
        Assert.Equal(2, (await repo.GetProductPackingHistory(fixture.ProductId)).Value.Count());
    }

    [Fact]
    public async Task Changing_unit_rows_requires_edit_permission_and_approved_save_has_its_own_key()
    {
        await using var db = CreateContext();
        var fixture = await SeedPacking(db);
        var addOnly = GrantActor(db, PermissionKeys.CanAddProductionProductPackingStyles);
        var approved = GrantActor(db, PermissionKeys.CanEditApprovedProductPackingStyle);
        await db.SaveChangesAsync();
        var repo = Repository(db);

        Assert.True((await repo.CreateProductPacking([Layout(fixture)], fixture.ProductId, addOnly)).IsSuccess);
        var style = await db.ProductPackings.SingleAsync();
        var edit = Layout(fixture, style.Id, 1);
        edit.PackingLists[2].Quantity = 31;
        edit.ChangeReason = "Correct fill metadata";
        var unauthorised = await repo.CreateProductPacking([edit], fixture.ProductId, addOnly);
        Assert.Equal("ProductPacking.Permission", unauthorised.Error.Code);
        Assert.Equal("ProductPacking.Permission",
            (await repo.CreateProductPacking([edit], fixture.ProductId, fixture.ActorId, productContext: null)).Error.Code);
        Assert.True((await repo.CreateProductPacking([edit], fixture.ProductId, approved, productContext: null)).IsSuccess);
        Assert.Equal(2, await db.ProductPackingRevisions.CountAsync());
    }

    private const string PostgresVariable = "ORYX_PACKING_HISTORY_TEST_CONNECTION";

    private sealed class PostgresFactAttribute : FactAttribute
    {
        public PostgresFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(PostgresVariable)))
                Skip = $"Set {PostgresVariable} to an isolated PostgreSQL instance.";
        }
    }

    [PostgresFact]
    public async Task Concurrent_style_edits_commit_one_revision_and_keep_the_matching_unit_rows()
    {
        var connection = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable(PostgresVariable))
        {
            Database = "packing_history_" + Guid.NewGuid().ToString("N"),
        };
        ApplicationDbContext Open() => new(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(connection.ConnectionString).Options, new Actor());
        await using var db = Open();
        await db.Database.EnsureCreatedAsync();
        try
        {
            var fixture = await SeedPacking(db);
            Assert.True((await Repository(db).CreateProductPacking([Layout(fixture)], fixture.ProductId, fixture.ActorId)).IsSuccess);
            var id = await db.ProductPackings.Select(style => style.Id).SingleAsync();
            var editCartons = Layout(fixture, id, 1, 18);
            editCartons.ChangeReason = "Price per outer carton";
            var editFill = Layout(fixture, id, 1);
            editFill.PackingLists[2].Quantity = 32;
            editFill.ChangeReason = "Correct fill metadata";

            await using var first = Open();
            await using var second = Open();
            var results = await Task.WhenAll(
                Repository(first).CreateProductPacking([editCartons], fixture.ProductId, fixture.ActorId),
                Repository(second).CreateProductPacking([editFill], fixture.ProductId, fixture.ActorId));
            Assert.Single(results, result => result.IsSuccess);
            Assert.Equal("ProductPacking.Stale", Assert.Single(results, result => result.IsFailure).Error.Code);

            db.ChangeTracker.Clear();
            var saved = await db.ProductPackings.Include(style => style.PackingLists).SingleAsync();
            var revisions = (await Repository(db).GetProductPackingHistory(fixture.ProductId)).Value.ToList();
            Assert.Equal(new[] { 2, 1 }, revisions.Select(item => item.RevisionNumber));
            Assert.Equal(saved.PackPerShipper, revisions[0].PackPerShipper);
            Assert.Equal(saved.PackingLists.OrderBy(unit => unit.Order).Select(unit => unit.Quantity),
                revisions[0].Units.Select(unit => unit.Quantity));
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    private sealed class Actor : ICurrentUserService
    {
        public Guid? UserId => null;
        public Guid? DepartmentId => null;
        public string DepartmentType => "";
    }

    private static ApplicationDbContext CreateContext() => new(
        new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, new Actor());

    private static ProductRepository Repository(ApplicationDbContext db) =>
        new(db, new MapperConfiguration(config => config.AddProfile<OryxMapper>()).CreateMapper());

    private static int _nextClaimId;

    private static Guid GrantActor(ApplicationDbContext db, params string[] keys)
    {
        var role = new Role { Id = Guid.NewGuid(), Name = Guid.NewGuid().ToString(), DisplayName = "Test role" };
        var actor = new User { Id = Guid.NewGuid(), UserName = Guid.NewGuid().ToString(), FirstName = "Packing", LastName = "Editor" };
        db.Roles.Add(role);
        db.Users.Add(actor);
        db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = actor.Id, RoleId = role.Id });
        foreach (var key in keys)
        {
            var claim = db.RoleClaims.Add(new IdentityRoleClaim<Guid>
                { Id = Interlocked.Increment(ref _nextClaimId), RoleId = role.Id, ClaimType = AppConstants.Permission, ClaimValue = key }).Entity;
            db.PermissionTypes.Add(new PermissionType { Id = Guid.NewGuid(), RoleClaimId = claim.Id, Key = key, Type = "Access" });
        }
        return actor.Id;
    }

    private static async Task<bool> HasPolicy(ApplicationDbContext db, Guid actor, string key)
    {
        var policy = new AuthorizationHandlerContext([new PermissionRequirement(key)],
            new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, actor.ToString())], "test")), null);
        await new PermissionAuthorizationHandler(db).HandleAsync(policy);
        return policy.HasSucceeded;
    }

    private sealed record PackingFixture(Guid ProductId, Guid ActorId, Guid Shipper, Guid Carton, Guid Grams, Guid Tube);

    private static async Task<PackingFixture> SeedPacking(ApplicationDbContext db)
    {
        UnitOfMeasure Unit(string name, string symbol) =>
            db.UnitOfMeasures.Add(new UnitOfMeasure { Id = Guid.NewGuid(), Name = name, Symbol = symbol }).Entity;

        var product = db.Products.Add(new Product { Id = Guid.NewGuid(), Name = "Blopen Gel", Code = "BLP" }).Entity;
        var actor = GrantActor(db, PermissionKeys.CanAddProductionProductPackingStyles,
            PermissionKeys.CanEditProductionProductPackingStyles, PermissionKeys.CanDeleteProductionProductPackingStyles);
        var fixture = new PackingFixture(product.Id, actor, Unit("Shipper", "shipper").Id, Unit("Outer carton", "ctn").Id,
            Unit("Grams", "g").Id, Unit("Tube", "tube").Id);
        await db.SaveChangesAsync();
        return fixture;
    }

    private static CreateProductPacking Layout(PackingFixture fixture, Guid? styleId = null, int? expectedRevision = null,
        int packsPerShipper = 360) => new()
    {
        Id = styleId, ExpectedRevisionNumber = expectedRevision, Name = "Blopen style", PackPerShipper = packsPerShipper,
        BasePackingUomId = fixture.Tube, BasePackingQuantity = 30, ExpectedYield = 75_000, IsDefault = true,
        PackingLists =
        [
            new() { UomId = fixture.Shipper, Order = 1, Quantity = 18 },
            new() { UomId = fixture.Carton, Order = 2, Quantity = 20 },
            new() { UomId = fixture.Grams, Order = 3, Quantity = 30 },
        ],
    };
}
