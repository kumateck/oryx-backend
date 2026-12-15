using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class AddPackingListRevisions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "AmendmentAppliedAt",
                table: "CustomerQuotations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AmendmentReason",
                table: "CustomerQuotations",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "AmendsQuotationId",
                table: "CustomerQuotations",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Revision",
                table: "CustomerQuotations",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "SupersededAt",
                table: "CustomerQuotations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RevisedAt",
                table: "AllocateProductionOrders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RevisedById",
                table: "AllocateProductionOrders",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RevisionNumber",
                table: "AllocateProductionOrders",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<Guid>(
                name: "RevisionOfId",
                table: "AllocateProductionOrders",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RevisionRequiredAt",
                table: "AllocateProductionOrders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RevisionRequiredByQuotationId",
                table: "AllocateProductionOrders",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RevisionRequiredReason",
                table: "AllocateProductionOrders",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_CustomerQuotations_AmendsQuotationId_Revision",
                table: "CustomerQuotations",
                columns: new[] { "AmendsQuotationId", "Revision" },
                unique: true,
                filter: "\"AmendsQuotationId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_AllocateProductionOrders_RevisionOfId",
                table: "AllocateProductionOrders",
                column: "RevisionOfId");

            migrationBuilder.AddForeignKey(
                name: "FK_CustomerQuotations_CustomerQuotations_AmendsQuotationId",
                table: "CustomerQuotations",
                column: "AmendsQuotationId",
                principalTable: "CustomerQuotations",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_CustomerQuotations_CustomerQuotations_AmendsQuotationId",
                table: "CustomerQuotations");

            migrationBuilder.DropIndex(
                name: "IX_CustomerQuotations_AmendsQuotationId_Revision",
                table: "CustomerQuotations");

            migrationBuilder.DropIndex(
                name: "IX_AllocateProductionOrders_RevisionOfId",
                table: "AllocateProductionOrders");

            migrationBuilder.DropColumn(
                name: "AmendmentAppliedAt",
                table: "CustomerQuotations");

            migrationBuilder.DropColumn(
                name: "AmendmentReason",
                table: "CustomerQuotations");

            migrationBuilder.DropColumn(
                name: "AmendsQuotationId",
                table: "CustomerQuotations");

            migrationBuilder.DropColumn(
                name: "Revision",
                table: "CustomerQuotations");

            migrationBuilder.DropColumn(
                name: "SupersededAt",
                table: "CustomerQuotations");

            migrationBuilder.DropColumn(
                name: "RevisedAt",
                table: "AllocateProductionOrders");

            migrationBuilder.DropColumn(
                name: "RevisedById",
                table: "AllocateProductionOrders");

            migrationBuilder.DropColumn(
                name: "RevisionNumber",
                table: "AllocateProductionOrders");

            migrationBuilder.DropColumn(
                name: "RevisionOfId",
                table: "AllocateProductionOrders");

            migrationBuilder.DropColumn(
                name: "RevisionRequiredAt",
                table: "AllocateProductionOrders");

            migrationBuilder.DropColumn(
                name: "RevisionRequiredByQuotationId",
                table: "AllocateProductionOrders");

            migrationBuilder.DropColumn(
                name: "RevisionRequiredReason",
                table: "AllocateProductionOrders");
        }
    }
}
