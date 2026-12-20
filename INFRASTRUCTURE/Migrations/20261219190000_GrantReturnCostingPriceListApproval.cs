using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace INFRASTRUCTURE.Migrations;

/// <summary>Whoever may reject a price-list revision may also return it for correction, which is the milder decision.</summary>
[DbContext(typeof(ApplicationDbContext))]
[Migration("20261219190000_GrantReturnCostingPriceListApproval")]
public sealed class GrantReturnCostingPriceListApproval : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        INSERT INTO "roleclaims" ("RoleId", "ClaimType", "ClaimValue")
        SELECT DISTINCT source."RoleId", 'permission', target.key
        FROM "roleclaims" source
        CROSS JOIN (VALUES ('CanReturnCostingPriceListApproval')) target(key)
        WHERE source."ClaimType" = 'permission' AND source."ClaimValue" = 'CanRejectCostingPriceList'
          AND NOT EXISTS (SELECT 1 FROM "roleclaims" existing
              WHERE existing."RoleId" = source."RoleId" AND existing."ClaimType" = 'permission' AND existing."ClaimValue" = target.key);

        INSERT INTO "PermissionTypes" ("Id", "Key", "RoleClaimId", "Type")
        SELECT DISTINCT ON (target."Id", granted."Type") gen_random_uuid(), target."ClaimValue", target."Id", granted."Type"
        FROM "roleclaims" source
        JOIN "PermissionTypes" granted ON granted."RoleClaimId" = source."Id" AND granted."Key" = source."ClaimValue"
        JOIN "roleclaims" target ON target."RoleId" = source."RoleId" AND target."ClaimType" = 'permission'
            AND target."ClaimValue" IN ('CanReturnCostingPriceListApproval')
        WHERE source."ClaimType" = 'permission' AND source."ClaimValue" = 'CanRejectCostingPriceList'
          AND NOT EXISTS (SELECT 1 FROM "PermissionTypes" existing
              WHERE existing."RoleClaimId" = target."Id" AND existing."Type" = granted."Type");
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DELETE FROM "PermissionTypes" WHERE "Key" IN ('CanReturnCostingPriceListApproval');
        DELETE FROM "roleclaims" WHERE "ClaimType" = 'permission' AND "ClaimValue" IN ('CanReturnCostingPriceListApproval');
        """);
}
