using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class AddCustomerPackingListDraftsAndDepartments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "DepartmentId",
                table: "AllocateProductionOrders",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "DepartmentProductionOrderId",
                table: "AllocateProductionOrders",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Notes",
                table: "AllocateProductionOrders",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "PackingDate",
                table: "AllocateProductionOrders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SubmittedAt",
                table: "AllocateProductionOrders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SubmittedById",
                table: "AllocateProductionOrders",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_AllocateProductionOrders_DepartmentId",
                table: "AllocateProductionOrders",
                column: "DepartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_AllocateProductionOrders_DepartmentProductionOrderId",
                table: "AllocateProductionOrders",
                column: "DepartmentProductionOrderId");

            migrationBuilder.AddForeignKey(
                name: "FK_AllocateProductionOrders_DepartmentProductionOrders_Departm~",
                table: "AllocateProductionOrders",
                column: "DepartmentProductionOrderId",
                principalTable: "DepartmentProductionOrders",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_AllocateProductionOrders_Departments_DepartmentId",
                table: "AllocateProductionOrders",
                column: "DepartmentId",
                principalTable: "Departments",
                principalColumn: "Id");

            // Lists made before drafts existed had already gone to review, so they count as submitted.
            // A list whose products all belong to one department takes that department.
            migrationBuilder.Sql("""
                UPDATE "AllocateProductionOrders" SET "SubmittedAt" = "CreatedAt" WHERE "SubmittedAt" IS NULL;

                UPDATE "AllocateProductionOrders" list SET "DepartmentId" = single."DepartmentId"
                FROM (
                    SELECT line."AllocateProductionOrderId", MIN(product."DepartmentId"::text)::uuid AS "DepartmentId"
                    FROM "AllocateProductionOrderProduct" line
                    JOIN "Products" product ON product."Id" = line."ProductId"
                    GROUP BY line."AllocateProductionOrderId"
                    HAVING COUNT(DISTINCT product."DepartmentId") = 1 AND COUNT(product."DepartmentId") = COUNT(*)
                ) single
                WHERE list."Id" = single."AllocateProductionOrderId" AND list."DepartmentId" IS NULL;
                """);

            // Editing a packing list gets its own key; everyone who makes packing lists keeps editing them.
            migrationBuilder.Sql("""
                INSERT INTO "roleclaims" ("RoleId", "ClaimType", "ClaimValue")
                SELECT DISTINCT source."RoleId", 'permission', 'CanEditPackingList'
                FROM "roleclaims" source
                WHERE source."ClaimType" = 'permission' AND source."ClaimValue" = 'CanGeneratePackingList'
                  AND NOT EXISTS (
                      SELECT 1 FROM "roleclaims" existing
                      WHERE existing."RoleId" = source."RoleId" AND existing."ClaimType" = 'permission'
                        AND existing."ClaimValue" = 'CanEditPackingList');

                INSERT INTO "PermissionTypes" ("Id", "Key", "RoleClaimId", "Type")
                SELECT DISTINCT ON (target."Id", granted."Type") gen_random_uuid(), 'CanEditPackingList', target."Id", granted."Type"
                FROM "roleclaims" source
                JOIN "PermissionTypes" granted ON granted."RoleClaimId" = source."Id"
                JOIN "roleclaims" target ON target."RoleId" = source."RoleId" AND target."ClaimType" = 'permission'
                     AND target."ClaimValue" = 'CanEditPackingList'
                WHERE source."ClaimType" = 'permission' AND source."ClaimValue" = 'CanGeneratePackingList'
                  AND NOT EXISTS (
                      SELECT 1 FROM "PermissionTypes" existing
                      WHERE existing."RoleClaimId" = target."Id" AND existing."Type" = granted."Type");
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DELETE FROM "PermissionTypes" WHERE "Key" = 'CanEditPackingList';
                DELETE FROM "roleclaims" WHERE "ClaimType" = 'permission' AND "ClaimValue" = 'CanEditPackingList';
                """);
            migrationBuilder.DropForeignKey(
                name: "FK_AllocateProductionOrders_DepartmentProductionOrders_Departm~",
                table: "AllocateProductionOrders");

            migrationBuilder.DropForeignKey(
                name: "FK_AllocateProductionOrders_Departments_DepartmentId",
                table: "AllocateProductionOrders");

            migrationBuilder.DropIndex(
                name: "IX_AllocateProductionOrders_DepartmentId",
                table: "AllocateProductionOrders");

            migrationBuilder.DropIndex(
                name: "IX_AllocateProductionOrders_DepartmentProductionOrderId",
                table: "AllocateProductionOrders");

            migrationBuilder.DropColumn(
                name: "DepartmentId",
                table: "AllocateProductionOrders");

            migrationBuilder.DropColumn(
                name: "DepartmentProductionOrderId",
                table: "AllocateProductionOrders");

            migrationBuilder.DropColumn(
                name: "Notes",
                table: "AllocateProductionOrders");

            migrationBuilder.DropColumn(
                name: "PackingDate",
                table: "AllocateProductionOrders");

            migrationBuilder.DropColumn(
                name: "SubmittedAt",
                table: "AllocateProductionOrders");

            migrationBuilder.DropColumn(
                name: "SubmittedById",
                table: "AllocateProductionOrders");
        }
    }
}
