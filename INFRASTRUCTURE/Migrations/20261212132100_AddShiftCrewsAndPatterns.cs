using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class AddShiftCrewsAndPatterns : Migration
    {
        /// <summary>Crews and patterns are part of planning a schedule, so each task goes to the roles that hold its schedule key.</summary>
        public static readonly (string Existing, string Granted)[] Grants =
        [
            ("CanViewShiftSchedule", "CanViewShiftCrews"), ("CanCreateShiftSchedule", "CanCreateShiftCrew"),
            ("CanEditShiftSchedule", "CanEditShiftCrew"), ("CanDeleteShiftSchedule", "CanDeleteShiftCrew"),
            ("CanViewShiftSchedule", "CanViewShiftPatterns"), ("CanCreateShiftSchedule", "CanCreateShiftPattern"),
            ("CanEditShiftSchedule", "CanEditShiftPattern"), ("CanDeleteShiftSchedule", "CanDeleteShiftPattern")
        ];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "AveragingWeeks",
                table: "WorkingHoursPolicies",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<bool>(
                name: "RunsOnHolidays",
                table: "ShiftTypes",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "UnpaidBreakMinutes",
                table: "ShiftTypes",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "ShiftCrews",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: true),
                    DepartmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShiftCrews", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ShiftCrews_Departments_DepartmentId",
                        column: x => x.DepartmentId,
                        principalTable: "Departments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ShiftCrews_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_ShiftCrews_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_ShiftCrews_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "ShiftPatterns",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShiftPatterns", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ShiftPatterns_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_ShiftPatterns_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_ShiftPatterns_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "ShiftCrewMembers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ShiftCrewId = table.Column<Guid>(type: "uuid", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShiftCrewMembers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ShiftCrewMembers_Employees_EmployeeId",
                        column: x => x.EmployeeId,
                        principalTable: "Employees",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ShiftCrewMembers_ShiftCrews_ShiftCrewId",
                        column: x => x.ShiftCrewId,
                        principalTable: "ShiftCrews",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ShiftPatternDays",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ShiftPatternId = table.Column<Guid>(type: "uuid", nullable: false),
                    Position = table.Column<int>(type: "integer", nullable: false),
                    ShiftTypeId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShiftPatternDays", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ShiftPatternDays_ShiftPatterns_ShiftPatternId",
                        column: x => x.ShiftPatternId,
                        principalTable: "ShiftPatterns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ShiftPatternDays_ShiftTypes_ShiftTypeId",
                        column: x => x.ShiftTypeId,
                        principalTable: "ShiftTypes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ShiftCrewMembers_EmployeeId",
                table: "ShiftCrewMembers",
                column: "EmployeeId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ShiftCrewMembers_ShiftCrewId",
                table: "ShiftCrewMembers",
                column: "ShiftCrewId");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftCrews_CreatedById",
                table: "ShiftCrews",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftCrews_DepartmentId",
                table: "ShiftCrews",
                column: "DepartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftCrews_LastDeletedById",
                table: "ShiftCrews",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftCrews_LastUpdatedById",
                table: "ShiftCrews",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftPatternDays_ShiftPatternId",
                table: "ShiftPatternDays",
                column: "ShiftPatternId");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftPatternDays_ShiftTypeId",
                table: "ShiftPatternDays",
                column: "ShiftTypeId");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftPatterns_CreatedById",
                table: "ShiftPatterns",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftPatterns_LastDeletedById",
                table: "ShiftPatterns",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftPatterns_LastUpdatedById",
                table: "ShiftPatterns",
                column: "LastUpdatedById");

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

            migrationBuilder.DropTable(
                name: "ShiftCrewMembers");

            migrationBuilder.DropTable(
                name: "ShiftPatternDays");

            migrationBuilder.DropTable(
                name: "ShiftCrews");

            migrationBuilder.DropTable(
                name: "ShiftPatterns");

            migrationBuilder.DropColumn(
                name: "AveragingWeeks",
                table: "WorkingHoursPolicies");

            migrationBuilder.DropColumn(
                name: "RunsOnHolidays",
                table: "ShiftTypes");

            migrationBuilder.DropColumn(
                name: "UnpaidBreakMinutes",
                table: "ShiftTypes");
        }
    }
}
