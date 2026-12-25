using INFRASTRUCTURE.FinanceLedger;
using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class AddFinanceDailyWorkAndCredit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "FinanceBatchHours",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductionId = table.Column<Guid>(type: "uuid", nullable: false),
                    BatchNumber = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    WorkCentre = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Hours = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceBatchHours", x => x.Id);
                    table.CheckConstraint("CK_FinanceBatchHours_Hours", "\"Hours\" > 0");
                    table.ForeignKey(
                        name: "FK_FinanceBatchHours_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceBatchHours_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceBatchHours_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceCollectionNotes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    PartyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Contact = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Text = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    NextOn = table.Column<DateOnly>(type: "date", nullable: true),
                    PromisedAmount = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: true),
                    CurrencyId = table.Column<Guid>(type: "uuid", nullable: true),
                    PromisedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    CancelledAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CancelledById = table.Column<Guid>(type: "uuid", nullable: true),
                    CancelReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceCollectionNotes", x => x.Id);
                    table.CheckConstraint("CK_FinanceCollectionNotes_Promise", "\"PromisedAmount\" IS NULL AND \"CurrencyId\" IS NULL AND \"PromisedOn\" IS NULL OR \"PromisedAmount\" > 0 AND \"CurrencyId\" IS NOT NULL AND \"PromisedOn\" >= \"Date\"");
                    table.ForeignKey(
                        name: "FK_FinanceCollectionNotes_Currencies_CurrencyId",
                        column: x => x.CurrencyId,
                        principalTable: "Currencies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceCollectionNotes_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceCollectionNotes_FinanceParties_PartyId",
                        column: x => x.PartyId,
                        principalTable: "FinanceParties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceCollectionNotes_users_CancelledById",
                        column: x => x.CancelledById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceCollectionNotes_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceCreditLimits",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    PartyId = table.Column<Guid>(type: "uuid", nullable: false),
                    FromDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: true),
                    CurrencyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceCreditLimits", x => x.Id);
                    table.CheckConstraint("CK_FinanceCreditLimits_Amount", "\"Amount\" IS NULL OR \"Amount\" >= 0");
                    table.ForeignKey(
                        name: "FK_FinanceCreditLimits_Currencies_CurrencyId",
                        column: x => x.CurrencyId,
                        principalTable: "Currencies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceCreditLimits_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceCreditLimits_FinanceParties_PartyId",
                        column: x => x.PartyId,
                        principalTable: "FinanceParties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceCreditLimits_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceCreditLimits_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceCreditReleases",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    PartyId = table.Column<Guid>(type: "uuid", nullable: false),
                    UntilDate = table.Column<DateOnly>(type: "date", nullable: false),
                    UpTo = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: true),
                    CurrencyId = table.Column<Guid>(type: "uuid", nullable: true),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    EndedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    EndedById = table.Column<Guid>(type: "uuid", nullable: true),
                    EndReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceCreditReleases", x => x.Id);
                    table.CheckConstraint("CK_FinanceCreditReleases_UpTo", "\"UpTo\" IS NULL AND \"CurrencyId\" IS NULL OR \"UpTo\" > 0 AND \"CurrencyId\" IS NOT NULL");
                    table.ForeignKey(
                        name: "FK_FinanceCreditReleases_Currencies_CurrencyId",
                        column: x => x.CurrencyId,
                        principalTable: "Currencies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceCreditReleases_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceCreditReleases_FinanceParties_PartyId",
                        column: x => x.PartyId,
                        principalTable: "FinanceParties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceCreditReleases_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceCreditReleases_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceCreditReleases_users_EndedById",
                        column: x => x.EndedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceCreditRules",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    FromDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Action = table.Column<int>(type: "integer", nullable: false),
                    LateDays = table.Column<int>(type: "integer", nullable: false),
                    CountDelivered = table.Column<bool>(type: "boolean", nullable: false),
                    CountOrders = table.Column<bool>(type: "boolean", nullable: false),
                    NeedsLimit = table.Column<bool>(type: "boolean", nullable: false),
                    DisputedOutOfHolds = table.Column<bool>(type: "boolean", nullable: false),
                    DisputedOutOfReminders = table.Column<bool>(type: "boolean", nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceCreditRules", x => x.Id);
                    table.CheckConstraint("CK_FinanceCreditRules_Values", "\"LateDays\" BETWEEN 0 AND 365 AND \"Action\" BETWEEN 0 AND 2");
                    table.ForeignKey(
                        name: "FK_FinanceCreditRules_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceCreditRules_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceCreditRules_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceDailyChecks",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Day = table.Column<DateOnly>(type: "date", nullable: false),
                    RanAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    RanById = table.Column<Guid>(type: "uuid", nullable: true),
                    Compared = table.Column<int>(type: "integer", nullable: false),
                    More = table.Column<bool>(type: "boolean", nullable: false),
                    Findings = table.Column<string>(type: "jsonb", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceDailyChecks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceDailyChecks_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceDailyChecks_users_RanById",
                        column: x => x.RanById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceDailyFacts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Area = table.Column<int>(type: "integer", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    SourceId = table.Column<Guid>(type: "uuid", nullable: false),
                    SubjectId = table.Column<Guid>(type: "uuid", nullable: true),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Reference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Says = table.Column<string>(type: "jsonb", nullable: false),
                    AddedLate = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    NextAttemptAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Facts = table.Column<string>(type: "jsonb", nullable: true),
                    SettledAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    SettledById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceDailyFacts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceDailyFacts_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceDailyFacts_users_SettledById",
                        column: x => x.SettledById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceDailyLinks",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Area = table.Column<int>(type: "integer", nullable: false),
                    FromDate = table.Column<DateOnly>(type: "date", nullable: false),
                    SwitchedOnAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    SwitchedOnById = table.Column<Guid>(type: "uuid", nullable: false),
                    SwitchedOffAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    SwitchedOffById = table.Column<Guid>(type: "uuid", nullable: true),
                    SwitchOffReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceDailyLinks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceDailyLinks_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceDailyLinks_users_SwitchedOffById",
                        column: x => x.SwitchedOffById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceDailyLinks_users_SwitchedOnById",
                        column: x => x.SwitchedOnById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceDisputes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    PartyId = table.Column<Guid>(type: "uuid", nullable: false),
                    EntryLineId = table.Column<Guid>(type: "uuid", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    CurrencyId = table.Column<Guid>(type: "uuid", nullable: false),
                    OpenedOn = table.Column<DateOnly>(type: "date", nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    Outcome = table.Column<int>(type: "integer", nullable: true),
                    OutcomeText = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    SettledOn = table.Column<DateOnly>(type: "date", nullable: true),
                    SettledAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    SettledById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceDisputes", x => x.Id);
                    table.CheckConstraint("CK_FinanceDisputes_Amount", "\"Amount\" > 0 AND (\"Status\" = 0) = (\"Outcome\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_FinanceDisputes_Currencies_CurrencyId",
                        column: x => x.CurrencyId,
                        principalTable: "Currencies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceDisputes_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceDisputes_FinanceEntryLines_EntryLineId",
                        column: x => x.EntryLineId,
                        principalTable: "FinanceEntryLines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceDisputes_FinanceParties_PartyId",
                        column: x => x.PartyId,
                        principalTable: "FinanceParties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceDisputes_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceDisputes_users_OwnerId",
                        column: x => x.OwnerId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceDisputes_users_SettledById",
                        column: x => x.SettledById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceLossRates",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    FromDate = table.Column<DateOnly>(type: "date", nullable: false),
                    NotDue = table.Column<decimal>(type: "numeric(7,4)", precision: 7, scale: 4, nullable: false),
                    Days1To30 = table.Column<decimal>(type: "numeric(7,4)", precision: 7, scale: 4, nullable: false),
                    Days31To60 = table.Column<decimal>(type: "numeric(7,4)", precision: 7, scale: 4, nullable: false),
                    Days61To90 = table.Column<decimal>(type: "numeric(7,4)", precision: 7, scale: 4, nullable: false),
                    Over90 = table.Column<decimal>(type: "numeric(7,4)", precision: 7, scale: 4, nullable: false),
                    Basis = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceLossRates", x => x.Id);
                    table.CheckConstraint("CK_FinanceLossRates_Rising", "\"NotDue\" >= 0 AND \"NotDue\" <= \"Days1To30\" AND \"Days1To30\" <= \"Days31To60\" AND \"Days31To60\" <= \"Days61To90\" AND \"Days61To90\" <= \"Over90\" AND \"Over90\" <= 100");
                    table.ForeignKey(
                        name: "FK_FinanceLossRates_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceLossRates_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceLossRates_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceReminderLevels",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Level = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    DaysLate = table.Column<int>(type: "integer", nullable: false),
                    Subject = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Body = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    InUse = table.Column<bool>(type: "boolean", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedById = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceReminderLevels", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceReminderLevels_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceReminderLevels_users_UpdatedById",
                        column: x => x.UpdatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceReminders",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    PartyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Level = table.Column<int>(type: "integer", nullable: false),
                    LevelName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Subject = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Body = table.Column<string>(type: "character varying(8000)", maxLength: 8000, nullable: false),
                    Items = table.Column<string>(type: "jsonb", nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    SentOn = table.Column<DateOnly>(type: "date", nullable: true),
                    SentHow = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ClosedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ClosedById = table.Column<Guid>(type: "uuid", nullable: true),
                    CancelReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceReminders", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceReminders_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceReminders_FinanceParties_PartyId",
                        column: x => x.PartyId,
                        principalTable: "FinanceParties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceReminders_users_ClosedById",
                        column: x => x.ClosedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceReminders_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceWriteOffs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    PartyId = table.Column<Guid>(type: "uuid", nullable: false),
                    EntryLineId = table.Column<Guid>(type: "uuid", nullable: false),
                    Document = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    CurrencyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    EventId = table.Column<Guid>(type: "uuid", nullable: true),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceWriteOffs", x => x.Id);
                    table.CheckConstraint("CK_FinanceWriteOffs_Amount", "\"Amount\" > 0");
                    table.ForeignKey(
                        name: "FK_FinanceWriteOffs_Currencies_CurrencyId",
                        column: x => x.CurrencyId,
                        principalTable: "Currencies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceWriteOffs_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceWriteOffs_FinanceEntryLines_EntryLineId",
                        column: x => x.EntryLineId,
                        principalTable: "FinanceEntryLines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceWriteOffs_FinanceEvents_EventId",
                        column: x => x.EventId,
                        principalTable: "FinanceEvents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceWriteOffs_FinanceParties_PartyId",
                        column: x => x.PartyId,
                        principalTable: "FinanceParties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceWriteOffs_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceWriteOffs_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceCreditChecks",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    PartyId = table.Column<Guid>(type: "uuid", nullable: true),
                    Customer = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Document = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    DocumentId = table.Column<Guid>(type: "uuid", nullable: false),
                    CheckedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Outcome = table.Column<int>(type: "integer", nullable: false),
                    ReleaseId = table.Column<Guid>(type: "uuid", nullable: true),
                    Detail = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceCreditChecks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceCreditChecks_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceCreditChecks_FinanceCreditReleases_ReleaseId",
                        column: x => x.ReleaseId,
                        principalTable: "FinanceCreditReleases",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceCreditChecks_FinanceParties_PartyId",
                        column: x => x.PartyId,
                        principalTable: "FinanceParties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceLossRuns",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    RatesId = table.Column<Guid>(type: "uuid", nullable: false),
                    Rows = table.Column<string>(type: "jsonb", nullable: true),
                    Needed = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    Held = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    EventId = table.Column<Guid>(type: "uuid", nullable: true),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceLossRuns", x => x.Id);
                    table.CheckConstraint("CK_FinanceLossRuns_Needed", "\"Needed\" >= 0");
                    table.ForeignKey(
                        name: "FK_FinanceLossRuns_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceLossRuns_FinanceEvents_EventId",
                        column: x => x.EventId,
                        principalTable: "FinanceEvents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceLossRuns_FinanceLossRates_RatesId",
                        column: x => x.RatesId,
                        principalTable: "FinanceLossRates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceLossRuns_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceLossRuns_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceWriteOffRecoveries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    WriteOffId = table.Column<Guid>(type: "uuid", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    EventId = table.Column<Guid>(type: "uuid", nullable: true),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecidedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceWriteOffRecoveries", x => x.Id);
                    table.CheckConstraint("CK_FinanceWriteOffRecoveries_Amount", "\"Amount\" > 0");
                    table.ForeignKey(
                        name: "FK_FinanceWriteOffRecoveries_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceWriteOffRecoveries_FinanceEvents_EventId",
                        column: x => x.EventId,
                        principalTable: "FinanceEvents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceWriteOffRecoveries_FinanceWriteOffs_WriteOffId",
                        column: x => x.WriteOffId,
                        principalTable: "FinanceWriteOffs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceWriteOffRecoveries_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceWriteOffRecoveries_users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceBatchHours_CompanyId_Status_Date",
                table: "FinanceBatchHours",
                columns: new[] { "CompanyId", "Status", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceBatchHours_CreatedById",
                table: "FinanceBatchHours",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceBatchHours_DecidedById",
                table: "FinanceBatchHours",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceCollectionNotes_CancelledById",
                table: "FinanceCollectionNotes",
                column: "CancelledById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceCollectionNotes_CompanyId_PartyId_Date",
                table: "FinanceCollectionNotes",
                columns: new[] { "CompanyId", "PartyId", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceCollectionNotes_CompanyId_RequestId",
                table: "FinanceCollectionNotes",
                columns: new[] { "CompanyId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceCollectionNotes_CreatedById",
                table: "FinanceCollectionNotes",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceCollectionNotes_CurrencyId",
                table: "FinanceCollectionNotes",
                column: "CurrencyId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceCollectionNotes_PartyId",
                table: "FinanceCollectionNotes",
                column: "PartyId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceCreditChecks_CompanyId_CheckedAt",
                table: "FinanceCreditChecks",
                columns: new[] { "CompanyId", "CheckedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceCreditChecks_PartyId",
                table: "FinanceCreditChecks",
                column: "PartyId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceCreditChecks_ReleaseId",
                table: "FinanceCreditChecks",
                column: "ReleaseId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceCreditLimits_CompanyId_PartyId_FromDate",
                table: "FinanceCreditLimits",
                columns: new[] { "CompanyId", "PartyId", "FromDate" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceCreditLimits_CompanyId_RequestId",
                table: "FinanceCreditLimits",
                columns: new[] { "CompanyId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceCreditLimits_CreatedById",
                table: "FinanceCreditLimits",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceCreditLimits_CurrencyId",
                table: "FinanceCreditLimits",
                column: "CurrencyId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceCreditLimits_DecidedById",
                table: "FinanceCreditLimits",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceCreditLimits_OneWaiting",
                table: "FinanceCreditLimits",
                column: "PartyId",
                unique: true,
                filter: "\"Status\" = 0");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceCreditReleases_CompanyId_PartyId_UntilDate",
                table: "FinanceCreditReleases",
                columns: new[] { "CompanyId", "PartyId", "UntilDate" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceCreditReleases_CompanyId_RequestId",
                table: "FinanceCreditReleases",
                columns: new[] { "CompanyId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceCreditReleases_CreatedById",
                table: "FinanceCreditReleases",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceCreditReleases_CurrencyId",
                table: "FinanceCreditReleases",
                column: "CurrencyId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceCreditReleases_DecidedById",
                table: "FinanceCreditReleases",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceCreditReleases_EndedById",
                table: "FinanceCreditReleases",
                column: "EndedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceCreditReleases_OneWaiting",
                table: "FinanceCreditReleases",
                column: "PartyId",
                unique: true,
                filter: "\"Status\" = 0");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceCreditRules_CompanyId_FromDate",
                table: "FinanceCreditRules",
                columns: new[] { "CompanyId", "FromDate" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceCreditRules_CreatedById",
                table: "FinanceCreditRules",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceCreditRules_DecidedById",
                table: "FinanceCreditRules",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceCreditRules_OneWaiting",
                table: "FinanceCreditRules",
                column: "CompanyId",
                unique: true,
                filter: "\"Status\" = 0");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceDailyChecks_CompanyId_RanAt",
                table: "FinanceDailyChecks",
                columns: new[] { "CompanyId", "RanAt" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceDailyChecks_OneEachNight",
                table: "FinanceDailyChecks",
                columns: new[] { "CompanyId", "Day" },
                unique: true,
                filter: "\"RanById\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceDailyChecks_RanById",
                table: "FinanceDailyChecks",
                column: "RanById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceDailyFacts_CompanyId_Kind_SourceId",
                table: "FinanceDailyFacts",
                columns: new[] { "CompanyId", "Kind", "SourceId" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceDailyFacts_CompanyId_Status_Date",
                table: "FinanceDailyFacts",
                columns: new[] { "CompanyId", "Status", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceDailyFacts_Due",
                table: "FinanceDailyFacts",
                column: "NextAttemptAt",
                filter: "\"Status\" = 0");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceDailyFacts_SettledById",
                table: "FinanceDailyFacts",
                column: "SettledById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceDailyFacts_SubjectId",
                table: "FinanceDailyFacts",
                column: "SubjectId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceDailyLinks_CompanyId_Area",
                table: "FinanceDailyLinks",
                columns: new[] { "CompanyId", "Area" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceDailyLinks_OneLivePerArea",
                table: "FinanceDailyLinks",
                column: "Area",
                unique: true,
                filter: "\"SwitchedOffAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceDailyLinks_SwitchedOffById",
                table: "FinanceDailyLinks",
                column: "SwitchedOffById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceDailyLinks_SwitchedOnById",
                table: "FinanceDailyLinks",
                column: "SwitchedOnById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceDisputes_CompanyId_RequestId",
                table: "FinanceDisputes",
                columns: new[] { "CompanyId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceDisputes_CompanyId_Status_OpenedOn",
                table: "FinanceDisputes",
                columns: new[] { "CompanyId", "Status", "OpenedOn" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceDisputes_CreatedById",
                table: "FinanceDisputes",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceDisputes_CurrencyId",
                table: "FinanceDisputes",
                column: "CurrencyId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceDisputes_OneOpen",
                table: "FinanceDisputes",
                column: "EntryLineId",
                unique: true,
                filter: "\"Status\" = 0");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceDisputes_OwnerId",
                table: "FinanceDisputes",
                column: "OwnerId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceDisputes_PartyId",
                table: "FinanceDisputes",
                column: "PartyId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceDisputes_SettledById",
                table: "FinanceDisputes",
                column: "SettledById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceLossRates_CompanyId_FromDate",
                table: "FinanceLossRates",
                columns: new[] { "CompanyId", "FromDate" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceLossRates_CreatedById",
                table: "FinanceLossRates",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceLossRates_DecidedById",
                table: "FinanceLossRates",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceLossRates_OneWaiting",
                table: "FinanceLossRates",
                column: "CompanyId",
                unique: true,
                filter: "\"Status\" = 0");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceLossRuns_CompanyId_Date",
                table: "FinanceLossRuns",
                columns: new[] { "CompanyId", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceLossRuns_CompanyId_RequestId",
                table: "FinanceLossRuns",
                columns: new[] { "CompanyId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceLossRuns_CreatedById",
                table: "FinanceLossRuns",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceLossRuns_DecidedById",
                table: "FinanceLossRuns",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceLossRuns_EventId",
                table: "FinanceLossRuns",
                column: "EventId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceLossRuns_OneWaiting",
                table: "FinanceLossRuns",
                column: "CompanyId",
                unique: true,
                filter: "\"Status\" = 0");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceLossRuns_RatesId",
                table: "FinanceLossRuns",
                column: "RatesId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceReminderLevels_CompanyId_Level",
                table: "FinanceReminderLevels",
                columns: new[] { "CompanyId", "Level" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceReminderLevels_UpdatedById",
                table: "FinanceReminderLevels",
                column: "UpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceReminders_ClosedById",
                table: "FinanceReminders",
                column: "ClosedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceReminders_CompanyId_PartyId",
                table: "FinanceReminders",
                columns: new[] { "CompanyId", "PartyId" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceReminders_CompanyId_RequestId",
                table: "FinanceReminders",
                columns: new[] { "CompanyId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceReminders_CreatedById",
                table: "FinanceReminders",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceReminders_OnePrepared",
                table: "FinanceReminders",
                column: "PartyId",
                unique: true,
                filter: "\"Status\" = 0");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceWriteOffRecoveries_CompanyId_RequestId",
                table: "FinanceWriteOffRecoveries",
                columns: new[] { "CompanyId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceWriteOffRecoveries_CreatedById",
                table: "FinanceWriteOffRecoveries",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceWriteOffRecoveries_DecidedById",
                table: "FinanceWriteOffRecoveries",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceWriteOffRecoveries_EventId",
                table: "FinanceWriteOffRecoveries",
                column: "EventId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceWriteOffRecoveries_WriteOffId",
                table: "FinanceWriteOffRecoveries",
                column: "WriteOffId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceWriteOffs_CompanyId_PartyId",
                table: "FinanceWriteOffs",
                columns: new[] { "CompanyId", "PartyId" });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceWriteOffs_CompanyId_RequestId",
                table: "FinanceWriteOffs",
                columns: new[] { "CompanyId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceWriteOffs_CreatedById",
                table: "FinanceWriteOffs",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceWriteOffs_CurrencyId",
                table: "FinanceWriteOffs",
                column: "CurrencyId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceWriteOffs_DecidedById",
                table: "FinanceWriteOffs",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceWriteOffs_EventId",
                table: "FinanceWriteOffs",
                column: "EventId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceWriteOffs_OneWaiting",
                table: "FinanceWriteOffs",
                column: "EntryLineId",
                unique: true,
                filter: "\"Status\" = 0");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceWriteOffs_PartyId",
                table: "FinanceWriteOffs",
                column: "PartyId");

            migrationBuilder.Sql(FinanceDailySchema.Up);
            migrationBuilder.Sql(FinanceCreditSchema.Up);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(FinanceCreditSchema.Down);
            migrationBuilder.DropTable(
                name: "FinanceBatchHours");

            migrationBuilder.DropTable(
                name: "FinanceCollectionNotes");

            migrationBuilder.DropTable(
                name: "FinanceCreditChecks");

            migrationBuilder.DropTable(
                name: "FinanceCreditLimits");

            migrationBuilder.DropTable(
                name: "FinanceCreditRules");

            migrationBuilder.DropTable(
                name: "FinanceDailyChecks");

            migrationBuilder.DropTable(
                name: "FinanceDailyFacts");

            migrationBuilder.DropTable(
                name: "FinanceDailyLinks");

            migrationBuilder.DropTable(
                name: "FinanceDisputes");

            migrationBuilder.DropTable(
                name: "FinanceLossRuns");

            migrationBuilder.DropTable(
                name: "FinanceReminderLevels");

            migrationBuilder.DropTable(
                name: "FinanceReminders");

            migrationBuilder.DropTable(
                name: "FinanceWriteOffRecoveries");

            migrationBuilder.DropTable(
                name: "FinanceCreditReleases");

            migrationBuilder.DropTable(
                name: "FinanceLossRates");

            migrationBuilder.DropTable(
                name: "FinanceWriteOffs");

            migrationBuilder.Sql(FinanceDailySchema.Down);
        }
    }
}
