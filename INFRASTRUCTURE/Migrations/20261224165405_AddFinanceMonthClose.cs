using System;
using INFRASTRUCTURE.FinanceLedger;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class AddFinanceMonthClose : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Kind",
                table: "FinanceEntries",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "FinanceCloseSignatures",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    PeriodId = table.Column<Guid>(type: "uuid", nullable: false),
                    Round = table.Column<int>(type: "integer", nullable: false),
                    Task = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Result = table.Column<int>(type: "integer", nullable: false),
                    Evidence = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    Seen = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceCloseSignatures", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceCloseSignatures_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceCloseSignatures_FinancePeriods_PeriodId",
                        column: x => x.PeriodId,
                        principalTable: "FinancePeriods",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceCloseSignatures_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinancePeriodClosings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    PeriodId = table.Column<Guid>(type: "uuid", nullable: false),
                    Round = table.Column<int>(type: "integer", nullable: false),
                    LastEntryNumber = table.Column<int>(type: "integer", nullable: false),
                    Tasks = table.Column<string>(type: "jsonb", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinancePeriodClosings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinancePeriodClosings_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinancePeriodClosings_FinancePeriods_PeriodId",
                        column: x => x.PeriodId,
                        principalTable: "FinancePeriods",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinancePeriodClosings_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinancePeriodReopenings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    PeriodId = table.Column<Guid>(type: "uuid", nullable: false),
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
                    table.PrimaryKey("PK_FinancePeriodReopenings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinancePeriodReopenings_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinancePeriodReopenings_FinancePeriods_PeriodId",
                        column: x => x.PeriodId,
                        principalTable: "FinancePeriods",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinancePeriodReopenings_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinancePeriodReopenings_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceCloseSignatures_CompanyId",
                table: "FinanceCloseSignatures",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceCloseSignatures_CreatedById",
                table: "FinanceCloseSignatures",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceCloseSignatures_PeriodId_Round_Task",
                table: "FinanceCloseSignatures",
                columns: new[] { "PeriodId", "Round", "Task" });

            migrationBuilder.CreateIndex(
                name: "IX_FinancePeriodClosings_CompanyId",
                table: "FinancePeriodClosings",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_FinancePeriodClosings_CreatedById",
                table: "FinancePeriodClosings",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinancePeriodClosings_PeriodId_Round",
                table: "FinancePeriodClosings",
                columns: new[] { "PeriodId", "Round" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinancePeriodReopenings_CompanyId",
                table: "FinancePeriodReopenings",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_FinancePeriodReopenings_CreatedById",
                table: "FinancePeriodReopenings",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinancePeriodReopenings_DecidedById",
                table: "FinancePeriodReopenings",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinancePeriodReopenings_OneWaiting",
                table: "FinancePeriodReopenings",
                column: "PeriodId",
                unique: true,
                filter: "\"Status\" = 0");

            migrationBuilder.CreateIndex(
                name: "IX_FinancePeriodReopenings_PeriodId_Status",
                table: "FinancePeriodReopenings",
                columns: new[] { "PeriodId", "Status" });

            migrationBuilder.Sql(FinanceCloseSchema.Up);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(FinanceCloseSchema.Down);

            migrationBuilder.DropTable(
                name: "FinanceCloseSignatures");

            migrationBuilder.DropTable(
                name: "FinancePeriodClosings");

            migrationBuilder.DropTable(
                name: "FinancePeriodReopenings");

            migrationBuilder.DropColumn(
                name: "Kind",
                table: "FinanceEntries");
        }
    }
}
