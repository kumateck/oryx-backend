using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class AddFinishedGoodsReceiptDispositions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "DamagedAtReceipt",
                table: "FinishedGoodsTransferNotes",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "PhysicalCount",
                table: "FinishedGoodsTransferNotes",
                type: "numeric",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "QuarantinedAtReceipt",
                table: "FinishedGoodsTransferNotes",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "RejectedAtReceipt",
                table: "FinishedGoodsTransferNotes",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "FinishedGoodsReceiptAdjustments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    FinishedGoodsTransferNoteId = table.Column<Guid>(type: "uuid", nullable: false),
                    PreviousPhysicalCount = table.Column<decimal>(type: "numeric", nullable: false),
                    PreviousReceived = table.Column<decimal>(type: "numeric", nullable: false),
                    PreviousQuarantined = table.Column<decimal>(type: "numeric", nullable: false),
                    PreviousDamaged = table.Column<decimal>(type: "numeric", nullable: false),
                    PreviousRejected = table.Column<decimal>(type: "numeric", nullable: false),
                    PhysicalCount = table.Column<decimal>(type: "numeric", nullable: false),
                    Received = table.Column<decimal>(type: "numeric", nullable: false),
                    Quarantined = table.Column<decimal>(type: "numeric", nullable: false),
                    Damaged = table.Column<decimal>(type: "numeric", nullable: false),
                    Rejected = table.Column<decimal>(type: "numeric", nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    AdjustedById = table.Column<Guid>(type: "uuid", nullable: false),
                    AdjustedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinishedGoodsReceiptAdjustments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinishedGoodsReceiptAdjustments_FinishedGoodsTransferNotes_~",
                        column: x => x.FinishedGoodsTransferNoteId,
                        principalTable: "FinishedGoodsTransferNotes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FinishedGoodsReceiptAdjustments_FinishedGoodsTransferNoteId",
                table: "FinishedGoodsReceiptAdjustments",
                column: "FinishedGoodsTransferNoteId");
            // The receiving supervisors (CanApproveFgtn) adjust their receipts, as the receipt dialog does both.
            migrationBuilder.Sql("""
                INSERT INTO "roleclaims" ("RoleId", "ClaimType", "ClaimValue")
                SELECT DISTINCT source."RoleId", 'permission', 'CanAdjustFgtnReceipt'
                FROM "roleclaims" source
                WHERE source."ClaimType" = 'permission' AND source."ClaimValue" = 'CanApproveFgtn'
                  AND NOT EXISTS (
                      SELECT 1 FROM "roleclaims" existing
                      WHERE existing."RoleId" = source."RoleId" AND existing."ClaimType" = 'permission'
                        AND existing."ClaimValue" = 'CanAdjustFgtnReceipt');

                INSERT INTO "PermissionTypes" ("Id", "Key", "RoleClaimId", "Type")
                SELECT DISTINCT ON (target."Id", granted."Type") gen_random_uuid(), 'CanAdjustFgtnReceipt', target."Id", granted."Type"
                FROM "roleclaims" source
                JOIN "PermissionTypes" granted ON granted."RoleClaimId" = source."Id"
                JOIN "roleclaims" target ON target."RoleId" = source."RoleId" AND target."ClaimType" = 'permission'
                     AND target."ClaimValue" = 'CanAdjustFgtnReceipt'
                WHERE source."ClaimType" = 'permission' AND source."ClaimValue" = 'CanApproveFgtn'
                  AND NOT EXISTS (
                      SELECT 1 FROM "PermissionTypes" existing
                      WHERE existing."RoleClaimId" = target."Id" AND existing."Type" = granted."Type");
                """);
            // The process document has no approval round for a transfer: the warehouse's Confirm Receipt is its approval.
            // Transfers still waiting in that round become ready to receive; rejected ones stay rejected.
            migrationBuilder.Sql("""
                UPDATE "FinishedGoodsTransferNotes" SET "Approved" = TRUE
                WHERE "Approved" = FALSE AND "ApprovalRejectedAt" IS NULL AND "IsApproved" = FALSE;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Removes every grant of the key, including any an administrator made after Up.
            migrationBuilder.Sql("""
                DELETE FROM "PermissionTypes" WHERE "Key" = 'CanAdjustFgtnReceipt';
                DELETE FROM "roleclaims" WHERE "ClaimType" = 'permission' AND "ClaimValue" = 'CanAdjustFgtnReceipt';
                """);
            migrationBuilder.DropTable(
                name: "FinishedGoodsReceiptAdjustments");

            migrationBuilder.DropColumn(
                name: "DamagedAtReceipt",
                table: "FinishedGoodsTransferNotes");

            migrationBuilder.DropColumn(
                name: "PhysicalCount",
                table: "FinishedGoodsTransferNotes");

            migrationBuilder.DropColumn(
                name: "QuarantinedAtReceipt",
                table: "FinishedGoodsTransferNotes");

            migrationBuilder.DropColumn(
                name: "RejectedAtReceipt",
                table: "FinishedGoodsTransferNotes");
        }
    }
}
