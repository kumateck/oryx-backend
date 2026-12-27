using INFRASTRUCTURE.FinanceLedger;
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class AddFinanceGroupGoods : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "FinanceGroupGoodsLinks",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    LotId = table.Column<Guid>(type: "uuid", nullable: false),
                    MaterialBatchId = table.Column<Guid>(type: "uuid", nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    FromDate = table.Column<DateOnly>(type: "date", nullable: true),
                    UndoneAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UndoneFromDate = table.Column<DateOnly>(type: "date", nullable: true),
                    UndoneById = table.Column<Guid>(type: "uuid", nullable: true),
                    UndoReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceGroupGoodsLinks", x => x.Id);
                    table.CheckConstraint("CK_FinanceGroupGoodsLinks_Quantity", "\"Quantity\" > 0");
                    table.ForeignKey(
                        name: "FK_FinanceGroupGoodsLinks_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceGroupGoodsLinks_FinanceLots_LotId",
                        column: x => x.LotId,
                        principalTable: "FinanceLots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceGroupGoodsLinks_MaterialBatches_MaterialBatchId",
                        column: x => x.MaterialBatchId,
                        principalTable: "MaterialBatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceGroupGoodsLinks_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceGroupGoodsLinks_users_UndoneById",
                        column: x => x.UndoneById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceGroupGoodsLinks_CompanyId_MaterialBatchId",
                table: "FinanceGroupGoodsLinks",
                columns: new[] { "CompanyId", "MaterialBatchId" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceGroupGoodsLinks_CreatedById",
                table: "FinanceGroupGoodsLinks",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceGroupGoodsLinks_LotId",
                table: "FinanceGroupGoodsLinks",
                column: "LotId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceGroupGoodsLinks_OneLive",
                table: "FinanceGroupGoodsLinks",
                column: "MaterialBatchId",
                unique: true,
                filter: "\"UndoneAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceGroupGoodsLinks_UndoneById",
                table: "FinanceGroupGoodsLinks",
                column: "UndoneById");

            migrationBuilder.Sql(FinanceGroupGoodsSchema.Up);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FinanceGroupGoodsLinks");

            migrationBuilder.Sql(FinanceGroupGoodsSchema.Down);
        }
    }
}
