using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <summary>
    /// What employees ask to change on their own record. Its two alerts need no rule: without one, the people concerned are told in the app.
    /// The five new keys are granted to nobody: an administrator gives the first two to staff and the others to HR and Finance.
    /// </summary>
    public partial class AddEmployeeDetailChanges : Migration
    {
        private static readonly string[] Keys =
        [
            "CanViewOwnDetails", "CanRequestOwnDetailChange", "CanViewEmployeeDetailChanges", "CanApproveEmployeeDetailChange", "CanRejectEmployeeDetailChange",
        ];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "EmployeeDetailChanges",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Other = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DecisionNote = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmployeeDetailChanges", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EmployeeDetailChanges_Employees_EmployeeId",
                        column: x => x.EmployeeId,
                        principalTable: "Employees",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_EmployeeDetailChanges_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EmployeeDetailChanges_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EmployeeDetailChanges_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EmployeeDetailChanges_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "EmployeeDetailChangeLine",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EmployeeDetailChangeId = table.Column<Guid>(type: "uuid", nullable: false),
                    Field = table.Column<int>(type: "integer", nullable: false),
                    OldValue = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    NewValue = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmployeeDetailChangeLine", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EmployeeDetailChangeLine_EmployeeDetailChanges_EmployeeDeta~",
                        column: x => x.EmployeeDetailChangeId,
                        principalTable: "EmployeeDetailChanges",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeDetailChangeLine_EmployeeDetailChangeId_Field",
                table: "EmployeeDetailChangeLine",
                columns: new[] { "EmployeeDetailChangeId", "Field" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeDetailChanges_CreatedById",
                table: "EmployeeDetailChanges",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeDetailChanges_DecidedById",
                table: "EmployeeDetailChanges",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeDetailChanges_EmployeeId_Kind",
                table: "EmployeeDetailChanges",
                columns: new[] { "EmployeeId", "Kind" },
                unique: true,
                filter: "\"Status\" = 0 AND \"DeletedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeDetailChanges_LastDeletedById",
                table: "EmployeeDetailChanges",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeDetailChanges_LastUpdatedById",
                table: "EmployeeDetailChanges",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeDetailChanges_Status_CreatedAt",
                table: "EmployeeDetailChanges",
                columns: new[] { "Status", "CreatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DELETE FROM "Alerts" WHERE "NotificationType" IN (38, 39);""");
            foreach (var key in Keys)
            {
                migrationBuilder.Sql($"""
                    DELETE FROM "PermissionTypes" WHERE "Key" = '{key}';
                    DELETE FROM "roleclaims" WHERE "ClaimType" = 'permission' AND "ClaimValue" = '{key}';
                    """);
            }

            migrationBuilder.DropTable(
                name: "EmployeeDetailChangeLine");

            migrationBuilder.DropTable(
                name: "EmployeeDetailChanges");
        }
    }
}
