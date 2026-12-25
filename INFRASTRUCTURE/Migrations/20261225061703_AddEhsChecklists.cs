using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class AddEhsChecklists : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_EhsHistory_OneRecord",
                table: "EhsHistory");

            migrationBuilder.AddColumn<Guid>(
                name: "ChecklistId",
                table: "EhsInspections",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ChecklistId",
                table: "EhsHistory",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "QuestionId",
                table: "EhsFiles",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "EhsChecklists",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    NameKey = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Active = table.Column<bool>(type: "boolean", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EhsChecklists", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EhsChecklists_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsChecklists_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsChecklists_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "EhsChecklistQuestions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ChecklistId = table.Column<Guid>(type: "uuid", nullable: false),
                    Section = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Text = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Type = table.Column<int>(type: "integer", nullable: false),
                    Options = table.Column<List<string>>(type: "text[]", nullable: true),
                    Required = table.Column<bool>(type: "boolean", nullable: false),
                    Order = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EhsChecklistQuestions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EhsChecklistQuestions_EhsChecklists_ChecklistId",
                        column: x => x.ChecklistId,
                        principalTable: "EhsChecklists",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsChecklistQuestions_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsChecklistQuestions_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsChecklistQuestions_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_EhsInspections_ChecklistId",
                table: "EhsInspections",
                column: "ChecklistId");

            migrationBuilder.CreateIndex(
                name: "IX_EhsHistory_ChecklistId",
                table: "EhsHistory",
                column: "ChecklistId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_EhsHistory_OneRecord",
                table: "EhsHistory",
                sql: "num_nonnulls(\"ReportId\", \"InspectionId\", \"ChecklistId\") = 1");

            migrationBuilder.CreateIndex(
                name: "IX_EhsFiles_QuestionId",
                table: "EhsFiles",
                column: "QuestionId");

            migrationBuilder.CreateIndex(
                name: "IX_EhsChecklistQuestions_ChecklistId_Order",
                table: "EhsChecklistQuestions",
                columns: new[] { "ChecklistId", "Order" });

            migrationBuilder.CreateIndex(
                name: "IX_EhsChecklistQuestions_CreatedById",
                table: "EhsChecklistQuestions",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsChecklistQuestions_LastDeletedById",
                table: "EhsChecklistQuestions",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsChecklistQuestions_LastUpdatedById",
                table: "EhsChecklistQuestions",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsChecklists_CreatedById",
                table: "EhsChecklists",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsChecklists_LastDeletedById",
                table: "EhsChecklists",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsChecklists_LastUpdatedById",
                table: "EhsChecklists",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsChecklists_NameKey",
                table: "EhsChecklists",
                column: "NameKey",
                unique: true,
                filter: "\"DeletedAt\" IS NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_EhsFiles_EhsInspectionQuestions_QuestionId",
                table: "EhsFiles",
                column: "QuestionId",
                principalTable: "EhsInspectionQuestions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_EhsHistory_EhsChecklists_ChecklistId",
                table: "EhsHistory",
                column: "ChecklistId",
                principalTable: "EhsChecklists",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_EhsInspections_EhsChecklists_ChecklistId",
                table: "EhsInspections",
                column: "ChecklistId",
                principalTable: "EhsChecklists",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_EhsFiles_EhsInspectionQuestions_QuestionId",
                table: "EhsFiles");

            migrationBuilder.DropForeignKey(
                name: "FK_EhsHistory_EhsChecklists_ChecklistId",
                table: "EhsHistory");

            migrationBuilder.DropForeignKey(
                name: "FK_EhsInspections_EhsChecklists_ChecklistId",
                table: "EhsInspections");

            migrationBuilder.DropTable(
                name: "EhsChecklistQuestions");

            migrationBuilder.DropTable(
                name: "EhsChecklists");

            migrationBuilder.DropIndex(
                name: "IX_EhsInspections_ChecklistId",
                table: "EhsInspections");

            migrationBuilder.DropIndex(
                name: "IX_EhsHistory_ChecklistId",
                table: "EhsHistory");

            migrationBuilder.DropCheckConstraint(
                name: "CK_EhsHistory_OneRecord",
                table: "EhsHistory");

            migrationBuilder.DropIndex(
                name: "IX_EhsFiles_QuestionId",
                table: "EhsFiles");

            migrationBuilder.DropColumn(
                name: "ChecklistId",
                table: "EhsInspections");

            migrationBuilder.DropColumn(
                name: "ChecklistId",
                table: "EhsHistory");

            migrationBuilder.DropColumn(
                name: "QuestionId",
                table: "EhsFiles");

            migrationBuilder.AddCheckConstraint(
                name: "CK_EhsHistory_OneRecord",
                table: "EhsHistory",
                sql: "(\"ReportId\" IS NULL) <> (\"InspectionId\" IS NULL)");
        }
    }
}
