using System.Reflection;
using API.Authorization;
using API.Controllers;
using APP.Repository;
using APP.Services.Authorization;
using APP.Utils;
using AutoMapper;
using DOMAIN.Entities.AnalyticalTestRequests;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Forms;
using DOMAIN.Entities.Notifications;
using DOMAIN.Entities.Permissions;
using DOMAIN.Entities.ProductAnalyticalRawData;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.ProductStandardTestProcedures;
using DOMAIN.Entities.QualityRoutines;
using DOMAIN.Entities.Roles;
using DOMAIN.Entities.Routes;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SHARED;
using SHARED.Services.Identity;
using Xunit;
using Route = DOMAIN.Entities.Routes.Route;

namespace APP.Tests.Repository;

public sealed class ProductProcedureCopyTests
{
    private sealed class Actor(Guid id) : ICurrentUserService { public Guid? UserId => id; public Guid? DepartmentId => null; public string DepartmentType => ""; }
    private readonly Guid actor = Guid.NewGuid();
    private ApplicationDbContext db;
    private readonly IMapper mapper = new MapperConfiguration(c => {
        c.CreateMap<CreateRouteRequest, Route>(); c.CreateMap<CreateRouteResponsibleUser, RouteResponsibleUser>();
        c.CreateMap<CreateRouteResponsibleRole, RouteResponsibleRole>(); c.CreateMap<CreateRouteResource, RouteResource>(); c.CreateMap<CreateRouteWorkCenter, RouteWorkCenter>();
    }).CreateMapper();
    public ProductProcedureCopyTests() => db = new(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, new Actor(actor));
    private ProductRepository Repository => new(db, mapper);
    private async Task<(Product Target, ProductAnalyticalRawData Source, ProductAnalyticalRawData Destination, Guid ResponsibleRole, Guid Operation)> Seed(params string[] keys)
    {
        var role = new Role { Id = Guid.NewGuid(), Name = "QC officer" }; var operation = new Operation { Id = Guid.NewGuid(), Name = "Bulk analysis" };
        var person = new User { Id = actor, UserName = "qc.operator" };
        db.AddRange(role, person, operation); db.UserRoles.Add(new() { UserId = actor, RoleId = role.Id }); var claimId = 1;
        foreach (var key in keys) { var claim = new IdentityRoleClaim<Guid> { Id = claimId++, RoleId = role.Id, ClaimType = AppConstants.Permission, ClaimValue = key };
            db.RoleClaims.Add(claim); db.PermissionTypes.Add(new() { Id = Guid.NewGuid(), Key = key, RoleClaimId = claim.Id, Type = "Access" }); }
        var source = new Product { Id = Guid.NewGuid(), Name = "Source", Code = "SRC" }; var target = new Product { Id = Guid.NewGuid(), Name = "Target", Code = "DST" };
        var sourceStp = new ProductStandardTestProcedure { Id = Guid.NewGuid(), Product = source, StpNumber = "STP-SRC" };
        var targetStp = new ProductStandardTestProcedure { Id = Guid.NewGuid(), Product = target, StpNumber = "STP-DST" };
        var form = new Form { Id = Guid.NewGuid(), Name = "Analysis worksheet" };
        var sourceArd = new ProductAnalyticalRawData { Id = Guid.NewGuid(), ProductStandardTestProcedure = sourceStp, Stage = TestStage.Bulk, AnalysisType = AnalysisType.Chemical, Form = form };
        var destinationArd = new ProductAnalyticalRawData { Id = Guid.NewGuid(), ProductStandardTestProcedure = targetStp, Stage = TestStage.Bulk, AnalysisType = AnalysisType.Chemical, Form = form };
        db.AddRange(source, target, sourceStp, targetStp, form, sourceArd, destinationArd); await db.SaveChangesAsync();
        return (target, sourceArd, destinationArd, role.Id, operation.Id);
    }
    private List<CreateRouteRequest> Rows(Guid operation, Guid role, Guid? ard) => [new() { OperationId = operation, Order = 1, IsCritical = true,
        ResponsibleUsers = [new() { UserId = actor, Action = OperationAction.StockRequisitionOrIssue }, new() { UserId = actor, Action = OperationAction.Atr, ProductAnalyticalRawDataId = ard }],
        ResponsibleRoles = [new() { RoleId = role, Action = OperationAction.Atr, ProductAnalyticalRawDataId = ard }, new() { RoleId = role, Action = OperationAction.FullReturn }] }];

    private async Task<ProcedureAtrMatchDto> MatchOne(Guid target, Guid source) => Assert.Single((await Repository.GetProcedureAtrMatches(target, [source])).Value);
    private ProductAnalyticalRawData Ard(ProductAnalyticalRawData like, TestStage stage, AnalysisType type) => new() { Id = Guid.NewGuid(), Stage = stage, AnalysisType = type,
        ProductStandardTestProcedure = like.ProductStandardTestProcedure, Form = like.Form };

    [Theory]
    [InlineData(TestStage.Intermediate)] [InlineData(TestStage.Bulk)] [InlineData(TestStage.Finished)]
    public async Task A_copy_links_the_receiving_products_ATR_and_keeps_every_user_and_role_action(TestStage stage)
    {
        var f = await Seed(PermissionKeys.CanAddProductionProductProcedure); f.Source.Stage = stage; f.Destination.Stage = stage;
        db.ProductAnalyticalRawData.Add(Ard(f.Destination, stage, AnalysisType.Microbial)); await db.SaveChangesAsync();
        var match = await MatchOne(f.Target.Id, f.Source.Id);
        Assert.Equal((ProcedureAtrMatchStatus.Ready, f.Destination.Id, stage, "STP-DST"), (match.Status, match.ArdId.Value, match.Stage.Value, match.StpNumber));
        var result = await Repository.CreateRoute(Rows(f.Operation, f.ResponsibleRole, match.ArdId), f.Target.Id, actor);
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Description : null);
        db.ChangeTracker.Clear(); var route = await db.Routes.Include(r => r.ResponsibleUsers).Include(r => r.ResponsibleRoles).SingleAsync();
        Assert.Equal(new[] { OperationAction.StockRequisitionOrIssue, OperationAction.Atr }, route.ResponsibleUsers.Select(p => p.Action).Order());
        Assert.Equal(new[] { OperationAction.FullReturn, OperationAction.Atr }, route.ResponsibleRoles.Select(p => p.Action).Order());
        Assert.Equal(f.Destination.Id, route.ResponsibleUsers.Single(p => p.Action == OperationAction.Atr).ProductAnalyticalRawDataId);
        Assert.Equal(f.Destination.Id, route.ResponsibleRoles.Single(p => p.Action == OperationAction.Atr).ProductAnalyticalRawDataId);
    }
    [Fact]
    public async Task Matches_report_each_ATR_separately_when_the_receiving_product_has_only_some()
    {
        var f = await Seed(PermissionKeys.CanAddProductionProductProcedure);
        var finished = Ard(f.Source, TestStage.Finished, AnalysisType.Chemical); var microbial = Ard(f.Source, TestStage.Finished, AnalysisType.Microbial);
        db.AddRange(finished, microbial, Ard(f.Destination, TestStage.Finished, AnalysisType.Microbial), Ard(f.Destination, TestStage.Finished, AnalysisType.Microbial));
        await db.SaveChangesAsync(); var unknown = Guid.NewGuid();
        var matches = (await Repository.GetProcedureAtrMatches(f.Target.Id, [f.Source.Id, finished.Id, microbial.Id, unknown])).Value;
        Assert.Equal(new[] { ProcedureAtrMatchStatus.Ready, ProcedureAtrMatchStatus.Missing, ProcedureAtrMatchStatus.Duplicate, ProcedureAtrMatchStatus.SourceUnavailable }, matches.Select(m => m.Status));
        Assert.Equal(new Guid?[] { f.Destination.Id, null, null, null }, matches.Select(m => m.ArdId));
        Assert.Equal((TestStage.Finished, AnalysisType.Chemical), (matches[1].Stage.Value, matches[1].AnalysisType.Value));
    }
    [Fact]
    public async Task An_ATR_removed_from_the_sending_product_still_finds_the_receiving_products_own()
    {
        var f = await Seed(PermissionKeys.CanAddProductionProductProcedure); f.Source.DeletedAt = DateTime.UtcNow; await db.SaveChangesAsync();
        Assert.Equal(f.Destination.Id, (await MatchOne(f.Target.Id, f.Source.Id)).ArdId);
    }
    [Theory]
    [InlineData("foreign", "Select Target's own Bulk chemical ATR")] [InlineData("missing", "Target has no Bulk chemical ATR: ask QC")]
    [InlineData("ambiguous", "Target has more than one Bulk chemical ATR")] [InlineData("removed", "uses an ATR that has been removed")]
    [InlineData("unselected", "no analytical raw data selected")]
    public async Task A_save_with_another_products_or_an_unresolved_ATR_is_refused_and_keeps_the_existing_procedure(string problem, string reason)
    {
        var f = await Seed(PermissionKeys.CanAddProductionProductProcedure, PermissionKeys.CanEditProductionProductProcedure, PermissionKeys.CanDeleteProductionProductProcedure);
        var old = new Route { Id = Guid.NewGuid(), ProductId = f.Target.Id, OperationId = f.Operation, IsCritical = true, Order = 1 };
        db.Routes.Add(old);
        if (problem is "missing" or "removed") f.Destination.DeletedAt = DateTime.UtcNow;
        if (problem == "ambiguous") db.ProductAnalyticalRawData.Add(Ard(f.Destination, TestStage.Bulk, AnalysisType.Chemical));
        await db.SaveChangesAsync();
        Guid? ard = problem switch { "unselected" => null, "removed" => f.Destination.Id, _ => f.Source.Id };
        var result = await Repository.CreateRoute(Rows(f.Operation, f.ResponsibleRole, ard), f.Target.Id, actor);
        Assert.Equal("Route.AtrProduct", result.Error.Code); Assert.Contains(reason, result.Error.Description); Assert.Contains("Step 1 (Bulk analysis)", result.Error.Description);
        Assert.Equal(old.Id, (await db.Routes.SingleAsync()).Id); Assert.Empty(db.RouteResponsibleUsers);
    }
    [Fact]
    public async Task One_refusal_names_every_affected_step_and_removing_those_ATRs_lets_the_copy_through()
    {
        var f = await Seed(PermissionKeys.CanAddProductionProductProcedure);
        var finished = Ard(f.Source, TestStage.Finished, AnalysisType.Chemical); var packing = new Operation { Id = Guid.NewGuid(), Name = "Final analysis" };
        db.AddRange(finished, packing); await db.SaveChangesAsync();
        var own = Rows(f.Operation, f.ResponsibleRole, f.Destination.Id)[0];
        var last = Rows(packing.Id, f.ResponsibleRole, finished.Id)[0]; last.Order = 2;
        var both = Rows(f.Operation, f.ResponsibleRole, f.Source.Id)[0];
        var refused = await Repository.CreateRoute([both, last], f.Target.Id, actor);
        Assert.Contains("Step 1 (Bulk analysis) uses the Bulk chemical ATR of Source", refused.Error.Description);
        Assert.Contains("Step 2 (Final analysis) uses the Finished chemical ATR of Source", refused.Error.Description);
        Assert.True((await Repository.CreateRoute([own, last], f.Target.Id, actor)).IsFailure); Assert.Empty(db.Routes);
        last.ResponsibleUsers.RemoveAll(p => p.Action == OperationAction.Atr); last.ResponsibleRoles.RemoveAll(p => p.Action == OperationAction.Atr);
        Assert.True((await Repository.CreateRoute([own, last], f.Target.Id, actor)).IsSuccess);
        Assert.Equal(2, await db.Routes.CountAsync());
    }
    [Theory]
    [InlineData(false)] [InlineData(true)]
    public async Task Copy_uses_only_the_permissions_for_the_current_product_page(bool qa)
    {
        var key = qa ? PermissionKeys.CanAddQaProductProcedure : PermissionKeys.CanAddProductionProductProcedure;
        var f = await Seed(key); var request = Rows(f.Operation, f.ResponsibleRole, f.Destination.Id);
        Assert.Equal(ErrorType.Forbidden, (await Repository.CreateRoute(request, f.Target.Id, actor, qa ? null : "qa")).Error.Type);
        Assert.Empty(db.Routes);
        Assert.True((await Repository.CreateRoute(request, f.Target.Id, actor, qa ? "qa" : null)).IsSuccess);
        db.RoleClaims.RemoveRange(db.RoleClaims); await db.SaveChangesAsync();
        Assert.Equal(ErrorType.Forbidden, (await Repository.CreateRoute(request, f.Target.Id, actor, qa ? "qa" : null)).Error.Type);
    }
    [Fact]
    public async Task Saving_the_same_products_selected_stage_does_not_replace_it_with_another_document()
    {
        var f = await Seed(PermissionKeys.CanAddProductionProductProcedure);
        db.ProductAnalyticalRawData.Add(Ard(f.Destination, TestStage.Bulk, AnalysisType.Chemical)); await db.SaveChangesAsync();
        Assert.Equal(f.Destination.Id, (await MatchOne(f.Target.Id, f.Destination.Id)).ArdId);
        Assert.True((await Repository.CreateRoute(Rows(f.Operation, f.ResponsibleRole, f.Destination.Id), f.Target.Id, actor)).IsSuccess);
        Assert.Equal(f.Destination.Id, (await db.RouteResponsibleRoles.SingleAsync(p => p.Action == OperationAction.Atr)).ProductAnalyticalRawDataId);
    }

    [Fact]
    public async Task Asking_QC_alerts_those_who_can_create_the_ATR_once_a_day()
    {
        var f = await Seed(PermissionKeys.CanEditProductionProductProcedure, PermissionKeys.CanCreateProductArd);
        f.Destination.DeletedAt = DateTime.UtcNow; await db.SaveChangesAsync();
        Assert.True((await Repository.RequestProcedureAtr(new() { SourceArdIds = [f.Source.Id] }, f.Target.Id, actor)).IsSuccess);
        Assert.True((await Repository.RequestProcedureAtr(new() { SourceArdIds = [f.Source.Id] }, f.Target.Id, actor)).IsSuccess);
        var alert = Assert.Single(db.Set<AlertDispatchRequest>());
        Assert.Equal((NotificationType.ProductAtrNeeded, f.Target.Id), (alert.Type, alert.RelatedEntityId.Value)); Assert.Equal([actor], alert.AssignedUserIds);
        Assert.Contains("DST Target has no Bulk chemical ATR", alert.Message); Assert.DoesNotContain("Source", alert.Message);
    }
    [Fact]
    public async Task Asking_QC_is_refused_without_the_procedure_key_for_the_page_or_when_nothing_is_missing_or_nobody_can_create_it()
    {
        var f = await Seed(PermissionKeys.CanEditProductionProductProcedure); var ask = new RequestProcedureAtrRequest { SourceArdIds = [f.Source.Id] };
        Assert.Equal(ErrorType.Forbidden, (await Repository.RequestProcedureAtr(ask, f.Target.Id, actor, "qa")).Error.Type);
        Assert.Contains("already has these ATRs", (await Repository.RequestProcedureAtr(ask, f.Target.Id, actor)).Error.Description);
        f.Destination.DeletedAt = DateTime.UtcNow; await db.SaveChangesAsync();
        Assert.Contains("Nobody in QC", (await Repository.RequestProcedureAtr(ask, f.Target.Id, actor)).Error.Description);
        db.RoleClaims.RemoveRange(db.RoleClaims); await db.SaveChangesAsync();
        Assert.Equal(ErrorType.Forbidden, (await Repository.RequestProcedureAtr(ask, f.Target.Id, actor)).Error.Type);
        Assert.Empty(db.Set<AlertDispatchRequest>());
    }
    [Fact]
    public void The_new_endpoints_name_the_existing_procedure_change_keys_and_are_not_anonymous()
    {
        var read = typeof(ProductController).GetMethod(nameof(ProductController.GetProcedureAtrMatches))!;
        var ask = typeof(ProductController).GetMethod(nameof(ProductController.RequestProcedureAtr))!;
        Assert.Empty(read.GetCustomAttributes<AllowAnonymousAttribute>()); Assert.Empty(ask.GetCustomAttributes<AllowAnonymousAttribute>());
        Assert.NotNull(ask.GetCustomAttribute<PermissionCheckedInActionAttribute>());
        var keys = read.GetCustomAttribute<AnyPermissionAttribute>()!.Keys;
        Assert.Equal(new[] { ProductContext.Production, ProductContext.Qa }.SelectMany(context => new[] { ProductVerb.Add, ProductVerb.Edit, ProductVerb.Delete }
            .Select(verb => ProductPermissions.Key(context, ProductSection.Procedure, verb))), keys);
        Assert.All(keys, key => Assert.Single(PermissionUtils.GeneratePermissions(), permission => permission.Key == key));
    }

    [ProcedureCopyPostgresFact]
    public async Task PostgreSQL_maps_ATR_stages_and_rolls_back_the_whole_replacement_if_a_write_fails()
    {
        var connection = Environment.GetEnvironmentVariable("ORYX_PROCEDURE_COPY_TEST_CONNECTION")!;
        var name = "oryx_procedure_copy_" + Guid.NewGuid().ToString("N");
        await using var admin = new Npgsql.NpgsqlConnection(connection); await admin.OpenAsync();
        await new Npgsql.NpgsqlCommand($"CREATE DATABASE {name}", admin).ExecuteNonQueryAsync();
        try
        {
            await db.DisposeAsync();
            var testConnection = new Npgsql.NpgsqlConnectionStringBuilder(connection) { Database = name, Pooling = false }.ConnectionString;
            db = new(new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(testConnection).Options, new Actor(actor));
            await db.Database.EnsureCreatedAsync();
            var f = await Seed(PermissionKeys.CanAddProductionProductProcedure, PermissionKeys.CanEditProductionProductProcedure);
            Assert.True((await Repository.CreateRoute(Rows(f.Operation, f.ResponsibleRole, (await MatchOne(f.Target.Id, f.Source.Id)).ArdId), f.Target.Id, actor)).IsSuccess);
            db.ChangeTracker.Clear();
            var original = await db.Routes.Include(r => r.ResponsibleUsers).SingleAsync();
            Assert.Equal(f.Destination.Id, original.ResponsibleUsers.Single(p => p.Action == OperationAction.Atr).ProductAnalyticalRawDataId);
            await db.Database.ExecuteSqlRawAsync("""
                CREATE FUNCTION reject_test_procedure_insert() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN IF NEW."Order" = 99 THEN RAISE EXCEPTION 'deliberate procedure write failure'; END IF; RETURN NEW; END $$;
                CREATE TRIGGER reject_test_procedure_insert BEFORE INSERT ON "Routes" FOR EACH ROW EXECUTE FUNCTION reject_test_procedure_insert();
                """);
            var replacement = Rows(f.Operation, f.ResponsibleRole, f.Destination.Id); replacement[0].Order = 99;
            await Assert.ThrowsAsync<DbUpdateException>(() => Repository.CreateRoute(replacement, f.Target.Id, actor));
            db.ChangeTracker.Clear();
            var retained = await db.Routes.Include(r => r.ResponsibleUsers).Include(r => r.ResponsibleRoles).SingleAsync();
            Assert.Equal(original.Id, retained.Id); Assert.Equal(1, retained.Order);
            Assert.Equal(2, retained.ResponsibleUsers.Count); Assert.Equal(2, retained.ResponsibleRoles.Count);

            var refused = await Repository.CreateRoute(Rows(f.Operation, f.ResponsibleRole, f.Source.Id), f.Target.Id, actor);
            Assert.Equal("Route.AtrProduct", refused.Error.Code); db.ChangeTracker.Clear();
            // The detection script finds nothing in a correct procedure and both parties of one that is not.
            Assert.Equal(0, await Detected(testConnection));
            await db.RouteResponsibleUsers.Where(p => p.Action == OperationAction.Atr).ExecuteUpdateAsync(set => set.SetProperty(p => p.ProductAnalyticalRawDataId, f.Source.Id));
            await db.RouteResponsibleRoles.Where(p => p.Action == OperationAction.Atr).ExecuteUpdateAsync(set => set.SetProperty(p => p.ProductAnalyticalRawDataId, f.Source.Id));
            Assert.Equal(2, await Detected(testConnection));
        }
        finally { await db.DisposeAsync(); await new Npgsql.NpgsqlCommand($"DROP DATABASE {name} WITH (FORCE)", admin).ExecuteNonQueryAsync(); }
    }

    /// <summary>Rows in the first result of the detection script; the second one must at least run.</summary>
    private static async Task<int> Detected(string connection)
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder.FullName, "detect_foreign_procedure_atrs.sql"))) folder = folder.Parent!;
        await using var open = new Npgsql.NpgsqlConnection(connection); await open.OpenAsync();
        await using var reader = await new Npgsql.NpgsqlCommand(await File.ReadAllTextAsync(Path.Combine(folder.FullName, "detect_foreign_procedure_atrs.sql")), open).ExecuteReaderAsync();
        var rows = 0;
        while (await reader.ReadAsync()) { Assert.Equal("another product's ATR", reader["problem"]); Assert.Equal(1L, reader["own_matches"]); rows++; }
        Assert.True(await reader.NextResultAsync());
        return rows;
    }
}

public sealed class ProcedureCopyPostgresFactAttribute : FactAttribute
{
    public ProcedureCopyPostgresFactAttribute() { if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ORYX_PROCEDURE_COPY_TEST_CONNECTION"))) Skip = "Requires a disposable PostgreSQL connection."; }
}
