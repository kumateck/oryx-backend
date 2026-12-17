using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations;

/// <summary>Existing roles may see the approval assignment on their own requests.</summary>
[DbContext(typeof(ApplicationDbContext))]
[Migration("20261216183000_GrantViewOwnApprovalRouting")]
public partial class GrantViewOwnApprovalRouting : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        INSERT INTO "roleclaims" ("RoleId", "ClaimType", "ClaimValue")
        SELECT role."Id", 'permission', 'CanViewOwnApprovalRouting'
        FROM "roles" role
        WHERE role."DeletedAt" IS NULL AND NOT EXISTS (
            SELECT 1 FROM "roleclaims" existing
            WHERE existing."RoleId" = role."Id" AND existing."ClaimType" = 'permission'
              AND existing."ClaimValue" = 'CanViewOwnApprovalRouting');

        INSERT INTO "PermissionTypes" ("Id", "Key", "RoleClaimId", "Type")
        SELECT gen_random_uuid(), 'CanViewOwnApprovalRouting', claim."Id", 'Access'
        FROM "roleclaims" claim
        JOIN "roles" role ON role."Id" = claim."RoleId" AND role."DeletedAt" IS NULL
        WHERE claim."ClaimType" = 'permission' AND claim."ClaimValue" = 'CanViewOwnApprovalRouting'
          AND NOT EXISTS (
              SELECT 1 FROM "PermissionTypes" existing
              WHERE existing."RoleClaimId" = claim."Id" AND existing."Key" = claim."ClaimValue"
                AND existing."Type" = 'Access');
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DELETE FROM "PermissionTypes" WHERE "Key" = 'CanViewOwnApprovalRouting';
        DELETE FROM "roleclaims" WHERE "ClaimType" = 'permission' AND "ClaimValue" = 'CanViewOwnApprovalRouting';
        """);
}
