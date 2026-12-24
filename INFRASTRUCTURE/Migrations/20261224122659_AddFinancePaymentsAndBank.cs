using System;
using INFRASTRUCTURE.FinanceLedger;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class AddFinancePaymentsAndBank : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "BankAccountId",
                table: "FinanceEvents",
                type: "uuid",
                nullable: true);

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

            migrationBuilder.CreateIndex(
                name: "IX_FinanceEvents_BankAccountId",
                table: "FinanceEvents",
                column: "BankAccountId");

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

            migrationBuilder.AddForeignKey(
                name: "FK_FinanceEvents_FinanceBankAccounts_BankAccountId",
                table: "FinanceEvents",
                column: "BankAccountId",
                principalTable: "FinanceBankAccounts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql(FinanceBankSchema.Up);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(FinanceBankSchema.Down);

            migrationBuilder.DropForeignKey(
                name: "FK_FinanceEvents_FinanceBankAccounts_BankAccountId",
                table: "FinanceEvents");

            migrationBuilder.DropTable(
                name: "FinanceBankMatchLines");

            migrationBuilder.DropTable(
                name: "FinanceBankReconciliations");

            migrationBuilder.DropTable(
                name: "FinancePaymentHolds");

            migrationBuilder.DropTable(
                name: "FinancePaymentItems");

            migrationBuilder.DropTable(
                name: "FinanceReceipts");

            migrationBuilder.DropTable(
                name: "FinanceBankMatches");

            migrationBuilder.DropTable(
                name: "FinanceBankStatementLines");

            migrationBuilder.DropTable(
                name: "FinancePayments");

            migrationBuilder.DropTable(
                name: "FinanceBankStatements");

            migrationBuilder.DropTable(
                name: "FinancePartyBankDetails");

            migrationBuilder.DropTable(
                name: "FinancePaymentRuns");

            migrationBuilder.DropTable(
                name: "FinanceBankAccounts");

            migrationBuilder.DropIndex(
                name: "IX_FinanceEvents_BankAccountId",
                table: "FinanceEvents");

            migrationBuilder.DropColumn(
                name: "BankAccountId",
                table: "FinanceEvents");
        }
    }
}
