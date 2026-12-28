using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class AddEhsIncidentSteps : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AboutCosts",
                table: "EhsHistory",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "EhsIncidentCosts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ReportId = table.Column<Guid>(type: "uuid", nullable: false),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    TypeId = table.Column<Guid>(type: "uuid", nullable: false),
                    CurrencyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Rate = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    Total = table.Column<decimal>(type: "numeric(24,2)", precision: 24, scale: 2, nullable: false),
                    Notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    ActionId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EhsIncidentCosts", x => x.Id);
                    table.CheckConstraint("CK_EhsIncidentCosts_Amounts", "\"Rate\" > 0 AND \"Quantity\" > 0 AND \"Total\" > 0");
                    table.ForeignKey(
                        name: "FK_EhsIncidentCosts_Currencies_CurrencyId",
                        column: x => x.CurrencyId,
                        principalTable: "Currencies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsIncidentCosts_EhsActions_ActionId",
                        column: x => x.ActionId,
                        principalTable: "EhsActions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsIncidentCosts_EhsListItems_TypeId",
                        column: x => x.TypeId,
                        principalTable: "EhsListItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsIncidentCosts_EhsReports_ReportId",
                        column: x => x.ReportId,
                        principalTable: "EhsReports",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsIncidentCosts_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsIncidentCosts_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsIncidentCosts_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "EhsReportSites",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ReportId = table.Column<Guid>(type: "uuid", nullable: false),
                    SiteId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EhsReportSites", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EhsReportSites_EhsReports_ReportId",
                        column: x => x.ReportId,
                        principalTable: "EhsReports",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsReportSites_Sites_SiteId",
                        column: x => x.SiteId,
                        principalTable: "Sites",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsReportSites_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsReportSites_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsReportSites_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_EhsIncidentCosts_ActionId",
                table: "EhsIncidentCosts",
                column: "ActionId");

            migrationBuilder.CreateIndex(
                name: "IX_EhsIncidentCosts_CreatedById",
                table: "EhsIncidentCosts",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsIncidentCosts_CurrencyId",
                table: "EhsIncidentCosts",
                column: "CurrencyId");

            migrationBuilder.CreateIndex(
                name: "IX_EhsIncidentCosts_LastDeletedById",
                table: "EhsIncidentCosts",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsIncidentCosts_LastUpdatedById",
                table: "EhsIncidentCosts",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsIncidentCosts_ReportId",
                table: "EhsIncidentCosts",
                column: "ReportId");

            migrationBuilder.CreateIndex(
                name: "IX_EhsIncidentCosts_TypeId",
                table: "EhsIncidentCosts",
                column: "TypeId");

            migrationBuilder.CreateIndex(
                name: "IX_EhsReportSites_CreatedById",
                table: "EhsReportSites",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsReportSites_LastDeletedById",
                table: "EhsReportSites",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsReportSites_LastUpdatedById",
                table: "EhsReportSites",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsReportSites_ReportId_SiteId",
                table: "EhsReportSites",
                columns: new[] { "ReportId", "SiteId" },
                unique: true,
                filter: "\"DeletedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_EhsReportSites_SiteId",
                table: "EhsReportSites",
                column: "SiteId");

            // Usual types to start with; the company changes them on the EHS set-up page.
            migrationBuilder.Sql("""
                INSERT INTO "EhsListItems" ("Id", "Kind", "Name", "NameKey", "Order", "Active", "CreatedAt")
                SELECT gen_random_uuid(), 9, start.name, upper(start.name), start.place, true, now()
                FROM (VALUES (1, 'Medical treatment'), (2, 'Repair or replacement'), (3, 'Clean-up'), (4, 'Lost production'), (5, 'Lost working time'), (6, 'Outside services'), (7, 'Fine or claim'), (8, 'Other')) AS start (place, name);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Costs and other sites would be lost, and history about costs would lose the mark that keeps it from people who may not see costs.
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT 1 FROM "EhsIncidentCosts") OR EXISTS (SELECT 1 FROM "EhsReportSites") OR EXISTS (SELECT 1 FROM "EhsHistory" WHERE "AboutCosts") THEN RAISE EXCEPTION 'Costs or other sites of incidents exist, so this migration cannot be undone.'; END IF; END $$;""");
            migrationBuilder.Sql("""DELETE FROM "EhsListItems" WHERE "Kind" = 9;""");

            migrationBuilder.DropTable(
                name: "EhsIncidentCosts");

            migrationBuilder.DropTable(
                name: "EhsReportSites");

            migrationBuilder.DropColumn(
                name: "AboutCosts",
                table: "EhsHistory");
        }
    }
}
