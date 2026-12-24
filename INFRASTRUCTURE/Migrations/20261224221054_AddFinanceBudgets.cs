using System;
using INFRASTRUCTURE.FinanceLedger;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class AddFinanceBudgets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "CostCentreId",
                table: "FinanceExpenseLines",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CostCentreId",
                table: "FinanceEntryLines",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "NeedsCostCentre",
                table: "FinanceAccounts",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "FinanceBudgetRules",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: true),
                    FromDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Action = table.Column<int>(type: "integer", nullable: false),
                    Basis = table.Column<int>(type: "integer", nullable: false),
                    TolerancePercent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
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
                    table.PrimaryKey("PK_FinanceBudgetRules", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceBudgetRules_FinanceAccounts_AccountId",
                        column: x => x.AccountId,
                        principalTable: "FinanceAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceBudgetRules_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceBudgetRules_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceBudgetRules_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceBudgets",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    Year = table.Column<int>(type: "integer", nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    BasedOnId = table.Column<Guid>(type: "uuid", nullable: true),
                    ActualMonths = table.Column<int>(type: "integer", nullable: false),
                    Moves = table.Column<string>(type: "jsonb", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    SubmittedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    SubmittedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceBudgets", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceBudgets_FinanceBudgets_BasedOnId",
                        column: x => x.BasedOnId,
                        principalTable: "FinanceBudgets",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_FinanceBudgets_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceBudgets_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceBudgets_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceBudgets_users_SubmittedById",
                        column: x => x.SubmittedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceCostCentres",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uuid", nullable: true),
                    ManagerId = table.Column<Guid>(type: "uuid", nullable: true),
                    ClosedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ClosedById = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceCostCentres", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceCostCentres_Departments_DepartmentId",
                        column: x => x.DepartmentId,
                        principalTable: "Departments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceCostCentres_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceCostCentres_users_ManagerId",
                        column: x => x.ManagerId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceBudgetLines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BudgetId = table.Column<Guid>(type: "uuid", nullable: false),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    CostCentreId = table.Column<Guid>(type: "uuid", nullable: true),
                    Months = table.Column<string>(type: "jsonb", nullable: false),
                    ChangedById = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceBudgetLines", x => x.Id);
                    table.CheckConstraint("CK_FinanceBudgetLines_Months", "jsonb_array_length(\"Months\") = 12");
                    table.ForeignKey(
                        name: "FK_FinanceBudgetLines_FinanceAccounts_AccountId",
                        column: x => x.AccountId,
                        principalTable: "FinanceAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceBudgetLines_FinanceBudgets_BudgetId",
                        column: x => x.BudgetId,
                        principalTable: "FinanceBudgets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceBudgetLines_FinanceCostCentres_CostCentreId",
                        column: x => x.CostCentreId,
                        principalTable: "FinanceCostCentres",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceCommitments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    SourceKey = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    StepKey = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Order = table.Column<int>(type: "integer", nullable: false),
                    Stage = table.Column<int>(type: "integer", nullable: false),
                    IsRelease = table.Column<bool>(type: "boolean", nullable: false),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: true),
                    CostCentreId = table.Column<Guid>(type: "uuid", nullable: true),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    CurrencyId = table.Column<Guid>(type: "uuid", nullable: true),
                    CurrencyAmount = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    Reference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Outcome = table.Column<int>(type: "integer", nullable: false),
                    Message = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ApprovedOverById = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceCommitments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceCommitments_Currencies_CurrencyId",
                        column: x => x.CurrencyId,
                        principalTable: "Currencies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceCommitments_FinanceAccounts_AccountId",
                        column: x => x.AccountId,
                        principalTable: "FinanceAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceCommitments_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceCommitments_FinanceCostCentres_CostCentreId",
                        column: x => x.CostCentreId,
                        principalTable: "FinanceCostCentres",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceCommitments_users_ApprovedOverById",
                        column: x => x.ApprovedOverById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceCommitments_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceExpenseLines_CostCentreId",
                table: "FinanceExpenseLines",
                column: "CostCentreId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceEntryLines_CostCentreId",
                table: "FinanceEntryLines",
                column: "CostCentreId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceBudgetLines_AccountId",
                table: "FinanceBudgetLines",
                column: "AccountId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceBudgetLines_BudgetId_AccountId_CostCentreId",
                table: "FinanceBudgetLines",
                columns: new[] { "BudgetId", "AccountId", "CostCentreId" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceBudgetLines_CostCentreId",
                table: "FinanceBudgetLines",
                column: "CostCentreId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceBudgetRules_AccountId",
                table: "FinanceBudgetRules",
                column: "AccountId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceBudgetRules_CompanyId_AccountId_FromDate",
                table: "FinanceBudgetRules",
                columns: new[] { "CompanyId", "AccountId", "FromDate" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceBudgetRules_CreatedById",
                table: "FinanceBudgetRules",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceBudgetRules_DecidedById",
                table: "FinanceBudgetRules",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceBudgets_CompanyId_RequestId",
                table: "FinanceBudgets",
                columns: new[] { "CompanyId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceBudgets_CompanyId_Year_Number",
                table: "FinanceBudgets",
                columns: new[] { "CompanyId", "Year", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceBudgets_CreatedById",
                table: "FinanceBudgets",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceBudgets_DecidedById",
                table: "FinanceBudgets",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceBudgets_OneNext",
                table: "FinanceBudgets",
                column: "BasedOnId",
                unique: true,
                filter: "\"Kind\" <> 3 AND \"Status\" = 2");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceBudgets_OneOriginal",
                table: "FinanceBudgets",
                columns: new[] { "CompanyId", "Year" },
                unique: true,
                filter: "\"Kind\" = 0 AND \"Status\" = 2");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceBudgets_SubmittedById",
                table: "FinanceBudgets",
                column: "SubmittedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceCommitments_AccountId",
                table: "FinanceCommitments",
                column: "AccountId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceCommitments_ApprovedOverById",
                table: "FinanceCommitments",
                column: "ApprovedOverById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceCommitments_CompanyId_Date",
                table: "FinanceCommitments",
                columns: new[] { "CompanyId", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceCommitments_CompanyId_SourceKey",
                table: "FinanceCommitments",
                columns: new[] { "CompanyId", "SourceKey" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceCommitments_CompanyId_StepKey_Order",
                table: "FinanceCommitments",
                columns: new[] { "CompanyId", "StepKey", "Order" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceCommitments_CostCentreId",
                table: "FinanceCommitments",
                column: "CostCentreId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceCommitments_CreatedById",
                table: "FinanceCommitments",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceCommitments_CurrencyId",
                table: "FinanceCommitments",
                column: "CurrencyId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceCostCentres_CompanyId_Code",
                table: "FinanceCostCentres",
                columns: new[] { "CompanyId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceCostCentres_CompanyId_DepartmentId",
                table: "FinanceCostCentres",
                columns: new[] { "CompanyId", "DepartmentId" },
                unique: true,
                filter: "\"DepartmentId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceCostCentres_DepartmentId",
                table: "FinanceCostCentres",
                column: "DepartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceCostCentres_ManagerId",
                table: "FinanceCostCentres",
                column: "ManagerId");

            migrationBuilder.AddForeignKey(
                name: "FK_FinanceEntryLines_FinanceCostCentres_CostCentreId",
                table: "FinanceEntryLines",
                column: "CostCentreId",
                principalTable: "FinanceCostCentres",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_FinanceExpenseLines_FinanceCostCentres_CostCentreId",
                table: "FinanceExpenseLines",
                column: "CostCentreId",
                principalTable: "FinanceCostCentres",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql(FinanceCostCentreSchema.Up);
            migrationBuilder.Sql(FinanceBudgetSchema.Up);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(FinanceCostCentreSchema.Down);

            migrationBuilder.DropForeignKey(
                name: "FK_FinanceEntryLines_FinanceCostCentres_CostCentreId",
                table: "FinanceEntryLines");

            migrationBuilder.DropForeignKey(
                name: "FK_FinanceExpenseLines_FinanceCostCentres_CostCentreId",
                table: "FinanceExpenseLines");

            migrationBuilder.DropTable(
                name: "FinanceBudgetLines");

            migrationBuilder.DropTable(
                name: "FinanceBudgetRules");

            migrationBuilder.DropTable(
                name: "FinanceCommitments");

            migrationBuilder.DropTable(
                name: "FinanceBudgets");

            migrationBuilder.DropTable(
                name: "FinanceCostCentres");

            migrationBuilder.DropIndex(
                name: "IX_FinanceExpenseLines_CostCentreId",
                table: "FinanceExpenseLines");

            migrationBuilder.DropIndex(
                name: "IX_FinanceEntryLines_CostCentreId",
                table: "FinanceEntryLines");

            migrationBuilder.DropColumn(
                name: "CostCentreId",
                table: "FinanceExpenseLines");

            migrationBuilder.DropColumn(
                name: "CostCentreId",
                table: "FinanceEntryLines");

            migrationBuilder.DropColumn(
                name: "NeedsCostCentre",
                table: "FinanceAccounts");

            migrationBuilder.Sql(FinanceBudgetSchema.Down);
        }
    }
}
