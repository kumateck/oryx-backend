using System;
using INFRASTRUCTURE.FinanceLedger;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class AddFinanceStockValue : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Stock",
                table: "FinanceEvents",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "StockCostMethod",
                table: "FinanceCompanies",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "Stock",
                table: "FinanceAccounts",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "FinanceLots",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Number = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    ItemKey = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ItemName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Unit = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceLots", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceLots_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceProductionRates",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    WorkCentre = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    MonthlyCost = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    NormalHours = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    FromDate = table.Column<DateOnly>(type: "date", nullable: false),
                    IsSample = table.Column<bool>(type: "boolean", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceProductionRates", x => x.Id);
                    table.CheckConstraint("CK_FinanceProductionRates_Amounts", "\"MonthlyCost\" > 0 AND \"NormalHours\" > 0");
                    table.ForeignKey(
                        name: "FK_FinanceProductionRates_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceProductionRates_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceProductionRates_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceStockMoves",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    EntryId = table.Column<Guid>(type: "uuid", nullable: false),
                    Order = table.Column<int>(type: "integer", nullable: false),
                    LotId = table.Column<Guid>(type: "uuid", nullable: false),
                    Place = table.Column<int>(type: "integer", nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    Value = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    ActualCost = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    Part = table.Column<int>(type: "integer", nullable: true),
                    FromLotId = table.Column<Guid>(type: "uuid", nullable: true),
                    FromQuantity = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    FinishesBatch = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceStockMoves", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceStockMoves_FinanceEntries_EntryId",
                        column: x => x.EntryId,
                        principalTable: "FinanceEntries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceStockMoves_FinanceLots_FromLotId",
                        column: x => x.FromLotId,
                        principalTable: "FinanceLots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceStockMoves_FinanceLots_LotId",
                        column: x => x.LotId,
                        principalTable: "FinanceLots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceLots_CompanyId_ItemKey",
                table: "FinanceLots",
                columns: new[] { "CompanyId", "ItemKey" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceLots_CompanyId_Key",
                table: "FinanceLots",
                columns: new[] { "CompanyId", "Key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceLots_CompanyId_Number",
                table: "FinanceLots",
                columns: new[] { "CompanyId", "Number" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceProductionRates_CreatedById",
                table: "FinanceProductionRates",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceProductionRates_DecidedById",
                table: "FinanceProductionRates",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceProductionRates_OneLivePerDay",
                table: "FinanceProductionRates",
                columns: new[] { "CompanyId", "Kind", "WorkCentre", "FromDate" },
                unique: true,
                filter: "\"Status\" <> 2");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceStockMoves_CompanyId_Place",
                table: "FinanceStockMoves",
                columns: new[] { "CompanyId", "Place" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceStockMoves_EntryId_Order",
                table: "FinanceStockMoves",
                columns: new[] { "EntryId", "Order" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceStockMoves_FromLotId",
                table: "FinanceStockMoves",
                column: "FromLotId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceStockMoves_LotId_Place",
                table: "FinanceStockMoves",
                columns: new[] { "LotId", "Place" });

            migrationBuilder.Sql(FinanceStockSchema.Up);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(FinanceStockSchema.Down);

            migrationBuilder.DropTable(
                name: "FinanceProductionRates");

            migrationBuilder.DropTable(
                name: "FinanceStockMoves");

            migrationBuilder.DropTable(
                name: "FinanceLots");

            migrationBuilder.DropColumn(
                name: "Stock",
                table: "FinanceEvents");

            migrationBuilder.DropColumn(
                name: "StockCostMethod",
                table: "FinanceCompanies");

            migrationBuilder.DropColumn(
                name: "Stock",
                table: "FinanceAccounts");
        }
    }
}
