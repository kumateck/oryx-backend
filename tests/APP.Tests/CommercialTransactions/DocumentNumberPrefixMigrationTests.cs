using APP.Tests.ApprovedVendorLists;
using APP.Tests.Costing;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Xunit;

namespace APP.Tests.CommercialTransactions;

public class DocumentNumberPrefixMigrationTests
{
    [CostingPostgresFact]
    public async Task Migration_takes_the_prefix_off_saved_numbers_leaves_empty_ones_and_can_be_undone()
    {
        var adminString = Environment.GetEnvironmentVariable("ORYX_COSTING_TEST_CONNECTION")!;
        var name = "oryx_num_" + Guid.NewGuid().ToString("N");
        await using var admin = new NpgsqlConnection(adminString); await admin.OpenAsync();
        await new NpgsqlCommand($"CREATE DATABASE {name}", admin).ExecuteNonQueryAsync();
        try
        {
            var connection = new NpgsqlConnectionStringBuilder(adminString) { Database = name, Pooling = false }.ConnectionString;
            await using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(connection).Options, new AvlActor());
            await db.Database.ExecuteSqlRawAsync("""
                CREATE TABLE "CommercialTransactions" ("Id" integer PRIMARY KEY, "PfiCode" text UNIQUE, "InvoiceCode" text UNIQUE);
                CREATE TABLE "CommercialTransactionRevisions" ("Id" integer PRIMARY KEY, "PfiCode" text, "InvoiceCode" text);
                CREATE TABLE "__EFMigrationsHistory" ("MigrationId" varchar(150) PRIMARY KEY, "ProductVersion" varchar(32) NOT NULL);
                INSERT INTO "CommercialTransactions" VALUES (1, 'PFI-ENT/NT/0011226', 'INV-ENT/NT/0011226'), (2, 'PFI-0005', NULL), (3, NULL, NULL);
                INSERT INTO "CommercialTransactionRevisions" VALUES (1, 'PFI-ENT/NT/0011226-R1', 'INV-ENT/NT/0011226-R1');
                """);
            var migrations = db.Database.GetMigrations().ToList();
            var target = migrations.Single(id => id.EndsWith("_RemovePrefixesFromCommercialDocumentNumbers"));
            var before = migrations[migrations.IndexOf(target) - 1];
            var migrator = db.GetService<IMigrator>();
            Task<List<string>> Numbers() => db.Database.SqlQueryRaw<string>("""
                SELECT concat_ws('|', "PfiCode", "InvoiceCode") AS "Value" FROM (SELECT 1 AS part, * FROM "CommercialTransactions" UNION ALL SELECT 2, * FROM "CommercialTransactionRevisions") saved ORDER BY part, "Id"
                """).ToListAsync();
            var saved = await Numbers();
            await db.Database.ExecuteSqlRawAsync(migrator.GenerateScript(before, target));
            Assert.Equal(["ENT/NT/0011226|ENT/NT/0011226", "0005", "", "ENT/NT/0011226-R1|ENT/NT/0011226-R1"], await Numbers());
            await db.Database.ExecuteSqlRawAsync(migrator.GenerateScript(target, before));
            Assert.Equal(saved, await Numbers());
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await new NpgsqlCommand($"DROP DATABASE IF EXISTS {name} WITH (FORCE)", admin).ExecuteNonQueryAsync();
        }
    }
}
