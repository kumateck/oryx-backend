using APP.Tests.ApprovedVendorLists;
using APP.Tests.Costing;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Xunit;

namespace APP.Tests.CommercialTransactions;

public class CommercialTransactionPostgresTests
{
    [CostingPostgresFact]
    public async Task Migration_codes_existing_packing_lists_keeps_one_live_transaction_per_list_and_grants_proforma_makers()
    {
        var adminString = Environment.GetEnvironmentVariable("ORYX_COSTING_TEST_CONNECTION")!;
        var name = "oryx_ct_" + Guid.NewGuid().ToString("N");
        await using var admin = new NpgsqlConnection(adminString); await admin.OpenAsync();
        await new NpgsqlCommand($"CREATE DATABASE {name}", admin).ExecuteNonQueryAsync();
        try
        {
            var connection = new NpgsqlConnectionStringBuilder(adminString) { Database = name, Pooling = false }.ConnectionString;
            await using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(connection).Options, new AvlActor());
            await db.Database.ExecuteSqlRawAsync("""
                CREATE TABLE users ("Id" uuid PRIMARY KEY);
                CREATE TABLE "Customers" ("Id" uuid PRIMARY KEY);
                CREATE TABLE "AllocateProductionOrders" ("Id" uuid PRIMARY KEY, "CreatedAt" timestamptz NOT NULL, "RevisionOfId" uuid, "RevisionNumber" integer NOT NULL);
                CREATE TABLE roleclaims ("Id" serial PRIMARY KEY, "RoleId" uuid NOT NULL, "ClaimType" text, "ClaimValue" text);
                CREATE TABLE "PermissionTypes" ("Id" uuid PRIMARY KEY, "Key" text, "RoleClaimId" integer, "Type" text);
                CREATE TABLE "__EFMigrationsHistory" ("MigrationId" varchar(150) PRIMARY KEY, "ProductVersion" varchar(32) NOT NULL);
                INSERT INTO "AllocateProductionOrders" VALUES
                  ('00000000-0000-0000-0000-000000000001', '2026-12-01 08:00Z', NULL, 0),
                  ('00000000-0000-0000-0000-000000000002', '2026-12-01 09:00Z', NULL, 0),
                  ('00000000-0000-0000-0000-000000000003', '2026-12-03 09:00Z', '00000000-0000-0000-0000-000000000001', 1),
                  ('00000000-0000-0000-0000-000000000004', '2026-12-04 09:00Z', '00000000-0000-0000-0000-000000000003', 2);
                INSERT INTO roleclaims ("RoleId", "ClaimType", "ClaimValue") VALUES ('00000000-0000-0000-0000-0000000000aa', 'permission', 'CanGenerateProformaInvoice');
                INSERT INTO "PermissionTypes" VALUES (gen_random_uuid(), 'CanGenerateProformaInvoice', 1, 'Edit');
                """);
            var migrations = db.Database.GetMigrations().ToList();
            var target = migrations.Single(id => id.EndsWith("_AddCommercialTransactions"));
            var migrator = db.GetService<IMigrator>();
            await db.Database.ExecuteSqlRawAsync(migrator.GenerateScript(migrations[migrations.IndexOf(target) - 1], target));

            var codes = await db.Database.SqlQueryRaw<string>("""SELECT "Code" AS "Value" FROM "AllocateProductionOrders" ORDER BY "Id" """).ToListAsync();
            Assert.Equal(["PL-261201-001", "PL-261201-002", "PL-261201-001-R1", "PL-261201-001-R2"], codes);
            var grants = await db.Database.SqlQueryRaw<string>("""
                SELECT c."ClaimValue" || ':' || t."Type" AS "Value" FROM roleclaims c JOIN "PermissionTypes" t ON t."RoleClaimId" = c."Id"
                WHERE c."ClaimValue" LIKE '%CommercialTransaction%' ORDER BY 1
                """).ToListAsync();
            Assert.Equal(["CanCancelCommercialTransaction:Edit", "CanCreateCommercialTransaction:Edit", "CanViewCommercialTransactions:Edit"], grants);

            await db.Database.ExecuteSqlRawAsync("""
                INSERT INTO "Customers" VALUES ('00000000-0000-0000-0000-0000000000c1');
                INSERT INTO "CommercialTransactions" ("Id", "Code", "CustomerId", "Status", "PricedAt", "Version", "CreatedAt")
                  VALUES ('00000000-0000-0000-0000-0000000000f1', 'CT-1', '00000000-0000-0000-0000-0000000000c1', 0, now(), 0, now()),
                         ('00000000-0000-0000-0000-0000000000f2', 'CT-2', '00000000-0000-0000-0000-0000000000c1', 0, now(), 0, now());
                INSERT INTO "CommercialTransactionPackingLists" ("Id", "CommercialTransactionId", "AllocateProductionOrderId", "ReleasedAt")
                  VALUES (gen_random_uuid(), '00000000-0000-0000-0000-0000000000f1', '00000000-0000-0000-0000-000000000002', now()),
                         (gen_random_uuid(), '00000000-0000-0000-0000-0000000000f2', '00000000-0000-0000-0000-000000000002', NULL);
                """);
            var twice = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync("""
                INSERT INTO "CommercialTransactionPackingLists" ("Id", "CommercialTransactionId", "AllocateProductionOrderId")
                  VALUES (gen_random_uuid(), '00000000-0000-0000-0000-0000000000f1', '00000000-0000-0000-0000-000000000002');
                """));
            Assert.Equal("23505", twice.SqlState);
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await new NpgsqlCommand($"DROP DATABASE IF EXISTS {name} WITH (FORCE)", admin).ExecuteNonQueryAsync();
        }
    }
}
