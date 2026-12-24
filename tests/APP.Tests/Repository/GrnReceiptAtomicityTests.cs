using APP.Mapper;
using APP.Repository;
using AutoMapper;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Checklists;
using DOMAIN.Entities.Grns;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.Warehouses;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using SHARED;
using SHARED.Services.Identity;
using Xunit;

namespace APP.Tests.Repository;

/// <summary>A goods receipt saves the GRN and its batches' move to quarantine together, or saves nothing.</summary>
public sealed class GrnReceiptAtomicityTests
{
    private const string Variable = "ORYX_GRN_RECEIPT_TEST_CONNECTION";
    private const string Database = "oryx_grn_receipt_test";

    private sealed class PostgresFactAttribute : FactAttribute
    {
        public PostgresFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(Variable)))
                Skip = $"Set {Variable} to a disposable local PostgreSQL database named {Database}.";
        }
    }

    private sealed class Actor : ICurrentUserService
    {
        public Guid? UserId => null;
        public Guid? DepartmentId => null;
        public string DepartmentType => "";
    }

    private sealed record Seeded(Guid BatchId, Guid DistributedMaterialId);

    private static DbContextOptions<ApplicationDbContext> InMemory() =>
        new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;

    private static async Task<DbContextOptions<ApplicationDbContext>> Postgres()
    {
        var connection = Environment.GetEnvironmentVariable(Variable)!;
        var parsed = new NpgsqlConnectionStringBuilder(connection);
        if (parsed.Host is not ("127.0.0.1" or "localhost") || parsed.Database != Database)
            throw new InvalidOperationException("Only the dedicated local GRN receipt database is permitted.");
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(connection).Options;
        await using var db = Context(options);
        await db.Database.EnsureDeletedAsync();
        await db.Database.EnsureCreatedAsync();
        return options;
    }

    private static ApplicationDbContext Context(DbContextOptions<ApplicationDbContext> options) => new(options, new Actor());

    private static async Task<Seeded> Seed(DbContextOptions<ApplicationDbContext> options)
    {
        await using var db = Context(options);
        var unit = new UnitOfMeasure { Id = Guid.NewGuid(), Name = "Kilogram", Symbol = "kg" };
        var material = new Material { Id = Guid.NewGuid(), Code = "RM-TEST", Name = "Test material", Kind = MaterialKind.Raw };
        var distributed = new DistributedRequisitionMaterial
        {
            Id = Guid.NewGuid(), MaterialId = material.Id, UoMId = unit.Id, Quantity = 25,
            Status = DistributedRequisitionMaterialStatus.Checked,
        };
        var checklist = new Checklist
        {
            Id = Guid.NewGuid(), MaterialId = material.Id, DistributedRequisitionMaterialId = distributed.Id,
        };
        var batch = new MaterialBatch
        {
            Id = Guid.NewGuid(), MaterialId = material.Id, ChecklistId = checklist.Id, UoMId = unit.Id,
            BatchNumber = "LOT-TEST", TotalQuantity = 25, Status = BatchStatus.Received,
        };
        db.AddRange(unit, material, distributed, checklist, batch);
        await db.SaveChangesAsync();
        return new Seeded(batch.Id, distributed.Id);
    }

    private static async Task<Result<Guid>> Receive(DbContextOptions<ApplicationDbContext> options, params Guid[] batchIds)
    {
        await using var db = Context(options);
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(db);
        services.AddAutoMapper(_ => { }, typeof(OryxMapper));
        await using var provider = services.BuildServiceProvider();
        var repository = new WarehouseRepository(db, provider.GetRequiredService<IMapper>(), null!,
            NullLogger<WarehouseRepository>.Instance);
        var ids = batchIds.ToList();
        return await repository.CreateGrn(new CreateGrnRequest { GrnNumber = "GRN-TEST", MaterialBatchIds = ids }, ids);
    }

    private static async Task AssertNothingReceived(DbContextOptions<ApplicationDbContext> options, Seeded seeded)
    {
        await using var db = Context(options);
        Assert.Empty(await db.Grns.IgnoreQueryFilters().ToListAsync());
        var batch = await db.MaterialBatches.IgnoreAutoIncludes().SingleAsync(b => b.Id == seeded.BatchId);
        Assert.Null(batch.GrnId);
        Assert.Equal(BatchStatus.Received, batch.Status);
        var distributed = await db.DistributedRequisitionMaterials.IgnoreAutoIncludes()
            .SingleAsync(d => d.Id == seeded.DistributedMaterialId);
        Assert.Equal(DistributedRequisitionMaterialStatus.Checked, distributed.Status);
        Assert.Null(distributed.GrnGeneratedAt);
    }

    private static async Task NormalReceipt(DbContextOptions<ApplicationDbContext> options)
    {
        var seeded = await Seed(options);

        var result = await Receive(options, seeded.BatchId);

        Assert.True(result.IsSuccess);
        await using var db = Context(options);
        var grn = await db.Grns.IgnoreAutoIncludes().SingleAsync();
        Assert.Equal(result.Value, grn.Id);
        Assert.Equal("GRN-TEST", grn.GrnNumber);
        var batch = await db.MaterialBatches.IgnoreAutoIncludes().SingleAsync(b => b.Id == seeded.BatchId);
        Assert.Equal(grn.Id, batch.GrnId);
        Assert.Equal(BatchStatus.Quarantine, batch.Status);
        var distributed = await db.DistributedRequisitionMaterials.IgnoreAutoIncludes()
            .SingleAsync(d => d.Id == seeded.DistributedMaterialId);
        Assert.Equal(DistributedRequisitionMaterialStatus.GrnGenerated, distributed.Status);
        Assert.NotNull(distributed.GrnGeneratedAt);
    }

    private static async Task MissingBatch(DbContextOptions<ApplicationDbContext> options)
    {
        var seeded = await Seed(options);

        var result = await Receive(options, seeded.BatchId, Guid.NewGuid());

        Assert.True(result.IsFailure);
        Assert.Equal("MaterialBatch.NotFound", result.Error.Code);
        await AssertNothingReceived(options, seeded);
    }

    [Fact]
    public Task Normal_receipt_moves_its_batches_to_quarantine() => NormalReceipt(InMemory());

    [Fact]
    public Task Missing_batch_leaves_no_grn_and_no_changed_batch() => MissingBatch(InMemory());

    [PostgresFact]
    public async Task Normal_receipt_is_committed_on_postgres() => await NormalReceipt(await Postgres());

    [PostgresFact]
    public async Task Missing_batch_leaves_nothing_on_postgres() => await MissingBatch(await Postgres());

    [PostgresFact]
    public async Task Failing_batch_save_rolls_back_the_grn()
    {
        var options = await Postgres();
        var seeded = await Seed(options);
        await using (var db = Context(options))
            // The GRN insert succeeds; the database then refuses the batches' update.
            await db.Database.ExecuteSqlRawAsync(
                """ALTER TABLE "MaterialBatches" ADD CONSTRAINT refuse_receipt CHECK ("GrnId" IS NULL)""");

        var failure = await Assert.ThrowsAsync<DbUpdateException>(() => Receive(options, seeded.BatchId));

        Assert.Equal("refuse_receipt", Assert.IsType<PostgresException>(failure.InnerException).ConstraintName);
        await AssertNothingReceived(options, seeded);
    }
}
