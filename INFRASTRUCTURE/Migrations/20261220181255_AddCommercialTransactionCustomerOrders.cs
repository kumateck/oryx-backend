using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class AddCommercialTransactionCustomerOrders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ApprovedAt",
                table: "CommercialTransactions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CustomerPoAttachmentId",
                table: "CommercialTransactions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "CustomerPoDate",
                table: "CommercialTransactions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CustomerPoNotes",
                table: "CommercialTransactions",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CustomerPoNumber",
                table: "CommercialTransactions",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "CustomerPoReconciledAt",
                table: "CommercialTransactions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CustomerPoReconciledById",
                table: "CommercialTransactions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "InvoiceCode",
                table: "CommercialTransactions",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "InvoiceGeneratedAt",
                table: "CommercialTransactions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "InvoiceGeneratedById",
                table: "CommercialTransactions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PfiCode",
                table: "CommercialTransactions",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "PfiGeneratedAt",
                table: "CommercialTransactions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "PfiGeneratedById",
                table: "CommercialTransactions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "PfiSentAt",
                table: "CommercialTransactions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "PfiSentById",
                table: "CommercialTransactions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RejectedAt",
                table: "CommercialTransactions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RejectionReason",
                table: "CommercialTransactions",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_CommercialTransactions_InvoiceCode",
                table: "CommercialTransactions",
                column: "InvoiceCode",
                unique: true,
                filter: "\"InvoiceCode\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_CommercialTransactions_PfiCode",
                table: "CommercialTransactions",
                column: "PfiCode",
                unique: true,
                filter: "\"PfiCode\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_CommercialTransactions_InvoiceCode",
                table: "CommercialTransactions");

            migrationBuilder.DropIndex(
                name: "IX_CommercialTransactions_PfiCode",
                table: "CommercialTransactions");

            migrationBuilder.DropColumn(
                name: "ApprovedAt",
                table: "CommercialTransactions");

            migrationBuilder.DropColumn(
                name: "CustomerPoAttachmentId",
                table: "CommercialTransactions");

            migrationBuilder.DropColumn(
                name: "CustomerPoDate",
                table: "CommercialTransactions");

            migrationBuilder.DropColumn(
                name: "CustomerPoNotes",
                table: "CommercialTransactions");

            migrationBuilder.DropColumn(
                name: "CustomerPoNumber",
                table: "CommercialTransactions");

            migrationBuilder.DropColumn(
                name: "CustomerPoReconciledAt",
                table: "CommercialTransactions");

            migrationBuilder.DropColumn(
                name: "CustomerPoReconciledById",
                table: "CommercialTransactions");

            migrationBuilder.DropColumn(
                name: "InvoiceCode",
                table: "CommercialTransactions");

            migrationBuilder.DropColumn(
                name: "InvoiceGeneratedAt",
                table: "CommercialTransactions");

            migrationBuilder.DropColumn(
                name: "InvoiceGeneratedById",
                table: "CommercialTransactions");

            migrationBuilder.DropColumn(
                name: "PfiCode",
                table: "CommercialTransactions");

            migrationBuilder.DropColumn(
                name: "PfiGeneratedAt",
                table: "CommercialTransactions");

            migrationBuilder.DropColumn(
                name: "PfiGeneratedById",
                table: "CommercialTransactions");

            migrationBuilder.DropColumn(
                name: "PfiSentAt",
                table: "CommercialTransactions");

            migrationBuilder.DropColumn(
                name: "PfiSentById",
                table: "CommercialTransactions");

            migrationBuilder.DropColumn(
                name: "RejectedAt",
                table: "CommercialTransactions");

            migrationBuilder.DropColumn(
                name: "RejectionReason",
                table: "CommercialTransactions");
        }
    }
}
