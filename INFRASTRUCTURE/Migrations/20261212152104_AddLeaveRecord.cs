using System;
using INFRASTRUCTURE.Reporting;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class AddLeaveRecord : Migration
    {
        /// <summary>
        /// Whoever files leave already sees these balances, and whoever sets entitlements and leave types decides them. Staff who see
        /// their own shifts may see their own leave.
        /// </summary>
        public static readonly (string Existing, string Granted)[] Grants =
        [
            ("CanViewLeaveRequests", "CanViewLeaveBalances"), ("CanEditLeaveEntitlement", "CanAdjustLeaveBalance"),
            ("CanEditLeaveEntitlement", "CanSetOpeningLeaveBalances"), ("CanViewLeaveType", "CanViewLeaveRules"),
            ("CanEditLeaveType", "CanManageLeaveRules"), ("CanViewOwnShifts", "CanViewOwnLeave")
        ];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<decimal>(
                name: "AnnualLeaveDays",
                table: "Employees",
                type: "numeric(9,2)",
                precision: 9,
                scale: 2,
                nullable: false,
                oldClrType: typeof(int),
                oldType: "integer");

            migrationBuilder.CreateTable(
                name: "LeaveEntries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uuid", nullable: false),
                    Year = table.Column<int>(type: "integer", nullable: false),
                    Date = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    Days = table.Column<decimal>(type: "numeric(9,2)", precision: 9, scale: 2, nullable: false),
                    Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    LeaveRequestId = table.Column<Guid>(type: "uuid", nullable: true),
                    Key = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LeaveEntries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LeaveEntries_Employees_EmployeeId",
                        column: x => x.EmployeeId,
                        principalTable: "Employees",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LeaveEntries_LeaveRequests_LeaveRequestId",
                        column: x => x.LeaveRequestId,
                        principalTable: "LeaveRequests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LeaveEntries_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_LeaveEntries_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_LeaveEntries_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "LeaveRules",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Grant = table.Column<int>(type: "integer", nullable: false),
                    YearStartMonth = table.Column<int>(type: "integer", nullable: false),
                    MinimumDays = table.Column<int>(type: "integer", nullable: false),
                    CarryOverDays = table.Column<int>(type: "integer", nullable: true),
                    CarryOverMonths = table.Column<int>(type: "integer", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LeaveRules", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LeaveRules_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_LeaveRules_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_LeaveRules_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "LeaveGradeRules",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    LeaveRulesId = table.Column<Guid>(type: "uuid", nullable: false),
                    Level = table.Column<int>(type: "integer", nullable: false),
                    DaysPerYear = table.Column<int>(type: "integer", nullable: true),
                    CarryOverDays = table.Column<int>(type: "integer", nullable: true),
                    CarryOverMonths = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LeaveGradeRules", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LeaveGradeRules_LeaveRules_LeaveRulesId",
                        column: x => x.LeaveRulesId,
                        principalTable: "LeaveRules",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_LeaveEntries_CreatedById",
                table: "LeaveEntries",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_LeaveEntries_EmployeeId_Key",
                table: "LeaveEntries",
                columns: new[] { "EmployeeId", "Key" },
                unique: true,
                filter: "\"Key\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_LeaveEntries_EmployeeId_Year",
                table: "LeaveEntries",
                columns: new[] { "EmployeeId", "Year" });

            migrationBuilder.CreateIndex(
                name: "IX_LeaveEntries_LastDeletedById",
                table: "LeaveEntries",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_LeaveEntries_LastUpdatedById",
                table: "LeaveEntries",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_LeaveEntries_LeaveRequestId",
                table: "LeaveEntries",
                column: "LeaveRequestId");

            migrationBuilder.CreateIndex(
                name: "IX_LeaveGradeRules_LeaveRulesId_Level",
                table: "LeaveGradeRules",
                columns: new[] { "LeaveRulesId", "Level" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LeaveRules_CreatedById",
                table: "LeaveRules",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_LeaveRules_LastDeletedById",
                table: "LeaveRules",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_LeaveRules_LastUpdatedById",
                table: "LeaveRules",
                column: "LastUpdatedById");

            // The single number each person held becomes their first line, before the days of open requests that were already taken
            // from it. It has no author, which marks it as not yet confirmed by HR.
            migrationBuilder.Sql("""
                INSERT INTO "LeaveEntries" ("Id", "EmployeeId", "Year", "Date", "Kind", "Days", "Note", "LeaveRequestId", "CreatedAt")
                SELECT gen_random_uuid(), e."Id", EXTRACT(YEAR FROM now())::int, date_trunc('day', now()), 0, e."AnnualLeaveDays" + COALESCE(booked."Days", 0),
                       'Balance held before the leave record began. HR has not confirmed it.', NULL, now()
                FROM "Employees" e
                LEFT JOIN (
                    SELECT r."EmployeeId", SUM(COALESCE(r."PaidDays", 0) + COALESCE(r."UnpaidDays", 0)) AS "Days"
                    FROM "LeaveRequests" r JOIN "LeaveTypes" t ON t."Id" = r."LeaveTypeId" AND t."DeductFromBalance"
                    WHERE r."DeletedAt" IS NULL AND r."RequestCategory" IN (0, 1) AND r."LeaveStatus" IN (0, 1, 5) AND r."EndDate" >= date_trunc('day', now())
                    GROUP BY r."EmployeeId") booked ON booked."EmployeeId" = e."Id"
                WHERE e."DeletedAt" IS NULL AND e."DesignationId" IS NOT NULL;

                INSERT INTO "LeaveEntries" ("Id", "EmployeeId", "Year", "Date", "Kind", "Days", "Note", "LeaveRequestId", "CreatedAt")
                SELECT gen_random_uuid(), r."EmployeeId", EXTRACT(YEAR FROM r."StartDate")::int, r."StartDate", 3,
                       -(COALESCE(r."PaidDays", 0) + COALESCE(r."UnpaidDays", 0)), t."Name" || ', requested before the leave record began.', r."Id",
                       now() + interval '1 second'
                FROM "LeaveRequests" r
                JOIN "LeaveTypes" t ON t."Id" = r."LeaveTypeId" AND t."DeductFromBalance"
                JOIN "Employees" e ON e."Id" = r."EmployeeId" AND e."DeletedAt" IS NULL AND e."DesignationId" IS NOT NULL
                WHERE r."DeletedAt" IS NULL AND r."RequestCategory" IN (0, 1) AND r."LeaveStatus" IN (0, 1, 5) AND r."EndDate" >= date_trunc('day', now())
                  AND COALESCE(r."PaidDays", 0) + COALESCE(r."UnpaidDays", 0) <> 0;
                """);

            // Reports for a past date read recorded versions. These tables were empty until now, so recording them does not shorten
            // the history every other report can use.
            migrationBuilder.Sql(ReportHistorySchema.Install(["LeaveEntries", "LeaveRules", "LeaveGradeRules"]));
            migrationBuilder.Sql("""
                UPDATE "ReportHistoryCoverage" SET "AvailableFrom" = earlier."Last"
                FROM (SELECT MAX("AvailableFrom") AS "Last" FROM "ReportHistoryCoverage" WHERE "TableName" NOT IN ('LeaveEntries', 'LeaveRules', 'LeaveGradeRules')) earlier
                WHERE "TableName" IN ('LeaveEntries', 'LeaveRules', 'LeaveGradeRules') AND earlier."Last" IS NOT NULL;
                """);

            foreach (var (existing, granted) in Grants)
            {
                migrationBuilder.Sql($"""
                    INSERT INTO "roleclaims" ("RoleId", "ClaimType", "ClaimValue")
                    SELECT DISTINCT source."RoleId", 'permission', '{granted}'
                    FROM "roleclaims" source
                    WHERE source."ClaimType" = 'permission' AND source."ClaimValue" = '{existing}'
                      AND NOT EXISTS (
                          SELECT 1 FROM "roleclaims" target
                          WHERE target."RoleId" = source."RoleId" AND target."ClaimType" = 'permission'
                            AND target."ClaimValue" = '{granted}');

                    INSERT INTO "PermissionTypes" ("Id", "Key", "RoleClaimId", "Type")
                    SELECT DISTINCT ON (target."Id", held."Type") gen_random_uuid(), '{granted}', target."Id", held."Type"
                    FROM "roleclaims" source
                    JOIN "PermissionTypes" held ON held."RoleClaimId" = source."Id"
                    JOIN "roleclaims" target ON target."RoleId" = source."RoleId" AND target."ClaimType" = 'permission'
                         AND target."ClaimValue" = '{granted}'
                    WHERE source."ClaimType" = 'permission' AND source."ClaimValue" = '{existing}'
                      AND NOT EXISTS (
                          SELECT 1 FROM "PermissionTypes" current
                          WHERE current."RoleClaimId" = target."Id" AND current."Type" = held."Type");
                    """);
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var (_, granted) in Grants)
            {
                migrationBuilder.Sql($"""
                    DELETE FROM "PermissionTypes" WHERE "Key" = '{granted}';
                    DELETE FROM "roleclaims" WHERE "ClaimType" = 'permission' AND "ClaimValue" = '{granted}';
                    """);
            }

            // Recorded versions stay; only the tables they would be read for go.
            migrationBuilder.Sql("""DELETE FROM "ReportHistoryCoverage" WHERE "TableName" IN ('LeaveEntries', 'LeaveRules', 'LeaveGradeRules');""");

            migrationBuilder.DropTable(
                name: "LeaveEntries");

            migrationBuilder.DropTable(
                name: "LeaveGradeRules");

            migrationBuilder.DropTable(
                name: "LeaveRules");

            migrationBuilder.AlterColumn<int>(
                name: "AnnualLeaveDays",
                table: "Employees",
                type: "integer",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(9,2)",
                oldPrecision: 9,
                oldScale: 2);
        }
    }
}
