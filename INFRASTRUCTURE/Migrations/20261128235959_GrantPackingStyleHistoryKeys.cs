using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261128235959_GrantPackingStyleHistoryKeys")]
public sealed class GrantPackingStyleHistoryKeys : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        Grant(migrationBuilder, "CanEditProductionProductPackingStyles", "CanViewProductionProductPackingStyleHistory");
        Grant(migrationBuilder, "CanEditQaProductPackingStyles", "CanViewQaProductPackingStyleHistory");
    }

    private static void Grant(MigrationBuilder migrationBuilder, string existingKey, string historyKey)
    {
        migrationBuilder.Sql($"""
            INSERT INTO "roleclaims" ("RoleId", "ClaimType", "ClaimValue")
            SELECT DISTINCT source."RoleId", 'permission', '{historyKey}'
            FROM "roleclaims" source
            WHERE source."ClaimType" = 'permission' AND source."ClaimValue" = '{existingKey}'
              AND NOT EXISTS (
                  SELECT 1 FROM "roleclaims" target
                  WHERE target."RoleId" = source."RoleId" AND target."ClaimType" = 'permission'
                    AND target."ClaimValue" = '{historyKey}');

            INSERT INTO "PermissionTypes" ("Id", "Key", "RoleClaimId", "Type")
            SELECT DISTINCT ON (target."Id", granted."Type") gen_random_uuid(), '{historyKey}', target."Id", granted."Type"
            FROM "roleclaims" source
            JOIN "PermissionTypes" granted ON granted."RoleClaimId" = source."Id" AND granted."Key" = '{existingKey}'
            JOIN "roleclaims" target ON target."RoleId" = source."RoleId" AND target."ClaimType" = 'permission'
                 AND target."ClaimValue" = '{historyKey}'
            WHERE source."ClaimType" = 'permission' AND source."ClaimValue" = '{existingKey}'
              AND NOT EXISTS (
                  SELECT 1 FROM "PermissionTypes" recorded
                  WHERE recorded."RoleClaimId" = target."Id" AND recorded."Type" = granted."Type");
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DELETE FROM "PermissionTypes" WHERE "Key" IN (
                'CanViewProductionProductPackingStyleHistory', 'CanViewQaProductPackingStyleHistory');
            DELETE FROM "roleclaims" WHERE "ClaimType" = 'permission' AND "ClaimValue" IN (
                'CanViewProductionProductPackingStyleHistory', 'CanViewQaProductPackingStyleHistory');
            """);
    }
}
