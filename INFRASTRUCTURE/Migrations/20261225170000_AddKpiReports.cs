using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class AddKpiReports : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "InjuryRateHours",
                table: "EhsRules",
                type: "integer",
                nullable: false,
                defaultValue: 1000000);

            migrationBuilder.AddColumn<bool>(
                name: "Contractor",
                table: "EhsPeople",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "DaysAway",
                table: "EhsPeople",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "DaysRestricted",
                table: "EhsPeople",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "Outcome",
                table: "EhsPeople",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "EhsHours",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Month = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    SiteId = table.Column<Guid>(type: "uuid", nullable: false),
                    Workers = table.Column<int>(type: "integer", nullable: false),
                    Hours = table.Column<decimal>(type: "numeric(14,2)", precision: 14, scale: 2, nullable: false),
                    People = table.Column<int>(type: "integer", nullable: false),
                    Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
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
                    table.PrimaryKey("PK_EhsHours", x => x.Id);
                    table.CheckConstraint("CK_EhsHours_Amounts", "\"Hours\" >= 0 AND \"People\" >= 0");
                    table.ForeignKey(
                        name: "FK_EhsHours_Sites_SiteId",
                        column: x => x.SiteId,
                        principalTable: "Sites",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsHours_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsHours_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsHours_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_EhsRules_RateHours",
                table: "EhsRules",
                sql: "\"InjuryRateHours\" IN (200000, 1000000)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_EhsPeople_Days",
                table: "EhsPeople",
                sql: "\"DaysAway\" >= 0 AND \"DaysRestricted\" >= 0");

            migrationBuilder.CreateIndex(
                name: "IX_EhsHours_CreatedById",
                table: "EhsHours",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsHours_LastDeletedById",
                table: "EhsHours",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsHours_LastUpdatedById",
                table: "EhsHours",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsHours_Month_SiteId_Workers",
                table: "EhsHours",
                columns: new[] { "Month", "SiteId", "Workers" },
                unique: true,
                filter: "\"DeletedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_EhsHours_SiteId",
                table: "EhsHours",
                column: "SiteId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EhsHours");

            migrationBuilder.DropCheckConstraint(
                name: "CK_EhsRules_RateHours",
                table: "EhsRules");

            migrationBuilder.DropCheckConstraint(
                name: "CK_EhsPeople_Days",
                table: "EhsPeople");

            migrationBuilder.DropColumn(
                name: "InjuryRateHours",
                table: "EhsRules");

            migrationBuilder.DropColumn(
                name: "Contractor",
                table: "EhsPeople");

            migrationBuilder.DropColumn(
                name: "DaysAway",
                table: "EhsPeople");

            migrationBuilder.DropColumn(
                name: "DaysRestricted",
                table: "EhsPeople");

            migrationBuilder.DropColumn(
                name: "Outcome",
                table: "EhsPeople");
        }
    }
}
