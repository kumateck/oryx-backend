using INFRASTRUCTURE.FinanceLedger;
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class AddFinanceSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "FinanceSettingChanges",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Key = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    OldValue = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Value = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceSettingChanges", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceSettingChanges_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceSettingChanges_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceSettingChanges_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceSettingChanges_CompanyId_Key_Status_DecidedAt",
                table: "FinanceSettingChanges",
                columns: new[] { "CompanyId", "Key", "Status", "DecidedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceSettingChanges_CreatedById",
                table: "FinanceSettingChanges",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceSettingChanges_DecidedById",
                table: "FinanceSettingChanges",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceSettingChanges_OneWaiting",
                table: "FinanceSettingChanges",
                columns: new[] { "CompanyId", "Key" },
                unique: true,
                filter: "\"Status\" = 0");

            migrationBuilder.Sql(FinanceSettingSchema.Up);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(FinanceSettingSchema.Down);

            migrationBuilder.DropTable(
                name: "FinanceSettingChanges");
        }
    }
}
