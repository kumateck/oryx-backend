using System;
using INFRASTRUCTURE.FinanceLedger;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class AddFinanceExpenses : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Register",
                table: "FinanceAccounts",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "FinanceExpenseCategories",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    NeverCapitalise = table.Column<bool>(type: "boolean", nullable: false),
                    ClosedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UpdatedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceExpenseCategories", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceExpenseCategories_FinanceAccounts_AccountId",
                        column: x => x.AccountId,
                        principalTable: "FinanceAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceExpenseCategories_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceExpenseReceipts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ContentType = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Size = table.Column<long>(type: "bigint", nullable: false),
                    Fingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceExpenseReceipts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceExpenseReceipts_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceExpenseReceipts_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceExpenseSettings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    BasedOnId = table.Column<Guid>(type: "uuid", nullable: true),
                    FromDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ReceiptFrom = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    OldestDays = table.Column<int>(type: "integer", nullable: false),
                    AdvanceDays = table.Column<int>(type: "integer", nullable: false),
                    LongestAdvanceDays = table.Column<int>(type: "integer", nullable: false),
                    AdvanceLimit = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: true),
                    ReminderDays = table.Column<int>(type: "integer", nullable: false),
                    LongestTripDays = table.Column<int>(type: "integer", nullable: false),
                    LongestBillDays = table.Column<int>(type: "integer", nullable: false),
                    MostSpreadMonths = table.Column<int>(type: "integer", nullable: false),
                    CashDifferenceAccountId = table.Column<Guid>(type: "uuid", nullable: true),
                    AdvanceRate = table.Column<int>(type: "integer", nullable: false),
                    AssetFrom = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: true),
                    Limits = table.Column<string>(type: "jsonb", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceExpenseSettings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceExpenseSettings_FinanceAccounts_CashDifferenceAccoun~",
                        column: x => x.CashDifferenceAccountId,
                        principalTable: "FinanceAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceExpenseSettings_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceExpenseSettings_FinanceExpenseSettings_BasedOnId",
                        column: x => x.BasedOnId,
                        principalTable: "FinanceExpenseSettings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceExpenseSettings_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceExpenseSettings_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinancePettyCashBoxes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    CurrencyId = table.Column<Guid>(type: "uuid", nullable: false),
                    FixedAmount = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    KeeperId = table.Column<Guid>(type: "uuid", nullable: false),
                    ClosedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UpdatedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinancePettyCashBoxes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinancePettyCashBoxes_Currencies_CurrencyId",
                        column: x => x.CurrencyId,
                        principalTable: "Currencies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinancePettyCashBoxes_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinancePettyCashBoxes_users_KeeperId",
                        column: x => x.KeeperId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceProjects",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    RndProjectId = table.Column<Guid>(type: "uuid", nullable: true),
                    Budget = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: true),
                    SpentBefore = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: true),
                    CapitaliseFrom = table.Column<DateOnly>(type: "date", nullable: true),
                    CapitalAccountId = table.Column<Guid>(type: "uuid", nullable: true),
                    ClosedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UpdatedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceProjects", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceProjects_FinanceAccounts_CapitalAccountId",
                        column: x => x.CapitalAccountId,
                        principalTable: "FinanceAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceProjects_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceProjects_RndProjects_RndProjectId",
                        column: x => x.RndProjectId,
                        principalTable: "RndProjects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceTravelAllowances",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Place = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Level = table.Column<int>(type: "integer", nullable: true),
                    CurrencyId = table.Column<Guid>(type: "uuid", nullable: false),
                    DailyAmount = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    IsTaxed = table.Column<bool>(type: "boolean", nullable: false),
                    FromDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceTravelAllowances", x => x.Id);
                    table.CheckConstraint("CK_FinanceTravelAllowances_Amount", "\"DailyAmount\" > 0");
                    table.ForeignKey(
                        name: "FK_FinanceTravelAllowances_Currencies_CurrencyId",
                        column: x => x.CurrencyId,
                        principalTable: "Currencies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceTravelAllowances_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceTravelAllowances_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceTravelAllowances_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceExpenseDocuments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    EmployeeId = table.Column<Guid>(type: "uuid", nullable: true),
                    PartyKey = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    PartyName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Document = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    DueDate = table.Column<DateOnly>(type: "date", nullable: true),
                    ServiceMemoId = table.Column<Guid>(type: "uuid", nullable: true),
                    BoxId = table.Column<Guid>(type: "uuid", nullable: true),
                    AdvanceId = table.Column<Guid>(type: "uuid", nullable: true),
                    PrepaidId = table.Column<Guid>(type: "uuid", nullable: true),
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: true),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: true),
                    CurrencyId = table.Column<Guid>(type: "uuid", nullable: true),
                    Amount = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: true),
                    Expected = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: true),
                    ReceiptId = table.Column<Guid>(type: "uuid", nullable: true),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    SubmittedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    AcceptedWarnings = table.Column<string>(type: "jsonb", nullable: false),
                    PaidOn = table.Column<DateOnly>(type: "date", nullable: true),
                    PaidById = table.Column<Guid>(type: "uuid", nullable: true),
                    ReversedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceExpenseDocuments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceExpenseDocuments_Currencies_CurrencyId",
                        column: x => x.CurrencyId,
                        principalTable: "Currencies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceExpenseDocuments_Employees_EmployeeId",
                        column: x => x.EmployeeId,
                        principalTable: "Employees",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceExpenseDocuments_FinanceAccounts_AccountId",
                        column: x => x.AccountId,
                        principalTable: "FinanceAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceExpenseDocuments_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceExpenseDocuments_FinanceExpenseDocuments_AdvanceId",
                        column: x => x.AdvanceId,
                        principalTable: "FinanceExpenseDocuments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceExpenseDocuments_FinanceExpenseReceipts_ReceiptId",
                        column: x => x.ReceiptId,
                        principalTable: "FinanceExpenseReceipts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceExpenseDocuments_FinancePettyCashBoxes_BoxId",
                        column: x => x.BoxId,
                        principalTable: "FinancePettyCashBoxes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceExpenseDocuments_FinanceProjects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "FinanceProjects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceExpenseDocuments_ServiceMemos_ServiceMemoId",
                        column: x => x.ServiceMemoId,
                        principalTable: "ServiceMemos",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceExpenseDocuments_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceExpenseDocuments_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceExpenseDocuments_users_PaidById",
                        column: x => x.PaidById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceExpenseLines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    DocumentId = table.Column<Guid>(type: "uuid", nullable: false),
                    Order = table.Column<int>(type: "integer", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    CategoryId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: true),
                    Description = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    CurrencyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    Merchant = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ReceiptNumber = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    ReceiptId = table.Column<Guid>(type: "uuid", nullable: true),
                    NoReceiptReason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    AllowanceId = table.Column<Guid>(type: "uuid", nullable: true),
                    ToDate = table.Column<DateOnly>(type: "date", nullable: true),
                    Days = table.Column<decimal>(type: "numeric(9,2)", precision: 9, scale: 2, nullable: true),
                    SpreadMonths = table.Column<int>(type: "integer", nullable: true),
                    SpreadFrom = table.Column<DateOnly>(type: "date", nullable: true),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceExpenseLines", x => x.Id);
                    table.CheckConstraint("CK_FinanceExpenseLines_Amount", "\"Amount\" > 0");
                    table.ForeignKey(
                        name: "FK_FinanceExpenseLines_Currencies_CurrencyId",
                        column: x => x.CurrencyId,
                        principalTable: "Currencies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceExpenseLines_FinanceAccounts_AccountId",
                        column: x => x.AccountId,
                        principalTable: "FinanceAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceExpenseLines_FinanceExpenseCategories_CategoryId",
                        column: x => x.CategoryId,
                        principalTable: "FinanceExpenseCategories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceExpenseLines_FinanceExpenseDocuments_DocumentId",
                        column: x => x.DocumentId,
                        principalTable: "FinanceExpenseDocuments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceExpenseLines_FinanceExpenseReceipts_ReceiptId",
                        column: x => x.ReceiptId,
                        principalTable: "FinanceExpenseReceipts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceExpenseLines_FinanceProjects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "FinanceProjects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceExpenseLines_FinanceTravelAllowances_AllowanceId",
                        column: x => x.AllowanceId,
                        principalTable: "FinanceTravelAllowances",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceExpenseMoves",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    EntryId = table.Column<Guid>(type: "uuid", nullable: false),
                    Order = table.Column<int>(type: "integer", nullable: false),
                    Register = table.Column<int>(type: "integer", nullable: false),
                    ItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: true),
                    LineId = table.Column<Guid>(type: "uuid", nullable: true),
                    CurrencyId = table.Column<Guid>(type: "uuid", nullable: false),
                    CurrencyAmount = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceExpenseMoves", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceExpenseMoves_Currencies_CurrencyId",
                        column: x => x.CurrencyId,
                        principalTable: "Currencies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceExpenseMoves_FinanceAccounts_AccountId",
                        column: x => x.AccountId,
                        principalTable: "FinanceAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceExpenseMoves_FinanceEntries_EntryId",
                        column: x => x.EntryId,
                        principalTable: "FinanceEntries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceExpenseMoves_FinanceExpenseLines_LineId",
                        column: x => x.LineId,
                        principalTable: "FinanceExpenseLines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinancePrepaidCosts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    LineId = table.Column<Guid>(type: "uuid", nullable: false),
                    FirstMonth = table.Column<DateOnly>(type: "date", nullable: false),
                    Months = table.Column<int>(type: "integer", nullable: false),
                    StoppedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinancePrepaidCosts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinancePrepaidCosts_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinancePrepaidCosts_FinanceExpenseLines_LineId",
                        column: x => x.LineId,
                        principalTable: "FinanceExpenseLines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceExpenseCategories_AccountId",
                table: "FinanceExpenseCategories",
                column: "AccountId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceExpenseCategories_CompanyId_Name",
                table: "FinanceExpenseCategories",
                columns: new[] { "CompanyId", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceExpenseDocuments_AccountId",
                table: "FinanceExpenseDocuments",
                column: "AccountId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceExpenseDocuments_AdvanceId",
                table: "FinanceExpenseDocuments",
                column: "AdvanceId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceExpenseDocuments_BoxId",
                table: "FinanceExpenseDocuments",
                column: "BoxId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceExpenseDocuments_CompanyId_Kind_Number",
                table: "FinanceExpenseDocuments",
                columns: new[] { "CompanyId", "Kind", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceExpenseDocuments_CompanyId_PartyKey_Document",
                table: "FinanceExpenseDocuments",
                columns: new[] { "CompanyId", "PartyKey", "Document" },
                filter: "\"Kind\" = 7");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceExpenseDocuments_CompanyId_RequestId",
                table: "FinanceExpenseDocuments",
                columns: new[] { "CompanyId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceExpenseDocuments_CompanyId_Status_Kind",
                table: "FinanceExpenseDocuments",
                columns: new[] { "CompanyId", "Status", "Kind" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceExpenseDocuments_CreatedById",
                table: "FinanceExpenseDocuments",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceExpenseDocuments_CurrencyId",
                table: "FinanceExpenseDocuments",
                column: "CurrencyId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceExpenseDocuments_DecidedById",
                table: "FinanceExpenseDocuments",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceExpenseDocuments_EmployeeId",
                table: "FinanceExpenseDocuments",
                column: "EmployeeId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceExpenseDocuments_PaidById",
                table: "FinanceExpenseDocuments",
                column: "PaidById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceExpenseDocuments_PrepaidId",
                table: "FinanceExpenseDocuments",
                column: "PrepaidId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceExpenseDocuments_ProjectId",
                table: "FinanceExpenseDocuments",
                column: "ProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceExpenseDocuments_ReceiptId",
                table: "FinanceExpenseDocuments",
                column: "ReceiptId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceExpenseDocuments_ServiceMemoId",
                table: "FinanceExpenseDocuments",
                column: "ServiceMemoId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceExpenseLines_AccountId",
                table: "FinanceExpenseLines",
                column: "AccountId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceExpenseLines_AllowanceId",
                table: "FinanceExpenseLines",
                column: "AllowanceId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceExpenseLines_CategoryId",
                table: "FinanceExpenseLines",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceExpenseLines_CompanyId_Date",
                table: "FinanceExpenseLines",
                columns: new[] { "CompanyId", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceExpenseLines_CurrencyId",
                table: "FinanceExpenseLines",
                column: "CurrencyId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceExpenseLines_DocumentId_Order",
                table: "FinanceExpenseLines",
                columns: new[] { "DocumentId", "Order" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceExpenseLines_ProjectId",
                table: "FinanceExpenseLines",
                column: "ProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceExpenseLines_ReceiptId",
                table: "FinanceExpenseLines",
                column: "ReceiptId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceExpenseMoves_AccountId",
                table: "FinanceExpenseMoves",
                column: "AccountId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceExpenseMoves_CompanyId_Register",
                table: "FinanceExpenseMoves",
                columns: new[] { "CompanyId", "Register" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceExpenseMoves_CurrencyId",
                table: "FinanceExpenseMoves",
                column: "CurrencyId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceExpenseMoves_EntryId_Order",
                table: "FinanceExpenseMoves",
                columns: new[] { "EntryId", "Order" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceExpenseMoves_LineId",
                table: "FinanceExpenseMoves",
                column: "LineId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceExpenseMoves_Register_ItemId",
                table: "FinanceExpenseMoves",
                columns: new[] { "Register", "ItemId" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceExpenseReceipts_CompanyId_Fingerprint",
                table: "FinanceExpenseReceipts",
                columns: new[] { "CompanyId", "Fingerprint" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceExpenseReceipts_CreatedById",
                table: "FinanceExpenseReceipts",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceExpenseSettings_BasedOnId",
                table: "FinanceExpenseSettings",
                column: "BasedOnId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceExpenseSettings_CashDifferenceAccountId",
                table: "FinanceExpenseSettings",
                column: "CashDifferenceAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceExpenseSettings_CompanyId_FromDate",
                table: "FinanceExpenseSettings",
                columns: new[] { "CompanyId", "FromDate" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceExpenseSettings_CreatedById",
                table: "FinanceExpenseSettings",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceExpenseSettings_DecidedById",
                table: "FinanceExpenseSettings",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceExpenseSettings_OneWaiting",
                table: "FinanceExpenseSettings",
                column: "CompanyId",
                unique: true,
                filter: "\"Status\" = 0");

            migrationBuilder.CreateIndex(
                name: "IX_FinancePettyCashBoxes_CompanyId_Name",
                table: "FinancePettyCashBoxes",
                columns: new[] { "CompanyId", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinancePettyCashBoxes_CurrencyId",
                table: "FinancePettyCashBoxes",
                column: "CurrencyId");

            migrationBuilder.CreateIndex(
                name: "IX_FinancePettyCashBoxes_KeeperId",
                table: "FinancePettyCashBoxes",
                column: "KeeperId");

            migrationBuilder.CreateIndex(
                name: "IX_FinancePrepaidCosts_CompanyId_StoppedAt",
                table: "FinancePrepaidCosts",
                columns: new[] { "CompanyId", "StoppedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_FinancePrepaidCosts_LineId",
                table: "FinancePrepaidCosts",
                column: "LineId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceProjects_CapitalAccountId",
                table: "FinanceProjects",
                column: "CapitalAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceProjects_CompanyId_Code",
                table: "FinanceProjects",
                columns: new[] { "CompanyId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceProjects_CompanyId_RndProjectId",
                table: "FinanceProjects",
                columns: new[] { "CompanyId", "RndProjectId" },
                unique: true,
                filter: "\"RndProjectId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceProjects_RndProjectId",
                table: "FinanceProjects",
                column: "RndProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceTravelAllowances_CreatedById",
                table: "FinanceTravelAllowances",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceTravelAllowances_CurrencyId",
                table: "FinanceTravelAllowances",
                column: "CurrencyId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceTravelAllowances_DecidedById",
                table: "FinanceTravelAllowances",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceTravelAllowances_OneLivePerDay",
                table: "FinanceTravelAllowances",
                columns: new[] { "CompanyId", "Place", "Level", "FromDate" },
                unique: true,
                filter: "\"Status\" <> 2")
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.AddForeignKey(
                name: "FK_FinanceExpenseDocuments_FinancePrepaidCosts_PrepaidId",
                table: "FinanceExpenseDocuments",
                column: "PrepaidId",
                principalTable: "FinancePrepaidCosts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql(FinanceExpenseSchema.Up);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_FinanceExpenseDocuments_FinanceExpenseReceipts_ReceiptId",
                table: "FinanceExpenseDocuments");

            migrationBuilder.DropForeignKey(
                name: "FK_FinanceExpenseLines_FinanceExpenseReceipts_ReceiptId",
                table: "FinanceExpenseLines");

            migrationBuilder.DropForeignKey(
                name: "FK_FinanceExpenseDocuments_FinancePettyCashBoxes_BoxId",
                table: "FinanceExpenseDocuments");

            migrationBuilder.DropForeignKey(
                name: "FK_FinanceExpenseDocuments_FinancePrepaidCosts_PrepaidId",
                table: "FinanceExpenseDocuments");

            migrationBuilder.DropTable(
                name: "FinanceExpenseMoves");

            migrationBuilder.DropTable(
                name: "FinanceExpenseSettings");

            migrationBuilder.DropTable(
                name: "FinanceExpenseReceipts");

            migrationBuilder.DropTable(
                name: "FinancePettyCashBoxes");

            migrationBuilder.DropTable(
                name: "FinancePrepaidCosts");

            migrationBuilder.DropTable(
                name: "FinanceExpenseLines");

            migrationBuilder.DropTable(
                name: "FinanceExpenseCategories");

            migrationBuilder.DropTable(
                name: "FinanceExpenseDocuments");

            migrationBuilder.DropTable(
                name: "FinanceTravelAllowances");

            migrationBuilder.DropTable(
                name: "FinanceProjects");

            migrationBuilder.Sql(FinanceExpenseSchema.Down);

            migrationBuilder.DropColumn(
                name: "Register",
                table: "FinanceAccounts");
        }
    }
}
