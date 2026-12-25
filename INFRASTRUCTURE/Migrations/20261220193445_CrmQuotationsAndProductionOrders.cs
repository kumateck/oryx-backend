using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class CrmQuotationsAndProductionOrders : Migration
    {
        private static readonly string[] Keys = ["CanDeleteCustomerQuotation", "CanHoldCustomerQuotation"];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "CustomerQuotationId",
                table: "DepartmentProductionOrders",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Notes",
                table: "CustomerQuotations",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "OnHold",
                table: "CustomerQuotations",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "QuotationDate",
                table: "CustomerQuotations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RequiredDeliveryDate",
                table: "CustomerQuotations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SubmittedAt",
                table: "CustomerQuotations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SubmittedById",
                table: "CustomerQuotations",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Loose",
                table: "CustomerQuotationItems",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Shippers",
                table: "CustomerQuotationItems",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CustomerQuotationHolds",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CustomerQuotationId = table.Column<Guid>(type: "uuid", nullable: false),
                    Held = table.Column<bool>(type: "boolean", nullable: false),
                    Note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ById = table.Column<Guid>(type: "uuid", nullable: false),
                    At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomerQuotationHolds", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CustomerQuotationHolds_CustomerQuotations_CustomerQuotation~",
                        column: x => x.CustomerQuotationId,
                        principalTable: "CustomerQuotations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DepartmentProductionOrders_CustomerQuotationId_DepartmentId",
                table: "DepartmentProductionOrders",
                columns: new[] { "CustomerQuotationId", "DepartmentId" },
                unique: true,
                filter: "\"CustomerQuotationId\" IS NOT NULL AND \"DeletedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerQuotationHolds_CustomerQuotationId",
                table: "CustomerQuotationHolds",
                column: "CustomerQuotationId");
            // The founder's decision: every quotation made before the CRM rebuild returns to Draft. Their earlier customer
            // orders stay as they are, with their packing lists, but no longer count as the quotation's order, so a later
            // Submit makes a fresh order and production orders instead of a second copy of the old one.
            migrationBuilder.Sql("""
                UPDATE "ProductionOrders" SET "SourceCustomerQuotationId" = NULL WHERE "SourceCustomerQuotationId" IS NOT NULL;
                UPDATE "CustomerQuotations"
                SET "Status" = 0, "Approved" = FALSE, "OnHold" = FALSE,
                    "QuotationDate" = date_trunc('day', "CreatedAt"),
                    "RequiredDeliveryDate" = date_trunc('day', COALESCE("ValidUntil", "CreatedAt"))
                WHERE "AmendsQuotationId" IS NULL;
                """);

            foreach (var key in Keys)
                migrationBuilder.Sql($$"""
                    INSERT INTO "roleclaims" ("RoleId", "ClaimType", "ClaimValue")
                    SELECT DISTINCT source."RoleId", 'permission', '{{key}}'
                    FROM "roleclaims" source
                    WHERE source."ClaimType" = 'permission' AND source."ClaimValue" = 'CreateCustomerQuotation'
                      AND NOT EXISTS (
                          SELECT 1 FROM "roleclaims" existing
                          WHERE existing."RoleId" = source."RoleId" AND existing."ClaimType" = 'permission'
                            AND existing."ClaimValue" = '{{key}}');

                    INSERT INTO "PermissionTypes" ("Id", "Key", "RoleClaimId", "Type")
                    SELECT DISTINCT ON (target."Id", granted."Type") gen_random_uuid(), '{{key}}', target."Id", granted."Type"
                    FROM "roleclaims" source
                    JOIN "PermissionTypes" granted ON granted."RoleClaimId" = source."Id"
                    JOIN "roleclaims" target ON target."RoleId" = source."RoleId" AND target."ClaimType" = 'permission'
                         AND target."ClaimValue" = '{{key}}'
                    WHERE source."ClaimType" = 'permission' AND source."ClaimValue" = 'CreateCustomerQuotation'
                      AND NOT EXISTS (
                          SELECT 1 FROM "PermissionTypes" existing
                          WHERE existing."RoleClaimId" = target."Id" AND existing."Type" = granted."Type");
                    """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The returned-to-Draft statuses and detached orders are not restored.
            foreach (var key in Keys)
                migrationBuilder.Sql($$"""
                    DELETE FROM "PermissionTypes" WHERE "Key" = '{{key}}';
                    DELETE FROM "roleclaims" WHERE "ClaimType" = 'permission' AND "ClaimValue" = '{{key}}';
                    """);
            migrationBuilder.DropTable(
                name: "CustomerQuotationHolds");

            migrationBuilder.DropIndex(
                name: "IX_DepartmentProductionOrders_CustomerQuotationId_DepartmentId",
                table: "DepartmentProductionOrders");

            migrationBuilder.DropColumn(
                name: "CustomerQuotationId",
                table: "DepartmentProductionOrders");

            migrationBuilder.DropColumn(
                name: "Notes",
                table: "CustomerQuotations");

            migrationBuilder.DropColumn(
                name: "OnHold",
                table: "CustomerQuotations");

            migrationBuilder.DropColumn(
                name: "QuotationDate",
                table: "CustomerQuotations");

            migrationBuilder.DropColumn(
                name: "RequiredDeliveryDate",
                table: "CustomerQuotations");

            migrationBuilder.DropColumn(
                name: "SubmittedAt",
                table: "CustomerQuotations");

            migrationBuilder.DropColumn(
                name: "SubmittedById",
                table: "CustomerQuotations");

            migrationBuilder.DropColumn(
                name: "Loose",
                table: "CustomerQuotationItems");

            migrationBuilder.DropColumn(
                name: "Shippers",
                table: "CustomerQuotationItems");
        }
    }
}
