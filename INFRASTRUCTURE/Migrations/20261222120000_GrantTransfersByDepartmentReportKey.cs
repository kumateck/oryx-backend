using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace INFRASTRUCTURE.Migrations;

/// <summary>
/// The monthly finished goods transfers by department report gets its own key. Roles that run the finished goods transfer
/// summary or detail receive it, with the same access types.
/// </summary>
[DbContext(typeof(ApplicationDbContext))]
[Migration("20261222120000_GrantTransfersByDepartmentReportKey")]
public sealed class GrantTransfersByDepartmentReportKey : Migration
{
    private const string Pairs = """
        ('CanViewFinishedGoodsTransferSummaryReport', 'CanViewFinishedGoodsTransferByDepartmentReport'),
        ('CanViewFinishedGoodsTransferDetailReport', 'CanViewFinishedGoodsTransferByDepartmentReport')
        """;

    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql($$"""
        WITH keys(group_key, report_key) AS (VALUES {{Pairs}})
        INSERT INTO "roleclaims" ("RoleId", "ClaimType", "ClaimValue")
        SELECT DISTINCT source."RoleId", 'permission', keys.report_key
        FROM keys JOIN "roleclaims" source ON source."ClaimType" = 'permission' AND source."ClaimValue" = keys.group_key
        WHERE NOT EXISTS (
            SELECT 1 FROM "roleclaims" existing WHERE existing."RoleId" = source."RoleId"
                AND existing."ClaimType" = 'permission' AND existing."ClaimValue" = keys.report_key);

        WITH keys(group_key, report_key) AS (VALUES {{Pairs}})
        INSERT INTO "PermissionTypes" ("Id", "Key", "RoleClaimId", "Type")
        SELECT DISTINCT ON (target."Id", granted."Type") gen_random_uuid(), keys.report_key, target."Id", granted."Type"
        FROM keys JOIN "roleclaims" source ON source."ClaimType" = 'permission' AND source."ClaimValue" = keys.group_key
        JOIN "PermissionTypes" granted ON granted."RoleClaimId" = source."Id" AND granted."Key" = keys.group_key
        JOIN "roleclaims" target ON target."RoleId" = source."RoleId" AND target."ClaimType" = 'permission'
            AND target."ClaimValue" = keys.report_key
        WHERE NOT EXISTS (
            SELECT 1 FROM "PermissionTypes" existing WHERE existing."RoleClaimId" = target."Id"
                AND existing."Key" = keys.report_key AND existing."Type" = granted."Type");
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql($$"""
        WITH keys(group_key, report_key) AS (VALUES {{Pairs}})
        DELETE FROM "PermissionTypes" WHERE "Key" IN (SELECT report_key FROM keys);
        WITH keys(group_key, report_key) AS (VALUES {{Pairs}})
        DELETE FROM "roleclaims" WHERE "ClaimType" = 'permission' AND "ClaimValue" IN (SELECT report_key FROM keys);
        """);
}
