using System;
using INFRASTRUCTURE.FinanceLedger;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class AddFinanceOpenItems : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "DueDate",
                table: "FinanceEvents",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PartyKey",
                table: "FinanceEvents",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PartyName",
                table: "FinanceEvents",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Settles",
                table: "FinanceEvents",
                type: "jsonb",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<string>(
                name: "Document",
                table: "FinanceEntryLines",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "DueDate",
                table: "FinanceEntryLines",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "PartyId",
                table: "FinanceEntryLines",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Control",
                table: "FinanceAccounts",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "FinanceMatches",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    LineCount = table.Column<int>(type: "integer", nullable: false),
                    UndoesMatchId = table.Column<Guid>(type: "uuid", nullable: true),
                    EventId = table.Column<Guid>(type: "uuid", nullable: true),
                    ReversalId = table.Column<Guid>(type: "uuid", nullable: true),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceMatches", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceMatches_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceMatches_FinanceEntries_ReversalId",
                        column: x => x.ReversalId,
                        principalTable: "FinanceEntries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceMatches_FinanceEvents_EventId",
                        column: x => x.EventId,
                        principalTable: "FinanceEvents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceMatches_FinanceMatches_UndoesMatchId",
                        column: x => x.UndoesMatchId,
                        principalTable: "FinanceMatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceMatches_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceParties",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    PaymentDays = table.Column<int>(type: "integer", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UpdatedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceParties", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceParties_FinanceCompanies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "FinanceCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceMatchLines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    MatchId = table.Column<Guid>(type: "uuid", nullable: false),
                    EntryLineId = table.Column<Guid>(type: "uuid", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false),
                    CurrencyAmount = table.Column<decimal>(type: "numeric(29,10)", precision: 29, scale: 10, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceMatchLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinanceMatchLines_FinanceEntryLines_EntryLineId",
                        column: x => x.EntryLineId,
                        principalTable: "FinanceEntryLines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceMatchLines_FinanceMatches_MatchId",
                        column: x => x.MatchId,
                        principalTable: "FinanceMatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FinanceEntryLines_PartyId",
                table: "FinanceEntryLines",
                column: "PartyId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceMatches_CompanyId_RequestId",
                table: "FinanceMatches",
                columns: new[] { "CompanyId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceMatches_CreatedById",
                table: "FinanceMatches",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceMatches_EventId",
                table: "FinanceMatches",
                column: "EventId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceMatches_ReversalId",
                table: "FinanceMatches",
                column: "ReversalId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceMatches_UndoesMatchId",
                table: "FinanceMatches",
                column: "UndoesMatchId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceMatchLines_EntryLineId",
                table: "FinanceMatchLines",
                column: "EntryLineId");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceMatchLines_MatchId_EntryLineId",
                table: "FinanceMatchLines",
                columns: new[] { "MatchId", "EntryLineId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceParties_CompanyId_Key",
                table: "FinanceParties",
                columns: new[] { "CompanyId", "Key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceParties_CompanyId_Name",
                table: "FinanceParties",
                columns: new[] { "CompanyId", "Name" });

            migrationBuilder.AddForeignKey(
                name: "FK_FinanceEntryLines_FinanceParties_PartyId",
                table: "FinanceEntryLines",
                column: "PartyId",
                principalTable: "FinanceParties",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql(FinanceOpenItemSchema.Up);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(FinanceOpenItemSchema.Down);

            migrationBuilder.DropForeignKey(
                name: "FK_FinanceEntryLines_FinanceParties_PartyId",
                table: "FinanceEntryLines");

            migrationBuilder.DropTable(
                name: "FinanceMatchLines");

            migrationBuilder.DropTable(
                name: "FinanceParties");

            migrationBuilder.DropTable(
                name: "FinanceMatches");

            migrationBuilder.DropIndex(
                name: "IX_FinanceEntryLines_PartyId",
                table: "FinanceEntryLines");

            migrationBuilder.DropColumn(
                name: "DueDate",
                table: "FinanceEvents");

            migrationBuilder.DropColumn(
                name: "PartyKey",
                table: "FinanceEvents");

            migrationBuilder.DropColumn(
                name: "PartyName",
                table: "FinanceEvents");

            migrationBuilder.DropColumn(
                name: "Settles",
                table: "FinanceEvents");

            migrationBuilder.DropColumn(
                name: "Document",
                table: "FinanceEntryLines");

            migrationBuilder.DropColumn(
                name: "DueDate",
                table: "FinanceEntryLines");

            migrationBuilder.DropColumn(
                name: "PartyId",
                table: "FinanceEntryLines");

            migrationBuilder.DropColumn(
                name: "Control",
                table: "FinanceAccounts");
        }
    }
}
