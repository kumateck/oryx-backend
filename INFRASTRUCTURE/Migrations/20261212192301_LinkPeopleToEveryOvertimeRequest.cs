using System;
using INFRASTRUCTURE.Reporting;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class LinkPeopleToEveryOvertimeRequest : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "OvertimeRequestEmployees",
                columns: table => new
                {
                    EmployeesId = table.Column<Guid>(type: "uuid", nullable: false),
                    OvertimeRequestId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OvertimeRequestEmployees", x => new { x.EmployeesId, x.OvertimeRequestId });
                    table.ForeignKey(
                        name: "FK_OvertimeRequestEmployees_Employees_EmployeesId",
                        column: x => x.EmployeesId,
                        principalTable: "Employees",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_OvertimeRequestEmployees_OvertimeRequests_OvertimeRequestId",
                        column: x => x.OvertimeRequestId,
                        principalTable: "OvertimeRequests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_OvertimeRequestEmployees_OvertimeRequestId",
                table: "OvertimeRequestEmployees",
                column: "OvertimeRequestId");

            // Each person kept only their latest request. Links to earlier ones were overwritten and cannot be recovered.
            migrationBuilder.Sql("""
                INSERT INTO "OvertimeRequestEmployees" ("EmployeesId", "OvertimeRequestId")
                SELECT "Id", "OvertimeRequestId" FROM "Employees" WHERE "OvertimeRequestId" IS NOT NULL;
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_Employees_OvertimeRequests_OvertimeRequestId",
                table: "Employees");

            migrationBuilder.DropIndex(
                name: "IX_Employees_OvertimeRequestId",
                table: "Employees");

            migrationBuilder.DropColumn(
                name: "OvertimeRequestId",
                table: "Employees");

            // Reports for a past date read recorded versions. The links are recorded from when their request was made, so the
            // history every other report can use is not shortened.
            migrationBuilder.Sql("""
                INSERT INTO "ReportHistoryVersions" ("TableName", "EntityKey", "RecordedAt", "TransactionId", "IsDeleted", "Payload")
                SELECT 'OvertimeRequestEmployees', public.oryx_report_key(to_jsonb(link), ARRAY['EmployeesId', 'OvertimeRequestId']), request."CreatedAt", 0, false, to_jsonb(link)
                FROM "OvertimeRequestEmployees" link JOIN "OvertimeRequests" request ON request."Id" = link."OvertimeRequestId";
                """);
            migrationBuilder.Sql(ReportHistorySchema.Install(["OvertimeRequestEmployees"]));
            migrationBuilder.Sql("""
                UPDATE "ReportHistoryCoverage" SET "AvailableFrom" = earlier."Last"
                FROM (SELECT MAX("AvailableFrom") AS "Last" FROM "ReportHistoryCoverage" WHERE "TableName" <> 'OvertimeRequestEmployees') earlier
                WHERE "TableName" = 'OvertimeRequestEmployees' AND earlier."Last" IS NOT NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "OvertimeRequestId",
                table: "Employees",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Employees_OvertimeRequestId",
                table: "Employees",
                column: "OvertimeRequestId");

            migrationBuilder.AddForeignKey(
                name: "FK_Employees_OvertimeRequests_OvertimeRequestId",
                table: "Employees",
                column: "OvertimeRequestId",
                principalTable: "OvertimeRequests",
                principalColumn: "Id");

            // Only one link fits here, so each person keeps their latest request.
            migrationBuilder.Sql("""
                UPDATE "Employees" person SET "OvertimeRequestId" = latest."OvertimeRequestId"
                FROM (SELECT DISTINCT ON (link."EmployeesId") link."EmployeesId", link."OvertimeRequestId" FROM "OvertimeRequestEmployees" link
                      JOIN "OvertimeRequests" request ON request."Id" = link."OvertimeRequestId" ORDER BY link."EmployeesId", request."CreatedAt" DESC) latest
                WHERE latest."EmployeesId" = person."Id";
                -- Writes the waiting report history now, so a later change to this table in the same transaction is allowed.
                SET CONSTRAINTS ALL IMMEDIATE;
                SET CONSTRAINTS ALL DEFERRED;
                DELETE FROM "ReportHistoryCoverage" WHERE "TableName" = 'OvertimeRequestEmployees';
                """);

            migrationBuilder.DropTable(
                name: "OvertimeRequestEmployees");
        }
    }
}
