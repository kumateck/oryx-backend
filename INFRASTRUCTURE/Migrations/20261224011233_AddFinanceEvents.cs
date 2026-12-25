using System;
using INFRASTRUCTURE.FinanceLedger;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class AddFinanceEvents : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsSample",
                table: "FinanceRates",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "EventId",
                table: "FinanceEntries",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RuleId",
                table: "FinanceEntries",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "FinanceEvents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Type = table.Column<int>(type: "integer", nullable: false),
                    SourceKey = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    EffectKey = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Reference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Amounts = table.Column<string>(type: "jsonb", nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    NextAttemptAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    WaitReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    DismissedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DismissedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DismissReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceEvents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceEvents_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceEvents_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceEvents_users_DismissedById",
                        column: x => x.DismissedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinancePostingRules",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Type = table.Column<int>(type: "integer", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    FromDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Lines = table.Column<string>(type: "jsonb", nullable: true),
                    DifferenceRole = table.Column<int>(type: "integer", nullable: true),
                    Pack = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinancePostingRules", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinancePostingRules_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinancePostingRules_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinancePostingRules_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceEntries_EventId",
                table: "FinanceEntries",
                column: "EventId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceEntries_RuleId",
                table: "FinanceEntries",
                column: "RuleId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceEvents_CompanyId_SourceKey",
                table: "FinanceEvents",
                columns: new[] { "CompanyId", "SourceKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceEvents_CompanyId_Status_Date",
                table: "FinanceEvents",
                columns: new[] { "CompanyId", "Status", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceEvents_CreatedById",
                table: "FinanceEvents",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceEvents_DismissedById",
                table: "FinanceEvents",
                column: "DismissedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceEvents_Due",
                table: "FinanceEvents",
                column: "NextAttemptAt",
                filter: "\"Status\" = 0");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceEvents_OnePostedEffect",
                table: "FinanceEvents",
                columns: new[] { "CompanyId", "EffectKey" },
                unique: true,
                filter: "\"Status\" = 1");

            migrationBuilder.CreateIndex(
                name: "IX_FinancePostingRules_CompanyId_Type_Version",
                table: "FinancePostingRules",
                columns: new[] { "CompanyId", "Type", "Version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinancePostingRules_CreatedById",
                table: "FinancePostingRules",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinancePostingRules_DecidedById",
                table: "FinancePostingRules",
                column: "DecidedById");

            migrationBuilder.AddForeignKey(
                name: "FK_FinanceEntries_FinanceEvents_EventId",
                table: "FinanceEntries",
                column: "EventId",
                principalTable: "FinanceEvents",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_FinanceEntries_FinancePostingRules_RuleId",
                table: "FinanceEntries",
                column: "RuleId",
                principalTable: "FinancePostingRules",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql(FinanceEventSchema.Up);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_FinanceEntries_FinanceEvents_EventId",
                table: "FinanceEntries");

            migrationBuilder.DropForeignKey(
                name: "FK_FinanceEntries_FinancePostingRules_RuleId",
                table: "FinanceEntries");

            migrationBuilder.DropTable(
                name: "FinanceEvents");

            migrationBuilder.DropTable(
                name: "FinancePostingRules");

            migrationBuilder.DropIndex(
                name: "IX_FinanceEntries_EventId",
                table: "FinanceEntries");

            migrationBuilder.DropIndex(
                name: "IX_FinanceEntries_RuleId",
                table: "FinanceEntries");

            migrationBuilder.DropColumn(
                name: "IsSample",
                table: "FinanceRates");

            migrationBuilder.DropColumn(
                name: "EventId",
                table: "FinanceEntries");

            migrationBuilder.DropColumn(
                name: "RuleId",
                table: "FinanceEntries");

            migrationBuilder.Sql(FinanceEventSchema.Down);
        }
    }
}
