using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class AddCostingPriceListCorrections : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_CostingPriceLists_Division_RevisionNumber",
                table: "CostingPriceLists");

            migrationBuilder.AddColumn<Guid>(
                name: "CorrectionOfId",
                table: "CostingPriceLists",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_CostingPriceLists_CorrectionOfId",
                table: "CostingPriceLists",
                column: "CorrectionOfId");

            migrationBuilder.CreateIndex(
                name: "IX_CostingPriceLists_Division_RevisionNumber",
                table: "CostingPriceLists",
                columns: new[] { "Division", "RevisionNumber" },
                unique: true,
                filter: "\"CorrectionOfId\" IS NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_CostingPriceLists_CostingPriceLists_CorrectionOfId",
                table: "CostingPriceLists",
                column: "CorrectionOfId",
                principalTable: "CostingPriceLists",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_CostingPriceLists_CostingPriceLists_CorrectionOfId",
                table: "CostingPriceLists");

            migrationBuilder.DropIndex(
                name: "IX_CostingPriceLists_CorrectionOfId",
                table: "CostingPriceLists");

            migrationBuilder.DropIndex(
                name: "IX_CostingPriceLists_Division_RevisionNumber",
                table: "CostingPriceLists");

            migrationBuilder.DropColumn(
                name: "CorrectionOfId",
                table: "CostingPriceLists");

            migrationBuilder.CreateIndex(
                name: "IX_CostingPriceLists_Division_RevisionNumber",
                table: "CostingPriceLists",
                columns: new[] { "Division", "RevisionNumber" },
                unique: true);
        }
    }
}
