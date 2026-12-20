using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <summary>
    /// Costing's Commercial Transactions (one customer's packing lists consolidated and priced) and the
    /// packing list's own code (PL Ref). Existing packing lists get codes from their creation date
    /// (PL-yyMMdd-nnn, a revision keeps its first list's code with -R and its number); no other data
    /// changes. The three new keys go to every role that can generate proformas today, with the same
    /// access types, because consolidation replaces that step.
    /// </summary>
    public partial class AddCommercialTransactions : Migration
    {
        private static readonly string[] Keys =
            ["CanViewCommercialTransactions", "CanCreateCommercialTransaction", "CanCancelCommercialTransaction"];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Code",
                table: "AllocateProductionOrders",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.Sql("""
                WITH RECURSIVE firsts AS (
                    SELECT "Id", 'PL-' || to_char("CreatedAt", 'YYMMDD') || '-' || lpad(n::text, greatest(3, length(n::text)), '0') AS root
                    FROM (SELECT "Id", "CreatedAt", row_number() OVER (PARTITION BY to_char("CreatedAt", 'YYMMDD') ORDER BY "CreatedAt", "Id") AS n
                          FROM "AllocateProductionOrders" WHERE "RevisionOfId" IS NULL) numbered
                ), chain AS (
                    SELECT "Id", root FROM firsts
                    UNION ALL
                    SELECT list."Id", chain.root FROM "AllocateProductionOrders" list JOIN chain ON list."RevisionOfId" = chain."Id"
                )
                UPDATE "AllocateProductionOrders" list
                SET "Code" = CASE WHEN list."RevisionNumber" > 0 THEN chain.root || '-R' || list."RevisionNumber" ELSE chain.root END
                FROM chain WHERE chain."Id" = list."Id" AND list."Code" IS NULL;
                """);

            migrationBuilder.CreateTable(
                name: "CommercialTransactions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    CustomerId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    PricedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    CancelledAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CancelledById = table.Column<Guid>(type: "uuid", nullable: true),
                    CancellationReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CommercialTransactions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CommercialTransactions_Customers_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CommercialTransactions_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CommercialTransactions_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_CommercialTransactions_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "CommercialTransactionLines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CommercialTransactionId = table.Column<Guid>(type: "uuid", nullable: false),
                    AllocateProductionOrderId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductPackingId = table.Column<Guid>(type: "uuid", nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    UnitPrice = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    DiscountPercent = table.Column<decimal>(type: "numeric(9,4)", precision: 9, scale: 4, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    CurrencyId = table.Column<Guid>(type: "uuid", nullable: false),
                    PriceSource = table.Column<int>(type: "integer", nullable: false),
                    CustomerPricingAgreementId = table.Column<Guid>(type: "uuid", nullable: true),
                    PriceListRevisionId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CommercialTransactionLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CommercialTransactionLines_CommercialTransactions_Commercia~",
                        column: x => x.CommercialTransactionId,
                        principalTable: "CommercialTransactions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "CommercialTransactionPackingLists",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CommercialTransactionId = table.Column<Guid>(type: "uuid", nullable: false),
                    AllocateProductionOrderId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReleasedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CommercialTransactionPackingLists", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CommercialTransactionPackingLists_AllocateProductionOrders_~",
                        column: x => x.AllocateProductionOrderId,
                        principalTable: "AllocateProductionOrders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CommercialTransactionPackingLists_CommercialTransactions_Co~",
                        column: x => x.CommercialTransactionId,
                        principalTable: "CommercialTransactions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AllocateProductionOrders_Code",
                table: "AllocateProductionOrders",
                column: "Code",
                unique: true,
                filter: "\"Code\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_CommercialTransactionLines_CommercialTransactionId_Allocate~",
                table: "CommercialTransactionLines",
                columns: new[] { "CommercialTransactionId", "AllocateProductionOrderId", "ProductId", "ProductPackingId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CommercialTransactionPackingLists_CommercialTransactionId",
                table: "CommercialTransactionPackingLists",
                column: "CommercialTransactionId");

            migrationBuilder.CreateIndex(
                name: "IX_CommercialTransactionPackingLists_OneLive",
                table: "CommercialTransactionPackingLists",
                column: "AllocateProductionOrderId",
                unique: true,
                filter: "\"ReleasedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_CommercialTransactions_Code",
                table: "CommercialTransactions",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CommercialTransactions_CreatedById",
                table: "CommercialTransactions",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_CommercialTransactions_CustomerId_Status",
                table: "CommercialTransactions",
                columns: new[] { "CustomerId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_CommercialTransactions_LastDeletedById",
                table: "CommercialTransactions",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_CommercialTransactions_LastUpdatedById",
                table: "CommercialTransactions",
                column: "LastUpdatedById");

            foreach (var key in Keys)
                migrationBuilder.Sql($$"""
                    INSERT INTO "roleclaims" ("RoleId", "ClaimType", "ClaimValue")
                    SELECT DISTINCT source."RoleId", 'permission', '{{key}}'
                    FROM "roleclaims" source
                    WHERE source."ClaimType" = 'permission' AND source."ClaimValue" = 'CanGenerateProformaInvoice'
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
                    WHERE source."ClaimType" = 'permission' AND source."ClaimValue" = 'CanGenerateProformaInvoice'
                      AND NOT EXISTS (
                          SELECT 1 FROM "PermissionTypes" existing
                          WHERE existing."RoleClaimId" = target."Id" AND existing."Type" = granted."Type");
                    """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Removes every grant of the three keys, including any an administrator made after Up.
            foreach (var key in Keys)
                migrationBuilder.Sql($$"""
                    DELETE FROM "PermissionTypes" WHERE "Key" = '{{key}}';
                    DELETE FROM "roleclaims" WHERE "ClaimType" = 'permission' AND "ClaimValue" = '{{key}}';
                    """);

            migrationBuilder.DropTable(
                name: "CommercialTransactionLines");

            migrationBuilder.DropTable(
                name: "CommercialTransactionPackingLists");

            migrationBuilder.DropTable(
                name: "CommercialTransactions");

            migrationBuilder.DropIndex(
                name: "IX_AllocateProductionOrders_Code",
                table: "AllocateProductionOrders");

            migrationBuilder.DropColumn(
                name: "Code",
                table: "AllocateProductionOrders");
        }
    }
}
