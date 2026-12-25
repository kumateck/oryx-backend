using System;
using INFRASTRUCTURE.FinanceLedger;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class AddFinanceGroups : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Internal",
                table: "FinanceAccounts",
                type: "integer",
                nullable: true);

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

            migrationBuilder.Sql(FinanceGroupSchema.Up);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FinanceDealingParts");

            migrationBuilder.DropTable(
                name: "FinanceDealingPostings");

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
                name: "FinanceDealings");

            migrationBuilder.DropTable(
                name: "FinanceGroupAccounts");

            migrationBuilder.DropTable(
                name: "FinanceGroups");

            migrationBuilder.DropColumn(
                name: "Internal",
                table: "FinanceAccounts");

            // Their triggers go with their tables, so their functions go last.
            migrationBuilder.Sql(FinanceGroupSchema.Down);
        }
    }
}
