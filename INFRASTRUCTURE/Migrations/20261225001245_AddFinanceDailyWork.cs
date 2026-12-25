using System;
using INFRASTRUCTURE.FinanceLedger;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class AddFinanceDailyWork : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "FinanceBatchHours",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductionId = table.Column<Guid>(type: "uuid", nullable: false),
                    BatchNumber = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    WorkCentre = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Hours = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceBatchHours", x => x.Id);
                    table.CheckConstraint("CK_FinanceBatchHours_Hours", "\"Hours\" > 0");
                    table.ForeignKey(
                        name: "FK_FinanceBatchHours_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceBatchHours_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceBatchHours_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceDailyChecks",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Day = table.Column<DateOnly>(type: "date", nullable: false),
                    RanAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    RanById = table.Column<Guid>(type: "uuid", nullable: true),
                    Compared = table.Column<int>(type: "integer", nullable: false),
                    More = table.Column<bool>(type: "boolean", nullable: false),
                    Findings = table.Column<string>(type: "jsonb", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceDailyChecks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceDailyChecks_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceDailyChecks_users_RanById",
                        column: x => x.RanById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceDailyFacts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Area = table.Column<int>(type: "integer", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    SourceId = table.Column<Guid>(type: "uuid", nullable: false),
                    SubjectId = table.Column<Guid>(type: "uuid", nullable: true),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Reference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Says = table.Column<string>(type: "jsonb", nullable: false),
                    AddedLate = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    NextAttemptAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Facts = table.Column<string>(type: "jsonb", nullable: true),
                    SettledAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    SettledById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceDailyFacts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceDailyFacts_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceDailyFacts_users_SettledById",
                        column: x => x.SettledById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceDailyLinks",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Area = table.Column<int>(type: "integer", nullable: false),
                    FromDate = table.Column<DateOnly>(type: "date", nullable: false),
                    SwitchedOnAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    SwitchedOnById = table.Column<Guid>(type: "uuid", nullable: false),
                    SwitchedOffAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    SwitchedOffById = table.Column<Guid>(type: "uuid", nullable: true),
                    SwitchOffReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceDailyLinks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceDailyLinks_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceDailyLinks_users_SwitchedOffById",
                        column: x => x.SwitchedOffById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceDailyLinks_users_SwitchedOnById",
                        column: x => x.SwitchedOnById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceBatchHours_CompanyId_Status_Date",
                table: "FinanceBatchHours",
                columns: new[] { "CompanyId", "Status", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceBatchHours_CreatedById",
                table: "FinanceBatchHours",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceBatchHours_DecidedById",
                table: "FinanceBatchHours",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceDailyChecks_CompanyId_RanAt",
                table: "FinanceDailyChecks",
                columns: new[] { "CompanyId", "RanAt" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceDailyChecks_OneEachNight",
                table: "FinanceDailyChecks",
                columns: new[] { "CompanyId", "Day" },
                unique: true,
                filter: "\"RanById\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceDailyChecks_RanById",
                table: "FinanceDailyChecks",
                column: "RanById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceDailyFacts_CompanyId_Kind_SourceId",
                table: "FinanceDailyFacts",
                columns: new[] { "CompanyId", "Kind", "SourceId" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceDailyFacts_CompanyId_Status_Date",
                table: "FinanceDailyFacts",
                columns: new[] { "CompanyId", "Status", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceDailyFacts_Due",
                table: "FinanceDailyFacts",
                column: "NextAttemptAt",
                filter: "\"Status\" = 0");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceDailyFacts_SettledById",
                table: "FinanceDailyFacts",
                column: "SettledById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceDailyFacts_SubjectId",
                table: "FinanceDailyFacts",
                column: "SubjectId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceDailyLinks_CompanyId_Area",
                table: "FinanceDailyLinks",
                columns: new[] { "CompanyId", "Area" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceDailyLinks_OneLivePerArea",
                table: "FinanceDailyLinks",
                column: "Area",
                unique: true,
                filter: "\"SwitchedOffAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceDailyLinks_SwitchedOffById",
                table: "FinanceDailyLinks",
                column: "SwitchedOffById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceDailyLinks_SwitchedOnById",
                table: "FinanceDailyLinks",
                column: "SwitchedOnById");

            migrationBuilder.Sql(FinanceDailySchema.Up);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FinanceBatchHours");

            migrationBuilder.DropTable(
                name: "FinanceDailyChecks");

            migrationBuilder.DropTable(
                name: "FinanceDailyFacts");

            migrationBuilder.DropTable(
                name: "FinanceDailyLinks");

            migrationBuilder.Sql(FinanceDailySchema.Down);
        }
    }
}
