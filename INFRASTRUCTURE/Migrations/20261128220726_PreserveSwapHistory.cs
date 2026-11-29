using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class PreserveSwapHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_SwapRequests_FirstSwapShelfMaterialBatches_ShelfMaterialBat~",
                table: "SwapRequests_FirstSwapShelfMaterialBatches");

            migrationBuilder.DropForeignKey(
                name: "FK_SwapRequests_SecondSwapShelfMaterialBatches_ShelfMaterialBa~",
                table: "SwapRequests_SecondSwapShelfMaterialBatches");

            migrationBuilder.DropIndex(
                name: "IX_SwapRequests_SecondSwapShelfMaterialBatches_ShelfMaterialBa~",
                table: "SwapRequests_SecondSwapShelfMaterialBatches");

            migrationBuilder.DropIndex(
                name: "IX_SwapRequests_FirstSwapShelfMaterialBatches_ShelfMaterialBat~",
                table: "SwapRequests_FirstSwapShelfMaterialBatches");

            migrationBuilder.AddColumn<Guid>(
                name: "WarehouseLocationShelfId",
                table: "SwapRequests_SecondSwapShelfMaterialBatches",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "WarehouseLocationShelfId",
                table: "SwapRequests_FirstSwapShelfMaterialBatches",
                type: "uuid",
                nullable: true);

            // Retain the location on all historical lines that survived the former cascade.
            migrationBuilder.Sql("""
                UPDATE "SwapRequests_FirstSwapShelfMaterialBatches" line
                SET "WarehouseLocationShelfId" = shelf."WarehouseLocationShelfId"
                FROM "ShelfMaterialBatches" shelf
                WHERE line."ShelfMaterialBatchId" = shelf."Id";

                UPDATE "SwapRequests_SecondSwapShelfMaterialBatches" line
                SET "WarehouseLocationShelfId" = shelf."WarehouseLocationShelfId"
                FROM "ShelfMaterialBatches" shelf
                WHERE line."ShelfMaterialBatchId" = shelf."Id";
                """);

            migrationBuilder.CreateIndex(
                name: "IX_SwapRequests_SecondSwapShelfMaterialBatches_WarehouseLocati~",
                table: "SwapRequests_SecondSwapShelfMaterialBatches",
                column: "WarehouseLocationShelfId");

            migrationBuilder.CreateIndex(
                name: "IX_SwapRequests_FirstSwapShelfMaterialBatches_WarehouseLocatio~",
                table: "SwapRequests_FirstSwapShelfMaterialBatches",
                column: "WarehouseLocationShelfId");

            migrationBuilder.AddForeignKey(
                name: "FK_SwapRequests_FirstSwapShelfMaterialBatches_WarehouseLocatio~",
                table: "SwapRequests_FirstSwapShelfMaterialBatches",
                column: "WarehouseLocationShelfId",
                principalTable: "WarehouseLocationShelves",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_SwapRequests_SecondSwapShelfMaterialBatches_WarehouseLocati~",
                table: "SwapRequests_SecondSwapShelfMaterialBatches",
                column: "WarehouseLocationShelfId",
                principalTable: "WarehouseLocationShelves",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_SwapRequests_FirstSwapShelfMaterialBatches_WarehouseLocatio~",
                table: "SwapRequests_FirstSwapShelfMaterialBatches");

            migrationBuilder.DropForeignKey(
                name: "FK_SwapRequests_SecondSwapShelfMaterialBatches_WarehouseLocati~",
                table: "SwapRequests_SecondSwapShelfMaterialBatches");

            migrationBuilder.DropIndex(
                name: "IX_SwapRequests_SecondSwapShelfMaterialBatches_WarehouseLocati~",
                table: "SwapRequests_SecondSwapShelfMaterialBatches");

            migrationBuilder.DropIndex(
                name: "IX_SwapRequests_FirstSwapShelfMaterialBatches_WarehouseLocatio~",
                table: "SwapRequests_FirstSwapShelfMaterialBatches");

            migrationBuilder.DropColumn(
                name: "WarehouseLocationShelfId",
                table: "SwapRequests_SecondSwapShelfMaterialBatches");

            migrationBuilder.DropColumn(
                name: "WarehouseLocationShelfId",
                table: "SwapRequests_FirstSwapShelfMaterialBatches");

            migrationBuilder.CreateIndex(
                name: "IX_SwapRequests_SecondSwapShelfMaterialBatches_ShelfMaterialBa~",
                table: "SwapRequests_SecondSwapShelfMaterialBatches",
                column: "ShelfMaterialBatchId");

            migrationBuilder.CreateIndex(
                name: "IX_SwapRequests_FirstSwapShelfMaterialBatches_ShelfMaterialBat~",
                table: "SwapRequests_FirstSwapShelfMaterialBatches",
                column: "ShelfMaterialBatchId");

            migrationBuilder.AddForeignKey(
                name: "FK_SwapRequests_FirstSwapShelfMaterialBatches_ShelfMaterialBat~",
                table: "SwapRequests_FirstSwapShelfMaterialBatches",
                column: "ShelfMaterialBatchId",
                principalTable: "ShelfMaterialBatches",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_SwapRequests_SecondSwapShelfMaterialBatches_ShelfMaterialBa~",
                table: "SwapRequests_SecondSwapShelfMaterialBatches",
                column: "ShelfMaterialBatchId",
                principalTable: "ShelfMaterialBatches",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
