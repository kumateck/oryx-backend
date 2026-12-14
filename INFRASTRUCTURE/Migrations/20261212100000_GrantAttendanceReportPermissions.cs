using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace INFRASTRUCTURE.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261212100000_GrantAttendanceReportPermissions")]
public sealed class GrantAttendanceReportPermissions : Migration
{
    /// <summary>
    /// The first two show, per person, what the daily attendance report already shows; the trend counts departments
    /// as the department report does. Each goes to the roles that hold the report it grew from.
    /// </summary>
    public static readonly (string Existing, string Report)[] Grants =
    [
        ("CanViewDailyAttendanceReport", "CanViewAttendanceExceptionsReport"),
        ("CanViewDailyAttendanceReport", "CanViewAttendanceHoursReport"),
        ("CanViewDepartmentAttendanceReport", "CanViewAttendanceTrendReport")
    ];

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        foreach (var (existing, report) in Grants)
        {
            migrationBuilder.Sql($"""
                INSERT INTO "roleclaims" ("RoleId", "ClaimType", "ClaimValue")
                SELECT DISTINCT source."RoleId", 'permission', '{report}'
                FROM "roleclaims" source
                WHERE source."ClaimType" = 'permission' AND source."ClaimValue" = '{existing}'
                  AND NOT EXISTS (
                      SELECT 1 FROM "roleclaims" target
                      WHERE target."RoleId" = source."RoleId" AND target."ClaimType" = 'permission'
                        AND target."ClaimValue" = '{report}');

                INSERT INTO "PermissionTypes" ("Id", "Key", "RoleClaimId", "Type")
                SELECT DISTINCT ON (target."Id", granted."Type") gen_random_uuid(), '{report}', target."Id", granted."Type"
                FROM "roleclaims" source
                JOIN "PermissionTypes" granted ON granted."RoleClaimId" = source."Id"
                JOIN "roleclaims" target ON target."RoleId" = source."RoleId" AND target."ClaimType" = 'permission'
                     AND target."ClaimValue" = '{report}'
                WHERE source."ClaimType" = 'permission' AND source."ClaimValue" = '{existing}'
                  AND NOT EXISTS (
                      SELECT 1 FROM "PermissionTypes" current
                      WHERE current."RoleClaimId" = target."Id" AND current."Type" = granted."Type");
                """);
        }
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        foreach (var (_, report) in Grants)
        {
            migrationBuilder.Sql($"""
                DELETE FROM "PermissionTypes" WHERE "Key" = '{report}';
                DELETE FROM "roleclaims" WHERE "ClaimType" = 'permission' AND "ClaimValue" = '{report}';
                """);
        }
    }
}
