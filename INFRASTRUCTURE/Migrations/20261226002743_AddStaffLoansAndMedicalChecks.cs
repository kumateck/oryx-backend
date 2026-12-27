using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class AddStaffLoansAndMedicalChecks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "StaffLoanId",
                table: "PayrollDeductions",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "MedicalCheckTypes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    RepeatMonths = table.Column<int>(type: "integer", nullable: true),
                    ReminderDays = table.Column<int>(type: "integer", nullable: false),
                    ForEveryone = table.Column<bool>(type: "boolean", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MedicalCheckTypes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MedicalCheckTypes_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_MedicalCheckTypes_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_MedicalCheckTypes_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "StaffLoanRules",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    LoanMonthsOfSalary = table.Column<decimal>(type: "numeric", nullable: false),
                    LongestMonths = table.Column<int>(type: "integer", nullable: false),
                    AdvancePercent = table.Column<decimal>(type: "numeric", nullable: false),
                    MonthlyPercent = table.Column<decimal>(type: "numeric", nullable: false),
                    ServiceMonths = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StaffLoanRules", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StaffLoanRules_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_StaffLoanRules_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_StaffLoanRules_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "StaffLoans",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric", nullable: false),
                    Months = table.Column<int>(type: "integer", nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DecisionNote = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    PaidOutOn = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    PaidOutById = table.Column<Guid>(type: "uuid", nullable: true),
                    PaymentReference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    PlanReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    WrittenOff = table.Column<decimal>(type: "numeric", nullable: true),
                    ClosedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ClosedById = table.Column<Guid>(type: "uuid", nullable: true),
                    CloseReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StaffLoans", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StaffLoans_Employees_EmployeeId",
                        column: x => x.EmployeeId,
                        principalTable: "Employees",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StaffLoans_users_ClosedById",
                        column: x => x.ClosedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_StaffLoans_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_StaffLoans_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_StaffLoans_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_StaffLoans_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_StaffLoans_users_PaidOutById",
                        column: x => x.PaidOutById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "MedicalChecks",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uuid", nullable: false),
                    MedicalCheckTypeId = table.Column<Guid>(type: "uuid", nullable: false),
                    CheckedOn = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Result = table.Column<int>(type: "integer", nullable: false),
                    Limits = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Provider = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    NextDueOn = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MedicalChecks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MedicalChecks_Employees_EmployeeId",
                        column: x => x.EmployeeId,
                        principalTable: "Employees",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MedicalChecks_MedicalCheckTypes_MedicalCheckTypeId",
                        column: x => x.MedicalCheckTypeId,
                        principalTable: "MedicalCheckTypes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MedicalChecks_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_MedicalChecks_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_MedicalChecks_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "MedicalCheckTypeDepartment",
                columns: table => new
                {
                    MedicalCheckTypeId = table.Column<Guid>(type: "uuid", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MedicalCheckTypeDepartment", x => new { x.MedicalCheckTypeId, x.DepartmentId });
                    table.ForeignKey(
                        name: "FK_MedicalCheckTypeDepartment_Departments_DepartmentId",
                        column: x => x.DepartmentId,
                        principalTable: "Departments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_MedicalCheckTypeDepartment_MedicalCheckTypes_MedicalCheckTy~",
                        column: x => x.MedicalCheckTypeId,
                        principalTable: "MedicalCheckTypes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "StaffLoanRepayments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    StaffLoanId = table.Column<Guid>(type: "uuid", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric", nullable: false),
                    PaidOn = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Reference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StaffLoanRepayments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StaffLoanRepayments_StaffLoans_StaffLoanId",
                        column: x => x.StaffLoanId,
                        principalTable: "StaffLoans",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_StaffLoanRepayments_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_StaffLoanRepayments_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_StaffLoanRepayments_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_PayrollDeductions_StaffLoanId",
                table: "PayrollDeductions",
                column: "StaffLoanId");

            migrationBuilder.CreateIndex(
                name: "IX_MedicalChecks_CreatedById",
                table: "MedicalChecks",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_MedicalChecks_EmployeeId_MedicalCheckTypeId_CheckedOn",
                table: "MedicalChecks",
                columns: new[] { "EmployeeId", "MedicalCheckTypeId", "CheckedOn" });

            migrationBuilder.CreateIndex(
                name: "IX_MedicalChecks_LastDeletedById",
                table: "MedicalChecks",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_MedicalChecks_LastUpdatedById",
                table: "MedicalChecks",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_MedicalChecks_MedicalCheckTypeId",
                table: "MedicalChecks",
                column: "MedicalCheckTypeId");

            migrationBuilder.CreateIndex(
                name: "IX_MedicalCheckTypeDepartment_DepartmentId",
                table: "MedicalCheckTypeDepartment",
                column: "DepartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_MedicalCheckTypes_CreatedById",
                table: "MedicalCheckTypes",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_MedicalCheckTypes_LastDeletedById",
                table: "MedicalCheckTypes",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_MedicalCheckTypes_LastUpdatedById",
                table: "MedicalCheckTypes",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_MedicalCheckTypes_Name",
                table: "MedicalCheckTypes",
                column: "Name",
                unique: true,
                filter: "\"DeletedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_StaffLoanRepayments_CreatedById",
                table: "StaffLoanRepayments",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_StaffLoanRepayments_LastDeletedById",
                table: "StaffLoanRepayments",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_StaffLoanRepayments_LastUpdatedById",
                table: "StaffLoanRepayments",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_StaffLoanRepayments_StaffLoanId",
                table: "StaffLoanRepayments",
                column: "StaffLoanId");

            migrationBuilder.CreateIndex(
                name: "IX_StaffLoanRules_CreatedById",
                table: "StaffLoanRules",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_StaffLoanRules_LastDeletedById",
                table: "StaffLoanRules",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_StaffLoanRules_LastUpdatedById",
                table: "StaffLoanRules",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_StaffLoans_ClosedById",
                table: "StaffLoans",
                column: "ClosedById");

            migrationBuilder.CreateIndex(
                name: "IX_StaffLoans_CreatedById",
                table: "StaffLoans",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_StaffLoans_DecidedById",
                table: "StaffLoans",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_StaffLoans_EmployeeId",
                table: "StaffLoans",
                column: "EmployeeId");

            migrationBuilder.CreateIndex(
                name: "IX_StaffLoans_LastDeletedById",
                table: "StaffLoans",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_StaffLoans_LastUpdatedById",
                table: "StaffLoans",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_StaffLoans_PaidOutById",
                table: "StaffLoans",
                column: "PaidOutById");

            migrationBuilder.CreateIndex(
                name: "IX_StaffLoans_Status_CreatedAt",
                table: "StaffLoans",
                columns: new[] { "Status", "CreatedAt" });

            migrationBuilder.AddForeignKey(
                name: "FK_PayrollDeductions_StaffLoans_StaffLoanId",
                table: "PayrollDeductions",
                column: "StaffLoanId",
                principalTable: "StaffLoans",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_PayrollDeductions_StaffLoans_StaffLoanId",
                table: "PayrollDeductions");

            migrationBuilder.DropTable(
                name: "MedicalChecks");

            migrationBuilder.DropTable(
                name: "MedicalCheckTypeDepartment");

            migrationBuilder.DropTable(
                name: "StaffLoanRepayments");

            migrationBuilder.DropTable(
                name: "StaffLoanRules");

            migrationBuilder.DropTable(
                name: "MedicalCheckTypes");

            migrationBuilder.DropTable(
                name: "StaffLoans");

            migrationBuilder.DropIndex(
                name: "IX_PayrollDeductions_StaffLoanId",
                table: "PayrollDeductions");

            migrationBuilder.DropColumn(
                name: "StaffLoanId",
                table: "PayrollDeductions");
        }
    }
}
