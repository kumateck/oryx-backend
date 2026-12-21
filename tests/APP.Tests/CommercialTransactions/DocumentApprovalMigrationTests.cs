using APP.Tests.ApprovedVendorLists;
using APP.Tests.Costing;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Xunit;

namespace APP.Tests.CommercialTransactions;

public class DocumentApprovalMigrationTests
{
    [CostingPostgresFact]
    public async Task Migration_moves_unsent_documents_to_approval_grants_the_new_keys_and_can_be_undone()
    {
        var adminString = Environment.GetEnvironmentVariable("ORYX_COSTING_TEST_CONNECTION")!;
        var name = "oryx_ctd_" + Guid.NewGuid().ToString("N");
        await using var admin = new NpgsqlConnection(adminString); await admin.OpenAsync();
        await new NpgsqlCommand($"CREATE DATABASE {name}", admin).ExecuteNonQueryAsync();
        try
        {
            var connection = new NpgsqlConnectionStringBuilder(adminString) { Database = name, Pooling = false }.ConnectionString;
            await using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(connection).Options, new AvlActor());
            await db.Database.ExecuteSqlRawAsync("""
                CREATE TABLE users ("Id" uuid PRIMARY KEY);
                CREATE TABLE "Departments" ("Id" uuid PRIMARY KEY);
                CREATE TABLE "AllocateProductionOrders" ("Id" uuid PRIMARY KEY);
                CREATE TABLE "BatchManufacturingRecords" ("Id" uuid PRIMARY KEY);
                CREATE TABLE "LoadingRecords" ("Id" uuid PRIMARY KEY);
                CREATE TABLE "LoadingRecordLines" ("Id" uuid PRIMARY KEY);
                CREATE TABLE "ProductionExtraPackings" ("Id" uuid PRIMARY KEY);
                CREATE TABLE "FinishedGoodsTransferNotes" ("Id" uuid PRIMARY KEY);
                CREATE TABLE "FinishedGoodsReceiptAdjustments" ("Id" uuid PRIMARY KEY);
                CREATE TABLE "CommercialTransactions" ("Id" uuid PRIMARY KEY, "Status" integer NOT NULL, "Version" integer NOT NULL, "PfiSentAt" timestamptz, "InvoiceCode" text, "CustomerPoReconciledAt" timestamptz);
                CREATE TABLE roleclaims ("Id" serial PRIMARY KEY, "RoleId" uuid NOT NULL, "ClaimType" text, "ClaimValue" text);
                CREATE TABLE "PermissionTypes" ("Id" uuid PRIMARY KEY, "Key" text, "RoleClaimId" integer, "Type" text);
                CREATE TABLE "__EFMigrationsHistory" ("MigrationId" varchar(150) PRIMARY KEY, "ProductVersion" varchar(32) NOT NULL);
                INSERT INTO "CommercialTransactions" VALUES
                  ('00000000-0000-0000-0000-000000000001', 0, 0, NULL, NULL, NULL),
                  ('00000000-0000-0000-0000-000000000002', 2, 2, NULL, 'INV-0001', NULL),
                  ('00000000-0000-0000-0000-000000000003', 3, 3, now(), 'INV-0002', NULL),
                  ('00000000-0000-0000-0000-000000000004', 4, 4, now(), 'INV-0003', now()),
                  ('00000000-0000-0000-0000-000000000005', 5, 5, now(), 'INV-0004', now());
                INSERT INTO roleclaims ("RoleId", "ClaimType", "ClaimValue") VALUES
                  ('00000000-0000-0000-0000-0000000000aa', 'permission', 'CanViewFgtn'),
                  ('00000000-0000-0000-0000-0000000000aa', 'permission', 'CanApproveFgtn'),
                  ('00000000-0000-0000-0000-0000000000aa', 'permission', 'CanCreateFgtn'),
                  ('00000000-0000-0000-0000-0000000000bb', 'permission', 'CanCreateFgtn'),
                  ('00000000-0000-0000-0000-0000000000bb', 'permission', 'CanLoadFinishedGoods'),
                  ('00000000-0000-0000-0000-0000000000cc', 'permission', 'CanViewProducts');
                INSERT INTO "PermissionTypes" SELECT gen_random_uuid(), "ClaimValue", "Id", 'Edit' FROM roleclaims;
                """);
            var migrations = db.Database.GetMigrations().ToList();
            var target = migrations.Single(id => id.EndsWith("_AddFinishedGoodsRepackagingAndDocumentApproval"));
            var before = migrations[migrations.IndexOf(target) - 1];
            var migrator = db.GetService<IMigrator>();
            await db.Database.ExecuteSqlRawAsync(migrator.GenerateScript(before, target));
            Task<List<int>> Statuses() => db.Database.SqlQueryRaw<int>("""SELECT "Status" AS "Value" FROM "CommercialTransactions" ORDER BY "Id" """).ToListAsync();
            Assert.Equal([0, 4, 3, 4, 5], await Statuses());
            const string granted = """
                SELECT right(c."RoleId"::text, 2) || ':' || c."ClaimValue" || ':' || t."Type" AS "Value" FROM roleclaims c JOIN "PermissionTypes" t ON t."RoleClaimId" = c."Id"
                WHERE c."ClaimValue" IN ('CanReturnFgtn', 'CanUnloadFinishedGoods', 'CanViewFinishedGoodsRepackaging') ORDER BY 1
                """;
            Assert.Equal(["aa:CanReturnFgtn:Edit", "aa:CanViewFinishedGoodsRepackaging:Edit", "bb:CanUnloadFinishedGoods:Edit", "bb:CanViewFinishedGoodsRepackaging:Edit"],
                await db.Database.SqlQueryRaw<string>(granted).ToListAsync());

            await db.Database.ExecuteSqlRawAsync(migrator.GenerateScript(target, before));
            Assert.Equal([0, 2, 3, 4, 5], await Statuses());
            Assert.Empty(await db.Database.SqlQueryRaw<string>(granted).ToListAsync());
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await new NpgsqlCommand($"DROP DATABASE IF EXISTS {name} WITH (FORCE)", admin).ExecuteNonQueryAsync();
        }
    }
}
