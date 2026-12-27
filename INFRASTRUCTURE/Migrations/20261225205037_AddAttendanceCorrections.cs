using System;
using System.Linq;
using INFRASTRUCTURE.Reporting;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <summary>
    /// Attendance completed by HR, the company's lateness limits, and a fixed number of days for part-month pay.
    /// Bank details and identity numbers leave the general private-details key. Whoever saw or changed them keeps doing so.
    /// The five attendance keys are granted to nobody: an administrator gives them to HR.
    /// </summary>
    public partial class AddAttendanceCorrections : Migration
    {
        public static readonly (string Existing, string Granted)[] Views =
        [
            ("CanViewEmployeePrivateDetails", "CanViewEmployeeBankDetails"),
            ("CanViewEmployeePrivateDetails", "CanViewEmployeeIdentityNumbers"),
        ];

        /// <summary>Changing them took both keys: one to save the employee and one to see private details.</summary>
        public static readonly (string Existing, string AlsoHeld, string Granted)[] Edits =
        [
            ("CanUpdateEmployeeInfo", "CanViewEmployeePrivateDetails", "CanEditEmployeeBankDetails"),
            ("CanUpdateEmployeeInfo", "CanViewEmployeePrivateDetails", "CanEditEmployeeIdentityNumbers"),
        ];

        private static readonly string[] AttendanceKeys =
        [
            "CanViewAttendanceCorrections", "CanCreateAttendanceCorrection", "CanWithdrawAttendanceCorrection", "CanViewAttendanceSettings", "CanManageAttendanceSettings",
        ];

        private static string GrantToHoldersOfBoth(string existing, string alsoHeld, string granted) => $"""
            INSERT INTO "roleclaims" ("RoleId", "ClaimType", "ClaimValue")
            SELECT DISTINCT source."RoleId", 'permission', '{granted}'
            FROM "roleclaims" source
            JOIN "roleclaims" other ON other."RoleId" = source."RoleId" AND other."ClaimType" = 'permission' AND other."ClaimValue" = '{alsoHeld}'
            WHERE source."ClaimType" = 'permission' AND source."ClaimValue" = '{existing}'
              AND NOT EXISTS (
                  SELECT 1 FROM "roleclaims" held
                  WHERE held."RoleId" = source."RoleId" AND held."ClaimType" = 'permission' AND held."ClaimValue" = '{granted}');

            INSERT INTO "PermissionTypes" ("Id", "Key", "RoleClaimId", "Type")
            SELECT DISTINCT ON (target."Id", access."Type") gen_random_uuid(), '{granted}', target."Id", access."Type"
            FROM "roleclaims" source
            JOIN "roleclaims" other ON other."RoleId" = source."RoleId" AND other."ClaimType" = 'permission' AND other."ClaimValue" = '{alsoHeld}'
            JOIN "PermissionTypes" access ON access."RoleClaimId" = source."Id"
            JOIN "roleclaims" target ON target."RoleId" = source."RoleId" AND target."ClaimType" = 'permission' AND target."ClaimValue" = '{granted}'
            WHERE source."ClaimType" = 'permission' AND source."ClaimValue" = '{existing}'
              AND NOT EXISTS (
                  SELECT 1 FROM "PermissionTypes" held
                  WHERE held."RoleClaimId" = target."Id" AND held."Type" = access."Type");
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "PartMonthDays",
                table: "PayrollRules",
                type: "integer",
                nullable: false,
                defaultValue: 22);

            migrationBuilder.CreateTable(
                name: "AttendanceCorrections",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uuid", nullable: false),
                    TimeStamp = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    WorkState = table.Column<int>(type: "integer", nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    WithdrawnAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    WithdrawnById = table.Column<Guid>(type: "uuid", nullable: true),
                    WithdrawnReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AttendanceCorrections", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AttendanceCorrections_Employees_EmployeeId",
                        column: x => x.EmployeeId,
                        principalTable: "Employees",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AttendanceCorrections_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_AttendanceCorrections_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_AttendanceCorrections_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_AttendanceCorrections_users_WithdrawnById",
                        column: x => x.WithdrawnById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "AttendanceSettings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    LateAfterMinutes = table.Column<int>(type: "integer", nullable: false),
                    EarlyBeforeMinutes = table.Column<int>(type: "integer", nullable: false),
                    OutsideShiftMinutes = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AttendanceSettings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AttendanceSettings_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_AttendanceSettings_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_AttendanceSettings_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceCorrections_CreatedById",
                table: "AttendanceCorrections",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceCorrections_EmployeeId_TimeStamp_WorkState",
                table: "AttendanceCorrections",
                columns: new[] { "EmployeeId", "TimeStamp", "WorkState" },
                unique: true,
                filter: "\"WithdrawnAt\" IS NULL AND \"DeletedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceCorrections_LastDeletedById",
                table: "AttendanceCorrections",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceCorrections_LastUpdatedById",
                table: "AttendanceCorrections",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceCorrections_TimeStamp",
                table: "AttendanceCorrections",
                column: "TimeStamp");

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceCorrections_WithdrawnById",
                table: "AttendanceCorrections",
                column: "WithdrawnById");

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceSettings_CreatedById",
                table: "AttendanceSettings",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceSettings_LastDeletedById",
                table: "AttendanceSettings",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceSettings_LastUpdatedById",
                table: "AttendanceSettings",
                column: "LastUpdatedById");

            // Reports for a past date read recorded versions. Both tables start empty, so recording them does not shorten the
            // history every other report can use.
            migrationBuilder.Sql(ReportHistorySchema.Install(["AttendanceCorrections", "AttendanceSettings"]));
            migrationBuilder.Sql("""
                UPDATE "ReportHistoryCoverage" SET "AvailableFrom" = earlier."Last"
                FROM (SELECT MAX("AvailableFrom") AS "Last" FROM "ReportHistoryCoverage" WHERE "TableName" NOT IN ('AttendanceCorrections', 'AttendanceSettings')) earlier
                WHERE "TableName" IN ('AttendanceCorrections', 'AttendanceSettings') AND earlier."Last" IS NOT NULL;
                """);

            foreach (var (existing, granted) in Views)
                migrationBuilder.Sql(GrantProductSectionPermissions.Grant(granted, existing));
            foreach (var (existing, alsoHeld, granted) in Edits)
                migrationBuilder.Sql(GrantToHoldersOfBoth(existing, alsoHeld, granted));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var key in Views.Select(grant => grant.Granted).Concat(Edits.Select(grant => grant.Granted)).Concat(AttendanceKeys))
                migrationBuilder.Sql($"""
                    DELETE FROM "PermissionTypes" WHERE "Key" = '{key}';
                    DELETE FROM "roleclaims" WHERE "ClaimType" = 'permission' AND "ClaimValue" = '{key}';
                    """);

            // Recorded versions stay; only the tables they would be read for go.
            migrationBuilder.Sql("""DELETE FROM "ReportHistoryCoverage" WHERE "TableName" IN ('AttendanceCorrections', 'AttendanceSettings');""");

            migrationBuilder.DropTable(
                name: "AttendanceCorrections");

            migrationBuilder.DropTable(
                name: "AttendanceSettings");

            migrationBuilder.DropColumn(
                name: "PartMonthDays",
                table: "PayrollRules");
        }
    }
}
