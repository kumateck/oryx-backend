using SHARED;
using APP.Utils;
using APP.Tests.Rnd;
using APP.Mapper;
using APP.Repository;
using AutoMapper;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.RndAnalyticalMethods;
using DOMAIN.Entities.RndProjects;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SHARED.Services.Identity;
using Xunit;

namespace APP.Tests.Repository;

file class NoCurrentUserService : ICurrentUserService
{
    public Guid? UserId => null;
    public Guid? DepartmentId => null;
    public string DepartmentType => string.Empty;
}

public class RndAnalyticalMethodRepositoryTests
{
    private static ApplicationDbContext CreateContext() =>
        new(
            new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options,
            new NoCurrentUserService()
        );

    private static IMapper CreateMapper()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHttpContextAccessor();
        services.AddAutoMapper(cfg => { }, typeof(OryxMapper));
        return services.BuildServiceProvider().GetRequiredService<IMapper>();
    }

    private static RndAnalyticalMethodRepository CreateRepository(ApplicationDbContext context) =>
        new(context, CreateMapper(), new APP.Tests.Rnd.RndTestSignatures());

    private static async Task<(Guid projectId, Guid materialId)> SeedProjectAndMaterial(
        ApplicationDbContext context,
        bool approved = true
    )
    {
        var project = new RndProject
        {
            Id = Guid.NewGuid(),
            Code = "RND-2026-0001",
            Title = "Test project",
            DepartmentId = Guid.NewGuid(),
            RequestedById = Guid.NewGuid(),
            Status = RndProjectStatus.InDevelopment,
            Approved = approved,
        };
        var material = new Material { Id = Guid.NewGuid() };
        context.AddRange(project, material);
        await context.SaveChangesAsync();
        return (project.Id, material.Id);
    }

    private static CreateRndAnalyticalMethodRequest BuildRequest(Guid? materialId, Guid? productId) =>
        new()
        {
            MaterialId = materialId,
            ProductId = productId,
            MethodName = "Assay by HPLC",
            Description = "Reverse-phase HPLC assay method.",
            Purpose = "Release and stability assay",
            Technique = "HPLC",
            Requirements = [new RndMethodRequirementRequest { Name = "Accuracy", Criterion = "98 to 102%", Lower = 98, Upper = 102, Unit = "%" }],
        };

    [Fact]
    public async Task CreateMethod_rejects_pending_project()
    {
        await using var context = CreateContext();
        var (projectId, materialId) = await SeedProjectAndMaterial(context, approved: false);
        var repository = CreateRepository(context);

        var result = await repository.CreateMethod(projectId, BuildRequest(materialId, null), Guid.NewGuid());

        Assert.True(result.IsFailure);
        Assert.Equal("Approval.Required", result.Error.Code);
        Assert.Empty(context.RndAnalyticalMethods);
    }

    [Fact]
    public async Task CreateMethod_rejects_neither_material_nor_product_set()
    {
        await using var context = CreateContext();
        var (projectId, _) = await SeedProjectAndMaterial(context);
        var repository = CreateRepository(context);

        var result = await repository.CreateMethod(projectId, BuildRequest(null, null), Guid.NewGuid());

        Assert.True(result.IsFailure);
    }

    [Fact]
    public async Task CreateMethod_rejects_both_material_and_product_set()
    {
        await using var context = CreateContext();
        var (projectId, materialId) = await SeedProjectAndMaterial(context);
        var product = new Product { Id = Guid.NewGuid() };
        context.Products.Add(product);
        await context.SaveChangesAsync();
        var repository = CreateRepository(context);

        var result = await repository.CreateMethod(
            projectId,
            BuildRequest(materialId, product.Id),
            Guid.NewGuid()
        );

        Assert.True(result.IsFailure);
    }

    [Fact]
    public async Task CreateMethod_rejects_nonexistent_material()
    {
        await using var context = CreateContext();
        var (projectId, _) = await SeedProjectAndMaterial(context);
        var repository = CreateRepository(context);

        var result = await repository.CreateMethod(
            projectId,
            BuildRequest(Guid.NewGuid(), null),
            Guid.NewGuid()
        );

        Assert.True(result.IsFailure);
    }

    [Fact]
    public async Task CreateMethod_defaults_to_draft()
    {
        await using var context = CreateContext();
        var (projectId, materialId) = await SeedProjectAndMaterial(context);
        var repository = CreateRepository(context);

        var result = await repository.CreateMethod(projectId, BuildRequest(materialId, null), Guid.NewGuid());

        Assert.True(result.IsSuccess);
        var method = await context.RndAnalyticalMethods.SingleAsync(m => m.Id == result.Value);
        Assert.Equal(RndAnalyticalMethodStatus.Draft, method.Status);
        Assert.Equal(materialId, method.MaterialId);
        Assert.Null(method.ProductId);
    }

    [Fact]
    public async Task UpdateMethod_fails_once_out_of_draft()
    {
        await using var context = CreateContext();
        var (projectId, materialId) = await SeedProjectAndMaterial(context);
        var repository = CreateRepository(context);
        var created = await repository.CreateMethod(projectId, BuildRequest(materialId, null), Guid.NewGuid());
        Assert.True((await repository.UpdateStatus(
            created.Value,
            new UpdateRndAnalyticalMethodStatusRequest { Status = RndAnalyticalMethodStatus.UnderValidation },
            await RndTestPeople.Add(context, PermissionKeys.CanEditRndAnalyticalMethod)
        )).IsSuccess);

        var result = await repository.UpdateMethod(
            created.Value,
            BuildRequest(materialId, null),
            Guid.NewGuid()
        );

        Assert.True(result.IsFailure);
    }

    [Fact]
    public async Task UpdateStatus_rejects_skipping_straight_to_validated()
    {
        await using var context = CreateContext();
        var (projectId, materialId) = await SeedProjectAndMaterial(context);
        var repository = CreateRepository(context);
        var created = await repository.CreateMethod(projectId, BuildRequest(materialId, null), Guid.NewGuid());

        var result = await repository.UpdateStatus(
            created.Value,
            new UpdateRndAnalyticalMethodStatusRequest { Status = RndAnalyticalMethodStatus.Validated },
            Guid.NewGuid()
        );

        Assert.True(result.IsFailure);
    }

    [Fact]
    public async Task A_method_is_validated_by_someone_who_did_not_record_its_results_once_every_requirement_is_met()
    {
        await using var context = CreateContext();
        var (projectId, materialId) = await SeedProjectAndMaterial(context);
        var repository = CreateRepository(context);
        string[] keys = [PermissionKeys.CanEditRndAnalyticalMethod, PermissionKeys.CanRecordRndMethodResult, PermissionKeys.CanValidateRndAnalyticalMethod];
        var scientist = await RndTestPeople.Add(context, keys);
        var validator = await RndTestPeople.Add(context, keys);
        var method = (await repository.CreateMethod(projectId, BuildRequest(materialId, null), scientist)).Value;
        var requirement = (await context.RndMethodRequirements.SingleAsync()).Id;
        Task<Result<Guid>> Record(decimal value, string correction = null!) => repository.RecordResult(method, requirement,
            new RecordRndMethodResultRequest { Value = value, RawDataReference = "NB-2 p.7", CorrectionReason = correction }, scientist);
        Task<Result> Validate(Guid by, string password = "right") => repository.Validate(method, new ValidateRndAnalyticalMethodRequest { Password = password }, by);

        Assert.Equal("RndAnalyticalMethod.Status", (await Record(100)).Errors.Single().Code);
        Assert.True((await repository.UpdateStatus(method, new UpdateRndAnalyticalMethodStatusRequest { Status = RndAnalyticalMethodStatus.UnderValidation }, scientist)).IsSuccess);
        Assert.Equal("RndAnalyticalMethod.Open", (await Validate(validator)).Errors.Single().Code);
        Assert.True((await Record(97)).IsSuccess);
        Assert.Equal("RndAnalyticalMethod.Open", (await Validate(validator)).Errors.Single().Code);
        Assert.Equal("RndAnalyticalMethod.Correction", (await Record(99)).Errors.Single().Code);
        Assert.True((await Record(99, "The standard was prepared again.")).IsSuccess);
        Assert.Equal("RndAnalyticalMethod.ValidateOwn", (await Validate(scientist)).Errors.Single().Code);
        Assert.Equal("Test.Password", (await Validate(validator, "wrong")).Errors.Single().Code);
        Assert.Equal("RndTrial.Permission", (await Validate(await RndTestPeople.Add(context))).Errors.Single().Code);
        Assert.True((await Validate(validator)).IsSuccess);

        var saved = await context.RndAnalyticalMethods.SingleAsync(m => m.Id == method);
        Assert.Equal(RndAnalyticalMethodStatus.Validated, saved.Status);
        Assert.Equal(validator, saved.ValidatedById);
        Assert.NotNull(saved.ValidatedAt);
        Assert.Equal([97m, 99m], await context.RndMethodResults.OrderBy(item => item.EntryNumber).Select(item => item.Value!.Value).ToListAsync());
        Assert.Single(context.RndSignatures);
    }
}
