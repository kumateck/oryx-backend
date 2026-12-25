using System;
using INFRASTRUCTURE.FinanceLedger;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class AddFinanceLoansAndTradeCredit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Funding",
                table: "FinanceAccounts",
                type: "integer",
                nullable: true);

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

            migrationBuilder.Sql(FinanceFundingSchema.Up);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(FinanceFundingSchema.Down);

            migrationBuilder.DropTable(
                name: "FinanceCovenantTests");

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
                name: "FinanceCovenants");

            migrationBuilder.DropTable(
                name: "FinanceFundingDocuments");

            migrationBuilder.DropTable(
                name: "FinanceFundings");

            migrationBuilder.DropTable(
                name: "FinanceFacilities");

            migrationBuilder.DropColumn(
                name: "Funding",
                table: "FinanceAccounts");
        }
    }
}
