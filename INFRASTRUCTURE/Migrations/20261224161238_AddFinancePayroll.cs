using System;
using INFRASTRUCTURE.FinanceLedger;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class AddFinancePayroll : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "FinancePayDepartments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uuid", nullable: true),
                    Parts = table.Column<string>(type: "jsonb", nullable: true),
                    IsClosed = table.Column<bool>(type: "boolean", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UpdatedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinancePayDepartments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinancePayDepartments_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinancePayItems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    Use = table.Column<int>(type: "integer", nullable: true),
                    Body = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    DueDay = table.Column<int>(type: "integer", nullable: true),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: true),
                    IsClosed = table.Column<bool>(type: "boolean", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UpdatedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinancePayItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinancePayItems_FinanceAccounts_AccountId",
                        column: x => x.AccountId,
                        principalTable: "FinanceAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinancePayItems_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinancePayrollGroupChanges",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    OldPeople = table.Column<int>(type: "integer", nullable: false),
                    People = table.Column<int>(type: "integer", nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinancePayrollGroupChanges", x => x.Id);
                    table.CheckConstraint("CK_FinancePayrollGroupChanges_People", "\"People\" BETWEEN 3 AND 100 AND \"People\" <> \"OldPeople\"");
                    table.ForeignKey(
                        name: "FK_FinancePayrollGroupChanges_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinancePayrollGroupChanges_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinancePayrollGroupChanges_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinancePayrolls",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    Reference = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    StaffGroup = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    PeriodStart = table.Column<DateOnly>(type: "date", nullable: false),
                    PeriodEnd = table.Column<DateOnly>(type: "date", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    PayDate = table.Column<DateOnly>(type: "date", nullable: false),
                    CurrencyId = table.Column<Guid>(type: "uuid", nullable: false),
                    People = table.Column<int>(type: "integer", nullable: false),
                    GrossPay = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    EmployerCost = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    Deductions = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    NetPay = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    Items = table.Column<string>(type: "jsonb", nullable: true),
                    Costs = table.Column<string>(type: "jsonb", nullable: true),
                    Debts = table.Column<string>(type: "jsonb", nullable: true),
                    Source = table.Column<int>(type: "integer", nullable: false),
                    RunId = table.Column<Guid>(type: "uuid", nullable: true),
                    Fingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CorrectsId = table.Column<Guid>(type: "uuid", nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    EventId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinancePayrolls", x => x.Id);
                    table.CheckConstraint("CK_FinancePayrolls_Totals", "\"NetPay\" = \"GrossPay\" - \"Deductions\" AND \"People\" >= 3 AND \"PeriodEnd\" >= \"PeriodStart\"");
                    table.ForeignKey(
                        name: "FK_FinancePayrolls_Currencies_CurrencyId",
                        column: x => x.CurrencyId,
                        principalTable: "Currencies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinancePayrolls_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinancePayrolls_FinanceEvents_EventId",
                        column: x => x.EventId,
                        principalTable: "FinanceEvents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinancePayrolls_FinancePayrolls_CorrectsId",
                        column: x => x.CorrectsId,
                        principalTable: "FinancePayrolls",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinancePayrolls_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinancePayrolls_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceStaffProvisions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    CurrencyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    People = table.Column<int>(type: "integer", nullable: false),
                    Basis = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    EventId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceStaffProvisions", x => x.Id);
                    table.CheckConstraint("CK_FinanceStaffProvisions_Amount", "\"Amount\" >= 0 AND \"People\" >= 3");
                    table.ForeignKey(
                        name: "FK_FinanceStaffProvisions_Currencies_CurrencyId",
                        column: x => x.CurrencyId,
                        principalTable: "Currencies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceStaffProvisions_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceStaffProvisions_FinanceEvents_EventId",
                        column: x => x.EventId,
                        principalTable: "FinanceEvents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceStaffProvisions_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceStaffProvisions_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FinancePayDepartments_CompanyId_DepartmentId",
                table: "FinancePayDepartments",
                columns: new[] { "CompanyId", "DepartmentId" },
                unique: true,
                filter: "\"DepartmentId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FinancePayDepartments_CompanyId_Name",
                table: "FinancePayDepartments",
                columns: new[] { "CompanyId", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinancePayItems_AccountId",
                table: "FinancePayItems",
                column: "AccountId");

            migrationBuilder.CreateIndex(
                name: "IX_FinancePayItems_CompanyId_Code",
                table: "FinancePayItems",
                columns: new[] { "CompanyId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinancePayrollGroupChanges_CompanyId_DecidedAt",
                table: "FinancePayrollGroupChanges",
                columns: new[] { "CompanyId", "DecidedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_FinancePayrollGroupChanges_CreatedById",
                table: "FinancePayrollGroupChanges",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinancePayrollGroupChanges_DecidedById",
                table: "FinancePayrollGroupChanges",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinancePayrollGroupChanges_OneWaiting",
                table: "FinancePayrollGroupChanges",
                column: "CompanyId",
                unique: true,
                filter: "\"Status\" = 0");

            migrationBuilder.CreateIndex(
                name: "IX_FinancePayrolls_CompanyId_PeriodEnd",
                table: "FinancePayrolls",
                columns: new[] { "CompanyId", "PeriodEnd" });

            migrationBuilder.CreateIndex(
                name: "IX_FinancePayrolls_CompanyId_RequestId",
                table: "FinancePayrolls",
                columns: new[] { "CompanyId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinancePayrolls_CorrectsId",
                table: "FinancePayrolls",
                column: "CorrectsId");

            migrationBuilder.CreateIndex(
                name: "IX_FinancePayrolls_CreatedById",
                table: "FinancePayrolls",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinancePayrolls_CurrencyId",
                table: "FinancePayrolls",
                column: "CurrencyId");

            migrationBuilder.CreateIndex(
                name: "IX_FinancePayrolls_DecidedById",
                table: "FinancePayrolls",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinancePayrolls_EventId",
                table: "FinancePayrolls",
                column: "EventId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinancePayrolls_OneLiveFile",
                table: "FinancePayrolls",
                columns: new[] { "CompanyId", "Fingerprint" },
                unique: true,
                filter: "\"Status\" IN (0, 1)");

            migrationBuilder.CreateIndex(
                name: "IX_FinancePayrolls_OneLiveReference",
                table: "FinancePayrolls",
                columns: new[] { "CompanyId", "Reference" },
                unique: true,
                filter: "\"Status\" IN (0, 1)");

            migrationBuilder.CreateIndex(
                name: "IX_FinancePayrolls_OneLiveRegular",
                table: "FinancePayrolls",
                columns: new[] { "CompanyId", "StaffGroup", "PeriodStart", "PeriodEnd" },
                unique: true,
                filter: "\"Status\" IN (0, 1) AND \"Kind\" = 0");

            migrationBuilder.CreateIndex(
                name: "IX_FinancePayrolls_OneLiveRun",
                table: "FinancePayrolls",
                column: "RunId",
                unique: true,
                filter: "\"Status\" IN (0, 1) AND \"RunId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceStaffProvisions_CompanyId_Kind_Date",
                table: "FinanceStaffProvisions",
                columns: new[] { "CompanyId", "Kind", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceStaffProvisions_CompanyId_RequestId",
                table: "FinanceStaffProvisions",
                columns: new[] { "CompanyId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceStaffProvisions_CreatedById",
                table: "FinanceStaffProvisions",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceStaffProvisions_CurrencyId",
                table: "FinanceStaffProvisions",
                column: "CurrencyId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceStaffProvisions_DecidedById",
                table: "FinanceStaffProvisions",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceStaffProvisions_EventId",
                table: "FinanceStaffProvisions",
                column: "EventId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceStaffProvisions_OneWaiting",
                table: "FinanceStaffProvisions",
                columns: new[] { "CompanyId", "Kind" },
                unique: true,
                filter: "\"Status\" = 0");

            migrationBuilder.Sql(FinancePayrollSchema.Up);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FinancePayDepartments");

            migrationBuilder.DropTable(
                name: "FinancePayItems");

            migrationBuilder.DropTable(
                name: "FinancePayrollGroupChanges");

            migrationBuilder.DropTable(
                name: "FinancePayrolls");

            migrationBuilder.DropTable(
                name: "FinanceStaffProvisions");

            migrationBuilder.Sql(FinancePayrollSchema.Down);
        }
    }
}
