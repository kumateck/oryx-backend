using System;
using INFRASTRUCTURE.FinanceLedger;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class AddFinanceFundingRebatesBudgetsAndGroups : Migration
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

            migrationBuilder.AddColumn<int>(
                name: "Funding",
                table: "FinanceAccounts",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Internal",
                table: "FinanceAccounts",
                type: "integer",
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
                name: "FinanceFacilities",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Reference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    BankId = table.Column<Guid>(type: "uuid", nullable: false),
                    CurrencyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Security = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    WarnAtPercent = table.Column<int>(type: "integer", nullable: false),
                    ClosedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    ClosedById = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceFacilities", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceFacilities_Currencies_CurrencyId",
                        column: x => x.CurrencyId,
                        principalTable: "Currencies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceFacilities_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceFacilities_FinanceParties_BankId",
                        column: x => x.BankId,
                        principalTable: "FinanceParties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceFacilities_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceFundingSettings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    DueSoonDays = table.Column<int>(type: "integer", nullable: false),
                    InterestCheckPercent = table.Column<decimal>(type: "numeric(9,4)", precision: 9, scale: 4, nullable: false),
                    RateCheckPercent = table.Column<decimal>(type: "numeric(9,4)", precision: 9, scale: 4, nullable: false),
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
                    table.PrimaryKey("PK_FinanceFundingSettings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceFundingSettings_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceFundingSettings_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceFundingSettings_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceGroups",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CurrencyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Decimals = table.Column<int>(type: "integer", nullable: false),
                    ParentCompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    LastDealingNumber = table.Column<int>(type: "integer", nullable: false),
                    LastEntryNumber = table.Column<int>(type: "integer", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceGroups", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceGroups_Currencies_CurrencyId",
                        column: x => x.CurrencyId,
                        principalTable: "Currencies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceGroups_FinanceCompanies_ParentCompanyId",
                        column: x => x.ParentCompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceGroups_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceRebateAgreements",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    PartyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Reference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    StartDate = table.Column<DateOnly>(type: "date", nullable: false),
                    EndDate = table.Column<DateOnly>(type: "date", nullable: false),
                    CurrencyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Items = table.Column<string>(type: "jsonb", nullable: false),
                    Unit = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    Measure = table.Column<int>(type: "integer", nullable: false),
                    Reward = table.Column<int>(type: "integer", nullable: false),
                    Scope = table.Column<int>(type: "integer", nullable: false),
                    GrowthBase = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: true),
                    Steps = table.Column<string>(type: "jsonb", nullable: false),
                    ClaimDays = table.Column<int>(type: "integer", nullable: false),
                    CreditDays = table.Column<int>(type: "integer", nullable: false),
                    Notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    EndedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    EndReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    EndedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    EndedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceRebateAgreements", x => x.Id);
                    table.CheckConstraint("CK_FinanceRebateAgreements_Terms", "\"EndDate\" >= \"StartDate\" AND (\"GrowthBase\" IS NULL OR \"GrowthBase\" > 0) AND \"ClaimDays\" >= 0 AND \"CreditDays\" >= 0");
                    table.ForeignKey(
                        name: "FK_FinanceRebateAgreements_Currencies_CurrencyId",
                        column: x => x.CurrencyId,
                        principalTable: "Currencies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceRebateAgreements_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceRebateAgreements_FinanceParties_PartyId",
                        column: x => x.PartyId,
                        principalTable: "FinanceParties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceRebateAgreements_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceRebateAgreements_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceRebateAgreements_users_EndedById",
                        column: x => x.EndedById,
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

            migrationBuilder.CreateTable(
                name: "FinanceFacilityLimits",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    FacilityId = table.Column<Guid>(type: "uuid", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    FromDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Limit = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    ExpiresOn = table.Column<DateOnly>(type: "date", nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceFacilityLimits", x => x.Id);
                    table.CheckConstraint("CK_FinanceFacilityLimits_Limit", "\"Limit\" > 0 AND \"ExpiresOn\" > \"FromDate\"");
                    table.ForeignKey(
                        name: "FK_FinanceFacilityLimits_FinanceFacilities_FacilityId",
                        column: x => x.FacilityId,
                        principalTable: "FinanceFacilities",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceFacilityLimits_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceFacilityLimits_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceFundings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    Number = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    BankReference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Purpose = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    FacilityId = table.Column<Guid>(type: "uuid", nullable: true),
                    BankId = table.Column<Guid>(type: "uuid", nullable: false),
                    BeneficiaryId = table.Column<Guid>(type: "uuid", nullable: true),
                    CurrencyId = table.Column<Guid>(type: "uuid", nullable: false),
                    StartDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Security = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    RelatedParty = table.Column<bool>(type: "boolean", nullable: false),
                    Variable = table.Column<bool>(type: "boolean", nullable: false),
                    Revolving = table.Column<bool>(type: "boolean", nullable: false),
                    DayBasis = table.Column<int>(type: "integer", nullable: false),
                    Plan = table.Column<int>(type: "integer", nullable: false),
                    RepayEveryMonths = table.Column<int>(type: "integer", nullable: false),
                    InterestEveryMonths = table.Column<int>(type: "integer", nullable: false),
                    FirstRepaymentOn = table.Column<DateOnly>(type: "date", nullable: true),
                    PaysId = table.Column<Guid>(type: "uuid", nullable: true),
                    DeferredDays = table.Column<int>(type: "integer", nullable: false),
                    MarginPercent = table.Column<decimal>(type: "numeric(9,4)", precision: 9, scale: 4, nullable: false),
                    ReplyDays = table.Column<int>(type: "integer", nullable: false),
                    Papers = table.Column<string>(type: "jsonb", nullable: true),
                    Guarantee = table.Column<int>(type: "integer", nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    AppliedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    IssuedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    ClosedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    ClosingEvidence = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceFundings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceFundings_Currencies_CurrencyId",
                        column: x => x.CurrencyId,
                        principalTable: "Currencies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceFundings_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceFundings_FinanceFacilities_FacilityId",
                        column: x => x.FacilityId,
                        principalTable: "FinanceFacilities",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceFundings_FinanceFundings_PaysId",
                        column: x => x.PaysId,
                        principalTable: "FinanceFundings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceFundings_FinanceParties_BankId",
                        column: x => x.BankId,
                        principalTable: "FinanceParties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceFundings_FinanceParties_BeneficiaryId",
                        column: x => x.BeneficiaryId,
                        principalTable: "FinanceParties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceFundings_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceFundings_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceDealings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    GroupId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    ClaimCompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    DebtCompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    PreparedByCompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    DueDate = table.Column<DateOnly>(type: "date", nullable: true),
                    Document = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Description = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    CurrencyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    PriceBasis = table.Column<int>(type: "integer", nullable: false),
                    Agreement = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    Lots = table.Column<string>(type: "jsonb", nullable: true),
                    CostAccountId = table.Column<Guid>(type: "uuid", nullable: true),
                    ClaimLedger = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    DebtLedger = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    ClaimRateId = table.Column<Guid>(type: "uuid", nullable: true),
                    DebtRateId = table.Column<Guid>(type: "uuid", nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    ApprovedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ApprovedById = table.Column<Guid>(type: "uuid", nullable: true),
                    AcceptedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    AcceptedById = table.Column<Guid>(type: "uuid", nullable: true),
                    Remark = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Answer = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CancelCompanyId = table.Column<Guid>(type: "uuid", nullable: true),
                    CancelDate = table.Column<DateOnly>(type: "date", nullable: true),
                    CancelReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CancelAskedById = table.Column<Guid>(type: "uuid", nullable: true),
                    CancelAcceptedById = table.Column<Guid>(type: "uuid", nullable: true),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceDealings", x => x.Id);
                    table.CheckConstraint("CK_FinanceDealings_TwoCompanies", "\"ClaimCompanyId\" <> \"DebtCompanyId\" AND \"PreparedByCompanyId\" IN (\"ClaimCompanyId\", \"DebtCompanyId\") AND \"Amount\" > 0");
                    table.ForeignKey(
                        name: "FK_FinanceDealings_Currencies_CurrencyId",
                        column: x => x.CurrencyId,
                        principalTable: "Currencies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceDealings_FinanceAccounts_CostAccountId",
                        column: x => x.CostAccountId,
                        principalTable: "FinanceAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceDealings_FinanceCompanies_ClaimCompanyId",
                        column: x => x.ClaimCompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceDealings_FinanceCompanies_DebtCompanyId",
                        column: x => x.DebtCompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceDealings_FinanceGroups_GroupId",
                        column: x => x.GroupId,
                        principalTable: "FinanceGroups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceDealings_users_AcceptedById",
                        column: x => x.AcceptedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceDealings_users_ApprovedById",
                        column: x => x.ApprovedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceDealings_users_CancelAcceptedById",
                        column: x => x.CancelAcceptedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceDealings_users_CancelAskedById",
                        column: x => x.CancelAskedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceDealings_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceGroupAccounts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    GroupId = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Type = table.Column<int>(type: "integer", nullable: false),
                    Place = table.Column<int>(type: "integer", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UpdatedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceGroupAccounts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceGroupAccounts_FinanceGroups_GroupId",
                        column: x => x.GroupId,
                        principalTable: "FinanceGroups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceGroupCompanies",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    GroupId = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceGroupCompanies", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceGroupCompanies_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceGroupCompanies_FinanceGroups_GroupId",
                        column: x => x.GroupId,
                        principalTable: "FinanceGroups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceGroupEntries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    GroupId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: true),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: true),
                    Lines = table.Column<string>(type: "jsonb", nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceGroupEntries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceGroupEntries_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceGroupEntries_FinanceGroups_GroupId",
                        column: x => x.GroupId,
                        principalTable: "FinanceGroups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceGroupEntries_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceGroupEntries_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceGroupInflations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    GroupId = table.Column<Guid>(type: "uuid", nullable: false),
                    CurrencyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Year = table.Column<int>(type: "integer", nullable: false),
                    VeryHigh = table.Column<bool>(type: "boolean", nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceGroupInflations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceGroupInflations_Currencies_CurrencyId",
                        column: x => x.CurrencyId,
                        principalTable: "Currencies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceGroupInflations_FinanceGroups_GroupId",
                        column: x => x.GroupId,
                        principalTable: "FinanceGroups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceGroupInflations_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceGroupMembers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    GroupId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceGroupMembers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceGroupMembers_FinanceGroups_GroupId",
                        column: x => x.GroupId,
                        principalTable: "FinanceGroups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceGroupMembers_users_UserId",
                        column: x => x.UserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceGroupRates",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    GroupId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    BaseCurrencyId = table.Column<Guid>(type: "uuid", nullable: false),
                    QuoteCurrencyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Rate = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    Source = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceGroupRates", x => x.Id);
                    table.CheckConstraint("CK_FinanceGroupRates_Rate", "\"Rate\" > 0 AND \"BaseCurrencyId\" <> \"QuoteCurrencyId\"");
                    table.ForeignKey(
                        name: "FK_FinanceGroupRates_Currencies_BaseCurrencyId",
                        column: x => x.BaseCurrencyId,
                        principalTable: "Currencies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceGroupRates_Currencies_QuoteCurrencyId",
                        column: x => x.QuoteCurrencyId,
                        principalTable: "Currencies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceGroupRates_FinanceGroups_GroupId",
                        column: x => x.GroupId,
                        principalTable: "FinanceGroups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceGroupRates_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceGroupRates_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceGroupReports",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    GroupId = table.Column<Guid>(type: "uuid", nullable: false),
                    From = table.Column<DateOnly>(type: "date", nullable: false),
                    To = table.Column<DateOnly>(type: "date", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    Content = table.Column<string>(type: "jsonb", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceGroupReports", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceGroupReports_FinanceGroups_GroupId",
                        column: x => x.GroupId,
                        principalTable: "FinanceGroups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceGroupReports_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceGroupReports_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceOwnershipChanges",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    GroupId = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Share = table.Column<decimal>(type: "numeric(9,6)", precision: 9, scale: 6, nullable: false),
                    Price = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    Cost = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    PostInBooks = table.Column<bool>(type: "boolean", nullable: false),
                    EntryId = table.Column<Guid>(type: "uuid", nullable: true),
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
                    table.PrimaryKey("PK_FinanceOwnershipChanges", x => x.Id);
                    table.CheckConstraint("CK_FinanceOwnershipChanges_Share", "\"Share\" >= 0 AND \"Share\" <= 100 AND \"Price\" >= 0");
                    table.ForeignKey(
                        name: "FK_FinanceOwnershipChanges_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceOwnershipChanges_FinanceEntries_EntryId",
                        column: x => x.EntryId,
                        principalTable: "FinanceEntries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceOwnershipChanges_FinanceGroups_GroupId",
                        column: x => x.GroupId,
                        principalTable: "FinanceGroups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceOwnershipChanges_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceOwnershipChanges_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceRebateClaims",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    AgreementId = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    DueDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceRebateClaims", x => x.Id);
                    table.CheckConstraint("CK_FinanceRebateClaims_Amount", "\"Amount\" > 0");
                    table.ForeignKey(
                        name: "FK_FinanceRebateClaims_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceRebateClaims_FinanceRebateAgreements_AgreementId",
                        column: x => x.AgreementId,
                        principalTable: "FinanceRebateAgreements",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceRebateClaims_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceCovenants",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    FacilityId = table.Column<Guid>(type: "uuid", nullable: true),
                    FundingId = table.Column<Guid>(type: "uuid", nullable: true),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Measure = table.Column<int>(type: "integer", nullable: false),
                    AtLeast = table.Column<bool>(type: "boolean", nullable: false),
                    Limit = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    WarnWithinPercent = table.Column<int>(type: "integer", nullable: false),
                    FirstTestOn = table.Column<DateOnly>(type: "date", nullable: false),
                    EveryMonths = table.Column<int>(type: "integer", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    EndedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    EndedById = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceCovenants", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceCovenants_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceCovenants_FinanceFacilities_FacilityId",
                        column: x => x.FacilityId,
                        principalTable: "FinanceFacilities",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceCovenants_FinanceFundings_FundingId",
                        column: x => x.FundingId,
                        principalTable: "FinanceFundings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceCovenants_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceCovenants_users_OwnerId",
                        column: x => x.OwnerId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceFundingDocuments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    FundingId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    Reference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    ReceivedOn = table.Column<DateOnly>(type: "date", nullable: false),
                    ReplyBy = table.Column<DateOnly>(type: "date", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    Differences = table.Column<string>(type: "jsonb", nullable: true),
                    ShipmentId = table.Column<Guid>(type: "uuid", nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    AnsweredOn = table.Column<DateOnly>(type: "date", nullable: true),
                    DueOn = table.Column<DateOnly>(type: "date", nullable: true),
                    AnswerReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    AnsweredAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    AnsweredById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceFundingDocuments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceFundingDocuments_FinanceFundings_FundingId",
                        column: x => x.FundingId,
                        principalTable: "FinanceFundings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceFundingDocuments_users_AnsweredById",
                        column: x => x.AnsweredById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceFundingDocuments_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceFundingMoves",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    EntryId = table.Column<Guid>(type: "uuid", nullable: false),
                    FundingId = table.Column<Guid>(type: "uuid", nullable: false),
                    Role = table.Column<int>(type: "integer", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    Ledger = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceFundingMoves", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceFundingMoves_FinanceEntries_EntryId",
                        column: x => x.EntryId,
                        principalTable: "FinanceEntries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceFundingMoves_FinanceFundings_FundingId",
                        column: x => x.FundingId,
                        principalTable: "FinanceFundings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceFundingOrders",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    FundingId = table.Column<Guid>(type: "uuid", nullable: false),
                    PurchaseOrderId = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Total = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    CurrencyId = table.Column<Guid>(type: "uuid", nullable: true),
                    Quantity = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    DeliverBy = table.Column<DateOnly>(type: "date", nullable: true),
                    TakenAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceFundingOrders", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceFundingOrders_FinanceFundings_FundingId",
                        column: x => x.FundingId,
                        principalTable: "FinanceFundings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceFundingTerms",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    FundingId = table.Column<Guid>(type: "uuid", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    FromDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    EndDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Rate = table.Column<decimal>(type: "numeric(12,6)", precision: 12, scale: 6, nullable: false),
                    ReferenceRate = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Instalments = table.Column<string>(type: "jsonb", nullable: true),
                    OnDemand = table.Column<bool>(type: "boolean", nullable: false),
                    TolerancePercent = table.Column<decimal>(type: "numeric(9,4)", precision: 9, scale: 4, nullable: false),
                    LatestShipmentOn = table.Column<DateOnly>(type: "date", nullable: true),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    ConfirmedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    ConfirmationReference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceFundingTerms", x => x.Id);
                    table.CheckConstraint("CK_FinanceFundingTerms_Terms", "\"Amount\" > 0 AND \"Rate\" >= 0 AND \"TolerancePercent\" >= 0");
                    table.ForeignKey(
                        name: "FK_FinanceFundingTerms_FinanceFundings_FundingId",
                        column: x => x.FundingId,
                        principalTable: "FinanceFundings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceFundingTerms_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceFundingTerms_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceDealingParts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DealingId = table.Column<Guid>(type: "uuid", nullable: false),
                    SettlesId = table.Column<Guid>(type: "uuid", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    ClaimLedger = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    DebtLedger = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceDealingParts", x => x.Id);
                    table.CheckConstraint("CK_FinanceDealingParts_Amount", "\"Amount\" > 0 AND \"DealingId\" <> \"SettlesId\"");
                    table.ForeignKey(
                        name: "FK_FinanceDealingParts_FinanceDealings_DealingId",
                        column: x => x.DealingId,
                        principalTable: "FinanceDealings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceDealingParts_FinanceDealings_SettlesId",
                        column: x => x.SettlesId,
                        principalTable: "FinanceDealings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceDealingPostings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DealingId = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    EntryId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceDealingPostings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceDealingPostings_FinanceDealings_DealingId",
                        column: x => x.DealingId,
                        principalTable: "FinanceDealings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceDealingPostings_FinanceEntries_EntryId",
                        column: x => x.EntryId,
                        principalTable: "FinanceEntries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceGroupAccountMatches",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    GroupId = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    GroupAccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedById = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceGroupAccountMatches", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceGroupAccountMatches_FinanceAccounts_AccountId",
                        column: x => x.AccountId,
                        principalTable: "FinanceAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceGroupAccountMatches_FinanceGroupAccounts_GroupAccoun~",
                        column: x => x.GroupAccountId,
                        principalTable: "FinanceGroupAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceGroupAccountMatches_FinanceGroups_GroupId",
                        column: x => x.GroupId,
                        principalTable: "FinanceGroups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceRebateChanges",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    AgreementId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    ClaimId = table.Column<Guid>(type: "uuid", nullable: true),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Counted = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    ExpectedTotal = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: true),
                    Total = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Shares = table.Column<string>(type: "jsonb", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceRebateChanges", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceRebateChanges_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceRebateChanges_FinanceRebateAgreements_AgreementId",
                        column: x => x.AgreementId,
                        principalTable: "FinanceRebateAgreements",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceRebateChanges_FinanceRebateClaims_ClaimId",
                        column: x => x.ClaimId,
                        principalTable: "FinanceRebateClaims",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceRebateChanges_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceRebateChanges_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceRebateCredits",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    ClaimId = table.Column<Guid>(type: "uuid", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Document = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceRebateCredits", x => x.Id);
                    table.CheckConstraint("CK_FinanceRebateCredits_Amount", "\"Amount\" > 0");
                    table.ForeignKey(
                        name: "FK_FinanceRebateCredits_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceRebateCredits_FinanceRebateClaims_ClaimId",
                        column: x => x.ClaimId,
                        principalTable: "FinanceRebateClaims",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceRebateCredits_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceCovenantTests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CovenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    TestedOn = table.Column<DateOnly>(type: "date", nullable: false),
                    Value = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: true),
                    Limit = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    Met = table.Column<bool>(type: "boolean", nullable: false),
                    Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceCovenantTests", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceCovenantTests_FinanceCovenants_CovenantId",
                        column: x => x.CovenantId,
                        principalTable: "FinanceCovenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceCovenantTests_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceFundingPayments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    FundingId = table.Column<Guid>(type: "uuid", nullable: true),
                    FacilityId = table.Column<Guid>(type: "uuid", nullable: true),
                    DocumentsId = table.Column<Guid>(type: "uuid", nullable: true),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    Reference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Form = table.Column<string>(type: "jsonb", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceFundingPayments", x => x.Id);
                    table.CheckConstraint("CK_FinanceFundingPayments_Owner", "(\"FundingId\" IS NULL) <> (\"FacilityId\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_FinanceFundingPayments_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceFundingPayments_FinanceFacilities_FacilityId",
                        column: x => x.FacilityId,
                        principalTable: "FinanceFacilities",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceFundingPayments_FinanceFundingDocuments_DocumentsId",
                        column: x => x.DocumentsId,
                        principalTable: "FinanceFundingDocuments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceFundingPayments_FinanceFundings_FundingId",
                        column: x => x.FundingId,
                        principalTable: "FinanceFundings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceFundingPayments_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceFundingPayments_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceFundingSteps",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    Order = table.Column<int>(type: "integer", nullable: false),
                    FundingId = table.Column<Guid>(type: "uuid", nullable: true),
                    FacilityId = table.Column<Guid>(type: "uuid", nullable: true),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    InterestFrom = table.Column<DateOnly>(type: "date", nullable: true),
                    InterestTo = table.Column<DateOnly>(type: "date", nullable: true),
                    Principal = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    Early = table.Column<bool>(type: "boolean", nullable: false),
                    Reference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    DocumentsId = table.Column<Guid>(type: "uuid", nullable: true),
                    EntryId = table.Column<Guid>(type: "uuid", nullable: false),
                    UndoesStepId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceFundingSteps", x => x.Id);
                    table.CheckConstraint("CK_FinanceFundingSteps_Owner", "(\"FundingId\" IS NULL) <> (\"FacilityId\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_FinanceFundingSteps_FinanceEntries_EntryId",
                        column: x => x.EntryId,
                        principalTable: "FinanceEntries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceFundingSteps_FinanceFacilities_FacilityId",
                        column: x => x.FacilityId,
                        principalTable: "FinanceFacilities",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceFundingSteps_FinanceFundingDocuments_DocumentsId",
                        column: x => x.DocumentsId,
                        principalTable: "FinanceFundingDocuments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceFundingSteps_FinanceFundingSteps_UndoesStepId",
                        column: x => x.UndoesStepId,
                        principalTable: "FinanceFundingSteps",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceFundingSteps_FinanceFundings_FundingId",
                        column: x => x.FundingId,
                        principalTable: "FinanceFundings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceFundingSteps_users_CreatedById",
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

            migrationBuilder.CreateIndex(
                name: "IX_FinanceCovenants_CompanyId_RequestId",
                table: "FinanceCovenants",
                columns: new[] { "CompanyId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceCovenants_CreatedById",
                table: "FinanceCovenants",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceCovenants_FacilityId",
                table: "FinanceCovenants",
                column: "FacilityId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceCovenants_FundingId",
                table: "FinanceCovenants",
                column: "FundingId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceCovenants_OwnerId",
                table: "FinanceCovenants",
                column: "OwnerId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceCovenantTests_CovenantId_TestedOn",
                table: "FinanceCovenantTests",
                columns: new[] { "CovenantId", "TestedOn" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceCovenantTests_CreatedById",
                table: "FinanceCovenantTests",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceDealingParts_DealingId_SettlesId",
                table: "FinanceDealingParts",
                columns: new[] { "DealingId", "SettlesId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceDealingParts_SettlesId",
                table: "FinanceDealingParts",
                column: "SettlesId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceDealingPostings_DealingId_CompanyId",
                table: "FinanceDealingPostings",
                columns: new[] { "DealingId", "CompanyId" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceDealingPostings_EntryId",
                table: "FinanceDealingPostings",
                column: "EntryId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceDealings_AcceptedById",
                table: "FinanceDealings",
                column: "AcceptedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceDealings_ApprovedById",
                table: "FinanceDealings",
                column: "ApprovedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceDealings_CancelAcceptedById",
                table: "FinanceDealings",
                column: "CancelAcceptedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceDealings_CancelAskedById",
                table: "FinanceDealings",
                column: "CancelAskedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceDealings_ClaimCompanyId_Date",
                table: "FinanceDealings",
                columns: new[] { "ClaimCompanyId", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceDealings_CostAccountId",
                table: "FinanceDealings",
                column: "CostAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceDealings_CreatedById",
                table: "FinanceDealings",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceDealings_CurrencyId",
                table: "FinanceDealings",
                column: "CurrencyId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceDealings_DebtCompanyId_Date",
                table: "FinanceDealings",
                columns: new[] { "DebtCompanyId", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceDealings_GroupId_Number",
                table: "FinanceDealings",
                columns: new[] { "GroupId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceDealings_GroupId_RequestId",
                table: "FinanceDealings",
                columns: new[] { "GroupId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceFacilities_BankId",
                table: "FinanceFacilities",
                column: "BankId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceFacilities_CompanyId_Name",
                table: "FinanceFacilities",
                columns: new[] { "CompanyId", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceFacilities_CompanyId_RequestId",
                table: "FinanceFacilities",
                columns: new[] { "CompanyId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceFacilities_CreatedById",
                table: "FinanceFacilities",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceFacilities_CurrencyId",
                table: "FinanceFacilities",
                column: "CurrencyId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceFacilityLimits_CreatedById",
                table: "FinanceFacilityLimits",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceFacilityLimits_DecidedById",
                table: "FinanceFacilityLimits",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceFacilityLimits_FacilityId_Version",
                table: "FinanceFacilityLimits",
                columns: new[] { "FacilityId", "Version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceFundingDocuments_AnsweredById",
                table: "FinanceFundingDocuments",
                column: "AnsweredById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceFundingDocuments_CreatedById",
                table: "FinanceFundingDocuments",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceFundingDocuments_FundingId_RequestId",
                table: "FinanceFundingDocuments",
                columns: new[] { "FundingId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceFundingMoves_CompanyId_Role",
                table: "FinanceFundingMoves",
                columns: new[] { "CompanyId", "Role" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceFundingMoves_EntryId_Role",
                table: "FinanceFundingMoves",
                columns: new[] { "EntryId", "Role" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceFundingMoves_FundingId_Role",
                table: "FinanceFundingMoves",
                columns: new[] { "FundingId", "Role" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceFundingOrders_FundingId_PurchaseOrderId",
                table: "FinanceFundingOrders",
                columns: new[] { "FundingId", "PurchaseOrderId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceFundingPayments_CompanyId_RequestId",
                table: "FinanceFundingPayments",
                columns: new[] { "CompanyId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceFundingPayments_CompanyId_Status",
                table: "FinanceFundingPayments",
                columns: new[] { "CompanyId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceFundingPayments_CreatedById",
                table: "FinanceFundingPayments",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceFundingPayments_DecidedById",
                table: "FinanceFundingPayments",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceFundingPayments_DocumentsId",
                table: "FinanceFundingPayments",
                column: "DocumentsId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceFundingPayments_FacilityId",
                table: "FinanceFundingPayments",
                column: "FacilityId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceFundingPayments_FundingId",
                table: "FinanceFundingPayments",
                column: "FundingId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceFundings_BankId",
                table: "FinanceFundings",
                column: "BankId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceFundings_BeneficiaryId",
                table: "FinanceFundings",
                column: "BeneficiaryId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceFundings_CompanyId_Kind_Status",
                table: "FinanceFundings",
                columns: new[] { "CompanyId", "Kind", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceFundings_CompanyId_RequestId",
                table: "FinanceFundings",
                columns: new[] { "CompanyId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceFundings_CreatedById",
                table: "FinanceFundings",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceFundings_CurrencyId",
                table: "FinanceFundings",
                column: "CurrencyId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceFundings_DecidedById",
                table: "FinanceFundings",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceFundings_FacilityId",
                table: "FinanceFundings",
                column: "FacilityId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceFundings_OneLiveNumber",
                table: "FinanceFundings",
                columns: new[] { "CompanyId", "Number" },
                unique: true,
                filter: "\"Status\" <> 5");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceFundings_PaysId",
                table: "FinanceFundings",
                column: "PaysId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceFundingSettings_CompanyId_Version",
                table: "FinanceFundingSettings",
                columns: new[] { "CompanyId", "Version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceFundingSettings_CreatedById",
                table: "FinanceFundingSettings",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceFundingSettings_DecidedById",
                table: "FinanceFundingSettings",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceFundingSteps_CompanyId_RequestId",
                table: "FinanceFundingSteps",
                columns: new[] { "CompanyId", "RequestId" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceFundingSteps_CreatedById",
                table: "FinanceFundingSteps",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceFundingSteps_DocumentsId",
                table: "FinanceFundingSteps",
                column: "DocumentsId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceFundingSteps_EntryId",
                table: "FinanceFundingSteps",
                column: "EntryId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceFundingSteps_FacilityId",
                table: "FinanceFundingSteps",
                column: "FacilityId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceFundingSteps_FundingId_Order",
                table: "FinanceFundingSteps",
                columns: new[] { "FundingId", "Order" },
                unique: true,
                filter: "\"FundingId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceFundingSteps_UndoesStepId",
                table: "FinanceFundingSteps",
                column: "UndoesStepId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceFundingTerms_CreatedById",
                table: "FinanceFundingTerms",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceFundingTerms_DecidedById",
                table: "FinanceFundingTerms",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceFundingTerms_FundingId_Version",
                table: "FinanceFundingTerms",
                columns: new[] { "FundingId", "Version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceGroupAccountMatches_AccountId",
                table: "FinanceGroupAccountMatches",
                column: "AccountId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceGroupAccountMatches_GroupAccountId",
                table: "FinanceGroupAccountMatches",
                column: "GroupAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceGroupAccountMatches_GroupId_CompanyId",
                table: "FinanceGroupAccountMatches",
                columns: new[] { "GroupId", "CompanyId" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceGroupAccounts_GroupId_Number",
                table: "FinanceGroupAccounts",
                columns: new[] { "GroupId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceGroupCompanies_CompanyId",
                table: "FinanceGroupCompanies",
                column: "CompanyId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceGroupCompanies_GroupId",
                table: "FinanceGroupCompanies",
                column: "GroupId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceGroupEntries_CompanyId",
                table: "FinanceGroupEntries",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceGroupEntries_CreatedById",
                table: "FinanceGroupEntries",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceGroupEntries_DecidedById",
                table: "FinanceGroupEntries",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceGroupEntries_GroupId_Number",
                table: "FinanceGroupEntries",
                columns: new[] { "GroupId", "Number" },
                unique: true,
                filter: "\"Number\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceGroupEntries_GroupId_RequestId",
                table: "FinanceGroupEntries",
                columns: new[] { "GroupId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceGroupEntries_GroupId_Status_Date",
                table: "FinanceGroupEntries",
                columns: new[] { "GroupId", "Status", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceGroupInflations_CurrencyId",
                table: "FinanceGroupInflations",
                column: "CurrencyId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceGroupInflations_DecidedById",
                table: "FinanceGroupInflations",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceGroupInflations_GroupId_CurrencyId_Year",
                table: "FinanceGroupInflations",
                columns: new[] { "GroupId", "CurrencyId", "Year" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceGroupMembers_GroupId_UserId",
                table: "FinanceGroupMembers",
                columns: new[] { "GroupId", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceGroupMembers_UserId",
                table: "FinanceGroupMembers",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceGroupRates_BaseCurrencyId",
                table: "FinanceGroupRates",
                column: "BaseCurrencyId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceGroupRates_CreatedById",
                table: "FinanceGroupRates",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceGroupRates_DecidedById",
                table: "FinanceGroupRates",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceGroupRates_OneLivePerDay",
                table: "FinanceGroupRates",
                columns: new[] { "GroupId", "Kind", "BaseCurrencyId", "QuoteCurrencyId", "Date" },
                unique: true,
                filter: "\"Status\" <> 2");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceGroupRates_QuoteCurrencyId",
                table: "FinanceGroupRates",
                column: "QuoteCurrencyId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceGroupReports_CreatedById",
                table: "FinanceGroupReports",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceGroupReports_DecidedById",
                table: "FinanceGroupReports",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceGroupReports_GroupId_From_To_Version",
                table: "FinanceGroupReports",
                columns: new[] { "GroupId", "From", "To", "Version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceGroups_CreatedById",
                table: "FinanceGroups",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceGroups_CurrencyId",
                table: "FinanceGroups",
                column: "CurrencyId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceGroups_Name",
                table: "FinanceGroups",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceGroups_ParentCompanyId",
                table: "FinanceGroups",
                column: "ParentCompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceOwnershipChanges_CreatedById",
                table: "FinanceOwnershipChanges",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceOwnershipChanges_DecidedById",
                table: "FinanceOwnershipChanges",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceOwnershipChanges_EntryId",
                table: "FinanceOwnershipChanges",
                column: "EntryId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceOwnershipChanges_GroupId",
                table: "FinanceOwnershipChanges",
                column: "GroupId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceOwnershipChanges_OneLivePerDay",
                table: "FinanceOwnershipChanges",
                columns: new[] { "CompanyId", "Date" },
                unique: true,
                filter: "\"Status\" <> 2");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceRebateAgreements_CompanyId_PartyId",
                table: "FinanceRebateAgreements",
                columns: new[] { "CompanyId", "PartyId" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceRebateAgreements_CompanyId_RequestId",
                table: "FinanceRebateAgreements",
                columns: new[] { "CompanyId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceRebateAgreements_CreatedById",
                table: "FinanceRebateAgreements",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceRebateAgreements_CurrencyId",
                table: "FinanceRebateAgreements",
                column: "CurrencyId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceRebateAgreements_DecidedById",
                table: "FinanceRebateAgreements",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceRebateAgreements_EndedById",
                table: "FinanceRebateAgreements",
                column: "EndedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceRebateAgreements_PartyId",
                table: "FinanceRebateAgreements",
                column: "PartyId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceRebateChanges_ClaimId",
                table: "FinanceRebateChanges",
                column: "ClaimId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceRebateChanges_CompanyId_AgreementId_Date",
                table: "FinanceRebateChanges",
                columns: new[] { "CompanyId", "AgreementId", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceRebateChanges_CompanyId_RequestId",
                table: "FinanceRebateChanges",
                columns: new[] { "CompanyId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceRebateChanges_CreatedById",
                table: "FinanceRebateChanges",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceRebateChanges_DecidedById",
                table: "FinanceRebateChanges",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceRebateChanges_OneWaiting",
                table: "FinanceRebateChanges",
                column: "AgreementId",
                unique: true,
                filter: "\"Status\" = 0");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceRebateClaims_AgreementId",
                table: "FinanceRebateClaims",
                column: "AgreementId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceRebateClaims_CompanyId_Number",
                table: "FinanceRebateClaims",
                columns: new[] { "CompanyId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceRebateClaims_CompanyId_RequestId",
                table: "FinanceRebateClaims",
                columns: new[] { "CompanyId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceRebateClaims_CreatedById",
                table: "FinanceRebateClaims",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceRebateCredits_ClaimId",
                table: "FinanceRebateCredits",
                column: "ClaimId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceRebateCredits_CompanyId_RequestId",
                table: "FinanceRebateCredits",
                columns: new[] { "CompanyId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceRebateCredits_CreatedById",
                table: "FinanceRebateCredits",
                column: "CreatedById");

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
            migrationBuilder.Sql(FinanceGroupSchema.Up);
            migrationBuilder.Sql(FinanceFundingSchema.Up);
            migrationBuilder.Sql(FinanceRebateSchema.Up);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(FinanceFundingSchema.Down);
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
                name: "FinanceCovenantTests");

            migrationBuilder.DropTable(
                name: "FinanceDealingParts");

            migrationBuilder.DropTable(
                name: "FinanceDealingPostings");

            migrationBuilder.DropTable(
                name: "FinanceFacilityLimits");

            migrationBuilder.DropTable(
                name: "FinanceFundingMoves");

            migrationBuilder.DropTable(
                name: "FinanceFundingOrders");

            migrationBuilder.DropTable(
                name: "FinanceFundingPayments");

            migrationBuilder.DropTable(
                name: "FinanceFundingSettings");

            migrationBuilder.DropTable(
                name: "FinanceFundingSteps");

            migrationBuilder.DropTable(
                name: "FinanceFundingTerms");

            migrationBuilder.DropTable(
                name: "FinanceGroupAccountMatches");

            migrationBuilder.DropTable(
                name: "FinanceGroupCompanies");

            migrationBuilder.DropTable(
                name: "FinanceGroupEntries");

            migrationBuilder.DropTable(
                name: "FinanceGroupInflations");

            migrationBuilder.DropTable(
                name: "FinanceGroupMembers");

            migrationBuilder.DropTable(
                name: "FinanceGroupRates");

            migrationBuilder.DropTable(
                name: "FinanceGroupReports");

            migrationBuilder.DropTable(
                name: "FinanceOwnershipChanges");

            migrationBuilder.DropTable(
                name: "FinanceRebateChanges");

            migrationBuilder.DropTable(
                name: "FinanceRebateCredits");

            migrationBuilder.DropTable(
                name: "FinanceBudgets");

            migrationBuilder.DropTable(
                name: "FinanceCostCentres");

            migrationBuilder.DropTable(
                name: "FinanceCovenants");

            migrationBuilder.DropTable(
                name: "FinanceDealings");

            migrationBuilder.DropTable(
                name: "FinanceFundingDocuments");

            migrationBuilder.DropTable(
                name: "FinanceGroupAccounts");

            migrationBuilder.DropTable(
                name: "FinanceRebateClaims");

            migrationBuilder.DropTable(
                name: "FinanceFundings");

            migrationBuilder.DropTable(
                name: "FinanceGroups");

            migrationBuilder.DropTable(
                name: "FinanceRebateAgreements");

            migrationBuilder.DropTable(
                name: "FinanceFacilities");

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
                name: "Funding",
                table: "FinanceAccounts");

            migrationBuilder.DropColumn(
                name: "Internal",
                table: "FinanceAccounts");

            migrationBuilder.DropColumn(
                name: "NeedsCostCentre",
                table: "FinanceAccounts");

            // Their triggers go with their tables, so their functions go last.
            migrationBuilder.Sql(FinanceRebateSchema.Down);
            migrationBuilder.Sql(FinanceGroupSchema.Down);
            migrationBuilder.Sql(FinanceBudgetSchema.Down);
        }
    }
}
