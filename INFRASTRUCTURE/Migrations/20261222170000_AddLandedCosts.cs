using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class AddLandedCosts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "AddedAt",
                table: "BillingSheetCharges",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsTopUp",
                table: "BillingSheetCharges",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "FreeZonesRates",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AmountPerContainer = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    CurrencyId = table.Column<Guid>(type: "uuid", nullable: false),
                    EffectiveDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FreeZonesRates", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FreeZonesRates_Currencies_CurrencyId",
                        column: x => x.CurrencyId,
                        principalTable: "Currencies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FreeZonesRates_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_FreeZonesRates_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_FreeZonesRates_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "LandedCosts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ShipmentInvoiceId = table.Column<Guid>(type: "uuid", nullable: false),
                    InvoiceCode = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    Mode = table.Column<int>(type: "integer", nullable: false),
                    Containers = table.Column<int>(type: "integer", nullable: false),
                    ClearedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    DollarRate = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    Freight = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    Insurance = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    InvoiceCurrencyId = table.Column<Guid>(type: "uuid", nullable: false),
                    InvoiceRate = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    FobUsd = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    FreightInsuranceUsd = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    BillingUsd = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    FreeZonesUsd = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    OtherChargesUsd = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    CancelledAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CancelledById = table.Column<Guid>(type: "uuid", nullable: true),
                    CancelReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LandedCosts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LandedCosts_Currencies_InvoiceCurrencyId",
                        column: x => x.InvoiceCurrencyId,
                        principalTable: "Currencies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LandedCosts_ShipmentInvoices_ShipmentInvoiceId",
                        column: x => x.ShipmentInvoiceId,
                        principalTable: "ShipmentInvoices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LandedCosts_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_LandedCosts_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_LandedCosts_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "LandedCostLines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    LandedCostId = table.Column<Guid>(type: "uuid", nullable: false),
                    ShipmentInvoiceItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    MaterialId = table.Column<Guid>(type: "uuid", nullable: false),
                    ManufacturerId = table.Column<Guid>(type: "uuid", nullable: false),
                    MaterialName = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    MaterialCode = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    Quantity = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    Unit = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    RateUsd = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    AmountUsd = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    AllocationUsd = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    UnitCostUsd = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LandedCostLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LandedCostLines_LandedCosts_LandedCostId",
                        column: x => x.LandedCostId,
                        principalTable: "LandedCosts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "LandedCostTopUps",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    LandedCostId = table.Column<Guid>(type: "uuid", nullable: false),
                    Month = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    AmountUsd = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LandedCostTopUps", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LandedCostTopUps_LandedCosts_LandedCostId",
                        column: x => x.LandedCostId,
                        principalTable: "LandedCosts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_LandedCostTopUps_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_LandedCostTopUps_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_LandedCostTopUps_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "LandedCostCharges",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    LandedCostId = table.Column<Guid>(type: "uuid", nullable: false),
                    TopUpId = table.Column<Guid>(type: "uuid", nullable: true),
                    BillingSheetChargeId = table.Column<Guid>(type: "uuid", nullable: true),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Amount = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    CurrencyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Rate = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    AmountUsd = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LandedCostCharges", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LandedCostCharges_Currencies_CurrencyId",
                        column: x => x.CurrencyId,
                        principalTable: "Currencies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LandedCostCharges_LandedCostTopUps_TopUpId",
                        column: x => x.TopUpId,
                        principalTable: "LandedCostTopUps",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LandedCostCharges_LandedCosts_LandedCostId",
                        column: x => x.LandedCostId,
                        principalTable: "LandedCosts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "LandedCostTopUpBatches",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TopUpId = table.Column<Guid>(type: "uuid", nullable: false),
                    LineId = table.Column<Guid>(type: "uuid", nullable: false),
                    MaterialBatchId = table.Column<Guid>(type: "uuid", nullable: true),
                    BatchNumber = table.Column<string>(type: "character varying(10000)", maxLength: 10000, nullable: true),
                    OnHandQuantity = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    UsedQuantity = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    PerUnitUsd = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    OnHandUsd = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    UsedUsd = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LandedCostTopUpBatches", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LandedCostTopUpBatches_LandedCostLines_LineId",
                        column: x => x.LineId,
                        principalTable: "LandedCostLines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LandedCostTopUpBatches_LandedCostTopUps_TopUpId",
                        column: x => x.TopUpId,
                        principalTable: "LandedCostTopUps",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FreeZonesRates_CreatedById",
                table: "FreeZonesRates",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FreeZonesRates_CurrencyId",
                table: "FreeZonesRates",
                column: "CurrencyId");

            migrationBuilder.CreateIndex(
                name: "IX_FreeZonesRates_EffectiveDate",
                table: "FreeZonesRates",
                column: "EffectiveDate",
                unique: true,
                filter: "\"DeletedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FreeZonesRates_LastDeletedById",
                table: "FreeZonesRates",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_FreeZonesRates_LastUpdatedById",
                table: "FreeZonesRates",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_LandedCostCharges_CurrencyId",
                table: "LandedCostCharges",
                column: "CurrencyId");

            migrationBuilder.CreateIndex(
                name: "IX_LandedCostCharges_LandedCostId_BillingSheetChargeId",
                table: "LandedCostCharges",
                columns: new[] { "LandedCostId", "BillingSheetChargeId" },
                unique: true,
                filter: "\"BillingSheetChargeId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_LandedCostCharges_TopUpId",
                table: "LandedCostCharges",
                column: "TopUpId");

            migrationBuilder.CreateIndex(
                name: "IX_LandedCostLines_LandedCostId",
                table: "LandedCostLines",
                column: "LandedCostId");

            migrationBuilder.CreateIndex(
                name: "IX_LandedCostLines_MaterialId",
                table: "LandedCostLines",
                column: "MaterialId");

            migrationBuilder.CreateIndex(
                name: "IX_LandedCosts_CreatedById",
                table: "LandedCosts",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_LandedCosts_InvoiceCurrencyId",
                table: "LandedCosts",
                column: "InvoiceCurrencyId");

            migrationBuilder.CreateIndex(
                name: "IX_LandedCosts_LastDeletedById",
                table: "LandedCosts",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_LandedCosts_LastUpdatedById",
                table: "LandedCosts",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_LandedCosts_OnePerInvoice",
                table: "LandedCosts",
                column: "ShipmentInvoiceId",
                unique: true,
                filter: "\"CancelledAt\" IS NULL AND \"DeletedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_LandedCostTopUpBatches_LineId",
                table: "LandedCostTopUpBatches",
                column: "LineId");

            migrationBuilder.CreateIndex(
                name: "IX_LandedCostTopUpBatches_MaterialBatchId",
                table: "LandedCostTopUpBatches",
                column: "MaterialBatchId");

            migrationBuilder.CreateIndex(
                name: "IX_LandedCostTopUpBatches_TopUpId",
                table: "LandedCostTopUpBatches",
                column: "TopUpId");

            migrationBuilder.CreateIndex(
                name: "IX_LandedCostTopUps_CreatedById",
                table: "LandedCostTopUps",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_LandedCostTopUps_LandedCostId",
                table: "LandedCostTopUps",
                column: "LandedCostId");

            migrationBuilder.CreateIndex(
                name: "IX_LandedCostTopUps_LastDeletedById",
                table: "LandedCostTopUps",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_LandedCostTopUps_LastUpdatedById",
                table: "LandedCostTopUps",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_LandedCostTopUps_Month",
                table: "LandedCostTopUps",
                column: "Month");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FreeZonesRates");

            migrationBuilder.DropTable(
                name: "LandedCostCharges");

            migrationBuilder.DropTable(
                name: "LandedCostTopUpBatches");

            migrationBuilder.DropTable(
                name: "LandedCostLines");

            migrationBuilder.DropTable(
                name: "LandedCostTopUps");

            migrationBuilder.DropTable(
                name: "LandedCosts");

            migrationBuilder.DropColumn(
                name: "AddedAt",
                table: "BillingSheetCharges");

            migrationBuilder.DropColumn(
                name: "IsTopUp",
                table: "BillingSheetCharges");
        }
    }
}
