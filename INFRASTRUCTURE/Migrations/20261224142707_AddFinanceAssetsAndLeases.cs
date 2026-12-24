using System;
using INFRASTRUCTURE.FinanceLedger;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class AddFinanceAssetsAndLeases : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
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

            migrationBuilder.Sql(FinanceAssetSchema.Up);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(FinanceAssetSchema.Down);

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
                name: "FinanceLeaseChanges");

            migrationBuilder.DropTable(
                name: "FinanceLeaseMoves");

            migrationBuilder.DropTable(
                name: "FinanceAssetCounts");

            migrationBuilder.DropTable(
                name: "FinanceAssetChanges");

            migrationBuilder.DropTable(
                name: "FinanceAssets");

            migrationBuilder.DropTable(
                name: "FinanceAssetTerms");

            migrationBuilder.DropTable(
                name: "FinanceAssetClasses");

            migrationBuilder.DropTable(
                name: "FinanceLeases");

            migrationBuilder.DropTable(
                name: "FinanceLeaseTerms");
        }
    }
}
