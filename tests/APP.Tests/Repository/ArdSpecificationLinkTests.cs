using APP.Repository;
using APP.Tests.Costing;
using AutoMapper;
using DOMAIN.Entities.AnalyticalTestRequests;
using DOMAIN.Entities.Forms;
using DOMAIN.Entities.MaterialARD;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.MaterialSpecifications;
using DOMAIN.Entities.MaterialStandardTestProcedures;
using DOMAIN.Entities.ProductAnalyticalRawData;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.ProductSpecifications;
using DOMAIN.Entities.ProductStandardTestProcedures;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using SHARED.Services.Identity;
using Xunit;

namespace APP.Tests.Repository;

/// <summary>A worksheet's specification number is the one on its linked specification, whatever anyone typed.</summary>
public sealed class ArdSpecificationLinkTests
{
    [Fact]
    public async Task Renumbering_one_stage_changes_only_that_stages_worksheet()
    {
        await using var f = await Fixture.Create();
        await f.CreateArd(TestStage.Bulk); await f.CreateArd(TestStage.Finished);

        var result = await f.Specifications.UpdateProductSpecification(f.Bulk.Id, Revise("SPC/B/009", TestStage.Bulk));

        Assert.True(result.IsSuccess);
        Assert.Equal("SPC/B/009", await f.Number(TestStage.Bulk));
        Assert.Equal("SPC/FP/003", await f.Number(TestStage.Finished));
    }

    [Fact]
    public async Task A_typed_number_is_ignored_on_create_and_edit()
    {
        await using var f = await Fixture.Create();
        var id = await f.CreateArd(TestStage.Finished, "SPC/B/001");
        Assert.Equal("SPC/FP/003", await f.Number(TestStage.Finished));

        var edited = await f.Ards.UpdateAnalyticalRawData(id, f.Request(TestStage.Finished, "typed by hand"));

        Assert.True(edited.IsSuccess);
        Assert.Equal("SPC/FP/003", await f.Number(TestStage.Finished));
        Assert.Equal("SPC/FP/003", (await f.Ards.GetAnalyticalRawData(id)).Value.SpecNumber);
        Assert.Equal("SPC/FP/003", Assert.Single((await f.Ards.GetAnalyticalRawDataByProduct(f.Product.Id)).Value).SpecNumber);
    }

    [Fact]
    public async Task A_worksheet_needs_a_specification_for_its_stage()
    {
        await using var f = await Fixture.Create();

        var result = await f.Ards.CreateAnalyticalRawData(f.Request(TestStage.Intermediate, "SPC/FP/003"));

        Assert.Equal("ProductArd.Specification", Assert.Single(result.Errors).Code);
        Assert.Empty(await f.Db.ProductAnalyticalRawData.ToListAsync());
    }

    [Fact]
    public async Task A_linked_specification_cannot_be_deleted_or_moved_to_another_stage()
    {
        await using var f = await Fixture.Create();
        await f.CreateArd(TestStage.Finished);

        var deleted = await f.Specifications.DeleteProductSpecification(f.Finished.Id, Guid.NewGuid());
        var moved = await f.Specifications.UpdateProductSpecification(f.Finished.Id, Revise("SPC/FP/003", TestStage.Intermediate));

        Assert.Equal("ProductSpecification.LinkedToArd", Assert.Single(deleted.Errors).Code);
        Assert.Equal("ProductSpecification.StageInUse", Assert.Single(moved.Errors).Code);
    }

    [Fact]
    public async Task A_stage_keeps_one_specification_and_a_shared_number_at_another_stage_is_left_alone()
    {
        await using var f = await Fixture.Create();
        var second = await f.Specifications.CreateProductSpecification(new CreateProductSpecificationRequest
        {
            ProductIds = [f.Product.Id], SpecificationNumber = "SPC/FP/099", RevisionNumber = "01", SupersedesNumber = "None",
            TestStage = TestStage.Finished, FormId = f.Form.Id, DueDate = DateTime.UtcNow.AddDays(1),
        });
        Assert.Equal("ProductSpecification.StageExists", Assert.Single(second.Errors).Code);

        var elsewhere = new ProductSpecification { Id = Guid.NewGuid(), ProductId = Guid.NewGuid(), SpecificationNumber = f.Bulk.SpecificationNumber,
            RevisionNumber = "01", SupersedesNumber = "None", TestStage = TestStage.Intermediate, FormId = f.Form.Id };
        f.Db.ProductSpecifications.Add(elsewhere); await f.Db.SaveChangesAsync();
        Assert.True((await f.Specifications.UpdateProductSpecification(f.Bulk.Id, Revise("SPC/B/009", TestStage.Bulk))).IsSuccess);
        var untouched = await f.Db.ProductSpecifications.AsNoTracking().SingleAsync(spec => spec.Id == elsewhere.Id);
        Assert.Equal(("SPC/B/001", TestStage.Intermediate), (untouched.SpecificationNumber, untouched.TestStage));
    }

    [Fact]
    public async Task An_older_worksheet_without_a_specification_keeps_its_number_until_one_is_created()
    {
        await using var f = await Fixture.Create();
        f.Db.ProductAnalyticalRawData.Add(new ProductAnalyticalRawData { Id = Guid.NewGuid(), StpId = f.Stp.Id, FormId = f.Form.Id,
            Stage = TestStage.Intermediate, LegacySpecNumber = "OLD/IPC/1" });
        await f.Db.SaveChangesAsync();
        Assert.Equal("OLD/IPC/1", await f.Number(TestStage.Intermediate));

        var created = await f.Specifications.CreateProductSpecification(new CreateProductSpecificationRequest
        {
            ProductIds = [f.Product.Id], SpecificationNumber = "SPC/IPC/001", RevisionNumber = "01", SupersedesNumber = "None",
            TestStage = TestStage.Intermediate, FormId = f.Form.Id, DueDate = DateTime.UtcNow.AddDays(1),
        });

        Assert.True(created.IsSuccess, string.Join("; ", created.Errors?.Select(error => error.Description) ?? []));
        Assert.Equal("SPC/IPC/001", await f.Number(TestStage.Intermediate));
    }

    [Fact]
    public async Task A_material_worksheet_follows_its_materials_specification()
    {
        await using var f = await Fixture.Create();
        var material = new Material { Id = Guid.NewGuid(), Name = "Foil", Code = "PM-1", Kind = MaterialKind.Package };
        var stp = new MaterialStandardTestProcedure { Id = Guid.NewGuid(), StpNumber = "STP-P", MaterialId = material.Id };
        var spec = new MaterialSpecification { Id = Guid.NewGuid(), SpecificationNumber = "SP-P", RevisionNumber = "01", SupersedesNumber = "None", MaterialId = material.Id, FormId = f.Form.Id };
        f.Db.AddRange(material, stp, spec); await f.Db.SaveChangesAsync();
        var ards = new MaterialAnalyticalRawDataRepository(f.Db, f.Mapper);

        var created = await ards.CreateAnalyticalRawData(new CreateMaterialAnalyticalRawDataRequest
            { StpId = stp.Id, FormId = f.Form.Id, MaterialId = material.Id, SpecNumber = "typed by hand" });
        Assert.True(created.IsSuccess);
        Assert.Equal("SP-P", (await ards.GetAnalyticalRawData(created.Value)).Value.SpecNumber);

        var revised = await new MaterialSpecificationRepository(f.Db, f.Mapper).UpdateMaterialSpecification(spec.Id, new UpdateMaterialSpecificationRequest
            { SpecificationNumber = "SP-P2", RevisionNumber = "02", SupersedesNumber = "01", FormId = f.Form.Id, RevisionReason = "Renumbered by QA." });
        Assert.True(revised.IsSuccess);
        f.Db.ChangeTracker.Clear();
        Assert.Equal("SP-P2", (await ards.GetAnalyticalRawDataByMaterial(material.Id)).Value.SpecNumber);
    }

    [CostingPostgresFact]
    public async Task The_migration_links_each_worksheet_to_the_one_specification_it_can_belong_to()
    {
        await OnPostgres(async (db, _) =>
        {
            await db.Database.ExecuteSqlRawAsync("""
                CREATE TABLE "ProductStandardTestProcedures" ("Id" uuid PRIMARY KEY, "ProductId" uuid);
                CREATE TABLE "ProductSpecifications" ("Id" uuid PRIMARY KEY, "ProductId" uuid, "TestStage" int, "SpecificationNumber" text, "DeletedAt" timestamptz);
                CREATE TABLE "ProductAnalyticalRawData" ("Id" uuid PRIMARY KEY, "StpId" uuid, "Stage" int, "SpecNumber" text, "DeletedAt" timestamptz);
                CREATE TABLE "MaterialStandardTestProcedures" ("Id" uuid PRIMARY KEY, "MaterialId" uuid);
                CREATE TABLE "MaterialSpecifications" ("Id" uuid PRIMARY KEY, "MaterialId" uuid, "SpecificationNumber" text, "DeletedAt" timestamptz);
                CREATE TABLE "MaterialAnalyticalRawData" ("Id" uuid PRIMARY KEY, "StpId" uuid, "SpecNumber" text, "DeletedAt" timestamptz);
                CREATE TABLE "__EFMigrationsHistory" ("MigrationId" varchar(150) PRIMARY KEY, "ProductVersion" varchar(32) NOT NULL);
                CREATE FUNCTION u(n int) RETURNS uuid LANGUAGE sql IMMUTABLE AS $$ SELECT lpad(n::text, 32, '0')::uuid $$;
                INSERT INTO "ProductStandardTestProcedures" VALUES (u(1), u(100)), (u(2), u(200));
                INSERT INTO "ProductSpecifications" VALUES
                    (u(11), u(100), 1, 'NME/B/SPC/001', NULL), (u(12), u(100), 2, 'NMP/FP/SPC/003', NULL), (u(13), u(100), 2, 'NMP/FP/SPC/003', now()),
                    (u(21), u(200), 2, 'A', NULL), (u(22), u(200), 2, 'B', NULL);
                INSERT INTO "ProductAnalyticalRawData" VALUES
                    (u(1001), u(1), 1, 'NME/B/SPC/001 ', NULL), (u(1002), u(1), 2, 'NME/B/SPC/001', NULL),
                    (u(1003), u(2), 2, 'B', NULL), (u(1004), u(2), 2, 'neither', NULL), (u(1005), u(2), 0, 'no stage specification', NULL);
                INSERT INTO "MaterialStandardTestProcedures" VALUES (u(3), u(300)), (u(4), u(400));
                INSERT INTO "MaterialSpecifications" VALUES (u(31), u(300), 'M', NULL);
                INSERT INTO "MaterialAnalyticalRawData" VALUES (u(2001), u(3), 'wrong', NULL), (u(2002), u(4), 'PM/SPC/PM/003', NULL);
                """);
            var migrations = db.Database.GetMigrations().ToList();
            var target = migrations.Single(id => id.EndsWith("_LinkArdsToSpecifications"));
            var before = migrations[migrations.IndexOf(target) - 1];
            var migrator = db.GetService<IMigrator>();

            await db.Database.ExecuteSqlRawAsync(migrator.GenerateScript(before, target));

            var links = await db.Database.SqlQueryRaw<string>("""
                SELECT concat_ws('|', right("Id"::text, 4)::int, coalesce(right(link::text, 4)::int::text, 'none'), "SpecNumber") AS "Value" FROM (
                    SELECT "Id", "ProductSpecificationId" AS link, "SpecNumber" FROM "ProductAnalyticalRawData"
                    UNION ALL SELECT "Id", "MaterialSpecificationId", "SpecNumber" FROM "MaterialAnalyticalRawData") saved ORDER BY "Id"
                """).ToListAsync();
            Assert.Equal(["1001|11|NME/B/SPC/001 ", "1002|12|NME/B/SPC/001", "1003|22|B", "1004|none|neither", "1005|none|no stage specification",
                "2001|31|wrong", "2002|none|PM/SPC/PM/003"], links);
            await db.Database.ExecuteSqlRawAsync(migrator.GenerateScript(target, before));
        });
    }

    [CostingPostgresFact]
    public async Task On_Postgres_lists_sort_and_search_by_the_linked_number()
    {
        await OnPostgres(async (db, connection) =>
        {
            await db.Database.EnsureCreatedAsync();
            await using var f = await Fixture.Create(connection);
            await f.CreateArd(TestStage.Finished); await f.CreateArd(TestStage.Bulk);

            var all = await f.Ards.GetAnalyticalRawData(1, 10, null);
            Assert.Equal(["SPC/B/001", "SPC/FP/003"], all.Value.Data.Select(row => row.SpecNumber));
            var found = await f.Ards.GetAnalyticalRawData(1, 10, "FP/003");
            Assert.Equal(TestStage.Finished, Assert.Single(found.Value.Data).Stage);
            Assert.True((await new MaterialAnalyticalRawDataRepository(f.Db, f.Mapper).GetAnalyticalRawData(1, 10, "SP", MaterialKind.Raw)).IsSuccess);
            Assert.True((await new ProductSpecificationRepository(f.Db, f.Mapper).UpdateProductSpecification(f.Bulk.Id, Revise("SPC/B/009", TestStage.Bulk))).IsSuccess);
            Assert.Equal("SPC/B/009", await f.Number(TestStage.Bulk));
        });
    }

    private static async Task OnPostgres(Func<ApplicationDbContext, string, Task> run)
    {
        var adminString = Environment.GetEnvironmentVariable("ORYX_COSTING_TEST_CONNECTION")!;
        var name = "oryx_ard_" + Guid.NewGuid().ToString("N");
        await using var admin = new NpgsqlConnection(adminString); await admin.OpenAsync();
        await new NpgsqlCommand($"CREATE DATABASE {name}", admin).ExecuteNonQueryAsync();
        try
        {
            // Foreign keys unrelated to the link are not enforced, so the fixture holds only what the test reads.
            var connection = new NpgsqlConnectionStringBuilder(adminString) { Database = name, Pooling = false, Options = "-c session_replication_role=replica" }.ConnectionString;
            await using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(connection).Options, new Actor());
            await run(db, connection);
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await new NpgsqlCommand($"DROP DATABASE IF EXISTS {name} WITH (FORCE)", admin).ExecuteNonQueryAsync();
        }
    }

    private static UpdateProductSpecificationRequest Revise(string number, TestStage stage) => new()
    {
        SpecificationNumber = number, RevisionNumber = "02", SupersedesNumber = "01", EffectiveDate = DateTime.UtcNow,
        ReviewDate = DateTime.UtcNow.AddYears(1), FormId = Guid.NewGuid(), TestStage = stage, RevisionReason = "Renumbered by QA.",
    };

    private sealed class Fixture(ApplicationDbContext db, IMapper mapper) : IAsyncDisposable
    {
        public ApplicationDbContext Db => db;
        public IMapper Mapper => mapper;
        public Product Product = new() { Id = Guid.NewGuid(), Name = "Paracetamol Syrup", Code = "NL-001" };
        public Form Form = new() { Id = Guid.NewGuid(), Name = "Worksheet", Sections = [new FormSection { Name = "Assay", Description = "95 to 105%",
            Fields = [new FormField { Question = new Question { Label = "Assay", Type = QuestionType.Formula } }] }] };
        public ProductStandardTestProcedure Stp = null!;
        public ProductSpecification Bulk = null!, Finished = null!;
        public ProductAnalyticalRawDataRepository Ards => new(db, mapper);
        public ProductSpecificationRepository Specifications => new(db, mapper);

        public static async Task<Fixture> Create(string? connection = null)
        {
            var options = new DbContextOptionsBuilder<ApplicationDbContext>();
            if (connection is null) options.UseInMemoryDatabase(Guid.NewGuid().ToString(), inMemory => inMemory.EnableNullChecks(false)); else options.UseNpgsql(connection);
            var db = new ApplicationDbContext(options.Options, new Actor());
            var services = new ServiceCollection(); services.AddLogging(); services.AddHttpContextAccessor(); services.AddSingleton(db);
            services.AddAutoMapper(_ => { }, typeof(APP.Mapper.OryxMapper));
            var f = new Fixture(db, services.BuildServiceProvider().GetRequiredService<IMapper>());
            f.Stp = new() { Id = Guid.NewGuid(), StpNumber = "QCD/STP/FP/139", ProductId = f.Product.Id };
            f.Bulk = f.Spec("SPC/B/001", TestStage.Bulk); f.Finished = f.Spec("SPC/FP/003", TestStage.Finished);
            db.AddRange(f.Product, f.Form, f.Stp, f.Bulk, f.Finished);
            await db.SaveChangesAsync(); db.ChangeTracker.Clear();
            return f;
        }

        private ProductSpecification Spec(string number, TestStage stage) => new() { Id = Guid.NewGuid(), ProductId = Product.Id, FormId = Form.Id,
            SpecificationNumber = number, RevisionNumber = "01", SupersedesNumber = "None", TestStage = stage };

        public CreateProductAnalyticalRawDataRequest Request(TestStage stage, string? typed = null) => new() { StpId = Stp.Id, FormId = Form.Id, Stage = stage, SpecNumber = typed! };

        public async Task<Guid> CreateArd(TestStage stage, string? typed = null)
        {
            var result = await Ards.CreateAnalyticalRawData(Request(stage, typed));
            Assert.True(result.IsSuccess, string.Join("; ", result.Errors?.Select(error => error.Description) ?? []));
            db.ChangeTracker.Clear();
            return result.Value;
        }

        public async Task<string> Number(TestStage stage)
        {
            db.ChangeTracker.Clear();
            return (await Ards.GetAnalyticalRawData(1, 20, null)).Value.Data.Single(row => row.Stage == stage).SpecNumber;
        }

        public async ValueTask DisposeAsync() => await db.DisposeAsync();
    }

    private sealed class Actor : ICurrentUserService
    { public Guid? UserId => null; public Guid? DepartmentId => null; public string DepartmentType => "NonProduction"; }
}
