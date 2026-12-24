using System;
using INFRASTRUCTURE.FinanceLedger;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class AddFinanceRebates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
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

            migrationBuilder.Sql(FinanceRebateSchema.Up);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FinanceRebateChanges");

            migrationBuilder.DropTable(
                name: "FinanceRebateCredits");

            migrationBuilder.DropTable(
                name: "FinanceRebateClaims");

            migrationBuilder.DropTable(
                name: "FinanceRebateAgreements");

            // The triggers go with their tables, so only the functions are left.
            migrationBuilder.Sql(FinanceRebateSchema.Down);
        }
    }
}
