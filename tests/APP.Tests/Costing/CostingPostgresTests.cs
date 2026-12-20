using APP.Services.Costing;
using APP.Tests.ApprovedVendorLists;
using DOMAIN.Entities.Costing;
using DOMAIN.Entities.Products;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Xunit;

namespace APP.Tests.Costing;

public sealed class CostingPostgresFactAttribute : FactAttribute
{
    public CostingPostgresFactAttribute() { if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ORYX_COSTING_TEST_CONNECTION"))) Skip="Requires a local PostgreSQL role allowed to create disposable databases."; }
}
public class CostingPostgresTests
{
    [CostingPostgresFact]
    public async Task Migration_enforces_one_open_revision_unique_pack_lines_and_optimistic_writes_and_executes_narrow_queries()
    {
        var adminString=Environment.GetEnvironmentVariable("ORYX_COSTING_TEST_CONNECTION")!;
        var name="oryx_costing_"+Guid.NewGuid().ToString("N");
        await using var admin=new NpgsqlConnection(adminString); await admin.OpenAsync();
        await new NpgsqlCommand($"CREATE DATABASE {name}",admin).ExecuteNonQueryAsync();
        try {
            var connection=new NpgsqlConnectionStringBuilder(adminString) { Database=name,Pooling=false }.ConnectionString;
            var options=new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(connection).Options;
            await using var db=new ApplicationDbContext(options,new AvlActor());
            await db.Database.ExecuteSqlRawAsync("""
                CREATE TABLE users ("Id" uuid PRIMARY KEY, "FirstName" text, "LastName" text, "DeletedAt" timestamptz);
                CREATE TABLE roles ("Id" uuid PRIMARY KEY);
                CREATE TABLE "Approvals" ("Id" uuid PRIMARY KEY);
                CREATE TABLE "ProformaInvoiceProducts" ("Id" uuid PRIMARY KEY);
                CREATE TABLE "ProductionOrderProducts" ("Id" uuid PRIMARY KEY);
                CREATE TABLE "CustomerQuotationItems" ("Id" uuid PRIMARY KEY);
                CREATE TABLE "Products" ("Id" uuid PRIMARY KEY,"Division" integer NOT NULL,"DeletedAt" timestamptz);
                CREATE TABLE "Departments" ("Id" uuid PRIMARY KEY,"Name" text,"DeletedAt" timestamptz);
                CREATE TABLE "DocumentReviews" ("ModelId" uuid, "ModelType" text, "Submission" integer, "Status" integer);
                CREATE TABLE "__EFMigrationsHistory" ("MigrationId" varchar(150) PRIMARY KEY,"ProductVersion" varchar(32) NOT NULL);
                """);
            var migrations=db.Database.GetMigrations().ToList(); var target=migrations.Single(id=>id.EndsWith("_AddVersionedCostingPriceLists"));
            var index=migrations.IndexOf(target);
            var sql=db.GetService<IMigrator>().GenerateScript(migrations[index-1],target);
            await db.Database.ExecuteSqlRawAsync(sql);
            var correctionMigration = migrations.Single(item => item.EndsWith("_AddCostingPriceListCorrections"));
            var correctionIndex = migrations.IndexOf(correctionMigration);
            await db.Database.ExecuteSqlRawAsync(db.GetService<IMigrator>().GenerateScript(migrations[correctionIndex - 1], correctionMigration));
            var id=Guid.NewGuid();var product=Guid.NewGuid();var packing=Guid.NewGuid();var currency=Guid.NewGuid();var date=DateTime.UtcNow.Date;
            var list=new CostingPriceList { Id=id,DocumentNumber="FIN/PL",RevisionReason="First",Division=(Division)0,RevisionNumber=0,
                EffectiveFrom=date,Status=CostingPriceListStatus.Draft,Version=1,
                Lines=[new() { Id=Guid.NewGuid(),ProductId=product,ProductPackingId=packing,ProductName="Snapshot",PackingStyle="24 bottles",Price=123m,CurrencyId=currency }] };
            db.CostingPriceLists.Add(list); await db.SaveChangesAsync();
            await using var second=new ApplicationDbContext(options,new AvlActor());
            second.CostingPriceLists.Add(new() { Id=Guid.NewGuid(),Division=(Division)0,RevisionNumber=1,EffectiveFrom=date,Status=CostingPriceListStatus.Draft });
            var duplicate=await Assert.ThrowsAsync<DbUpdateException>(()=>second.SaveChangesAsync());
            Assert.Equal("23505",Assert.IsType<PostgresException>(duplicate.InnerException).SqlState); second.ChangeTracker.Clear();
            var stale=await second.CostingPriceLists.SingleAsync(item=>item.Id==id);
            list.Version++;list.RevisionReason="Changed";await db.SaveChangesAsync();
            stale.Version++;stale.RevisionReason="Stale";
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(()=>second.SaveChangesAsync());second.ChangeTracker.Clear();
            second.CostingPriceListLines.Add(new() { Id=Guid.NewGuid(),CostingPriceListId=id,ProductId=product,ProductPackingId=packing });
            var duplicateLine=await Assert.ThrowsAsync<DbUpdateException>(()=>second.SaveChangesAsync());
            Assert.Equal("23505",Assert.IsType<PostgresException>(duplicateLine.InnerException).SqlState);
            list.Status=CostingPriceListStatus.Approved;list.ApprovedAt=date;await db.SaveChangesAsync();
            await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO \"Products\" (\"Id\",\"Division\") VALUES ({product},0)");
            Assert.Equal(123m,(await EffectiveCostingPrice.Resolve(db,product,packing,date)).Price);
            var lines=new CostingPriceListService(db,null!).LineQuery(id,"Snapshot");
            var query=lines.Take(30).ToQueryString();
            Assert.DoesNotContain("Warehouse",query);Assert.DoesNotContain("ProductPrices",query);
            Assert.Equal("24 bottles",Assert.Single(await lines.ToListAsync()).PackingStyle);

            var correction = new CostingPriceList
            {
                Id = Guid.NewGuid(), CorrectionOfId = id, Division = list.Division, RevisionNumber = list.RevisionNumber,
                DocumentNumber = "FIN/CORRECTED", RevisionReason = "Corrected price", EffectiveFrom = date,
                ApprovedAt = date.AddHours(1), Status = CostingPriceListStatus.Approved, Version = 1,
                Lines = [new CostingPriceListLine
                {
                    Id = Guid.NewGuid(), ProductId = product, ProductPackingId = packing, ProductName = "Snapshot",
                    PackingStyle = "24 bottles", Price = 135m, CurrencyId = currency,
                }],
            };
            db.CostingPriceLists.Add(correction);
            await db.SaveChangesAsync();
            var prices = await EffectiveCostingPrice.Load(db, [product], date.AddHours(2));
            Assert.Equal(123m, prices(product, packing, date).Price);
            Assert.Equal(135m, prices(product, packing, date.AddHours(2)).Price);
            Assert.Equal(prices(product, packing, date.AddHours(2)), await EffectiveCostingPrice.Resolve(db, product, packing, date.AddHours(2)));

            var lists = new CostingPriceListService(db, null!, new CostingTestClock(date.AddHours(2)));
            var row = Assert.Single((await lists.List(Division.BetaLactam, 1, 20, "corrected")).Data);
            Assert.Equal(id, row.Id);
            Assert.Equal("FIN/CORRECTED", row.DocumentNumber);
            Assert.Equal(135m, Assert.Single((await lists.Lines(id, 1, 30, "bottles")).Value.Data).Price);
            list.DeletedAt = date.AddHours(3);
            await db.SaveChangesAsync();
            Assert.False((await EffectiveCostingPrice.Resolve(db, product, packing, list.DeletedAt.Value)).HasRevision);
            Assert.Equal(135m, (await EffectiveCostingPrice.Resolve(db, product, packing, date.AddHours(2))).Price);
            Assert.Empty((await lists.List(Division.BetaLactam, 1, 20, null)).Data);

            // The consolidated master: no division, one open revision at a time, and it outranks the division list once effective.
            var master = migrations.Single(item => item.EndsWith("_AddConsolidatedPriceListMaster"));
            var masterIndex = migrations.IndexOf(master);
            await db.Database.ExecuteSqlRawAsync(db.GetService<IMigrator>().GenerateScript(migrations[masterIndex - 1], master));
            list.DeletedAt = null; await db.SaveChangesAsync();
            var masterId = Guid.NewGuid();
            db.CostingPriceLists.Add(new CostingPriceList { Id = masterId, Division = null, DocumentNumber = "FIN/PLM", RevisionReason = "Master",
                RevisionNumber = 1, EffectiveFrom = date.AddDays(1), ApprovedAt = date, Status = CostingPriceListStatus.Approved, Version = 1,
                Lines = [new CostingPriceListLine { Id = Guid.NewGuid(), ProductId = product, ProductPackingId = packing, ProductName = "Snapshot",
                    PackingStyle = "24 bottles", Price = 150m, CurrencyId = currency }] });
            db.CostingPriceLists.Add(new CostingPriceList { Id = Guid.NewGuid(), Division = null, DocumentNumber = "FIN/PLM", RevisionReason = "Next",
                RevisionNumber = 2, EffectiveFrom = date.AddDays(2), Status = CostingPriceListStatus.Draft, Version = 1 });
            await db.SaveChangesAsync();
            await using (var third = new ApplicationDbContext(options, new AvlActor()))
            {
                third.CostingPriceLists.Add(new() { Id = Guid.NewGuid(), Division = null, RevisionNumber = 3, EffectiveFrom = date, Status = CostingPriceListStatus.Draft });
                var secondOpen = await Assert.ThrowsAsync<DbUpdateException>(() => third.SaveChangesAsync());
                Assert.Equal("23505", Assert.IsType<PostgresException>(secondOpen.InnerException).SqlState);
                third.ChangeTracker.Clear();
                third.CostingPriceLists.Add(new() { Id = Guid.NewGuid(), Division = null, RevisionNumber = 1, EffectiveFrom = date, Status = CostingPriceListStatus.Rejected });
                var sameNumber = await Assert.ThrowsAsync<DbUpdateException>(() => third.SaveChangesAsync());
                Assert.Equal("23505", Assert.IsType<PostgresException>(sameNumber.InnerException).SqlState);
            }
            Assert.Equal(135m, (await EffectiveCostingPrice.Resolve(db, product, packing, date.AddHours(2))).Price);
            var inForce = await EffectiveCostingPrice.Resolve(db, product, packing, date.AddDays(1));
            Assert.Equal((150m, (Guid?)masterId), (inForce.Price, inForce.RevisionId));
            Assert.Equal(150m, (await EffectiveCostingPrice.Load(db, [product], date.AddDays(1)))(product, packing, date.AddDays(1)).Price);
            Assert.Equal(masterId, (await lists.List(null, 1, 20, null)).LatestApproved.Id);
            Assert.Equal(DivisionFilterCount(await new CostingPriceListService(db, null!).Lines(masterId, 1, 30, null, new(null, Division.BetaLactam))), 1);
            Assert.Equal(DivisionFilterCount(await new CostingPriceListService(db, null!).Lines(masterId, 1, 30, null, new(null, Division.NonBetaLactam))), 0);

            // Rolling back is refused while master revisions exist, so none is silently relabelled Beta-lactam.
            var down = db.GetService<IMigrator>().GenerateScript(master, migrations[masterIndex - 1]);
            var refused = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync(down));
            Assert.Contains("Price List Master", refused.MessageText);
            Assert.Null((await db.CostingPriceLists.AsNoTracking().SingleAsync(item => item.Id == masterId)).Division);
        } finally { await new NpgsqlCommand($"DROP DATABASE {name} WITH (FORCE)",admin).ExecuteNonQueryAsync(); }
    }

    private static int DivisionFilterCount(SHARED.Result<APP.Utils.Paginateable<IEnumerable<CostingPriceListLineDto>>> result) => result.Value.Data.Count();

    private sealed class CostingTestClock(DateTime asOf) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(asOf);
    }
}
