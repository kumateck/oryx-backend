using APP.Tests.ApprovedVendorLists;
using APP.Tests.Costing;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Xunit;

namespace APP.Tests.Crm;

public class CrmQuotationPostgresTests
{
    [CostingPostgresFact]
    public async Task Migration_returns_quotations_to_draft_detaches_their_old_orders_and_grants_the_quotation_makers()
    {
        var adminString = Environment.GetEnvironmentVariable("ORYX_COSTING_TEST_CONNECTION")!;
        var name = "oryx_crm_" + Guid.NewGuid().ToString("N");
        await using var admin = new NpgsqlConnection(adminString); await admin.OpenAsync();
        await new NpgsqlCommand($"CREATE DATABASE {name}", admin).ExecuteNonQueryAsync();
        try
        {
            var connection = new NpgsqlConnectionStringBuilder(adminString) { Database = name, Pooling = false }.ConnectionString;
            await using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(connection).Options, new AvlActor());
            await db.Database.ExecuteSqlRawAsync("""
                CREATE TABLE "CustomerQuotations" ("Id" uuid PRIMARY KEY, "Status" integer NOT NULL, "Approved" boolean NOT NULL,
                  "CreatedAt" timestamptz NOT NULL, "ValidUntil" timestamptz, "AmendsQuotationId" uuid);
                CREATE TABLE "CustomerQuotationItems" ("Id" uuid PRIMARY KEY);
                CREATE TABLE "DepartmentProductionOrders" ("Id" uuid PRIMARY KEY, "DepartmentId" uuid NOT NULL, "DeletedAt" timestamptz);
                CREATE TABLE "ProductionOrders" ("Id" uuid PRIMARY KEY, "SourceCustomerQuotationId" uuid);
                CREATE TABLE roleclaims ("Id" serial PRIMARY KEY, "RoleId" uuid NOT NULL, "ClaimType" text, "ClaimValue" text);
                CREATE TABLE "PermissionTypes" ("Id" uuid PRIMARY KEY, "Key" text, "RoleClaimId" integer, "Type" text);
                CREATE TABLE "__EFMigrationsHistory" ("MigrationId" varchar(150) PRIMARY KEY, "ProductVersion" varchar(32) NOT NULL);
                INSERT INTO "CustomerQuotations" VALUES
                  ('00000000-0000-0000-0000-000000000001', 5, TRUE, '2026-11-03 14:30Z', '2026-12-01 23:59Z', NULL),
                  ('00000000-0000-0000-0000-000000000002', 3, FALSE, '2026-11-04 09:00Z', NULL, NULL),
                  ('00000000-0000-0000-0000-000000000003', 5, TRUE, '2026-11-05 09:00Z', NULL, '00000000-0000-0000-0000-000000000001');
                INSERT INTO "ProductionOrders" VALUES ('00000000-0000-0000-0000-0000000000a1', '00000000-0000-0000-0000-000000000001');
                INSERT INTO roleclaims ("RoleId", "ClaimType", "ClaimValue") VALUES ('00000000-0000-0000-0000-0000000000aa', 'permission', 'CreateCustomerQuotation');
                INSERT INTO "PermissionTypes" VALUES (gen_random_uuid(), 'CreateCustomerQuotation', 1, 'Edit');
                """);
            var migrations = db.Database.GetMigrations().ToList();
            var target = migrations.Single(id => id.EndsWith("_CrmQuotationsAndProductionOrders"));
            await db.Database.ExecuteSqlRawAsync(db.GetService<IMigrator>().GenerateScript(migrations[migrations.IndexOf(target) - 1], target));

            var quotations = await db.Database.SqlQueryRaw<string>("""
                SELECT "Status" || ':' || "Approved" || ':' || COALESCE(to_char("QuotationDate", 'YYYY-MM-DD'), '-') || ':' || COALESCE(to_char("RequiredDeliveryDate", 'YYYY-MM-DD'), '-') AS "Value"
                FROM "CustomerQuotations" ORDER BY "Id"
                """).ToListAsync();
            Assert.Equal(["0:false:2026-11-03:2026-12-01", "0:false:2026-11-04:2026-11-04", "5:true:-:-"], quotations);
            Assert.Empty(await db.Database.SqlQueryRaw<Guid>("""SELECT "SourceCustomerQuotationId" AS "Value" FROM "ProductionOrders" WHERE "SourceCustomerQuotationId" IS NOT NULL""").ToListAsync());
            var grants = await db.Database.SqlQueryRaw<string>("""
                SELECT c."ClaimValue" || ':' || t."Type" AS "Value" FROM roleclaims c JOIN "PermissionTypes" t ON t."RoleClaimId" = c."Id"
                WHERE c."ClaimValue" <> 'CreateCustomerQuotation' ORDER BY 1
                """).ToListAsync();
            Assert.Equal(["CanDeleteCustomerQuotation:Edit", "CanHoldCustomerQuotation:Edit"], grants);

            await db.Database.ExecuteSqlRawAsync("""
                INSERT INTO "DepartmentProductionOrders" ("Id", "DepartmentId", "CustomerQuotationId") VALUES
                  (gen_random_uuid(), '00000000-0000-0000-0000-0000000000d1', '00000000-0000-0000-0000-000000000001');
                """);
            var twice = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync("""
                INSERT INTO "DepartmentProductionOrders" ("Id", "DepartmentId", "CustomerQuotationId") VALUES
                  (gen_random_uuid(), '00000000-0000-0000-0000-0000000000d1', '00000000-0000-0000-0000-000000000001');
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
