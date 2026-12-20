using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class AddFinishedGoodsShipping : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "BatchSubstitutions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    AllocateProductionOrderId = table.Column<Guid>(type: "uuid", nullable: false),
                    OriginalNoteId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReplacementNoteId = table.Column<Guid>(type: "uuid", nullable: false),
                    Packs = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DecisionComments = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BatchSubstitutions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BatchSubstitutions_AllocateProductionOrders_AllocateProduct~",
                        column: x => x.AllocateProductionOrderId,
                        principalTable: "AllocateProductionOrders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BatchSubstitutions_FinishedGoodsTransferNotes_OriginalNoteId",
                        column: x => x.OriginalNoteId,
                        principalTable: "FinishedGoodsTransferNotes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BatchSubstitutions_FinishedGoodsTransferNotes_ReplacementNo~",
                        column: x => x.ReplacementNoteId,
                        principalTable: "FinishedGoodsTransferNotes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BatchSubstitutions_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BatchSubstitutions_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_BatchSubstitutions_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "LoadingRecords",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    CommercialTransactionId = table.Column<Guid>(type: "uuid", nullable: false),
                    CustomerId = table.Column<Guid>(type: "uuid", nullable: false),
                    Vehicle = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    ContainerReference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    LoadingSupervisorId = table.Column<Guid>(type: "uuid", nullable: false),
                    DriverName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    DriverPhone = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    CompletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LoadingRecords", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LoadingRecords_CommercialTransactions_CommercialTransaction~",
                        column: x => x.CommercialTransactionId,
                        principalTable: "CommercialTransactions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LoadingRecords_Customers_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LoadingRecords_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LoadingRecords_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_LoadingRecords_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_LoadingRecords_users_LoadingSupervisorId",
                        column: x => x.LoadingSupervisorId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LoadingRecordLines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    LoadingRecordId = table.Column<Guid>(type: "uuid", nullable: false),
                    AllocateProductionOrderId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductPackingId = table.Column<Guid>(type: "uuid", nullable: true),
                    FinishedGoodsTransferNoteId = table.Column<Guid>(type: "uuid", nullable: false),
                    PlannedPacks = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    LoadedPacks = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    UnitsPerPack = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    ShortageReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LoadingRecordLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LoadingRecordLines_AllocateProductionOrders_AllocateProduct~",
                        column: x => x.AllocateProductionOrderId,
                        principalTable: "AllocateProductionOrders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LoadingRecordLines_FinishedGoodsTransferNotes_FinishedGoods~",
                        column: x => x.FinishedGoodsTransferNoteId,
                        principalTable: "FinishedGoodsTransferNotes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LoadingRecordLines_LoadingRecords_LoadingRecordId",
                        column: x => x.LoadingRecordId,
                        principalTable: "LoadingRecords",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_LoadingRecordLines_ProductPackings_ProductPackingId",
                        column: x => x.ProductPackingId,
                        principalTable: "ProductPackings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LoadingRecordLines_Products_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ShipmentWaybills",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    LoadingRecordId = table.Column<Guid>(type: "uuid", nullable: false),
                    DeliveryMethod = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    IssuedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    IssuedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DispatchedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DispatchedById = table.Column<Guid>(type: "uuid", nullable: true),
                    ShipmentStatus = table.Column<int>(type: "integer", nullable: true),
                    PodReference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    ReceivedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    DeliveryNotes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    PodRecordedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    PodRecordedById = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShipmentWaybills", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ShipmentWaybills_LoadingRecords_LoadingRecordId",
                        column: x => x.LoadingRecordId,
                        principalTable: "LoadingRecords",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ShipmentWaybills_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ShipmentWaybills_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_ShipmentWaybills_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "ShipmentWaybillLines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ShipmentWaybillId = table.Column<Guid>(type: "uuid", nullable: false),
                    LoadingRecordLineId = table.Column<Guid>(type: "uuid", nullable: false),
                    LoadedPacks = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    DeliveredPacks = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShipmentWaybillLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ShipmentWaybillLines_LoadingRecordLines_LoadingRecordLineId",
                        column: x => x.LoadingRecordLineId,
                        principalTable: "LoadingRecordLines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ShipmentWaybillLines_ShipmentWaybills_ShipmentWaybillId",
                        column: x => x.ShipmentWaybillId,
                        principalTable: "ShipmentWaybills",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_BatchSubstitutions_AllocateProductionOrderId",
                table: "BatchSubstitutions",
                column: "AllocateProductionOrderId");

            migrationBuilder.CreateIndex(
                name: "IX_BatchSubstitutions_Code",
                table: "BatchSubstitutions",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BatchSubstitutions_CreatedById",
                table: "BatchSubstitutions",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_BatchSubstitutions_LastDeletedById",
                table: "BatchSubstitutions",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_BatchSubstitutions_LastUpdatedById",
                table: "BatchSubstitutions",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_BatchSubstitutions_OriginalNoteId",
                table: "BatchSubstitutions",
                column: "OriginalNoteId");

            migrationBuilder.CreateIndex(
                name: "IX_BatchSubstitutions_ReplacementNoteId",
                table: "BatchSubstitutions",
                column: "ReplacementNoteId");

            migrationBuilder.CreateIndex(
                name: "IX_LoadingRecordLines_AllocateProductionOrderId",
                table: "LoadingRecordLines",
                column: "AllocateProductionOrderId");

            migrationBuilder.CreateIndex(
                name: "IX_LoadingRecordLines_FinishedGoodsTransferNoteId",
                table: "LoadingRecordLines",
                column: "FinishedGoodsTransferNoteId");

            migrationBuilder.CreateIndex(
                name: "IX_LoadingRecordLines_LoadingRecordId",
                table: "LoadingRecordLines",
                column: "LoadingRecordId");

            migrationBuilder.CreateIndex(
                name: "IX_LoadingRecordLines_ProductId",
                table: "LoadingRecordLines",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_LoadingRecordLines_ProductPackingId",
                table: "LoadingRecordLines",
                column: "ProductPackingId");

            migrationBuilder.CreateIndex(
                name: "IX_LoadingRecords_Code",
                table: "LoadingRecords",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LoadingRecords_CommercialTransactionId",
                table: "LoadingRecords",
                column: "CommercialTransactionId");

            migrationBuilder.CreateIndex(
                name: "IX_LoadingRecords_CreatedById",
                table: "LoadingRecords",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_LoadingRecords_CustomerId",
                table: "LoadingRecords",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_LoadingRecords_LastDeletedById",
                table: "LoadingRecords",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_LoadingRecords_LastUpdatedById",
                table: "LoadingRecords",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_LoadingRecords_LoadingSupervisorId",
                table: "LoadingRecords",
                column: "LoadingSupervisorId");

            migrationBuilder.CreateIndex(
                name: "IX_ShipmentWaybillLines_LoadingRecordLineId",
                table: "ShipmentWaybillLines",
                column: "LoadingRecordLineId");

            migrationBuilder.CreateIndex(
                name: "IX_ShipmentWaybillLines_ShipmentWaybillId",
                table: "ShipmentWaybillLines",
                column: "ShipmentWaybillId");

            migrationBuilder.CreateIndex(
                name: "IX_ShipmentWaybills_Code",
                table: "ShipmentWaybills",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ShipmentWaybills_CreatedById",
                table: "ShipmentWaybills",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_ShipmentWaybills_LastDeletedById",
                table: "ShipmentWaybills",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_ShipmentWaybills_LastUpdatedById",
                table: "ShipmentWaybills",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_ShipmentWaybills_LoadingRecordId",
                table: "ShipmentWaybills",
                column: "LoadingRecordId",
                unique: true,
                filter: "\"DeletedAt\" IS NULL");

            // The new page and the substitution history go to whoever sees finished goods waybills today; recording a
            // substitution to whoever loads. Approving and rejecting a substitution is granted to nobody until assigned.
            migrationBuilder.Sql("""
                INSERT INTO "roleclaims" ("RoleId", "ClaimType", "ClaimValue")
                SELECT DISTINCT source."RoleId", 'permission', 'CanViewFinishedGoodsShipping'
                FROM "roleclaims" source
                WHERE source."ClaimType" = 'permission' AND source."ClaimValue" = 'CanViewWaybillForFgw'
                  AND NOT EXISTS (
                      SELECT 1 FROM "roleclaims" existing
                      WHERE existing."RoleId" = source."RoleId" AND existing."ClaimType" = 'permission'
                        AND existing."ClaimValue" = 'CanViewFinishedGoodsShipping');

                INSERT INTO "PermissionTypes" ("Id", "Key", "RoleClaimId", "Type")
                SELECT DISTINCT ON (target."Id", granted."Type") gen_random_uuid(), 'CanViewFinishedGoodsShipping', target."Id", granted."Type"
                FROM "roleclaims" source
                JOIN "PermissionTypes" granted ON granted."RoleClaimId" = source."Id"
                JOIN "roleclaims" target ON target."RoleId" = source."RoleId" AND target."ClaimType" = 'permission'
                     AND target."ClaimValue" = 'CanViewFinishedGoodsShipping'
                WHERE source."ClaimType" = 'permission' AND source."ClaimValue" = 'CanViewWaybillForFgw'
                  AND NOT EXISTS (
                      SELECT 1 FROM "PermissionTypes" existing
                      WHERE existing."RoleClaimId" = target."Id" AND existing."Type" = granted."Type");
                """);

            migrationBuilder.Sql("""
                INSERT INTO "roleclaims" ("RoleId", "ClaimType", "ClaimValue")
                SELECT DISTINCT source."RoleId", 'permission', 'CanViewBatchSubstitutions'
                FROM "roleclaims" source
                WHERE source."ClaimType" = 'permission' AND source."ClaimValue" = 'CanViewWaybillForFgw'
                  AND NOT EXISTS (
                      SELECT 1 FROM "roleclaims" existing
                      WHERE existing."RoleId" = source."RoleId" AND existing."ClaimType" = 'permission'
                        AND existing."ClaimValue" = 'CanViewBatchSubstitutions');

                INSERT INTO "PermissionTypes" ("Id", "Key", "RoleClaimId", "Type")
                SELECT DISTINCT ON (target."Id", granted."Type") gen_random_uuid(), 'CanViewBatchSubstitutions', target."Id", granted."Type"
                FROM "roleclaims" source
                JOIN "PermissionTypes" granted ON granted."RoleClaimId" = source."Id"
                JOIN "roleclaims" target ON target."RoleId" = source."RoleId" AND target."ClaimType" = 'permission'
                     AND target."ClaimValue" = 'CanViewBatchSubstitutions'
                WHERE source."ClaimType" = 'permission' AND source."ClaimValue" = 'CanViewWaybillForFgw'
                  AND NOT EXISTS (
                      SELECT 1 FROM "PermissionTypes" existing
                      WHERE existing."RoleClaimId" = target."Id" AND existing."Type" = granted."Type");
                """);

            migrationBuilder.Sql("""
                INSERT INTO "roleclaims" ("RoleId", "ClaimType", "ClaimValue")
                SELECT DISTINCT source."RoleId", 'permission', 'CanRequestBatchSubstitution'
                FROM "roleclaims" source
                WHERE source."ClaimType" = 'permission' AND source."ClaimValue" = 'CanLoadFinishedGoods'
                  AND NOT EXISTS (
                      SELECT 1 FROM "roleclaims" existing
                      WHERE existing."RoleId" = source."RoleId" AND existing."ClaimType" = 'permission'
                        AND existing."ClaimValue" = 'CanRequestBatchSubstitution');

                INSERT INTO "PermissionTypes" ("Id", "Key", "RoleClaimId", "Type")
                SELECT DISTINCT ON (target."Id", granted."Type") gen_random_uuid(), 'CanRequestBatchSubstitution', target."Id", granted."Type"
                FROM "roleclaims" source
                JOIN "PermissionTypes" granted ON granted."RoleClaimId" = source."Id"
                JOIN "roleclaims" target ON target."RoleId" = source."RoleId" AND target."ClaimType" = 'permission'
                     AND target."ClaimValue" = 'CanRequestBatchSubstitution'
                WHERE source."ClaimType" = 'permission' AND source."ClaimValue" = 'CanLoadFinishedGoods'
                  AND NOT EXISTS (
                      SELECT 1 FROM "PermissionTypes" existing
                      WHERE existing."RoleClaimId" = target."Id" AND existing."Type" = granted."Type");
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DELETE FROM "PermissionTypes" WHERE "Key" IN ('CanViewFinishedGoodsShipping', 'CanViewBatchSubstitutions', 'CanRequestBatchSubstitution', 'CanApproveBatchSubstitution', 'CanRejectBatchSubstitution');
                DELETE FROM "roleclaims" WHERE "ClaimType" = 'permission' AND "ClaimValue" IN ('CanViewFinishedGoodsShipping', 'CanViewBatchSubstitutions', 'CanRequestBatchSubstitution', 'CanApproveBatchSubstitution', 'CanRejectBatchSubstitution');
                """);
            migrationBuilder.DropTable(
                name: "BatchSubstitutions");

            migrationBuilder.DropTable(
                name: "ShipmentWaybillLines");

            migrationBuilder.DropTable(
                name: "LoadingRecordLines");

            migrationBuilder.DropTable(
                name: "ShipmentWaybills");

            migrationBuilder.DropTable(
                name: "LoadingRecords");
        }
    }
}
