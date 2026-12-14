using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class AddPayrollRulesAndReturns : Migration
    {
        /// <summary>The payroll register already holds these amounts, so whoever exports it may export the returns.</summary>
        public static readonly (string Existing, string Granted)[] Grants =
        [
            ("CanExportPayrollRegister", "CanExportPayeReturn"), ("CanExportPayrollRegister", "CanExportAnnualPayeReturn"),
            ("CanExportPayrollRegister", "CanExportSsnitReturn"), ("CanExportPayrollRegister", "CanExportTier2Return")
        ];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "Bonus",
                table: "Payslips",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "BonusAtSpecialRate",
                table: "Payslips",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "BonusTax",
                table: "Payslips",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "MonthlySalary",
                table: "Payslips",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "OtherTaxablePay",
                table: "Payslips",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "OvertimeAtSpecialRate",
                table: "Payslips",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "OvertimeTax",
                table: "Payslips",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<int>(
                name: "PaidDays",
                table: "Payslips",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<decimal>(
                name: "PensionablePay",
                table: "Payslips",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<int>(
                name: "PeriodDays",
                table: "Payslips",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "TaxStatus",
                table: "Payslips",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<decimal>(
                name: "Tier3Contribution",
                table: "Payslips",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<int>(
                name: "UnpaidLeaveDays",
                table: "Payslips",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<Guid>(
                name: "PayrollAdditionId",
                table: "PayslipLineItems",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "PayrollDeductionId",
                table: "PayslipLineItems",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "SsnitExempt",
                table: "EmployeeCompensations",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "TaxStatus",
                table: "EmployeeCompensations",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<decimal>(
                name: "Tier3Rate",
                table: "EmployeeCompensations",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "PayrollRules",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PartMonth = table.Column<int>(type: "integer", nullable: false),
                    BonusTaxRate = table.Column<decimal>(type: "numeric", nullable: false),
                    BonusLimitPercent = table.Column<decimal>(type: "numeric", nullable: false),
                    OvertimeTaxRate = table.Column<decimal>(type: "numeric", nullable: false),
                    OvertimeLimitPercent = table.Column<decimal>(type: "numeric", nullable: false),
                    OvertimeExcessTaxRate = table.Column<decimal>(type: "numeric", nullable: false),
                    OvertimeIncomeLimit = table.Column<decimal>(type: "numeric", nullable: false),
                    NonResidentTaxRate = table.Column<decimal>(type: "numeric", nullable: false),
                    NonResidentBonusTaxRate = table.Column<decimal>(type: "numeric", nullable: false),
                    CasualTaxRate = table.Column<decimal>(type: "numeric", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PayrollRules", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PayrollRules_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_PayrollRules_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_PayrollRules_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_PayslipLineItems_PayrollAdditionId",
                table: "PayslipLineItems",
                column: "PayrollAdditionId");

            migrationBuilder.CreateIndex(
                name: "IX_PayslipLineItems_PayrollDeductionId",
                table: "PayslipLineItems",
                column: "PayrollDeductionId");

            migrationBuilder.CreateIndex(
                name: "IX_PayrollRules_CreatedById",
                table: "PayrollRules",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_PayrollRules_LastDeletedById",
                table: "PayrollRules",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_PayrollRules_LastUpdatedById",
                table: "PayrollRules",
                column: "LastUpdatedById");

            // The yearly bands of Act 1178, in force from 1 September 2026. A new database gets them from the seeder, and a
            // company that already entered bands from that date or later keeps its own.
            migrationBuilder.Sql("""
                INSERT INTO "PayeTaxBands" ("Id", "LowerBound", "UpperBound", "Rate", "EffectiveFrom", "CreatedAt")
                SELECT gen_random_uuid(), band.lower, band.upper, band.rate, TIMESTAMPTZ '2026-09-01 00:00:00+00', now()
                FROM (VALUES (0, 7056, 0), (7056, 8016, 5), (8016, 9216, 10), (9216, 44016, 17.5), (44016, 236016, 25),
                             (236016, 600000, 30), (600000, NULL, 35)) AS band(lower, upper, rate)
                WHERE EXISTS (SELECT 1 FROM "PayeTaxBands" WHERE "DeletedAt" IS NULL)
                  AND NOT EXISTS (SELECT 1 FROM "PayeTaxBands"
                                  WHERE "DeletedAt" IS NULL AND "EffectiveFrom" >= TIMESTAMPTZ '2026-09-01 00:00:00+00');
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
            // The earlier version adds every open band together, so the second set must not stay behind.
            migrationBuilder.Sql("""
                DELETE FROM "PayeTaxBands" WHERE "EffectiveFrom" = TIMESTAMPTZ '2026-09-01 00:00:00+00' AND "CreatedById" IS NULL;
                """);

            foreach (var (_, granted) in Grants)
            {
                migrationBuilder.Sql($"""
                    DELETE FROM "PermissionTypes" WHERE "Key" = '{granted}';
                    DELETE FROM "roleclaims" WHERE "ClaimType" = 'permission' AND "ClaimValue" = '{granted}';
                    """);
            }

            migrationBuilder.DropTable(
                name: "PayrollRules");

            migrationBuilder.DropIndex(
                name: "IX_PayslipLineItems_PayrollAdditionId",
                table: "PayslipLineItems");

            migrationBuilder.DropIndex(
                name: "IX_PayslipLineItems_PayrollDeductionId",
                table: "PayslipLineItems");

            migrationBuilder.DropColumn(
                name: "Bonus",
                table: "Payslips");

            migrationBuilder.DropColumn(
                name: "BonusAtSpecialRate",
                table: "Payslips");

            migrationBuilder.DropColumn(
                name: "BonusTax",
                table: "Payslips");

            migrationBuilder.DropColumn(
                name: "MonthlySalary",
                table: "Payslips");

            migrationBuilder.DropColumn(
                name: "OtherTaxablePay",
                table: "Payslips");

            migrationBuilder.DropColumn(
                name: "OvertimeAtSpecialRate",
                table: "Payslips");

            migrationBuilder.DropColumn(
                name: "OvertimeTax",
                table: "Payslips");

            migrationBuilder.DropColumn(
                name: "PaidDays",
                table: "Payslips");

            migrationBuilder.DropColumn(
                name: "PensionablePay",
                table: "Payslips");

            migrationBuilder.DropColumn(
                name: "PeriodDays",
                table: "Payslips");

            migrationBuilder.DropColumn(
                name: "TaxStatus",
                table: "Payslips");

            migrationBuilder.DropColumn(
                name: "Tier3Contribution",
                table: "Payslips");

            migrationBuilder.DropColumn(
                name: "UnpaidLeaveDays",
                table: "Payslips");

            migrationBuilder.DropColumn(
                name: "PayrollAdditionId",
                table: "PayslipLineItems");

            migrationBuilder.DropColumn(
                name: "PayrollDeductionId",
                table: "PayslipLineItems");

            migrationBuilder.DropColumn(
                name: "SsnitExempt",
                table: "EmployeeCompensations");

            migrationBuilder.DropColumn(
                name: "TaxStatus",
                table: "EmployeeCompensations");

            migrationBuilder.DropColumn(
                name: "Tier3Rate",
                table: "EmployeeCompensations");
        }
    }
}
