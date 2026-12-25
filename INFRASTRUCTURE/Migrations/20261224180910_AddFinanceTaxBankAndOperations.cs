using System;
using INFRASTRUCTURE.FinanceLedger;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class AddFinanceTaxBankAndOperations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "BankAccountId",
                table: "FinanceEvents",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Taxes",
                table: "FinanceEvents",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");

            migrationBuilder.AddColumn<int>(
                name: "Register",
                table: "FinanceAccounts",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "FinanceAssetClasses",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    ClosedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceAssetClasses", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceAssetClasses_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceAssetCounts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Location = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceAssetCounts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceAssetCounts_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceAssetCounts_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceAssetCounts_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceAssetRuns",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    Month = table.Column<DateOnly>(type: "date", nullable: false),
                    Lines = table.Column<string>(type: "jsonb", nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    EntryId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceAssetRuns", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceAssetRuns_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceAssetRuns_FinanceEntries_EntryId",
                        column: x => x.EntryId,
                        principalTable: "FinanceEntries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceAssetRuns_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceAssetRuns_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceAssetTaxYears",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Year = table.Column<int>(type: "integer", nullable: false),
                    Rules = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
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
                    table.PrimaryKey("PK_FinanceAssetTaxYears", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceAssetTaxYears_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceAssetTaxYears_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceAssetTaxYears_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceBankAccounts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    BankName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Branch = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    AccountNumber = table.Column<string>(type: "character varying(34)", maxLength: 34, nullable: false),
                    Swift = table.Column<string>(type: "character varying(11)", maxLength: 11, nullable: true),
                    CurrencyId = table.Column<Guid>(type: "uuid", nullable: false),
                    LedgerAccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    PaymentLimit = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    DailyLimit = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    NewPaymentLimit = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: true),
                    NewDailyLimit = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: true),
                    LimitsAskedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LimitsAskedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LimitsDecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ClosedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ClosedById = table.Column<Guid>(type: "uuid", nullable: true),
                    Version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceBankAccounts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceBankAccounts_Currencies_CurrencyId",
                        column: x => x.CurrencyId,
                        principalTable: "Currencies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceBankAccounts_FinanceAccounts_LedgerAccountId",
                        column: x => x.LedgerAccountId,
                        principalTable: "FinanceAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceBankAccounts_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceBankAccounts_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceBankAccounts_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceBankAccounts_users_LimitsAskedById",
                        column: x => x.LimitsAskedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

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
                name: "FinanceIncomeTaxPapers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    FromDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ToDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Input = table.Column<string>(type: "jsonb", nullable: false),
                    Result = table.Column<string>(type: "jsonb", nullable: false),
                    EntryId = table.Column<Guid>(type: "uuid", nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceIncomeTaxPapers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceIncomeTaxPapers_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceIncomeTaxPapers_FinanceEntries_EntryId",
                        column: x => x.EntryId,
                        principalTable: "FinanceEntries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceIncomeTaxPapers_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceIncomeTaxPapers_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinancePartyBankDetails",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    PartyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Method = table.Column<int>(type: "integer", nullable: false),
                    CurrencyId = table.Column<Guid>(type: "uuid", nullable: false),
                    BankName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Branch = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Swift = table.Column<string>(type: "character varying(11)", maxLength: 11, nullable: true),
                    AccountName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    AccountNumber = table.Column<string>(type: "character varying(34)", maxLength: 34, nullable: false),
                    Evidence = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    CalledPerson = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    CalledOn = table.Column<DateOnly>(type: "date", nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    EndedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    EndedById = table.Column<Guid>(type: "uuid", nullable: true),
                    EndReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinancePartyBankDetails", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinancePartyBankDetails_Currencies_CurrencyId",
                        column: x => x.CurrencyId,
                        principalTable: "Currencies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinancePartyBankDetails_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinancePartyBankDetails_FinanceParties_PartyId",
                        column: x => x.PartyId,
                        principalTable: "FinanceParties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinancePartyBankDetails_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinancePartyBankDetails_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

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
                name: "FinancePaymentHolds",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    PartyId = table.Column<Guid>(type: "uuid", nullable: false),
                    EntryLineId = table.Column<Guid>(type: "uuid", nullable: true),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    ReleasedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ReleasedById = table.Column<Guid>(type: "uuid", nullable: true),
                    ReleaseReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinancePaymentHolds", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinancePaymentHolds_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinancePaymentHolds_FinanceEntryLines_EntryLineId",
                        column: x => x.EntryLineId,
                        principalTable: "FinanceEntryLines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinancePaymentHolds_FinanceParties_PartyId",
                        column: x => x.PartyId,
                        principalTable: "FinanceParties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinancePaymentHolds_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinancePaymentHolds_users_ReleasedById",
                        column: x => x.ReleasedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinancePaymentSettings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    NewBankDetailDays = table.Column<int>(type: "integer", nullable: false),
                    NewBankDetailWarningDays = table.Column<int>(type: "integer", nullable: false),
                    RateDifferencePercent = table.Column<int>(type: "integer", nullable: false),
                    MatchDaysBefore = table.Column<int>(type: "integer", nullable: false),
                    MatchDaysAfter = table.Column<int>(type: "integer", nullable: false),
                    ForecastWeeks = table.Column<int>(type: "integer", nullable: false),
                    ReconciledWithinDays = table.Column<int>(type: "integer", nullable: false),
                    ReceiptsNeedApproval = table.Column<bool>(type: "boolean", nullable: false),
                    TransfersNeedApproval = table.Column<bool>(type: "boolean", nullable: false),
                    ApproverMayConfirm = table.Column<bool>(type: "boolean", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinancePaymentSettings", x => x.Id);
                    table.CheckConstraint("CK_FinancePaymentSettings_Limits", "\"NewBankDetailDays\" BETWEEN 0 AND 60 AND \"NewBankDetailWarningDays\" BETWEEN 0 AND 365 AND \"RateDifferencePercent\" BETWEEN 1 AND 100 AND \"MatchDaysBefore\" BETWEEN 0 AND 365 AND \"MatchDaysAfter\" BETWEEN 0 AND 60 AND \"ForecastWeeks\" BETWEEN 1 AND 52 AND \"ReconciledWithinDays\" BETWEEN 1 AND 366");
                    table.ForeignKey(
                        name: "FK_FinancePaymentSettings_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinancePaymentSettings_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinancePaymentSettings_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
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
                name: "FinanceSettingChanges",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Key = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    OldValue = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Value = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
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
                    table.PrimaryKey("PK_FinanceSettingChanges", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceSettingChanges_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceSettingChanges_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceSettingChanges_users_DecidedById",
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

            migrationBuilder.CreateTable(
                name: "FinanceTaxAccountLabels",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    Label = table.Column<int>(type: "integer", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedById = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceTaxAccountLabels", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceTaxAccountLabels_FinanceAccounts_AccountId",
                        column: x => x.AccountId,
                        principalTable: "FinanceAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceTaxCodes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    Treatment = table.Column<int>(type: "integer", nullable: false),
                    Recovery = table.Column<int>(type: "integer", nullable: false),
                    Parts = table.Column<string>(type: "jsonb", nullable: false),
                    Return = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    YearlyThreshold = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: true),
                    FromDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ToDate = table.Column<DateOnly>(type: "date", nullable: true),
                    Source = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    SourceDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Pack = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceTaxCodes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceTaxCodes_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceTaxCodes_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceTaxCodes_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceTaxParties",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    PartyId = table.Column<Guid>(type: "uuid", nullable: false),
                    TaxNumber = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    ExemptionReference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    ExemptUntil = table.Column<DateOnly>(type: "date", nullable: true),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedById = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceTaxParties", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceTaxParties_FinanceParties_PartyId",
                        column: x => x.PartyId,
                        principalTable: "FinanceParties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceTaxReturns",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    Return = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    FromDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ToDate = table.Column<DateOnly>(type: "date", nullable: false),
                    DueDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Due = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    Charged = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    Claimed = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    Withheld = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    Lost = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    Expired = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    TaxableSales = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    AllSales = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    LineCount = table.Column<int>(type: "integer", nullable: false),
                    EntryId = table.Column<Guid>(type: "uuid", nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    FiledReference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    FiledOn = table.Column<DateOnly>(type: "date", nullable: true),
                    FiledById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceTaxReturns", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceTaxReturns_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceTaxReturns_FinanceEntries_EntryId",
                        column: x => x.EntryId,
                        principalTable: "FinanceEntries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceTaxReturns_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceTaxReturns_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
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
                name: "FinanceAssetRules",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    ClassId = table.Column<Guid>(type: "uuid", nullable: true),
                    BasedOnId = table.Column<Guid>(type: "uuid", nullable: true),
                    FromDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Values = table.Column<string>(type: "jsonb", nullable: true),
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
                    table.PrimaryKey("PK_FinanceAssetRules", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceAssetRules_FinanceAssetClasses_ClassId",
                        column: x => x.ClassId,
                        principalTable: "FinanceAssetClasses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceAssetRules_FinanceAssetRules_BasedOnId",
                        column: x => x.BasedOnId,
                        principalTable: "FinanceAssetRules",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceAssetRules_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceAssetRules_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceAssetRules_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceBankMatches",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    BankAccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    Why = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    LineCount = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    UndoneAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UndoneById = table.Column<Guid>(type: "uuid", nullable: true),
                    UndoReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceBankMatches", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceBankMatches_FinanceBankAccounts_BankAccountId",
                        column: x => x.BankAccountId,
                        principalTable: "FinanceBankAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceBankMatches_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceBankMatches_users_UndoneById",
                        column: x => x.UndoneById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceBankReconciliations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    BankAccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    AsOf = table.Column<DateOnly>(type: "date", nullable: false),
                    LedgerBalance = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    StatementBalance = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    Report = table.Column<string>(type: "jsonb", nullable: false),
                    Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ReopenedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ReopenedById = table.Column<Guid>(type: "uuid", nullable: true),
                    ReopenReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceBankReconciliations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceBankReconciliations_FinanceBankAccounts_BankAccountId",
                        column: x => x.BankAccountId,
                        principalTable: "FinanceBankAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceBankReconciliations_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceBankReconciliations_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceBankReconciliations_users_ReopenedById",
                        column: x => x.ReopenedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceBankStatements",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    BankAccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    FileName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Format = table.Column<int>(type: "integer", nullable: false),
                    Hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Content = table.Column<string>(type: "text", nullable: false),
                    FromDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ToDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Opening = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    Closing = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    NewLines = table.Column<int>(type: "integer", nullable: false),
                    KnownLines = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceBankStatements", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceBankStatements_FinanceBankAccounts_BankAccountId",
                        column: x => x.BankAccountId,
                        principalTable: "FinanceBankAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceBankStatements_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinancePaymentFileSetups",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    BankAccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    Format = table.Column<int>(type: "integer", nullable: false),
                    Columns = table.Column<string>(type: "jsonb", nullable: true),
                    Separator = table.Column<string>(type: "character varying(1)", maxLength: 1, nullable: true),
                    DateFormat = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    HasHeadings = table.Column<bool>(type: "boolean", nullable: false),
                    MessageVersion = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinancePaymentFileSetups", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinancePaymentFileSetups_FinanceBankAccounts_BankAccountId",
                        column: x => x.BankAccountId,
                        principalTable: "FinanceBankAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinancePaymentFileSetups_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinancePaymentFileSetups_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceReceipts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    BankAccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    PartyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Method = table.Column<int>(type: "integer", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    Reference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    EventId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    ReturnedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    ReturnedEventId = table.Column<Guid>(type: "uuid", nullable: true),
                    ReturnReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ReturnedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ReturnedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceReceipts", x => x.Id);
                    table.CheckConstraint("CK_FinanceReceipts_Amount", "\"Amount\" > 0");
                    table.ForeignKey(
                        name: "FK_FinanceReceipts_FinanceBankAccounts_BankAccountId",
                        column: x => x.BankAccountId,
                        principalTable: "FinanceBankAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceReceipts_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceReceipts_FinanceEvents_EventId",
                        column: x => x.EventId,
                        principalTable: "FinanceEvents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceReceipts_FinanceEvents_ReturnedEventId",
                        column: x => x.ReturnedEventId,
                        principalTable: "FinanceEvents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceReceipts_FinanceParties_PartyId",
                        column: x => x.PartyId,
                        principalTable: "FinanceParties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceReceipts_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceReceipts_users_ReturnedById",
                        column: x => x.ReturnedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceTaxLines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    EntryId = table.Column<Guid>(type: "uuid", nullable: false),
                    EntryLineId = table.Column<Guid>(type: "uuid", nullable: true),
                    CodeId = table.Column<Guid>(type: "uuid", nullable: false),
                    Part = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Rate = table.Column<decimal>(type: "numeric(9,4)", precision: 9, scale: 4, nullable: true),
                    Claimable = table.Column<bool>(type: "boolean", nullable: false),
                    CurrencyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Base = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    LedgerBase = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    LedgerAmount = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    TaxBase = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    TaxAmount = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    DocumentId = table.Column<Guid>(type: "uuid", nullable: false),
                    PartyId = table.Column<Guid>(type: "uuid", nullable: true),
                    Document = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Evidence = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    EvidenceDate = table.Column<DateOnly>(type: "date", nullable: true),
                    EvidenceById = table.Column<Guid>(type: "uuid", nullable: true),
                    ReversesLineId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceTaxLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceTaxLines_FinanceEntries_EntryId",
                        column: x => x.EntryId,
                        principalTable: "FinanceEntries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceTaxLines_FinanceEntryLines_EntryLineId",
                        column: x => x.EntryLineId,
                        principalTable: "FinanceEntryLines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceTaxLines_FinanceParties_PartyId",
                        column: x => x.PartyId,
                        principalTable: "FinanceParties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceTaxLines_FinanceTaxCodes_CodeId",
                        column: x => x.CodeId,
                        principalTable: "FinanceTaxCodes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceTaxLines_users_EvidenceById",
                        column: x => x.EvidenceById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceTaxPayments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    ReturnId = table.Column<Guid>(type: "uuid", nullable: true),
                    EntryId = table.Column<Guid>(type: "uuid", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    LedgerAmount = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    Reference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceTaxPayments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceTaxPayments_FinanceEntries_EntryId",
                        column: x => x.EntryId,
                        principalTable: "FinanceEntries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceTaxPayments_FinanceTaxReturns_ReturnId",
                        column: x => x.ReturnId,
                        principalTable: "FinanceTaxReturns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceBankStatementLines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    BankAccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    StatementId = table.Column<Guid>(type: "uuid", nullable: false),
                    Order = table.Column<int>(type: "integer", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    Reference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Fingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Explanation = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ExplainedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ExplainedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceBankStatementLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceBankStatementLines_FinanceBankAccounts_BankAccountId",
                        column: x => x.BankAccountId,
                        principalTable: "FinanceBankAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceBankStatementLines_FinanceBankStatements_StatementId",
                        column: x => x.StatementId,
                        principalTable: "FinanceBankStatements",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceBankStatementLines_users_ExplainedById",
                        column: x => x.ExplainedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinancePaymentRuns",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    BankAccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    PayDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Method = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    FileFormat = table.Column<int>(type: "integer", nullable: true),
                    FileSetupId = table.Column<Guid>(type: "uuid", nullable: true),
                    FileHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    FileMadeAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    FileMadeById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinancePaymentRuns", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinancePaymentRuns_FinanceBankAccounts_BankAccountId",
                        column: x => x.BankAccountId,
                        principalTable: "FinanceBankAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinancePaymentRuns_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinancePaymentRuns_FinancePaymentFileSetups_FileSetupId",
                        column: x => x.FileSetupId,
                        principalTable: "FinancePaymentFileSetups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinancePaymentRuns_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinancePaymentRuns_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinancePaymentRuns_users_FileMadeById",
                        column: x => x.FileMadeById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceTaxReturnLines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReturnId = table.Column<Guid>(type: "uuid", nullable: true),
                    PaperId = table.Column<Guid>(type: "uuid", nullable: true),
                    TaxLineId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceTaxReturnLines", x => x.Id);
                    table.CheckConstraint("CK_FinanceTaxReturnLines_OneOwner", "(\"ReturnId\" IS NULL) <> (\"PaperId\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_FinanceTaxReturnLines_FinanceIncomeTaxPapers_PaperId",
                        column: x => x.PaperId,
                        principalTable: "FinanceIncomeTaxPapers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceTaxReturnLines_FinanceTaxLines_TaxLineId",
                        column: x => x.TaxLineId,
                        principalTable: "FinanceTaxLines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceTaxReturnLines_FinanceTaxReturns_ReturnId",
                        column: x => x.ReturnId,
                        principalTable: "FinanceTaxReturns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceBankMatchLines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    MatchId = table.Column<Guid>(type: "uuid", nullable: false),
                    StatementLineId = table.Column<Guid>(type: "uuid", nullable: true),
                    EntryLineId = table.Column<Guid>(type: "uuid", nullable: true),
                    Amount = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    IsLive = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceBankMatchLines", x => x.Id);
                    table.CheckConstraint("CK_FinanceBankMatchLines_OneSide", "(\"StatementLineId\" IS NULL) <> (\"EntryLineId\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_FinanceBankMatchLines_FinanceBankMatches_MatchId",
                        column: x => x.MatchId,
                        principalTable: "FinanceBankMatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceBankMatchLines_FinanceBankStatementLines_StatementLi~",
                        column: x => x.StatementLineId,
                        principalTable: "FinanceBankStatementLines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceBankMatchLines_FinanceEntryLines_EntryLineId",
                        column: x => x.EntryLineId,
                        principalTable: "FinanceEntryLines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceMoneyRequests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    Content = table.Column<string>(type: "jsonb", nullable: false),
                    BankAccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    ToBankAccountId = table.Column<Guid>(type: "uuid", nullable: true),
                    PartyId = table.Column<Guid>(type: "uuid", nullable: true),
                    StatementLineId = table.Column<Guid>(type: "uuid", nullable: true),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    ReceivedAmount = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: true),
                    Reference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceMoneyRequests", x => x.Id);
                    table.CheckConstraint("CK_FinanceMoneyRequests_Kind", "\"Amount\" > 0 AND (\"Kind\" = 0 AND \"PartyId\" IS NOT NULL AND \"ToBankAccountId\" IS NULL OR \"Kind\" = 1 AND \"ToBankAccountId\" IS NOT NULL AND \"ReceivedAmount\" > 0)");
                    table.ForeignKey(
                        name: "FK_FinanceMoneyRequests_FinanceBankAccounts_BankAccountId",
                        column: x => x.BankAccountId,
                        principalTable: "FinanceBankAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceMoneyRequests_FinanceBankAccounts_ToBankAccountId",
                        column: x => x.ToBankAccountId,
                        principalTable: "FinanceBankAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceMoneyRequests_FinanceBankStatementLines_StatementLin~",
                        column: x => x.StatementLineId,
                        principalTable: "FinanceBankStatementLines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceMoneyRequests_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceMoneyRequests_FinanceParties_PartyId",
                        column: x => x.PartyId,
                        principalTable: "FinanceParties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceMoneyRequests_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceMoneyRequests_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinancePayments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    RunId = table.Column<Guid>(type: "uuid", nullable: false),
                    Order = table.Column<int>(type: "integer", nullable: false),
                    Number = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    PartyId = table.Column<Guid>(type: "uuid", nullable: false),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    CurrencyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    BankDetailId = table.Column<Guid>(type: "uuid", nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    SentAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    SentById = table.Column<Guid>(type: "uuid", nullable: true),
                    BankReference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    PaidOn = table.Column<DateOnly>(type: "date", nullable: true),
                    BankAmount = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: true),
                    PaidAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    PaidById = table.Column<Guid>(type: "uuid", nullable: true),
                    PaidEventId = table.Column<Guid>(type: "uuid", nullable: true),
                    EndReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    EndedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    EndedById = table.Column<Guid>(type: "uuid", nullable: true),
                    ReturnedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    ReturnedEventId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinancePayments", x => x.Id);
                    table.CheckConstraint("CK_FinancePayments_Amount", "\"Amount\" > 0 AND (\"BankAmount\" IS NULL OR \"BankAmount\" > 0)");
                    table.ForeignKey(
                        name: "FK_FinancePayments_Currencies_CurrencyId",
                        column: x => x.CurrencyId,
                        principalTable: "Currencies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinancePayments_FinanceAccounts_AccountId",
                        column: x => x.AccountId,
                        principalTable: "FinanceAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinancePayments_FinanceEvents_PaidEventId",
                        column: x => x.PaidEventId,
                        principalTable: "FinanceEvents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinancePayments_FinanceEvents_ReturnedEventId",
                        column: x => x.ReturnedEventId,
                        principalTable: "FinanceEvents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinancePayments_FinanceParties_PartyId",
                        column: x => x.PartyId,
                        principalTable: "FinanceParties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinancePayments_FinancePartyBankDetails_BankDetailId",
                        column: x => x.BankDetailId,
                        principalTable: "FinancePartyBankDetails",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinancePayments_FinancePaymentRuns_RunId",
                        column: x => x.RunId,
                        principalTable: "FinancePaymentRuns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinancePayments_users_EndedById",
                        column: x => x.EndedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinancePayments_users_PaidById",
                        column: x => x.PaidById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinancePaymentItems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    PaymentId = table.Column<Guid>(type: "uuid", nullable: false),
                    EntryLineId = table.Column<Guid>(type: "uuid", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinancePaymentItems", x => x.Id);
                    table.CheckConstraint("CK_FinancePaymentItems_Amount", "\"Amount\" > 0");
                    table.ForeignKey(
                        name: "FK_FinancePaymentItems_FinanceEntryLines_EntryLineId",
                        column: x => x.EntryLineId,
                        principalTable: "FinanceEntryLines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinancePaymentItems_FinancePayments_PaymentId",
                        column: x => x.PaymentId,
                        principalTable: "FinancePayments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceAssetChanges",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    AssetId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Details = table.Column<string>(type: "jsonb", nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    EntryId = table.Column<Guid>(type: "uuid", nullable: true),
                    Before = table.Column<string>(type: "jsonb", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceAssetChanges", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceAssetChanges_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceAssetChanges_FinanceEntries_EntryId",
                        column: x => x.EntryId,
                        principalTable: "FinanceEntries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceAssetChanges_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceAssetChanges_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceAssetCountLines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CountId = table.Column<Guid>(type: "uuid", nullable: false),
                    AssetId = table.Column<Guid>(type: "uuid", nullable: false),
                    Expected = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Found = table.Column<int>(type: "integer", nullable: false),
                    Location = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Condition = table.Column<int>(type: "integer", nullable: true),
                    Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CountedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CountedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceAssetCountLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceAssetCountLines_FinanceAssetCounts_CountId",
                        column: x => x.CountId,
                        principalTable: "FinanceAssetCounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceAssetCountLines_users_CountedById",
                        column: x => x.CountedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceAssetMoves",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    EntryId = table.Column<Guid>(type: "uuid", nullable: false),
                    AssetId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    Cost = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    Depreciation = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    Reserve = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    Result = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    Proceeds = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    TermsId = table.Column<Guid>(type: "uuid", nullable: true),
                    Units = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceAssetMoves", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceAssetMoves_FinanceEntries_EntryId",
                        column: x => x.EntryId,
                        principalTable: "FinanceEntries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceAssets",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ClassId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    ParentId = table.Column<Guid>(type: "uuid", nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    AcquiredOn = table.Column<DateOnly>(type: "date", nullable: false),
                    ReadyOn = table.Column<DateOnly>(type: "date", nullable: true),
                    DisposedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    Factory = table.Column<bool>(type: "boolean", nullable: false),
                    TermsId = table.Column<Guid>(type: "uuid", nullable: true),
                    Plan = table.Column<string>(type: "jsonb", nullable: true),
                    Location = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    DepartmentId = table.Column<Guid>(type: "uuid", nullable: true),
                    Custodian = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    SerialNumber = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    EquipmentId = table.Column<Guid>(type: "uuid", nullable: true),
                    LeaseId = table.Column<Guid>(type: "uuid", nullable: true),
                    TaxClass = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UpdatedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceAssets", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceAssets_FinanceAssetClasses_ClassId",
                        column: x => x.ClassId,
                        principalTable: "FinanceAssetClasses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceAssets_FinanceAssets_ParentId",
                        column: x => x.ParentId,
                        principalTable: "FinanceAssets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceAssets_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceAssetTaxItems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    AssetId = table.Column<Guid>(type: "uuid", nullable: true),
                    ChangeId = table.Column<Guid>(type: "uuid", nullable: true),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    TaxClass = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    AllowedBefore = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    LifeYears = table.Column<int>(type: "integer", nullable: true),
                    Description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Year = table.Column<int>(type: "integer", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceAssetTaxItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceAssetTaxItems_FinanceAssetChanges_ChangeId",
                        column: x => x.ChangeId,
                        principalTable: "FinanceAssetChanges",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceAssetTaxItems_FinanceAssets_AssetId",
                        column: x => x.AssetId,
                        principalTable: "FinanceAssets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceAssetTaxItems_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceAssetTerms",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    AssetId = table.Column<Guid>(type: "uuid", nullable: false),
                    FromMonth = table.Column<DateOnly>(type: "date", nullable: false),
                    Method = table.Column<int>(type: "integer", nullable: false),
                    Months = table.Column<int>(type: "integer", nullable: true),
                    YearRate = table.Column<decimal>(type: "numeric(18,10)", precision: 18, scale: 10, nullable: true),
                    Units = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: true),
                    Residual = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    Base = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceAssetTerms", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceAssetTerms_FinanceAssets_AssetId",
                        column: x => x.AssetId,
                        principalTable: "FinanceAssets",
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

            migrationBuilder.CreateTable(
                name: "FinanceLeaseChanges",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    LeaseId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    YearRate = table.Column<decimal>(type: "numeric(18,10)", precision: 18, scale: 10, nullable: true),
                    EndsOn = table.Column<DateOnly>(type: "date", nullable: true),
                    Payments = table.Column<string>(type: "jsonb", nullable: true),
                    GivenBack = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    EntryId = table.Column<Guid>(type: "uuid", nullable: true),
                    BeforeTermsId = table.Column<Guid>(type: "uuid", nullable: true),
                    BeforeAssetTermsId = table.Column<Guid>(type: "uuid", nullable: true),
                    AfterTermsId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceLeaseChanges", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceLeaseChanges_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceLeaseChanges_FinanceEntries_EntryId",
                        column: x => x.EntryId,
                        principalTable: "FinanceEntries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceLeaseChanges_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceLeaseChanges_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceLeaseMoves",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    EntryId = table.Column<Guid>(type: "uuid", nullable: false),
                    LeaseId = table.Column<Guid>(type: "uuid", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    Value = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    TermsId = table.Column<Guid>(type: "uuid", nullable: true),
                    PaidAmount = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    PaidOn = table.Column<DateOnly>(type: "date", nullable: true),
                    Interest = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    Exchange = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    Paid = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    Rent = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    Result = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceLeaseMoves", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceLeaseMoves_FinanceEntries_EntryId",
                        column: x => x.EntryId,
                        principalTable: "FinanceEntries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceLeases",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Lessor = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Contract = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    ClassId = table.Column<Guid>(type: "uuid", nullable: false),
                    Factory = table.Column<bool>(type: "boolean", nullable: false),
                    CurrencyId = table.Column<Guid>(type: "uuid", nullable: false),
                    StartsOn = table.Column<DateOnly>(type: "date", nullable: false),
                    EndsOn = table.Column<DateOnly>(type: "date", nullable: false),
                    Exemption = table.Column<int>(type: "integer", nullable: false),
                    PurchaseOption = table.Column<bool>(type: "boolean", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    StartCosts = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    Incentive = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    NewValue = table.Column<decimal>(type: "numeric", nullable: true),
                    TermsId = table.Column<Guid>(type: "uuid", nullable: true),
                    AssetId = table.Column<Guid>(type: "uuid", nullable: true),
                    EndedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    Note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceLeases", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceLeases_Currencies_CurrencyId",
                        column: x => x.CurrencyId,
                        principalTable: "Currencies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceLeases_FinanceAssetClasses_ClassId",
                        column: x => x.ClassId,
                        principalTable: "FinanceAssetClasses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceLeases_FinanceAssets_AssetId",
                        column: x => x.AssetId,
                        principalTable: "FinanceAssets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceLeases_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceLeases_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceLeases_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceLeaseTerms",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    LeaseId = table.Column<Guid>(type: "uuid", nullable: false),
                    FromDate = table.Column<DateOnly>(type: "date", nullable: false),
                    EndsOn = table.Column<DateOnly>(type: "date", nullable: false),
                    YearRate = table.Column<decimal>(type: "numeric(18,10)", precision: 18, scale: 10, nullable: false),
                    Payments = table.Column<string>(type: "jsonb", nullable: true),
                    Opening = table.Column<decimal>(type: "numeric(38,14)", precision: 38, scale: 14, nullable: false),
                    AssetMonths = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceLeaseTerms", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceLeaseTerms_FinanceLeases_LeaseId",
                        column: x => x.LeaseId,
                        principalTable: "FinanceLeases",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceEvents_BankAccountId",
                table: "FinanceEvents",
                column: "BankAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceAssetChanges_CompanyId_RequestId",
                table: "FinanceAssetChanges",
                columns: new[] { "CompanyId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceAssetChanges_CompanyId_Status",
                table: "FinanceAssetChanges",
                columns: new[] { "CompanyId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceAssetChanges_CreatedById",
                table: "FinanceAssetChanges",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceAssetChanges_DecidedById",
                table: "FinanceAssetChanges",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceAssetChanges_EntryId",
                table: "FinanceAssetChanges",
                column: "EntryId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceAssetChanges_OneWaiting",
                table: "FinanceAssetChanges",
                column: "AssetId",
                unique: true,
                filter: "\"Status\" = 0");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceAssetClasses_CompanyId_Name",
                table: "FinanceAssetClasses",
                columns: new[] { "CompanyId", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceAssetCountLines_AssetId",
                table: "FinanceAssetCountLines",
                column: "AssetId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceAssetCountLines_CountedById",
                table: "FinanceAssetCountLines",
                column: "CountedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceAssetCountLines_CountId_AssetId",
                table: "FinanceAssetCountLines",
                columns: new[] { "CountId", "AssetId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceAssetCounts_CompanyId_Date",
                table: "FinanceAssetCounts",
                columns: new[] { "CompanyId", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceAssetCounts_CreatedById",
                table: "FinanceAssetCounts",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceAssetCounts_DecidedById",
                table: "FinanceAssetCounts",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceAssetMoves_AssetId",
                table: "FinanceAssetMoves",
                column: "AssetId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceAssetMoves_CompanyId",
                table: "FinanceAssetMoves",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceAssetMoves_EntryId_AssetId",
                table: "FinanceAssetMoves",
                columns: new[] { "EntryId", "AssetId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceAssetMoves_TermsId",
                table: "FinanceAssetMoves",
                column: "TermsId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceAssetRules_BasedOnId",
                table: "FinanceAssetRules",
                column: "BasedOnId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceAssetRules_ClassId",
                table: "FinanceAssetRules",
                column: "ClassId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceAssetRules_CompanyId_ClassId_FromDate",
                table: "FinanceAssetRules",
                columns: new[] { "CompanyId", "ClassId", "FromDate" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceAssetRules_CreatedById",
                table: "FinanceAssetRules",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceAssetRules_DecidedById",
                table: "FinanceAssetRules",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceAssetRules_OneWaiting",
                table: "FinanceAssetRules",
                columns: new[] { "CompanyId", "ClassId" },
                unique: true,
                filter: "\"Status\" = 0");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceAssetRules_OneWaitingForLeases",
                table: "FinanceAssetRules",
                column: "CompanyId",
                unique: true,
                filter: "\"Status\" = 0 AND \"ClassId\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceAssetRuns_CompanyId_RequestId",
                table: "FinanceAssetRuns",
                columns: new[] { "CompanyId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceAssetRuns_CreatedById",
                table: "FinanceAssetRuns",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceAssetRuns_DecidedById",
                table: "FinanceAssetRuns",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceAssetRuns_EntryId",
                table: "FinanceAssetRuns",
                column: "EntryId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceAssetRuns_OneLivePerMonth",
                table: "FinanceAssetRuns",
                columns: new[] { "CompanyId", "Kind", "Month" },
                unique: true,
                filter: "\"Status\" IN (0, 1)");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceAssets_ClassId",
                table: "FinanceAssets",
                column: "ClassId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceAssets_CompanyId_Number",
                table: "FinanceAssets",
                columns: new[] { "CompanyId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceAssets_CompanyId_Status",
                table: "FinanceAssets",
                columns: new[] { "CompanyId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceAssets_ParentId",
                table: "FinanceAssets",
                column: "ParentId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceAssets_TermsId",
                table: "FinanceAssets",
                column: "TermsId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceAssetTaxItems_AssetId",
                table: "FinanceAssetTaxItems",
                column: "AssetId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceAssetTaxItems_ChangeId",
                table: "FinanceAssetTaxItems",
                column: "ChangeId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceAssetTaxItems_CompanyId_Date",
                table: "FinanceAssetTaxItems",
                columns: new[] { "CompanyId", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceAssetTaxYears_CreatedById",
                table: "FinanceAssetTaxYears",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceAssetTaxYears_DecidedById",
                table: "FinanceAssetTaxYears",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceAssetTaxYears_OneLive",
                table: "FinanceAssetTaxYears",
                columns: new[] { "CompanyId", "Year" },
                unique: true,
                filter: "\"Status\" <> 2");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceAssetTerms_AssetId",
                table: "FinanceAssetTerms",
                column: "AssetId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceBankAccounts_CreatedById",
                table: "FinanceBankAccounts",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceBankAccounts_CurrencyId",
                table: "FinanceBankAccounts",
                column: "CurrencyId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceBankAccounts_DecidedById",
                table: "FinanceBankAccounts",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceBankAccounts_LimitsAskedById",
                table: "FinanceBankAccounts",
                column: "LimitsAskedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceBankAccounts_OneLedgerAccount",
                table: "FinanceBankAccounts",
                column: "LedgerAccountId",
                unique: true,
                filter: "\"Status\" <> 2");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceBankAccounts_OneNumber",
                table: "FinanceBankAccounts",
                columns: new[] { "CompanyId", "AccountNumber" },
                unique: true,
                filter: "\"Status\" <> 2");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceBankMatches_BankAccountId",
                table: "FinanceBankMatches",
                column: "BankAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceBankMatches_CompanyId_RequestId",
                table: "FinanceBankMatches",
                columns: new[] { "CompanyId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceBankMatches_CreatedById",
                table: "FinanceBankMatches",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceBankMatches_UndoneById",
                table: "FinanceBankMatches",
                column: "UndoneById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceBankMatchLines_MatchId",
                table: "FinanceBankMatchLines",
                column: "MatchId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceBankMatchLines_OneLiveEntry",
                table: "FinanceBankMatchLines",
                column: "EntryLineId",
                unique: true,
                filter: "\"IsLive\" AND \"EntryLineId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceBankMatchLines_OneLiveStatement",
                table: "FinanceBankMatchLines",
                column: "StatementLineId",
                unique: true,
                filter: "\"IsLive\" AND \"StatementLineId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceBankReconciliations_CreatedById",
                table: "FinanceBankReconciliations",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceBankReconciliations_DecidedById",
                table: "FinanceBankReconciliations",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceBankReconciliations_OneLive",
                table: "FinanceBankReconciliations",
                columns: new[] { "BankAccountId", "AsOf" },
                unique: true,
                filter: "\"Status\" IN (0, 1)");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceBankReconciliations_ReopenedById",
                table: "FinanceBankReconciliations",
                column: "ReopenedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceBankStatementLines_BankAccountId_Date",
                table: "FinanceBankStatementLines",
                columns: new[] { "BankAccountId", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceBankStatementLines_BankAccountId_Fingerprint",
                table: "FinanceBankStatementLines",
                columns: new[] { "BankAccountId", "Fingerprint" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceBankStatementLines_ExplainedById",
                table: "FinanceBankStatementLines",
                column: "ExplainedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceBankStatementLines_StatementId",
                table: "FinanceBankStatementLines",
                column: "StatementId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceBankStatements_BankAccountId_Hash",
                table: "FinanceBankStatements",
                columns: new[] { "BankAccountId", "Hash" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceBankStatements_CreatedById",
                table: "FinanceBankStatements",
                column: "CreatedById");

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
                name: "IX_FinanceIncomeTaxPapers_CompanyId_RequestId",
                table: "FinanceIncomeTaxPapers",
                columns: new[] { "CompanyId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceIncomeTaxPapers_CreatedById",
                table: "FinanceIncomeTaxPapers",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceIncomeTaxPapers_DecidedById",
                table: "FinanceIncomeTaxPapers",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceIncomeTaxPapers_EntryId",
                table: "FinanceIncomeTaxPapers",
                column: "EntryId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceLeaseChanges_CompanyId_RequestId",
                table: "FinanceLeaseChanges",
                columns: new[] { "CompanyId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceLeaseChanges_CompanyId_Status",
                table: "FinanceLeaseChanges",
                columns: new[] { "CompanyId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceLeaseChanges_CreatedById",
                table: "FinanceLeaseChanges",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceLeaseChanges_DecidedById",
                table: "FinanceLeaseChanges",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceLeaseChanges_EntryId",
                table: "FinanceLeaseChanges",
                column: "EntryId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceLeaseChanges_LeaseId",
                table: "FinanceLeaseChanges",
                column: "LeaseId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceLeaseMoves_CompanyId",
                table: "FinanceLeaseMoves",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceLeaseMoves_EntryId_LeaseId",
                table: "FinanceLeaseMoves",
                columns: new[] { "EntryId", "LeaseId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceLeaseMoves_LeaseId",
                table: "FinanceLeaseMoves",
                column: "LeaseId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceLeaseMoves_TermsId",
                table: "FinanceLeaseMoves",
                column: "TermsId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceLeases_AssetId",
                table: "FinanceLeases",
                column: "AssetId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceLeases_ClassId",
                table: "FinanceLeases",
                column: "ClassId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceLeases_CompanyId_Number",
                table: "FinanceLeases",
                columns: new[] { "CompanyId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceLeases_CompanyId_RequestId",
                table: "FinanceLeases",
                columns: new[] { "CompanyId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceLeases_CreatedById",
                table: "FinanceLeases",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceLeases_CurrencyId",
                table: "FinanceLeases",
                column: "CurrencyId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceLeases_DecidedById",
                table: "FinanceLeases",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceLeases_TermsId",
                table: "FinanceLeases",
                column: "TermsId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceLeaseTerms_LeaseId",
                table: "FinanceLeaseTerms",
                column: "LeaseId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceMoneyRequests_BankAccountId",
                table: "FinanceMoneyRequests",
                column: "BankAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceMoneyRequests_CompanyId_Kind_Status",
                table: "FinanceMoneyRequests",
                columns: new[] { "CompanyId", "Kind", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceMoneyRequests_CompanyId_RequestId",
                table: "FinanceMoneyRequests",
                columns: new[] { "CompanyId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceMoneyRequests_CreatedById",
                table: "FinanceMoneyRequests",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceMoneyRequests_DecidedById",
                table: "FinanceMoneyRequests",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceMoneyRequests_OneOnLine",
                table: "FinanceMoneyRequests",
                column: "StatementLineId",
                unique: true,
                filter: "\"Status\" = 0 AND \"StatementLineId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceMoneyRequests_PartyId",
                table: "FinanceMoneyRequests",
                column: "PartyId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceMoneyRequests_ToBankAccountId",
                table: "FinanceMoneyRequests",
                column: "ToBankAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_FinancePartyBankDetails_CompanyId_AccountNumber",
                table: "FinancePartyBankDetails",
                columns: new[] { "CompanyId", "AccountNumber" });

            migrationBuilder.CreateIndex(
                name: "IX_FinancePartyBankDetails_CreatedById",
                table: "FinancePartyBankDetails",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinancePartyBankDetails_CurrencyId",
                table: "FinancePartyBankDetails",
                column: "CurrencyId");

            migrationBuilder.CreateIndex(
                name: "IX_FinancePartyBankDetails_DecidedById",
                table: "FinancePartyBankDetails",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinancePartyBankDetails_OneInUse",
                table: "FinancePartyBankDetails",
                columns: new[] { "PartyId", "Method", "CurrencyId" },
                unique: true,
                filter: "\"Status\" = 1 AND \"EndedAt\" IS NULL");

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
                name: "IX_FinancePaymentFileSetups_BankAccountId_DecidedAt",
                table: "FinancePaymentFileSetups",
                columns: new[] { "BankAccountId", "DecidedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_FinancePaymentFileSetups_CreatedById",
                table: "FinancePaymentFileSetups",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinancePaymentFileSetups_DecidedById",
                table: "FinancePaymentFileSetups",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinancePaymentFileSetups_OneWaiting",
                table: "FinancePaymentFileSetups",
                column: "BankAccountId",
                unique: true,
                filter: "\"Status\" = 0");

            migrationBuilder.CreateIndex(
                name: "IX_FinancePaymentHolds_CompanyId",
                table: "FinancePaymentHolds",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_FinancePaymentHolds_CreatedById",
                table: "FinancePaymentHolds",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinancePaymentHolds_OneOnBill",
                table: "FinancePaymentHolds",
                column: "EntryLineId",
                unique: true,
                filter: "\"EntryLineId\" IS NOT NULL AND \"ReleasedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FinancePaymentHolds_OneOnParty",
                table: "FinancePaymentHolds",
                column: "PartyId",
                unique: true,
                filter: "\"EntryLineId\" IS NULL AND \"ReleasedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FinancePaymentHolds_ReleasedById",
                table: "FinancePaymentHolds",
                column: "ReleasedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinancePaymentItems_EntryLineId",
                table: "FinancePaymentItems",
                column: "EntryLineId");

            migrationBuilder.CreateIndex(
                name: "IX_FinancePaymentItems_PaymentId_EntryLineId",
                table: "FinancePaymentItems",
                columns: new[] { "PaymentId", "EntryLineId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinancePaymentRuns_BankAccountId",
                table: "FinancePaymentRuns",
                column: "BankAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_FinancePaymentRuns_CompanyId_Number",
                table: "FinancePaymentRuns",
                columns: new[] { "CompanyId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinancePaymentRuns_CompanyId_RequestId",
                table: "FinancePaymentRuns",
                columns: new[] { "CompanyId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinancePaymentRuns_CreatedById",
                table: "FinancePaymentRuns",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinancePaymentRuns_DecidedById",
                table: "FinancePaymentRuns",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinancePaymentRuns_FileMadeById",
                table: "FinancePaymentRuns",
                column: "FileMadeById");

            migrationBuilder.CreateIndex(
                name: "IX_FinancePaymentRuns_FileSetupId",
                table: "FinancePaymentRuns",
                column: "FileSetupId");

            migrationBuilder.CreateIndex(
                name: "IX_FinancePayments_AccountId",
                table: "FinancePayments",
                column: "AccountId");

            migrationBuilder.CreateIndex(
                name: "IX_FinancePayments_BankDetailId",
                table: "FinancePayments",
                column: "BankDetailId");

            migrationBuilder.CreateIndex(
                name: "IX_FinancePayments_CompanyId_Number",
                table: "FinancePayments",
                columns: new[] { "CompanyId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinancePayments_CompanyId_Status",
                table: "FinancePayments",
                columns: new[] { "CompanyId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_FinancePayments_CurrencyId",
                table: "FinancePayments",
                column: "CurrencyId");

            migrationBuilder.CreateIndex(
                name: "IX_FinancePayments_EndedById",
                table: "FinancePayments",
                column: "EndedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinancePayments_PaidById",
                table: "FinancePayments",
                column: "PaidById");

            migrationBuilder.CreateIndex(
                name: "IX_FinancePayments_PaidEventId",
                table: "FinancePayments",
                column: "PaidEventId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinancePayments_PartyId",
                table: "FinancePayments",
                column: "PartyId");

            migrationBuilder.CreateIndex(
                name: "IX_FinancePayments_ReturnedEventId",
                table: "FinancePayments",
                column: "ReturnedEventId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinancePayments_RunId_Order",
                table: "FinancePayments",
                columns: new[] { "RunId", "Order" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinancePaymentSettings_CompanyId_DecidedAt",
                table: "FinancePaymentSettings",
                columns: new[] { "CompanyId", "DecidedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_FinancePaymentSettings_CreatedById",
                table: "FinancePaymentSettings",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinancePaymentSettings_DecidedById",
                table: "FinancePaymentSettings",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinancePaymentSettings_OneWaiting",
                table: "FinancePaymentSettings",
                column: "CompanyId",
                unique: true,
                filter: "\"Status\" = 0");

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
                name: "IX_FinanceReceipts_BankAccountId",
                table: "FinanceReceipts",
                column: "BankAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceReceipts_CompanyId_Date",
                table: "FinanceReceipts",
                columns: new[] { "CompanyId", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceReceipts_CompanyId_RequestId",
                table: "FinanceReceipts",
                columns: new[] { "CompanyId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceReceipts_CreatedById",
                table: "FinanceReceipts",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceReceipts_EventId",
                table: "FinanceReceipts",
                column: "EventId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceReceipts_PartyId",
                table: "FinanceReceipts",
                column: "PartyId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceReceipts_ReturnedById",
                table: "FinanceReceipts",
                column: "ReturnedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceReceipts_ReturnedEventId",
                table: "FinanceReceipts",
                column: "ReturnedEventId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceSettingChanges_CompanyId_Key_Status_DecidedAt",
                table: "FinanceSettingChanges",
                columns: new[] { "CompanyId", "Key", "Status", "DecidedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceSettingChanges_CreatedById",
                table: "FinanceSettingChanges",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceSettingChanges_DecidedById",
                table: "FinanceSettingChanges",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceSettingChanges_OneWaiting",
                table: "FinanceSettingChanges",
                columns: new[] { "CompanyId", "Key" },
                unique: true,
                filter: "\"Status\" = 0");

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

            migrationBuilder.CreateIndex(
                name: "IX_FinanceTaxAccountLabels_AccountId",
                table: "FinanceTaxAccountLabels",
                column: "AccountId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceTaxAccountLabels_CompanyId",
                table: "FinanceTaxAccountLabels",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceTaxCodes_CompanyId_Code_Version",
                table: "FinanceTaxCodes",
                columns: new[] { "CompanyId", "Code", "Version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceTaxCodes_CreatedById",
                table: "FinanceTaxCodes",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceTaxCodes_DecidedById",
                table: "FinanceTaxCodes",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceTaxLines_CodeId",
                table: "FinanceTaxLines",
                column: "CodeId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceTaxLines_CompanyId_DocumentId",
                table: "FinanceTaxLines",
                columns: new[] { "CompanyId", "DocumentId" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceTaxLines_EntryId",
                table: "FinanceTaxLines",
                column: "EntryId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceTaxLines_EntryLineId",
                table: "FinanceTaxLines",
                column: "EntryLineId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceTaxLines_EvidenceById",
                table: "FinanceTaxLines",
                column: "EvidenceById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceTaxLines_PartyId",
                table: "FinanceTaxLines",
                column: "PartyId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceTaxLines_ReversesLineId",
                table: "FinanceTaxLines",
                column: "ReversesLineId",
                filter: "\"ReversesLineId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceTaxParties_CompanyId",
                table: "FinanceTaxParties",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceTaxParties_PartyId",
                table: "FinanceTaxParties",
                column: "PartyId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceTaxPayments_CompanyId",
                table: "FinanceTaxPayments",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceTaxPayments_EntryId",
                table: "FinanceTaxPayments",
                column: "EntryId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceTaxPayments_ReturnId",
                table: "FinanceTaxPayments",
                column: "ReturnId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceTaxReturnLines_PaperId",
                table: "FinanceTaxReturnLines",
                column: "PaperId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceTaxReturnLines_ReturnId",
                table: "FinanceTaxReturnLines",
                column: "ReturnId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceTaxReturnLines_TaxLineId",
                table: "FinanceTaxReturnLines",
                column: "TaxLineId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceTaxReturns_CompanyId_RequestId",
                table: "FinanceTaxReturns",
                columns: new[] { "CompanyId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceTaxReturns_CreatedById",
                table: "FinanceTaxReturns",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceTaxReturns_DecidedById",
                table: "FinanceTaxReturns",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceTaxReturns_EntryId",
                table: "FinanceTaxReturns",
                column: "EntryId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceTaxReturns_OneLivePerMonth",
                table: "FinanceTaxReturns",
                columns: new[] { "CompanyId", "Return", "FromDate" },
                unique: true,
                filter: "\"Status\" <> 2");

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
                name: "FK_FinanceEvents_FinanceBankAccounts_BankAccountId",
                table: "FinanceEvents",
                column: "BankAccountId",
                principalTable: "FinanceBankAccounts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_FinanceAssetChanges_FinanceAssets_AssetId",
                table: "FinanceAssetChanges",
                column: "AssetId",
                principalTable: "FinanceAssets",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_FinanceAssetCountLines_FinanceAssets_AssetId",
                table: "FinanceAssetCountLines",
                column: "AssetId",
                principalTable: "FinanceAssets",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_FinanceAssetMoves_FinanceAssetTerms_TermsId",
                table: "FinanceAssetMoves",
                column: "TermsId",
                principalTable: "FinanceAssetTerms",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_FinanceAssetMoves_FinanceAssets_AssetId",
                table: "FinanceAssetMoves",
                column: "AssetId",
                principalTable: "FinanceAssets",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_FinanceAssets_FinanceAssetTerms_TermsId",
                table: "FinanceAssets",
                column: "TermsId",
                principalTable: "FinanceAssetTerms",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_FinanceExpenseDocuments_FinancePrepaidCosts_PrepaidId",
                table: "FinanceExpenseDocuments",
                column: "PrepaidId",
                principalTable: "FinancePrepaidCosts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_FinanceLeaseChanges_FinanceLeases_LeaseId",
                table: "FinanceLeaseChanges",
                column: "LeaseId",
                principalTable: "FinanceLeases",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_FinanceLeaseMoves_FinanceLeaseTerms_TermsId",
                table: "FinanceLeaseMoves",
                column: "TermsId",
                principalTable: "FinanceLeaseTerms",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_FinanceLeaseMoves_FinanceLeases_LeaseId",
                table: "FinanceLeaseMoves",
                column: "LeaseId",
                principalTable: "FinanceLeases",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_FinanceLeases_FinanceLeaseTerms_TermsId",
                table: "FinanceLeases",
                column: "TermsId",
                principalTable: "FinanceLeaseTerms",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql(FinanceSettingSchema.Up);
            migrationBuilder.Sql(FinanceTaxSchema.Up);
            migrationBuilder.Sql(FinanceBankSchema.Up);
            migrationBuilder.Sql(FinancePaymentSetupSchema.Up);
            migrationBuilder.Sql(FinanceExpenseSchema.Up);
            migrationBuilder.Sql(FinanceAssetSchema.Up);
            migrationBuilder.Sql(FinancePayrollSchema.Up);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(FinanceAssetSchema.Down);
            migrationBuilder.Sql(FinancePaymentSetupSchema.Down);
            migrationBuilder.Sql(FinanceBankSchema.Down);
            migrationBuilder.Sql(FinanceTaxSchema.Down);
            migrationBuilder.Sql(FinanceSettingSchema.Down);

            migrationBuilder.DropForeignKey(
                name: "FK_FinanceEvents_FinanceBankAccounts_BankAccountId",
                table: "FinanceEvents");

            migrationBuilder.DropForeignKey(
                name: "FK_FinanceAssetTerms_FinanceAssets_AssetId",
                table: "FinanceAssetTerms");

            migrationBuilder.DropForeignKey(
                name: "FK_FinanceLeases_FinanceAssets_AssetId",
                table: "FinanceLeases");

            migrationBuilder.DropForeignKey(
                name: "FK_FinanceLeases_FinanceAssetClasses_ClassId",
                table: "FinanceLeases");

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

            migrationBuilder.DropForeignKey(
                name: "FK_FinanceLeaseTerms_FinanceLeases_LeaseId",
                table: "FinanceLeaseTerms");

            migrationBuilder.DropTable(
                name: "FinanceAssetCountLines");

            migrationBuilder.DropTable(
                name: "FinanceAssetMoves");

            migrationBuilder.DropTable(
                name: "FinanceAssetRules");

            migrationBuilder.DropTable(
                name: "FinanceAssetRuns");

            migrationBuilder.DropTable(
                name: "FinanceAssetTaxItems");

            migrationBuilder.DropTable(
                name: "FinanceAssetTaxYears");

            migrationBuilder.DropTable(
                name: "FinanceBankMatchLines");

            migrationBuilder.DropTable(
                name: "FinanceBankReconciliations");

            migrationBuilder.DropTable(
                name: "FinanceExpenseMoves");

            migrationBuilder.DropTable(
                name: "FinanceExpenseSettings");

            migrationBuilder.DropTable(
                name: "FinanceLeaseChanges");

            migrationBuilder.DropTable(
                name: "FinanceLeaseMoves");

            migrationBuilder.DropTable(
                name: "FinanceMoneyRequests");

            migrationBuilder.DropTable(
                name: "FinancePayDepartments");

            migrationBuilder.DropTable(
                name: "FinancePayItems");

            migrationBuilder.DropTable(
                name: "FinancePaymentHolds");

            migrationBuilder.DropTable(
                name: "FinancePaymentItems");

            migrationBuilder.DropTable(
                name: "FinancePaymentSettings");

            migrationBuilder.DropTable(
                name: "FinancePayrollGroupChanges");

            migrationBuilder.DropTable(
                name: "FinancePayrolls");

            migrationBuilder.DropTable(
                name: "FinanceReceipts");

            migrationBuilder.DropTable(
                name: "FinanceSettingChanges");

            migrationBuilder.DropTable(
                name: "FinanceStaffProvisions");

            migrationBuilder.DropTable(
                name: "FinanceTaxAccountLabels");

            migrationBuilder.DropTable(
                name: "FinanceTaxParties");

            migrationBuilder.DropTable(
                name: "FinanceTaxPayments");

            migrationBuilder.DropTable(
                name: "FinanceTaxReturnLines");

            migrationBuilder.DropTable(
                name: "FinanceAssetCounts");

            migrationBuilder.DropTable(
                name: "FinanceAssetChanges");

            migrationBuilder.DropTable(
                name: "FinanceBankMatches");

            migrationBuilder.DropTable(
                name: "FinanceBankStatementLines");

            migrationBuilder.DropTable(
                name: "FinancePayments");

            migrationBuilder.DropTable(
                name: "FinanceIncomeTaxPapers");

            migrationBuilder.DropTable(
                name: "FinanceTaxLines");

            migrationBuilder.DropTable(
                name: "FinanceTaxReturns");

            migrationBuilder.DropTable(
                name: "FinanceBankStatements");

            migrationBuilder.DropTable(
                name: "FinancePartyBankDetails");

            migrationBuilder.DropTable(
                name: "FinancePaymentRuns");

            migrationBuilder.DropTable(
                name: "FinanceTaxCodes");

            migrationBuilder.DropTable(
                name: "FinancePaymentFileSetups");

            migrationBuilder.DropTable(
                name: "FinanceBankAccounts");

            migrationBuilder.DropTable(
                name: "FinanceAssets");

            migrationBuilder.DropTable(
                name: "FinanceAssetTerms");

            migrationBuilder.DropTable(
                name: "FinanceAssetClasses");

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

            migrationBuilder.DropTable(
                name: "FinanceLeases");

            migrationBuilder.DropTable(
                name: "FinanceLeaseTerms");

            migrationBuilder.DropIndex(
                name: "IX_FinanceEvents_BankAccountId",
                table: "FinanceEvents");

            migrationBuilder.DropColumn(
                name: "BankAccountId",
                table: "FinanceEvents");

            migrationBuilder.DropColumn(
                name: "Taxes",
                table: "FinanceEvents");

            migrationBuilder.DropColumn(
                name: "Register",
                table: "FinanceAccounts");

            // Their triggers go with their tables, so their functions go last.
            migrationBuilder.Sql(FinancePayrollSchema.Down);
            migrationBuilder.Sql(FinanceExpenseSchema.Down);
        }
    }
}
