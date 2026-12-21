using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class AddFinishedGoodsRepackagingAndDocumentApproval : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "UnloadReason",
                table: "LoadingRecords",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RepackagingId",
                table: "ProductionExtraPackings",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "DamagedPacks",
                table: "LoadingRecordLines",
                type: "numeric(29,10)",
                precision: 29,
                scale: 10,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<bool>(
                name: "IsReplacement",
                table: "LoadingRecordLines",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "NoLabelAtReceipt",
                table: "FinishedGoodsTransferNotes",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<Guid>(
                name: "RepackagingId",
                table: "FinishedGoodsTransferNotes",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReturnReason",
                table: "FinishedGoodsTransferNotes",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ReturnedAt",
                table: "FinishedGoodsTransferNotes",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ReturnedById",
                table: "FinishedGoodsTransferNotes",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "NoLabel",
                table: "FinishedGoodsReceiptAdjustments",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "PreviousNoLabel",
                table: "FinishedGoodsReceiptAdjustments",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<DateTime>(
                name: "DocumentsApprovedAt",
                table: "CommercialTransactions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PfiSentTo",
                table: "CommercialTransactions",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RevisionNumber",
                table: "CommercialTransactions",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "CommercialTransactionRevisions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CommercialTransactionId = table.Column<Guid>(type: "uuid", nullable: false),
                    RevisionNumber = table.Column<int>(type: "integer", nullable: false),
                    PfiCode = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    PfiGeneratedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    InvoiceCode = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    InvoiceGeneratedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DocumentsApprovedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    PfiSentAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    PfiSentTo = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    PricedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LinesJson = table.Column<string>(type: "text", nullable: true),
                    SupersededAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    SupersededById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CommercialTransactionRevisions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CommercialTransactionRevisions_CommercialTransactions_Comme~",
                        column: x => x.CommercialTransactionId,
                        principalTable: "CommercialTransactions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "FinishedGoodsRepackagings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    Source = table.Column<int>(type: "integer", nullable: false),
                    FinishedGoodsTransferNoteId = table.Column<Guid>(type: "uuid", nullable: false),
                    BatchManufacturingRecordId = table.Column<Guid>(type: "uuid", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uuid", nullable: true),
                    DamagedQuantity = table.Column<decimal>(type: "numeric", nullable: false),
                    NoLabelQuantity = table.Column<decimal>(type: "numeric", nullable: false),
                    UnitsPerPack = table.Column<decimal>(type: "numeric", nullable: false),
                    Notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    LoadingRecordId = table.Column<Guid>(type: "uuid", nullable: true),
                    AllocateProductionOrderId = table.Column<Guid>(type: "uuid", nullable: true),
                    ReplacedPacks = table.Column<decimal>(type: "numeric", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinishedGoodsRepackagings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinishedGoodsRepackagings_AllocateProductionOrders_Allocate~",
                        column: x => x.AllocateProductionOrderId,
                        principalTable: "AllocateProductionOrders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinishedGoodsRepackagings_BatchManufacturingRecords_BatchMa~",
                        column: x => x.BatchManufacturingRecordId,
                        principalTable: "BatchManufacturingRecords",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinishedGoodsRepackagings_Departments_DepartmentId",
                        column: x => x.DepartmentId,
                        principalTable: "Departments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinishedGoodsRepackagings_FinishedGoodsTransferNotes_Finish~",
                        column: x => x.FinishedGoodsTransferNoteId,
                        principalTable: "FinishedGoodsTransferNotes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinishedGoodsRepackagings_LoadingRecords_LoadingRecordId",
                        column: x => x.LoadingRecordId,
                        principalTable: "LoadingRecords",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinishedGoodsRepackagings_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinishedGoodsRepackagings_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_FinishedGoodsRepackagings_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_ProductionExtraPackings_RepackagingId",
                table: "ProductionExtraPackings",
                column: "RepackagingId");

            migrationBuilder.CreateIndex(
                name: "IX_FinishedGoodsTransferNotes_RepackagingId",
                table: "FinishedGoodsTransferNotes",
                column: "RepackagingId");

            migrationBuilder.CreateIndex(
                name: "IX_CommercialTransactionRevisions_CommercialTransactionId_Revi~",
                table: "CommercialTransactionRevisions",
                columns: new[] { "CommercialTransactionId", "RevisionNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinishedGoodsRepackagings_AllocateProductionOrderId",
                table: "FinishedGoodsRepackagings",
                column: "AllocateProductionOrderId");

            migrationBuilder.CreateIndex(
                name: "IX_FinishedGoodsRepackagings_BatchManufacturingRecordId",
                table: "FinishedGoodsRepackagings",
                column: "BatchManufacturingRecordId");

            migrationBuilder.CreateIndex(
                name: "IX_FinishedGoodsRepackagings_Code",
                table: "FinishedGoodsRepackagings",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinishedGoodsRepackagings_CreatedById",
                table: "FinishedGoodsRepackagings",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinishedGoodsRepackagings_DepartmentId",
                table: "FinishedGoodsRepackagings",
                column: "DepartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_FinishedGoodsRepackagings_LastDeletedById",
                table: "FinishedGoodsRepackagings",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinishedGoodsRepackagings_LastUpdatedById",
                table: "FinishedGoodsRepackagings",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinishedGoodsRepackagings_LoadingRecordId",
                table: "FinishedGoodsRepackagings",
                column: "LoadingRecordId");

            migrationBuilder.CreateIndex(
                name: "IX_FinishedGoodsRepackagings_ReceiptNote",
                table: "FinishedGoodsRepackagings",
                column: "FinishedGoodsTransferNoteId",
                unique: true,
                filter: "\"Source\" = 0 AND \"DeletedAt\" IS NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_FinishedGoodsTransferNotes_FinishedGoodsRepackagings_Repack~",
                table: "FinishedGoodsTransferNotes",
                column: "RepackagingId",
                principalTable: "FinishedGoodsRepackagings",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ProductionExtraPackings_FinishedGoodsRepackagings_Repackagi~",
                table: "ProductionExtraPackings",
                column: "RepackagingId",
                principalTable: "FinishedGoodsRepackagings",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            // Whoever receives transfers can return one sent by mistake; the store and the sending departments see the repackaging records.
            migrationBuilder.Sql("""
                INSERT INTO "roleclaims" ("RoleId", "ClaimType", "ClaimValue")
                SELECT DISTINCT source."RoleId", 'permission', 'CanReturnFgtn'
                FROM "roleclaims" source
                WHERE source."ClaimType" = 'permission' AND source."ClaimValue" IN ('CanApproveFgtn')
                  AND NOT EXISTS (
                      SELECT 1 FROM "roleclaims" existing
                      WHERE existing."RoleId" = source."RoleId" AND existing."ClaimType" = 'permission'
                        AND existing."ClaimValue" = 'CanReturnFgtn');

                INSERT INTO "PermissionTypes" ("Id", "Key", "RoleClaimId", "Type")
                SELECT DISTINCT ON (target."Id", granted."Type") gen_random_uuid(), 'CanReturnFgtn', target."Id", granted."Type"
                FROM "roleclaims" source
                JOIN "PermissionTypes" granted ON granted."RoleClaimId" = source."Id"
                JOIN "roleclaims" target ON target."RoleId" = source."RoleId" AND target."ClaimType" = 'permission'
                     AND target."ClaimValue" = 'CanReturnFgtn'
                WHERE source."ClaimType" = 'permission' AND source."ClaimValue" IN ('CanApproveFgtn')
                  AND NOT EXISTS (
                      SELECT 1 FROM "PermissionTypes" existing
                      WHERE existing."RoleClaimId" = target."Id" AND existing."Type" = granted."Type");

                INSERT INTO "roleclaims" ("RoleId", "ClaimType", "ClaimValue")
                SELECT DISTINCT source."RoleId", 'permission', 'CanUnloadFinishedGoods'
                FROM "roleclaims" source
                WHERE source."ClaimType" = 'permission' AND source."ClaimValue" IN ('CanLoadFinishedGoods')
                  AND NOT EXISTS (
                      SELECT 1 FROM "roleclaims" existing
                      WHERE existing."RoleId" = source."RoleId" AND existing."ClaimType" = 'permission'
                        AND existing."ClaimValue" = 'CanUnloadFinishedGoods');

                INSERT INTO "PermissionTypes" ("Id", "Key", "RoleClaimId", "Type")
                SELECT DISTINCT ON (target."Id", granted."Type") gen_random_uuid(), 'CanUnloadFinishedGoods', target."Id", granted."Type"
                FROM "roleclaims" source
                JOIN "PermissionTypes" granted ON granted."RoleClaimId" = source."Id"
                JOIN "roleclaims" target ON target."RoleId" = source."RoleId" AND target."ClaimType" = 'permission'
                     AND target."ClaimValue" = 'CanUnloadFinishedGoods'
                WHERE source."ClaimType" = 'permission' AND source."ClaimValue" IN ('CanLoadFinishedGoods')
                  AND NOT EXISTS (
                      SELECT 1 FROM "PermissionTypes" existing
                      WHERE existing."RoleClaimId" = target."Id" AND existing."Type" = granted."Type");

                INSERT INTO "roleclaims" ("RoleId", "ClaimType", "ClaimValue")
                SELECT DISTINCT source."RoleId", 'permission', 'CanViewFinishedGoodsRepackaging'
                FROM "roleclaims" source
                WHERE source."ClaimType" = 'permission' AND source."ClaimValue" IN ('CanViewFgtn', 'CanCreateFgtn')
                  AND NOT EXISTS (
                      SELECT 1 FROM "roleclaims" existing
                      WHERE existing."RoleId" = source."RoleId" AND existing."ClaimType" = 'permission'
                        AND existing."ClaimValue" = 'CanViewFinishedGoodsRepackaging');

                INSERT INTO "PermissionTypes" ("Id", "Key", "RoleClaimId", "Type")
                SELECT DISTINCT ON (target."Id", granted."Type") gen_random_uuid(), 'CanViewFinishedGoodsRepackaging', target."Id", granted."Type"
                FROM "roleclaims" source
                JOIN "PermissionTypes" granted ON granted."RoleClaimId" = source."Id"
                JOIN "roleclaims" target ON target."RoleId" = source."RoleId" AND target."ClaimType" = 'permission'
                     AND target."ClaimValue" = 'CanViewFinishedGoodsRepackaging'
                WHERE source."ClaimType" = 'permission' AND source."ClaimValue" IN ('CanViewFgtn', 'CanCreateFgtn')
                  AND NOT EXISTS (
                      SELECT 1 FROM "PermissionTypes" existing
                      WHERE existing."RoleClaimId" = target."Id" AND existing."Type" = granted."Type");
                """);
            // The documents are now approved before the customer sees them. A PFI generated with its invoice but not yet sent
            // waits for that approval; a PFI already sent keeps its approval after the customer's PO.
            migrationBuilder.Sql("""
                UPDATE "CommercialTransactions" SET "Status" = 4, "Version" = "Version" + 1 WHERE "Status" = 2;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The earlier version knows no approval before sending, no rejection and no recost: those transactions go back to
            // the step their documents had reached.
            migrationBuilder.Sql("""
                UPDATE "CommercialTransactions" SET "Status" = CASE WHEN "PfiSentAt" IS NOT NULL THEN 3 WHEN "InvoiceCode" IS NOT NULL THEN 2 ELSE 0 END
                WHERE "Status" IN (6, 7) OR ("Status" = 4 AND "CustomerPoReconciledAt" IS NULL);
                """);
            // Removes every grant of the keys, including any an administrator made after Up.
            migrationBuilder.Sql("""
                DELETE FROM "PermissionTypes" WHERE "Key" IN ('CanReturnFgtn', 'CanUnloadFinishedGoods', 'CanViewFinishedGoodsRepackaging');
                DELETE FROM "roleclaims" WHERE "ClaimType" = 'permission' AND "ClaimValue" IN ('CanReturnFgtn', 'CanUnloadFinishedGoods', 'CanViewFinishedGoodsRepackaging');
                """);
            migrationBuilder.DropForeignKey(
                name: "FK_FinishedGoodsTransferNotes_FinishedGoodsRepackagings_Repack~",
                table: "FinishedGoodsTransferNotes");

            migrationBuilder.DropForeignKey(
                name: "FK_ProductionExtraPackings_FinishedGoodsRepackagings_Repackagi~",
                table: "ProductionExtraPackings");

            migrationBuilder.DropTable(
                name: "CommercialTransactionRevisions");

            migrationBuilder.DropTable(
                name: "FinishedGoodsRepackagings");

            migrationBuilder.DropIndex(
                name: "IX_ProductionExtraPackings_RepackagingId",
                table: "ProductionExtraPackings");

            migrationBuilder.DropIndex(
                name: "IX_FinishedGoodsTransferNotes_RepackagingId",
                table: "FinishedGoodsTransferNotes");

            migrationBuilder.DropColumn(
                name: "UnloadReason",
                table: "LoadingRecords");

            migrationBuilder.DropColumn(
                name: "RepackagingId",
                table: "ProductionExtraPackings");

            migrationBuilder.DropColumn(
                name: "DamagedPacks",
                table: "LoadingRecordLines");

            migrationBuilder.DropColumn(
                name: "IsReplacement",
                table: "LoadingRecordLines");

            migrationBuilder.DropColumn(
                name: "NoLabelAtReceipt",
                table: "FinishedGoodsTransferNotes");

            migrationBuilder.DropColumn(
                name: "RepackagingId",
                table: "FinishedGoodsTransferNotes");

            migrationBuilder.DropColumn(
                name: "ReturnReason",
                table: "FinishedGoodsTransferNotes");

            migrationBuilder.DropColumn(
                name: "ReturnedAt",
                table: "FinishedGoodsTransferNotes");

            migrationBuilder.DropColumn(
                name: "ReturnedById",
                table: "FinishedGoodsTransferNotes");

            migrationBuilder.DropColumn(
                name: "NoLabel",
                table: "FinishedGoodsReceiptAdjustments");

            migrationBuilder.DropColumn(
                name: "PreviousNoLabel",
                table: "FinishedGoodsReceiptAdjustments");

            migrationBuilder.DropColumn(
                name: "DocumentsApprovedAt",
                table: "CommercialTransactions");

            migrationBuilder.DropColumn(
                name: "PfiSentTo",
                table: "CommercialTransactions");

            migrationBuilder.DropColumn(
                name: "RevisionNumber",
                table: "CommercialTransactions");
        }
    }
}
