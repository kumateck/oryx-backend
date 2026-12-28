using APP.Tests.Authorization;
using APP.Utils;
using APP.Mapper;
using APP.Repository;
using AutoMapper;
using DOMAIN.Entities.AnalyticalTestRequests;
using DOMAIN.Entities.Forms;
using DOMAIN.Entities.ProductAnalyticalRawData;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.Products.Production;
using DOMAIN.Entities.ProductionSchedules;
using DOMAIN.Entities.ProductStandardTestProcedures;
using DOMAIN.Entities.QualityRoutines;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SHARED.Services.Identity;
using Xunit;

namespace APP.Tests.Repository;

/// <summary>A batch holds one analytical test request per production step, not one per stage.</summary>
public sealed class AnalyticalTestRequestDuplicateTests
{
    [Fact]
    public async Task A_weight_based_fill_accepts_grams_and_rejects_volume()
    {
        await using var db = NewContext();
        var seed = await Seed(db, TestStage.Bulk, false);
        var request = Request(seed, seed.BulkStep);
        request.FilledMeasurement = new(30, "ml");
        Assert.True((await Repository(db).CreateAnalyticalTestRequest(request)).IsFailure);
        request.FilledMeasurement = new(30, "g");
        var result = await Repository(db).CreateAnalyticalTestRequest(request);
        Assert.True(result.IsSuccess);
        Assert.Equal("30 g", (await db.AnalyticalTestRequests.SingleAsync(item => item.Id == result.Value)).Filled);
    }

    [Fact]
    public async Task A_step_can_request_a_stage_another_step_already_requested()
    {
        await using var db = NewContext();
        var seed = await Seed(db, existingStage: TestStage.Bulk, deleted: false);

        var result = await Repository(db).CreateAnalyticalTestRequest(Request(seed, seed.BulkStep));

        Assert.True(result.IsSuccess);
        Assert.Equal(2, await db.AnalyticalTestRequests.CountAsync(item => item.Stage == TestStage.Bulk));
    }

    [Fact]
    public async Task A_step_cannot_raise_a_second_request()
    {
        await using var db = NewContext();
        var seed = await Seed(db, existingStage: TestStage.Bulk, deleted: false);

        var result = await Repository(db).CreateAnalyticalTestRequest(Request(seed, seed.GranulesStep));

        Assert.True(result.IsFailure);
        Assert.Equal("This step already has an analytical test request.", result.Errors.Single().Description);
        Assert.Equal(1, await db.AnalyticalTestRequests.CountAsync());
    }

    [Fact]
    public async Task A_deleted_request_does_not_block_its_step()
    {
        await using var db = NewContext();
        var seed = await Seed(db, existingStage: TestStage.Bulk, deleted: true);

        var result = await Repository(db).CreateAnalyticalTestRequest(Request(seed, seed.GranulesStep));

        Assert.True(result.IsSuccess);
    }

    private sealed record Seeded(Guid Batch, Guid ScheduleProduct, Guid GranulesStep, Guid BulkStep);

    /// <summary>A released request raised at Bulk by the granules step, as when the procedure was set wrongly at batch start.</summary>
    private static async Task<Seeded> Seed(ApplicationDbContext db, TestStage existingStage, bool deleted)
    {
        await MeasurementGrant.Allow(db, db.CurrentActorId!.Value, PermissionKeys.CanUpdateProductionStep);
        var product = new Product { Id = Guid.NewGuid(), Name = "Test product", BaseUoM = new DOMAIN.Entities.Base.UnitOfMeasure { Id = Guid.NewGuid(), Name = "Milligram", Symbol = "mg" } };
        var stp = new ProductStandardTestProcedure { Id = Guid.NewGuid(), StpNumber = "QCD/STP/FP/005", Product = product };
        var form = new Form { Id = Guid.NewGuid(), Name = "Bulk worksheet" };
        var scheduleProduct = new ProductionScheduleProduct
        {
            Id = Guid.NewGuid(), Product = product, ProductionSchedule = new ProductionSchedule { Id = Guid.NewGuid() }
        };
        var batch = new BatchManufacturingRecord { Id = Guid.NewGuid() };
        var granules = new ProductionActivityStep { Id = Guid.NewGuid(), Order = 6 };
        var bulk = new ProductionActivityStep { Id = Guid.NewGuid(), Order = 10 };
        db.AddRange(product, stp, form, scheduleProduct, batch, granules, bulk,
            new ProductAnalyticalRawData
            {
                Id = Guid.NewGuid(), LegacySpecNumber = "SPC-1", Stage = TestStage.Bulk, AnalysisType = AnalysisType.Chemical,
                IsVerified = true, ProductStandardTestProcedure = stp, Form = form
            },
            new AnalyticalTestRequest
            {
                Id = Guid.NewGuid(), Stage = existingStage, Status = AnalyticalTestStatus.Released,
                BatchManufacturingRecordId = batch.Id, ProductionScheduleProductId = scheduleProduct.Id,
                ProductionActivityStepId = granules.Id, StateId = Guid.NewGuid(),
                DeletedAt = deleted ? DateTime.UtcNow : null
            });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        return new Seeded(batch.Id, scheduleProduct.Id, granules.Id, bulk.Id);
    }

    private static CreateAnalyticalTestRequest Request(Seeded seed, Guid step) => new()
    {
        BatchManufacturingRecordId = seed.Batch, ProductionScheduleProductId = seed.ScheduleProduct,
        ProductionActivityStepId = step, Stage = TestStage.Bulk, StateId = Guid.NewGuid(), Filled = "100"
    };

    private static AnalyticalTestRequestRepository Repository(ApplicationDbContext db) =>
        new(db, new ServiceCollection().AddLogging().AddAutoMapper(configure => { }, typeof(OryxMapper))
            .BuildServiceProvider().GetRequiredService<IMapper>(), null!);

    private static ApplicationDbContext NewContext() => new(
        new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options,
        new Reader());

    private sealed class Reader : ICurrentUserService
    {
        public Guid? UserId { get; } = Guid.NewGuid();
        public Guid? DepartmentId => null;
        public string DepartmentType => "";
    }
}
