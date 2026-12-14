using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class AddOvertimePay : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "OvertimeRequestId",
                table: "PayslipLineItems",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "OvertimeRates",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EffectiveFrom = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    MonthlyHours = table.Column<decimal>(type: "numeric", nullable: false),
                    WorkingDayRate = table.Column<decimal>(type: "numeric", nullable: false),
                    RestDayRate = table.Column<decimal>(type: "numeric", nullable: false),
                    HolidayRate = table.Column<decimal>(type: "numeric", nullable: false),
                    JuniorStaff = table.Column<bool>(type: "boolean", nullable: false),
                    SeniorStaff = table.Column<bool>(type: "boolean", nullable: false),
                    SeniorManagement = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OvertimeRates", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OvertimeRates_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_OvertimeRates_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_OvertimeRates_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_PayslipLineItems_OvertimeRequestId",
                table: "PayslipLineItems",
                column: "OvertimeRequestId");

            migrationBuilder.CreateIndex(
                name: "IX_OvertimeRates_CreatedById",
                table: "OvertimeRates",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_OvertimeRates_LastDeletedById",
                table: "OvertimeRates",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_OvertimeRates_LastUpdatedById",
                table: "OvertimeRates",
                column: "LastUpdatedById");

            migrationBuilder.AddForeignKey(
                name: "FK_PayslipLineItems_OvertimeRequests_OvertimeRequestId",
                table: "PayslipLineItems",
                column: "OvertimeRequestId",
                principalTable: "OvertimeRequests",
                principalColumn: "Id");

            // An alert type with no configuration is never delivered, so payroll reminders start with an in-app one (type 22,
            // channel 1). It names no role: the server adds whoever holds the approval. Administrators can change it.
            migrationBuilder.Sql("""
                INSERT INTO "Alerts" ("Id", "Title", "NotificationType", "AlertTypes", "TimeFrame", "IsConfigurable", "IsDisabled", "CreatedAt")
                SELECT gen_random_uuid(), 'Payroll approval is late', 22, ARRAY[1], INTERVAL '0', TRUE, FALSE, now()
                WHERE NOT EXISTS (SELECT 1 FROM "Alerts" WHERE "NotificationType" = 22);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_PayslipLineItems_OvertimeRequests_OvertimeRequestId",
                table: "PayslipLineItems");

            migrationBuilder.DropTable(
                name: "OvertimeRates");

            migrationBuilder.DropIndex(
                name: "IX_PayslipLineItems_OvertimeRequestId",
                table: "PayslipLineItems");

            migrationBuilder.DropColumn(
                name: "OvertimeRequestId",
                table: "PayslipLineItems");
        }
    }
}
