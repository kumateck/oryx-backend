using System;
using INFRASTRUCTURE.FinanceLedger;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class AddFinancePaymentSetup : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "FileSetupId",
                table: "FinancePaymentRuns",
                type: "uuid",
                nullable: true);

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

            migrationBuilder.CreateIndex(
                name: "IX_FinancePaymentRuns_FileSetupId",
                table: "FinancePaymentRuns",
                column: "FileSetupId");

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

            migrationBuilder.AddForeignKey(
                name: "FK_FinancePaymentRuns_FinancePaymentFileSetups_FileSetupId",
                table: "FinancePaymentRuns",
                column: "FileSetupId",
                principalTable: "FinancePaymentFileSetups",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql(FinancePaymentSetupSchema.Up);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(FinancePaymentSetupSchema.Down);

            migrationBuilder.DropForeignKey(
                name: "FK_FinancePaymentRuns_FinancePaymentFileSetups_FileSetupId",
                table: "FinancePaymentRuns");

            migrationBuilder.DropTable(
                name: "FinanceMoneyRequests");

            migrationBuilder.DropTable(
                name: "FinancePaymentFileSetups");

            migrationBuilder.DropTable(
                name: "FinancePaymentSettings");

            migrationBuilder.DropIndex(
                name: "IX_FinancePaymentRuns_FileSetupId",
                table: "FinancePaymentRuns");

            migrationBuilder.DropColumn(
                name: "FileSetupId",
                table: "FinancePaymentRuns");
        }
    }
}
