using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class AddRosterApprovalAndSwaps : Migration
    {
        /// <summary>
        /// Planners keep every department they see today until a role is limited to its own. Approving goes to the people who
        /// set the working hours policy, and a person's own shifts to everyone who sees their own payslip.
        /// </summary>
        public static readonly (string Existing, string Granted)[] Grants =
        [
            ("CanCreateShiftSchedule", "CanSubmitShiftRoster"),
            ("CanManageWorkingHoursPolicy", "CanApproveShiftRoster"), ("CanManageWorkingHoursPolicy", "CanChangePublishedShiftRoster"),
            ("CanManageWorkingHoursPolicy", "CanManageShiftRosterRules"), ("CanManageWorkingHoursPolicy", "CanApproveShiftSwap"),
            ("CanViewWorkingHoursPolicy", "CanViewShiftRosterRules"), ("CanViewShiftSchedule", "CanViewShiftSwapRequests"),
            ("CanViewShiftSchedule", "CanPlanAllDepartmentShifts"), ("CanCreateShiftSchedule", "CanPlanAllDepartmentShifts"),
            ("CanViewOwnPayslip", "CanViewOwnShifts"), ("CanViewOwnPayslip", "CanRequestShiftSwap")
        ];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "RosterStatus",
                table: "ShiftSchedules",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "RosterVersion",
                table: "ShiftSchedules",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "ShiftRosterEvents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ShiftScheduleId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    Reason = table.Column<string>(type: "text", nullable: true),
                    ShiftsAdded = table.Column<int>(type: "integer", nullable: false),
                    ShiftsRemoved = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShiftRosterEvents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ShiftRosterEvents_ShiftSchedules_ShiftScheduleId",
                        column: x => x.ShiftScheduleId,
                        principalTable: "ShiftSchedules",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ShiftRosterEvents_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_ShiftRosterEvents_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_ShiftRosterEvents_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "ShiftRosterRules",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ApprovalRequired = table.Column<bool>(type: "boolean", nullable: false),
                    NoticeDays = table.Column<int>(type: "integer", nullable: false),
                    Swaps = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShiftRosterRules", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ShiftRosterRules_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_ShiftRosterRules_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_ShiftRosterRules_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "ShiftSwapRequests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ShiftScheduleId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequesterId = table.Column<Guid>(type: "uuid", nullable: false),
                    ColleagueId = table.Column<Guid>(type: "uuid", nullable: false),
                    ShiftAssignmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    ScheduleDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ShiftTypeId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReturnAssignmentId = table.Column<Guid>(type: "uuid", nullable: true),
                    ReturnDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ReturnShiftTypeId = table.Column<Guid>(type: "uuid", nullable: true),
                    Reason = table.Column<string>(type: "text", nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    AnsweredAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecisionComment = table.Column<string>(type: "text", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShiftSwapRequests", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ShiftSwapRequests_Employees_ColleagueId",
                        column: x => x.ColleagueId,
                        principalTable: "Employees",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ShiftSwapRequests_Employees_RequesterId",
                        column: x => x.RequesterId,
                        principalTable: "Employees",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ShiftSwapRequests_ShiftSchedules_ShiftScheduleId",
                        column: x => x.ShiftScheduleId,
                        principalTable: "ShiftSchedules",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ShiftSwapRequests_ShiftTypes_ReturnShiftTypeId",
                        column: x => x.ReturnShiftTypeId,
                        principalTable: "ShiftTypes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ShiftSwapRequests_ShiftTypes_ShiftTypeId",
                        column: x => x.ShiftTypeId,
                        principalTable: "ShiftTypes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ShiftSwapRequests_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_ShiftSwapRequests_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_ShiftSwapRequests_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_ShiftSwapRequests_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "ShiftRosterChanges",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ShiftRosterEventId = table.Column<Guid>(type: "uuid", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uuid", nullable: false),
                    ScheduleDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ShiftTypeId = table.Column<Guid>(type: "uuid", nullable: false),
                    Added = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShiftRosterChanges", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ShiftRosterChanges_Employees_EmployeeId",
                        column: x => x.EmployeeId,
                        principalTable: "Employees",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ShiftRosterChanges_ShiftRosterEvents_ShiftRosterEventId",
                        column: x => x.ShiftRosterEventId,
                        principalTable: "ShiftRosterEvents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ShiftRosterChanges_ShiftTypes_ShiftTypeId",
                        column: x => x.ShiftTypeId,
                        principalTable: "ShiftTypes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ShiftRosterChanges_EmployeeId",
                table: "ShiftRosterChanges",
                column: "EmployeeId");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftRosterChanges_ShiftRosterEventId",
                table: "ShiftRosterChanges",
                column: "ShiftRosterEventId");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftRosterChanges_ShiftTypeId",
                table: "ShiftRosterChanges",
                column: "ShiftTypeId");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftRosterEvents_CreatedById",
                table: "ShiftRosterEvents",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftRosterEvents_LastDeletedById",
                table: "ShiftRosterEvents",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftRosterEvents_LastUpdatedById",
                table: "ShiftRosterEvents",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftRosterEvents_ShiftScheduleId",
                table: "ShiftRosterEvents",
                column: "ShiftScheduleId");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftRosterRules_CreatedById",
                table: "ShiftRosterRules",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftRosterRules_LastDeletedById",
                table: "ShiftRosterRules",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftRosterRules_LastUpdatedById",
                table: "ShiftRosterRules",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftSwapRequests_ColleagueId",
                table: "ShiftSwapRequests",
                column: "ColleagueId");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftSwapRequests_CreatedById",
                table: "ShiftSwapRequests",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftSwapRequests_DecidedById",
                table: "ShiftSwapRequests",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftSwapRequests_LastDeletedById",
                table: "ShiftSwapRequests",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftSwapRequests_LastUpdatedById",
                table: "ShiftSwapRequests",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftSwapRequests_RequesterId",
                table: "ShiftSwapRequests",
                column: "RequesterId");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftSwapRequests_ReturnShiftTypeId",
                table: "ShiftSwapRequests",
                column: "ReturnShiftTypeId");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftSwapRequests_ShiftAssignmentId",
                table: "ShiftSwapRequests",
                column: "ShiftAssignmentId");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftSwapRequests_ShiftScheduleId",
                table: "ShiftSwapRequests",
                column: "ShiftScheduleId");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftSwapRequests_ShiftTypeId",
                table: "ShiftSwapRequests",
                column: "ShiftTypeId");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftSwapRequests_Status",
                table: "ShiftSwapRequests",
                column: "Status");

            // An alert type with no configuration is never delivered, so both start with an in-app one (channel 1). They name no
            // role: the server adds the people who plan or approve. Administrators can change them.
            migrationBuilder.Sql("""
                INSERT INTO "Alerts" ("Id", "Title", "NotificationType", "AlertTypes", "TimeFrame", "IsConfigurable", "IsDisabled", "CreatedAt")
                SELECT gen_random_uuid(), added.title, added.type, ARRAY[1], INTERVAL '0', TRUE, FALSE, now()
                FROM (VALUES ('Shift roster needs attention', 23), ('Shift swap needs a decision', 24)) AS added(title, type)
                WHERE NOT EXISTS (SELECT 1 FROM "Alerts" WHERE "NotificationType" = added.type);
                """);

            // Staff already work to the rosters that exist, so those count as published.
            migrationBuilder.Sql("""
                UPDATE "ShiftSchedules" schedule SET "RosterStatus" = 2, "RosterVersion" = 1
                WHERE EXISTS (SELECT 1 FROM "ShiftAssignments" shift
                              WHERE shift."ShiftScheduleId" = schedule."Id" AND shift."DeletedAt" IS NULL);
                -- Writes the waiting report history now, so a later change to this table in the same transaction is allowed.
                SET CONSTRAINTS ALL IMMEDIATE;
                SET CONSTRAINTS ALL DEFERRED;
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
            migrationBuilder.Sql("""DELETE FROM "Alerts" WHERE "NotificationType" IN (23, 24);""");

            foreach (var (_, granted) in Grants)
            {
                migrationBuilder.Sql($"""
                    DELETE FROM "PermissionTypes" WHERE "Key" = '{granted}';
                    DELETE FROM "roleclaims" WHERE "ClaimType" = 'permission' AND "ClaimValue" = '{granted}';
                    """);
            }

            migrationBuilder.DropTable(
                name: "ShiftRosterChanges");

            migrationBuilder.DropTable(
                name: "ShiftRosterRules");

            migrationBuilder.DropTable(
                name: "ShiftSwapRequests");

            migrationBuilder.DropTable(
                name: "ShiftRosterEvents");

            migrationBuilder.DropColumn(
                name: "RosterStatus",
                table: "ShiftSchedules");

            migrationBuilder.DropColumn(
                name: "RosterVersion",
                table: "ShiftSchedules");
        }
    }
}
