using System;
using INFRASTRUCTURE.FinanceLedger;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class AddFinanceTax : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Taxes",
                table: "FinanceEvents",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");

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

            migrationBuilder.Sql(FinanceTaxSchema.Up);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(FinanceTaxSchema.Down);

            migrationBuilder.DropTable(
                name: "FinanceTaxAccountLabels");

            migrationBuilder.DropTable(
                name: "FinanceTaxParties");

            migrationBuilder.DropTable(
                name: "FinanceTaxPayments");

            migrationBuilder.DropTable(
                name: "FinanceTaxReturnLines");

            migrationBuilder.DropTable(
                name: "FinanceIncomeTaxPapers");

            migrationBuilder.DropTable(
                name: "FinanceTaxLines");

            migrationBuilder.DropTable(
                name: "FinanceTaxReturns");

            migrationBuilder.DropTable(
                name: "FinanceTaxCodes");

            migrationBuilder.DropColumn(
                name: "Taxes",
                table: "FinanceEvents");
        }
    }
}
