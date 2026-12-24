using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class AddFinanceCompanySetup : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Address",
                table: "FinanceCompanies",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CountryPack",
                table: "FinanceCompanies",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "CountryPackVersion",
                table: "FinanceCompanies",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IndustryPack",
                table: "FinanceCompanies",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "IndustryPackVersion",
                table: "FinanceCompanies",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "InvoiceCurrencyId",
                table: "FinanceCompanies",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "TaxCurrencyId",
                table: "FinanceCompanies",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TaxNumber",
                table: "FinanceCompanies",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "UpdatedAt",
                table: "FinanceCompanies",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "UpdatedById",
                table: "FinanceCompanies",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Version",
                table: "FinanceCompanies",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceCompanies_InvoiceCurrencyId",
                table: "FinanceCompanies",
                column: "InvoiceCurrencyId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceCompanies_TaxCurrencyId",
                table: "FinanceCompanies",
                column: "TaxCurrencyId");

            migrationBuilder.AddForeignKey(
                name: "FK_FinanceCompanies_Currencies_InvoiceCurrencyId",
                table: "FinanceCompanies",
                column: "InvoiceCurrencyId",
                principalTable: "Currencies",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_FinanceCompanies_Currencies_TaxCurrencyId",
                table: "FinanceCompanies",
                column: "TaxCurrencyId",
                principalTable: "Currencies",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_FinanceCompanies_Currencies_InvoiceCurrencyId",
                table: "FinanceCompanies");

            migrationBuilder.DropForeignKey(
                name: "FK_FinanceCompanies_Currencies_TaxCurrencyId",
                table: "FinanceCompanies");

            migrationBuilder.DropIndex(
                name: "IX_FinanceCompanies_InvoiceCurrencyId",
                table: "FinanceCompanies");

            migrationBuilder.DropIndex(
                name: "IX_FinanceCompanies_TaxCurrencyId",
                table: "FinanceCompanies");

            migrationBuilder.DropColumn(
                name: "Address",
                table: "FinanceCompanies");

            migrationBuilder.DropColumn(
                name: "CountryPack",
                table: "FinanceCompanies");

            migrationBuilder.DropColumn(
                name: "CountryPackVersion",
                table: "FinanceCompanies");

            migrationBuilder.DropColumn(
                name: "IndustryPack",
                table: "FinanceCompanies");

            migrationBuilder.DropColumn(
                name: "IndustryPackVersion",
                table: "FinanceCompanies");

            migrationBuilder.DropColumn(
                name: "InvoiceCurrencyId",
                table: "FinanceCompanies");

            migrationBuilder.DropColumn(
                name: "TaxCurrencyId",
                table: "FinanceCompanies");

            migrationBuilder.DropColumn(
                name: "TaxNumber",
                table: "FinanceCompanies");

            migrationBuilder.DropColumn(
                name: "UpdatedAt",
                table: "FinanceCompanies");

            migrationBuilder.DropColumn(
                name: "UpdatedById",
                table: "FinanceCompanies");

            migrationBuilder.DropColumn(
                name: "Version",
                table: "FinanceCompanies");
        }
    }
}
