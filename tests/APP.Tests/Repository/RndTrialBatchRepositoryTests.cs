using APP.Mapper;
using APP.Repository;
using AutoMapper;
using DOMAIN.Entities.RndFormulations;
using DOMAIN.Entities.RndProjects;
using DOMAIN.Entities.RndTrialBatches;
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

public class RndTrialBatchRepositoryTests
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

    private static readonly Guid Kilogram = Guid.NewGuid();
    private static readonly Guid Tablets = Guid.NewGuid();

    private static RndTrialBatchRepository CreateRepository(ApplicationDbContext context) =>
        new(context, CreateMapper());

    private static async Task<(RndProject projectA, RndFormulation formulationA, RndProject projectB)> SeedTwoProjects(
        ApplicationDbContext context
    )
    {
        var projectA = new RndProject
        {
            Id = Guid.NewGuid(),
            Code = "RND-2026-0001",
            Title = "Project A",
            RequestedById = Guid.NewGuid(),
            Status = RndProjectStatus.InDevelopment,
            Approved = true,
        };
        var projectB = new RndProject
        {
            Id = Guid.NewGuid(),
            Code = "RND-2026-0002",
            Title = "Project B",
            RequestedById = Guid.NewGuid(),
            Status = RndProjectStatus.InDevelopment,
            Approved = true,
        };
        var formulationA = new RndFormulation
        {
            Id = Guid.NewGuid(),
            RndProjectId = projectA.Id,
            Version = 1,
            Status = RndFormulationStatus.Draft,
        };
        context.AddRange(projectA, projectB, formulationA, new DOMAIN.Entities.Base.UnitOfMeasure { Id = Kilogram, Name = "Kilogram", Symbol = "kg" },
            new DOMAIN.Entities.Warehouses.Warehouse
            {
                Id = Guid.NewGuid(), Name = "Raw store", Type = DOMAIN.Entities.Warehouses.WarehouseType.RawMaterialStorage,
                Department = new DOMAIN.Entities.Departments.Department { Id = Tablets, Name = "Tablets" },
            });
        await context.SaveChangesAsync();
        return (projectA, formulationA, projectB);
    }

    [Fact]
    public async Task CreateTrialBatch_rejects_formulation_from_a_different_project()
    {
        await using var context = CreateContext();
        var (_, formulationA, projectB) = await SeedTwoProjects(context);
        var repository = CreateRepository(context);

        var result = await repository.CreateTrialBatch(
            projectB.Id,
            new CreateRndTrialBatchRequest { RndFormulationId = formulationA.Id, BatchSize = 1, BatchSizeUoMId = Kilogram, DepartmentId = Tablets },
            Guid.NewGuid()
        );

        Assert.True(result.IsFailure);
    }

    [Fact]
    public async Task CreateTrialBatch_rejects_pending_project()
    {
        await using var context = CreateContext();
        var (project, formulation, _) = await SeedTwoProjects(context);
        project.Approved = false;
        await context.SaveChangesAsync();

        var result = await CreateRepository(context).CreateTrialBatch(
            project.Id,
            new CreateRndTrialBatchRequest { RndFormulationId = formulation.Id, BatchSize = 1, BatchSizeUoMId = Kilogram, DepartmentId = Tablets },
            Guid.NewGuid()
        );

        Assert.True(result.IsFailure);
        Assert.Equal("Approval.Required", result.Error.Code);
        Assert.Empty(context.RndTrialBatches);
    }

    [Fact]
    public async Task CreateTrialBatch_generates_sequential_code()
    {
        await using var context = CreateContext();
        var (projectA, formulationA, _) = await SeedTwoProjects(context);
        var repository = CreateRepository(context);

        var first = await repository.CreateTrialBatch(
            projectA.Id,
            new CreateRndTrialBatchRequest { RndFormulationId = formulationA.Id, BatchSize = 1, BatchSizeUoMId = Kilogram, DepartmentId = Tablets },
            Guid.NewGuid()
        );
        var second = await repository.CreateTrialBatch(
            projectA.Id,
            new CreateRndTrialBatchRequest { RndFormulationId = formulationA.Id, BatchSize = 1, BatchSizeUoMId = Kilogram, DepartmentId = Tablets },
            Guid.NewGuid()
        );

        Assert.True(first.IsSuccess);
        Assert.True(second.IsSuccess);
        var firstBatch = await context.RndTrialBatches.SingleAsync(b => b.Id == first.Value);
        var secondBatch = await context.RndTrialBatches.SingleAsync(b => b.Id == second.Value);
        var year = DateTime.UtcNow.Year;
        Assert.Equal($"TRB-{year}-0001", firstBatch.BatchCode);
        Assert.Equal($"TRB-{year}-0002", secondBatch.BatchCode);
        Assert.Equal(RndTrialBatchStatus.Planned, firstBatch.Status);
    }
}
