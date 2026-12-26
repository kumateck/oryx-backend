using System.Reflection;
using API.Controllers;
using APP.Repository;
using APP.Utils;
using DOMAIN.Entities.AnalyticalTestRequests;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Forms;
using DOMAIN.Entities.Permissions;
using DOMAIN.Entities.ProductAnalyticalRawData;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.Products.Production;
using DOMAIN.Entities.ProductionSchedules;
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

public sealed class ProductReleaseTestsTests : IDisposable
{
    private const string EditKey = PermissionKeys.CanEditProductReleaseTests;
    private sealed class Actor : ICurrentUserService { public Guid? UserId { get; set; } public Guid? DepartmentId => null; public string DepartmentType => ""; }
    private readonly Actor signedIn = new();
    private readonly ApplicationDbContext db;
    private readonly Product product = new() { Id = Guid.NewGuid(), Name = "Paracetamol", Code = "PCM" };
    private readonly ProductStandardTestProcedure stp;
    private readonly User person = new() { Id = Guid.NewGuid(), UserName = "qa", FirstName = "Ama", LastName = "Mensah" };

    public ProductReleaseTestsTests()
    {
        db = new(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, signedIn);
        stp = new() { Id = Guid.NewGuid(), Product = product, StpNumber = "STP-1" };
        db.AddRange(product, stp, person);
        db.SaveChanges();
    }

    public void Dispose() => db.Dispose();
    private ProductRepository Repository => new(db, null!);

    [Theory]
    [InlineData(nameof(ProductController.GetProductReleaseTests), PermissionKeys.CanViewProductReleaseTests)]
    [InlineData(nameof(ProductController.UpdateProductReleaseTests), EditKey)]
    public void Each_task_has_one_registered_permission(string action, string permission)
    {
        var method = typeof(ProductController).GetMethod(action)!;
        Assert.Equal(permission, Assert.Single(method.GetCustomAttributes<AuthorizeAttribute>()).Policy);
        Assert.Empty(method.GetCustomAttributes<AllowAnonymousAttribute>());
        Assert.Single(PermissionUtils.GeneratePermissions(), item => item.Key == permission);
    }

    [Fact]
    public async Task A_product_nobody_set_up_needs_its_finished_stage_tested_and_says_what_is_missing()
    {
        var tests = (await Repository.GetProductReleaseTests(product.Id)).Value;
        Assert.Equal((0, false, false, true, false), (tests.Number, tests.Intermediate, tests.Bulk, tests.Finished, tests.FinishedMicrobialRequired));
        Assert.Empty(tests.History);
        Assert.Equal([(TestStage.Finished, ReleaseTestGapKind.AnalyticalRawData), (TestStage.Finished, ReleaseTestGapKind.ProcedureStep)],
            tests.Gaps.Select(gap => (gap.Stage, gap.Kind)));
        Assert.True((await Repository.GetProductReleaseTests(Guid.NewGuid())).IsFailure);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_verified_document_and_a_critical_step_close_the_gaps(bool byRole)
    {
        await AddStep(await AddDocument(TestStage.Finished), byRole: byRole);
        Assert.Empty((await Repository.GetProductReleaseTests(product.Id)).Value.Gaps);
    }

    [Fact]
    public async Task Unverified_or_duplicate_documents_other_stages_and_automated_steps_do_not_count()
    {
        await AddStep(await AddDocument(TestStage.Bulk));
        var finished = await AddDocument(TestStage.Finished, verified: false);
        await AddStep(finished, critical: false);
        Assert.Equal([ReleaseTestGapKind.AnalyticalRawData, ReleaseTestGapKind.ProcedureStep],
            (await Repository.GetProductReleaseTests(product.Id)).Value.Gaps.Select(gap => gap.Kind));
        await AddDocument(TestStage.Finished);
        await AddDocument(TestStage.Finished);
        Assert.Contains((await Repository.GetProductReleaseTests(product.Id)).Value.Gaps, gap => gap.Kind == ReleaseTestGapKind.AnalyticalRawData);
    }

    [Fact]
    public async Task Microbial_analysis_follows_the_latest_verified_requirement()
    {
        await AddStep(await AddDocument(TestStage.Finished));
        void Requirement(bool required, bool verified, int day) => db.MicrobialRequirements.Add(new() { Id = Guid.NewGuid(), Subject = RequirementSubject.Product,
            ProductId = product.Id, Stage = TestStage.Finished, Required = required, IsVerified = verified, VerifiedAt = verified ? new DateTime(2026, 1, day, 0, 0, 0, DateTimeKind.Utc) : null });
        Requirement(true, false, 1);
        await db.SaveChangesAsync();
        Assert.False((await Repository.GetProductReleaseTests(product.Id)).Value.FinishedMicrobialRequired);
        Requirement(true, true, 2);
        await db.SaveChangesAsync();
        var needed = (await Repository.GetProductReleaseTests(product.Id)).Value;
        Assert.True(needed.FinishedMicrobialRequired);
        Assert.Equal(AnalysisType.Microbial, Assert.Single(needed.Gaps).AnalysisType);
        Requirement(false, true, 3);
        await db.SaveChangesAsync();
        Assert.False((await Repository.GetProductReleaseTests(product.Id)).Value.FinishedMicrobialRequired);
    }

    [Fact]
    public async Task Every_change_is_kept_with_its_reason_and_the_newest_is_in_force()
    {
        await Grant(EditKey);
        Assert.True((await Save(bulk: true, finished: true, reason: "  Liquid product  ")).IsSuccess);
        Assert.True((await Save(finished: true, reason: "Bulk test withdrawn", seen: 1)).IsSuccess);
        var tests = (await Repository.GetProductReleaseTests(product.Id)).Value;
        Assert.Equal((2, false, true), (tests.Number, tests.Bulk, tests.Finished));
        Assert.Equal([(2, false, "Bulk test withdrawn"), (1, true, "Liquid product")], tests.History.Select(item => (item.Number, item.Bulk, item.Reason)));
        Assert.All(tests.History, item => Assert.Equal((person.Id, "Ama Mensah"), (item.ChangedBy.Id!.Value, item.ChangedBy.Name)));
    }

    [Fact]
    public async Task A_change_needs_a_stage_a_reason_a_difference_and_the_latest_list()
    {
        await Grant(EditKey);
        Assert.Equal("ReleaseTests.Stages", Code(await Save()));
        Assert.Equal("ReleaseTests.Reason", Code(await Save(bulk: true, reason: "  a ")));
        Assert.Equal("ReleaseTests.Changed", Code(await Save(bulk: true, seen: 1)));
        Assert.True((await Save(bulk: true)).IsSuccess);
        Assert.Equal("ReleaseTests.Changed", Code(await Save(finished: true)));
        Assert.Equal("ReleaseTests.Unchanged", Code(await Save(bulk: true, seen: 1)));
        product.DeletedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        Assert.True((await Save(finished: true, seen: 1)).IsFailure);
        Assert.Single(db.ProductReleaseTestRevisions);
    }

    [Fact]
    public async Task Viewing_does_not_allow_changing()
    {
        await Grant(PermissionKeys.CanViewProductReleaseTests);
        Assert.Equal("ReleaseTests.Permission", Code(await Save(bulk: true)));
        Assert.Empty(db.ProductReleaseTestRevisions);
    }

    [Fact]
    public async Task A_step_keeps_who_started_and_who_completed_it()
    {
        var starter = Guid.NewGuid();
        var step = await AddProductionStep();
        Assert.Null(step.StartedById);
        signedIn.UserId = starter;
        step.Status = ProductionStatus.InProgress; step.StartedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        signedIn.UserId = person.Id;
        step.IsCritical = true;
        await db.SaveChangesAsync();
        Assert.Equal((starter, (Guid?)null), (step.StartedById, step.CompletedById));
        // Issuing a batch packaging record only changes the status, so the date alone cannot be relied on.
        step.Status = ProductionStatus.Completed;
        await db.SaveChangesAsync();
        signedIn.UserId = Guid.NewGuid();
        step.Order = 9;
        await db.SaveChangesAsync();
        Assert.Equal((starter, person.Id), (step.StartedById, step.CompletedById));
    }

    [Fact]
    public async Task A_step_moved_on_by_the_system_names_nobody()
    {
        var step = await AddProductionStep();
        step.Status = ProductionStatus.InProgress; step.StartedAt = DateTime.UtcNow;
        db.SaveChanges();
        Assert.Null(step.StartedById);
    }

    [ProductReleaseTestsPostgresFact]
    public async Task PostgreSQL_reads_the_gaps_and_keeps_one_of_two_changes_made_at_once()
    {
        var connection = Environment.GetEnvironmentVariable(ProductReleaseTestsPostgresFactAttribute.Variable)!;
        var name = "oryx_release_tests_" + Guid.NewGuid().ToString("N");
        await using var admin = new Npgsql.NpgsqlConnection(connection);
        await admin.OpenAsync();
        await new Npgsql.NpgsqlCommand($"CREATE DATABASE {name}", admin).ExecuteNonQueryAsync();
        try
        {
            var test = new Npgsql.NpgsqlConnectionStringBuilder(connection) { Database = name, Pooling = false }.ConnectionString;
            ApplicationDbContext Open() => new(new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(test).Options, signedIn);
            await using var first = Open();
            await first.Database.EnsureCreatedAsync();
            // Only the rules under test matter here, not the rest of the product's required links.
            await first.Database.OpenConnectionAsync();
            await first.Database.ExecuteSqlRawAsync("SET session_replication_role = replica");
            var role = new Role { Id = Guid.NewGuid(), Name = "QA" };
            var claim = new IdentityRoleClaim<Guid> { RoleId = role.Id, ClaimType = AppConstants.Permission, ClaimValue = EditKey };
            var item = new Product { Id = Guid.NewGuid(), Name = "Syrup", Code = "SYR" };
            var method = new ProductStandardTestProcedure { Id = Guid.NewGuid(), ProductId = item.Id, StpNumber = "STP-2" };
            var document = new ProductAnalyticalRawData { Id = Guid.NewGuid(), StpId = method.Id, Stage = TestStage.Finished, IsVerified = true, FormId = Guid.NewGuid() };
            var staff = new User { Id = Guid.NewGuid(), UserName = "qa", FirstName = "Ama", LastName = "Mensah" };
            var step = new Route { Id = Guid.NewGuid(), ProductId = item.Id, OperationId = Guid.NewGuid(), IsCritical = true };
            first.AddRange(role, claim, item, method, document, staff, step,
                new RouteResponsibleRole { Id = Guid.NewGuid(), RouteId = step.Id, RoleId = role.Id, Action = OperationAction.Atr, ProductAnalyticalRawDataId = document.Id });
            first.UserRoles.Add(new() { UserId = staff.Id, RoleId = role.Id });
            await first.SaveChangesAsync();
            first.PermissionTypes.Add(new() { Id = Guid.NewGuid(), Key = EditKey, RoleClaimId = claim.Id, Type = "Access" });
            await first.SaveChangesAsync();
            Assert.Empty((await new ProductRepository(first, null!).GetProductReleaseTests(item.Id)).Value.Gaps);

            await using var second = Open();
            Task<Result> Change(ApplicationDbContext source, bool bulk) => new ProductRepository(source, null!).UpdateProductReleaseTests(item.Id,
                new() { Bulk = bulk, Finished = true, Intermediate = !bulk, Reason = "Agreed with QA" }, staff.Id);
            var results = await Task.WhenAll(Change(first, true), Change(second, false));
            Assert.Equal("ReleaseTests.Changed", Code(Assert.Single(results, result => result.IsFailure)));
            var saved = (await new ProductRepository(second, null!).GetProductReleaseTests(item.Id)).Value;
            Assert.Equal((1, "Ama Mensah"), (Assert.Single(saved.History).Number, saved.History[0].ChangedBy.Name));
        }
        finally
        {
            await new Npgsql.NpgsqlCommand($"DROP DATABASE IF EXISTS {name} WITH (FORCE)", admin).ExecuteNonQueryAsync();
        }
    }

    private static string Code(Result result) => result.IsSuccess ? "" : result.Errors[0].Code;

    private Task<Result> Save(bool intermediate = false, bool bulk = false, bool finished = false, string reason = "Agreed with QA", int seen = 0) =>
        Repository.UpdateProductReleaseTests(product.Id, new() { Intermediate = intermediate, Bulk = bulk, Finished = finished, Reason = reason, SeenNumber = seen }, person.Id);

    private async Task Grant(string key)
    {
        var role = new Role { Id = Guid.NewGuid(), Name = "QA" };
        var claim = new IdentityRoleClaim<Guid> { Id = 1, RoleId = role.Id, ClaimType = AppConstants.Permission, ClaimValue = key };
        db.AddRange(role, claim, new PermissionType { Id = Guid.NewGuid(), Key = key, RoleClaimId = claim.Id, Type = "Access" });
        db.UserRoles.Add(new() { UserId = person.Id, RoleId = role.Id });
        await db.SaveChangesAsync();
    }

    private async Task<ProductAnalyticalRawData> AddDocument(TestStage stage, bool verified = true)
    {
        var document = new ProductAnalyticalRawData { Id = Guid.NewGuid(), ProductStandardTestProcedure = stp, Stage = stage, IsVerified = verified,
            AnalysisType = AnalysisType.Chemical, Form = new Form { Id = Guid.NewGuid(), Name = "Worksheet" } };
        db.Add(document);
        await db.SaveChangesAsync();
        return document;
    }

    private async Task AddStep(ProductAnalyticalRawData document, bool critical = true, bool byRole = false)
    {
        var step = new Route { Id = Guid.NewGuid(), ProductId = product.Id, Operation = new Operation { Id = Guid.NewGuid(), Name = "Sampling" }, IsCritical = critical };
        if (byRole) step.ResponsibleRoles.Add(new() { Id = Guid.NewGuid(), Role = new Role { Id = Guid.NewGuid(), Name = "Sampler" }, Action = OperationAction.Atr, ProductAnalyticalRawData = document });
        else step.ResponsibleUsers.Add(new() { Id = Guid.NewGuid(), UserId = person.Id, Action = OperationAction.Atr, ProductAnalyticalRawData = document });
        db.Add(step);
        await db.SaveChangesAsync();
    }

    private async Task<ProductionActivityStep> AddProductionStep()
    {
        var step = new ProductionActivityStep { Id = Guid.NewGuid(), Operation = new Operation { Id = Guid.NewGuid(), Name = "Mixing" },
            ProductionActivity = new ProductionActivity { Id = Guid.NewGuid(), ProductionScheduleProductId = Guid.NewGuid() } };
        db.Add(step);
        await db.SaveChangesAsync();
        return step;
    }
}

public sealed class ProductReleaseTestsPostgresFactAttribute : FactAttribute
{
    public const string Variable = "ORYX_RELEASE_TESTS_TEST_CONNECTION";
    public ProductReleaseTestsPostgresFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(Variable))) Skip = $"Set {Variable} to a PostgreSQL server to run this test.";
    }
}
