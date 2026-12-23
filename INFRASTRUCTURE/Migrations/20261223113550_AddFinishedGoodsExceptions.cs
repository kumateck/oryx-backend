using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class AddFinishedGoodsExceptions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "CompletedAt",
                table: "FinishedGoodsRepackagings",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CompletedById",
                table: "FinishedGoodsRepackagings",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CompletionNotes",
                table: "FinishedGoodsRepackagings",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "FinishedGoodsExceptionId",
                table: "FinishedGoodsRepackagings",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "RepackedQuantity",
                table: "FinishedGoodsRepackagings",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<bool>(
                name: "Rework",
                table: "FinishedGoodsRepackagings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "CustomerStockTransfers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    BatchManufacturingRecordId = table.Column<Guid>(type: "uuid", nullable: false),
                    FinishedGoodsTransferNoteId = table.Column<Guid>(type: "uuid", nullable: false),
                    FromCustomerId = table.Column<Guid>(type: "uuid", nullable: false),
                    ToCustomerId = table.Column<Guid>(type: "uuid", nullable: false),
                    Packs = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    TransferredAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Reference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomerStockTransfers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CustomerStockTransfers_BatchManufacturingRecords_BatchManuf~",
                        column: x => x.BatchManufacturingRecordId,
                        principalTable: "BatchManufacturingRecords",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CustomerStockTransfers_Customers_FromCustomerId",
                        column: x => x.FromCustomerId,
                        principalTable: "Customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CustomerStockTransfers_Customers_ToCustomerId",
                        column: x => x.ToCustomerId,
                        principalTable: "Customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CustomerStockTransfers_FinishedGoodsTransferNotes_FinishedG~",
                        column: x => x.FinishedGoodsTransferNoteId,
                        principalTable: "FinishedGoodsTransferNotes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CustomerStockTransfers_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CustomerStockTransfers_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_CustomerStockTransfers_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "FinishedGoodsExceptions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    Type = table.Column<int>(type: "integer", nullable: false),
                    BatchManufacturingRecordId = table.Column<Guid>(type: "uuid", nullable: false),
                    FinishedGoodsTransferNoteId = table.Column<Guid>(type: "uuid", nullable: false),
                    CustomerId = table.Column<Guid>(type: "uuid", nullable: true),
                    AllocateProductionOrderId = table.Column<Guid>(type: "uuid", nullable: true),
                    OriginalWaybill = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Packs = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    UnitsPerPack = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    WithDepartmentPacks = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    ReadyPacks = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    LoadedPacks = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    SentBackPacks = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    DestroyedPacks = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    ReturnedToDepartmentPacks = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    RecallRecoveryId = table.Column<Guid>(type: "uuid", nullable: true),
                    DestructionEvidence = table.Column<string>(type: "character varying(700)", maxLength: 700, nullable: true),
                    DestroyedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DestroyedById = table.Column<Guid>(type: "uuid", nullable: true),
                    CancelledAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CancelledById = table.Column<Guid>(type: "uuid", nullable: true),
                    CancellationReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinishedGoodsExceptions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinishedGoodsExceptions_AllocateProductionOrders_AllocatePr~",
                        column: x => x.AllocateProductionOrderId,
                        principalTable: "AllocateProductionOrders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinishedGoodsExceptions_BatchManufacturingRecords_BatchManu~",
                        column: x => x.BatchManufacturingRecordId,
                        principalTable: "BatchManufacturingRecords",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinishedGoodsExceptions_Customers_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinishedGoodsExceptions_FinishedGoodsRecallRecoveries_Recal~",
                        column: x => x.RecallRecoveryId,
                        principalTable: "FinishedGoodsRecallRecoveries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinishedGoodsExceptions_FinishedGoodsTransferNotes_Finished~",
                        column: x => x.FinishedGoodsTransferNoteId,
                        principalTable: "FinishedGoodsTransferNotes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinishedGoodsExceptions_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinishedGoodsExceptions_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_FinishedGoodsExceptions_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "ReturnedGoodsShipments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    WaybillCode = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    CustomerId = table.Column<Guid>(type: "uuid", nullable: false),
                    Vehicle = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    DriverName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    DriverPhone = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    LoadingSupervisorId = table.Column<Guid>(type: "uuid", nullable: false),
                    LoadedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    DispatchedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DispatchedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeliveredAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DeliveredById = table.Column<Guid>(type: "uuid", nullable: true),
                    PodReference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    ReceivedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    DeliveryNotes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    UnloadReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReturnedGoodsShipments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ReturnedGoodsShipments_Customers_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ReturnedGoodsShipments_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ReturnedGoodsShipments_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_ReturnedGoodsShipments_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_ReturnedGoodsShipments_users_LoadingSupervisorId",
                        column: x => x.LoadingSupervisorId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ReturnedGoodsShipmentLines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ReturnedGoodsShipmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    FinishedGoodsExceptionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Packs = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReturnedGoodsShipmentLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ReturnedGoodsShipmentLines_FinishedGoodsExceptions_Finished~",
                        column: x => x.FinishedGoodsExceptionId,
                        principalTable: "FinishedGoodsExceptions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ReturnedGoodsShipmentLines_ReturnedGoodsShipments_ReturnedG~",
                        column: x => x.ReturnedGoodsShipmentId,
                        principalTable: "ReturnedGoodsShipments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FinishedGoodsRepackagings_FinishedGoodsExceptionId",
                table: "FinishedGoodsRepackagings",
                column: "FinishedGoodsExceptionId");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerStockTransfers_BatchManufacturingRecordId",
                table: "CustomerStockTransfers",
                column: "BatchManufacturingRecordId");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerStockTransfers_Code",
                table: "CustomerStockTransfers",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CustomerStockTransfers_CreatedById",
                table: "CustomerStockTransfers",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerStockTransfers_FinishedGoodsTransferNoteId",
                table: "CustomerStockTransfers",
                column: "FinishedGoodsTransferNoteId");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerStockTransfers_FromCustomerId",
                table: "CustomerStockTransfers",
                column: "FromCustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerStockTransfers_LastDeletedById",
                table: "CustomerStockTransfers",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerStockTransfers_LastUpdatedById",
                table: "CustomerStockTransfers",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerStockTransfers_ToCustomerId",
                table: "CustomerStockTransfers",
                column: "ToCustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_FinishedGoodsExceptions_AllocateProductionOrderId",
                table: "FinishedGoodsExceptions",
                column: "AllocateProductionOrderId");

            migrationBuilder.CreateIndex(
                name: "IX_FinishedGoodsExceptions_BatchManufacturingRecordId",
                table: "FinishedGoodsExceptions",
                column: "BatchManufacturingRecordId");

            migrationBuilder.CreateIndex(
                name: "IX_FinishedGoodsExceptions_Code",
                table: "FinishedGoodsExceptions",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinishedGoodsExceptions_CreatedById",
                table: "FinishedGoodsExceptions",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinishedGoodsExceptions_CustomerId",
                table: "FinishedGoodsExceptions",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_FinishedGoodsExceptions_FinishedGoodsTransferNoteId",
                table: "FinishedGoodsExceptions",
                column: "FinishedGoodsTransferNoteId");

            migrationBuilder.CreateIndex(
                name: "IX_FinishedGoodsExceptions_LastDeletedById",
                table: "FinishedGoodsExceptions",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinishedGoodsExceptions_LastUpdatedById",
                table: "FinishedGoodsExceptions",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinishedGoodsExceptions_RecallRecoveryId",
                table: "FinishedGoodsExceptions",
                column: "RecallRecoveryId");

            migrationBuilder.CreateIndex(
                name: "IX_ReturnedGoodsShipmentLines_FinishedGoodsExceptionId",
                table: "ReturnedGoodsShipmentLines",
                column: "FinishedGoodsExceptionId");

            migrationBuilder.CreateIndex(
                name: "IX_ReturnedGoodsShipmentLines_ReturnedGoodsShipmentId",
                table: "ReturnedGoodsShipmentLines",
                column: "ReturnedGoodsShipmentId");

            migrationBuilder.CreateIndex(
                name: "IX_ReturnedGoodsShipments_Code",
                table: "ReturnedGoodsShipments",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ReturnedGoodsShipments_CreatedById",
                table: "ReturnedGoodsShipments",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_ReturnedGoodsShipments_CustomerId",
                table: "ReturnedGoodsShipments",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_ReturnedGoodsShipments_LastDeletedById",
                table: "ReturnedGoodsShipments",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_ReturnedGoodsShipments_LastUpdatedById",
                table: "ReturnedGoodsShipments",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_ReturnedGoodsShipments_LoadingSupervisorId",
                table: "ReturnedGoodsShipments",
                column: "LoadingSupervisorId");

            migrationBuilder.CreateIndex(
                name: "IX_ReturnedGoodsShipments_WaybillCode",
                table: "ReturnedGoodsShipments",
                column: "WaybillCode",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_FinishedGoodsRepackagings_FinishedGoodsExceptions_FinishedG~",
                table: "FinishedGoodsRepackagings",
                column: "FinishedGoodsExceptionId",
                principalTable: "FinishedGoodsExceptions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_FinishedGoodsRepackagings_FinishedGoodsExceptions_FinishedG~",
                table: "FinishedGoodsRepackagings");

            migrationBuilder.DropTable(
                name: "CustomerStockTransfers");

            migrationBuilder.DropTable(
                name: "ReturnedGoodsShipmentLines");

            migrationBuilder.DropTable(
                name: "FinishedGoodsExceptions");

            migrationBuilder.DropTable(
                name: "ReturnedGoodsShipments");

            migrationBuilder.DropIndex(
                name: "IX_FinishedGoodsRepackagings_FinishedGoodsExceptionId",
                table: "FinishedGoodsRepackagings");

            migrationBuilder.DropColumn(
                name: "CompletedAt",
                table: "FinishedGoodsRepackagings");

            migrationBuilder.DropColumn(
                name: "CompletedById",
                table: "FinishedGoodsRepackagings");

            migrationBuilder.DropColumn(
                name: "CompletionNotes",
                table: "FinishedGoodsRepackagings");

            migrationBuilder.DropColumn(
                name: "FinishedGoodsExceptionId",
                table: "FinishedGoodsRepackagings");

            migrationBuilder.DropColumn(
                name: "RepackedQuantity",
                table: "FinishedGoodsRepackagings");

            migrationBuilder.DropColumn(
                name: "Rework",
                table: "FinishedGoodsRepackagings");
        }
    }
}
