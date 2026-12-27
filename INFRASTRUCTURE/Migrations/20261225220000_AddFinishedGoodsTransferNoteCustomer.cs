using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class AddFinishedGoodsTransferNoteCustomer : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "CustomerHoldReleasedAt",
                table: "FinishedGoodsTransferNotes",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CustomerId",
                table: "FinishedGoodsTransferNotes",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinishedGoodsTransferNotes_CustomerId",
                table: "FinishedGoodsTransferNotes",
                column: "CustomerId");

            migrationBuilder.AddForeignKey(
                name: "FK_FinishedGoodsTransferNotes_Customers_CustomerId",
                table: "FinishedGoodsTransferNotes",
                column: "CustomerId",
                principalTable: "Customers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_FinishedGoodsTransferNotes_Customers_CustomerId",
                table: "FinishedGoodsTransferNotes");

            migrationBuilder.DropIndex(
                name: "IX_FinishedGoodsTransferNotes_CustomerId",
                table: "FinishedGoodsTransferNotes");

            migrationBuilder.DropColumn(
                name: "CustomerHoldReleasedAt",
                table: "FinishedGoodsTransferNotes");

            migrationBuilder.DropColumn(
                name: "CustomerId",
                table: "FinishedGoodsTransferNotes");
        }
    }
}
