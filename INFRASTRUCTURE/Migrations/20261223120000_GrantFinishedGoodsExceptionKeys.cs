using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace INFRASTRUCTURE.Migrations;

/// <summary>Returns, rework and customer transfers get their own keys. Roles that already do the nearest finished goods task receive them, with the same access types.</summary>
[DbContext(typeof(ApplicationDbContext))]
[Migration("20261223120000_GrantFinishedGoodsExceptionKeys")]
public sealed class GrantFinishedGoodsExceptionKeys : Migration
{
    private const string Pairs = """
        ('CanViewFinishedGoodsShipping', 'CanViewFinishedGoodsExceptions'),
        ('CanLoadFinishedGoods', 'CanLogFinishedGoodsException'),
        ('CanUnloadFinishedGoods', 'CanCancelFinishedGoodsException'),
        ('CanReturnFgtn', 'CanSendExceptionForRepackaging'),
        ('CanReleaseFinishedGoodsHold', 'CanAuthorizeExceptionRework'),
        ('CanDisposeRecalledFinishedGoodsStock', 'CanDestroyExceptionGoods'),
        ('CanCreateFgtn', 'CanCompleteReturnRepackaging'),
        ('CanViewFinishedGoodsShipping', 'CanViewCustomerStockTransfers'),
        ('CanLoadFinishedGoods', 'CanLogCustomerStockTransfer')
        """;

    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql($$"""
        WITH keys(held_key, new_key) AS (VALUES {{Pairs}})
        INSERT INTO "roleclaims" ("RoleId", "ClaimType", "ClaimValue")
        SELECT DISTINCT source."RoleId", 'permission', keys.new_key
        FROM keys JOIN "roleclaims" source ON source."ClaimType" = 'permission' AND source."ClaimValue" = keys.held_key
        WHERE NOT EXISTS (
            SELECT 1 FROM "roleclaims" existing WHERE existing."RoleId" = source."RoleId"
                AND existing."ClaimType" = 'permission' AND existing."ClaimValue" = keys.new_key);

        WITH keys(held_key, new_key) AS (VALUES {{Pairs}})
        INSERT INTO "PermissionTypes" ("Id", "Key", "RoleClaimId", "Type")
        SELECT DISTINCT ON (target."Id", granted."Type") gen_random_uuid(), keys.new_key, target."Id", granted."Type"
        FROM keys JOIN "roleclaims" source ON source."ClaimType" = 'permission' AND source."ClaimValue" = keys.held_key
        JOIN "PermissionTypes" granted ON granted."RoleClaimId" = source."Id" AND granted."Key" = keys.held_key
        JOIN "roleclaims" target ON target."RoleId" = source."RoleId" AND target."ClaimType" = 'permission'
            AND target."ClaimValue" = keys.new_key
        WHERE NOT EXISTS (
            SELECT 1 FROM "PermissionTypes" existing WHERE existing."RoleClaimId" = target."Id"
                AND existing."Key" = keys.new_key AND existing."Type" = granted."Type");
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql($$"""
        WITH keys(held_key, new_key) AS (VALUES {{Pairs}})
        DELETE FROM "PermissionTypes" WHERE "Key" IN (SELECT new_key FROM keys);
        WITH keys(held_key, new_key) AS (VALUES {{Pairs}})
        DELETE FROM "roleclaims" WHERE "ClaimType" = 'permission' AND "ClaimValue" IN (SELECT new_key FROM keys);
        """);
}
