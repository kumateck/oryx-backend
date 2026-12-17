using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace INFRASTRUCTURE.Migrations;

/// <summary>Production can read the status of automatically filed reports. QA review and decisions require separate assignments.</summary>
[DbContext(typeof(ApplicationDbContext))]
[Migration("20261217111325_GrantPackingDeviationReporting")]
public sealed class GrantPackingDeviationReporting : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        INSERT INTO "roleclaims" ("RoleId", "ClaimType", "ClaimValue")
        SELECT DISTINCT source."RoleId", 'permission', target.key
        FROM "roleclaims" source
        CROSS JOIN (VALUES ('CanViewPackingDeviationStatus')) target(key)
        WHERE source."ClaimType" = 'permission' AND source."ClaimValue" = 'CanRecordFinalPacking'
          AND NOT EXISTS (SELECT 1 FROM "roleclaims" existing
              WHERE existing."RoleId" = source."RoleId" AND existing."ClaimType" = 'permission' AND existing."ClaimValue" = target.key);

        INSERT INTO "PermissionTypes" ("Id", "Key", "RoleClaimId", "Type")
        SELECT DISTINCT ON (target."Id", granted."Type") gen_random_uuid(), target."ClaimValue", target."Id", granted."Type"
        FROM "roleclaims" source
        JOIN "PermissionTypes" granted ON granted."RoleClaimId" = source."Id" AND granted."Key" = source."ClaimValue"
        JOIN "roleclaims" target ON target."RoleId" = source."RoleId" AND target."ClaimType" = 'permission'
            AND target."ClaimValue" IN ('CanViewPackingDeviationStatus')
        WHERE source."ClaimType" = 'permission' AND source."ClaimValue" = 'CanRecordFinalPacking'
          AND NOT EXISTS (SELECT 1 FROM "PermissionTypes" existing
              WHERE existing."RoleClaimId" = target."Id" AND existing."Type" = granted."Type");
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DELETE FROM "PermissionTypes" WHERE "Key" IN ('CanViewPackingDeviationStatus');
        DELETE FROM "roleclaims" WHERE "ClaimType" = 'permission' AND "ClaimValue" IN ('CanViewPackingDeviationStatus');
        """);
}
