using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class AddEhsAudits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_EhsInspections_Status_DueDate",
                table: "EhsInspections");

            // The rule is on at the start, also where the rules were saved before.
            migrationBuilder.AddColumn<bool>(
                name: "AuditorsNotResponsible",
                table: "EhsRules",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<int>(
                name: "Kind",
                table: "EhsInspections",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "Version",
                table: "EhsInspectionQuestions",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "UsedFor",
                table: "EhsChecklists",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "EhsAudits",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    InspectionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Type = table.Column<int>(type: "integer", nullable: false),
                    Scope = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Standard = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    PlannedFrom = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ClosingNotes = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EhsAudits", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EhsAudits_EhsInspections_InspectionId",
                        column: x => x.InspectionId,
                        principalTable: "EhsInspections",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsAudits_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsAudits_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsAudits_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "EhsAuditMembers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AuditId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EhsAuditMembers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EhsAuditMembers_EhsAudits_AuditId",
                        column: x => x.AuditId,
                        principalTable: "EhsAudits",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsAuditMembers_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsAuditMembers_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsAuditMembers_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsAuditMembers_users_UserId",
                        column: x => x.UserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "EhsAuditOutsiders",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AuditId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Organisation = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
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
                    table.PrimaryKey("PK_EhsAuditOutsiders", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EhsAuditOutsiders_EhsAudits_AuditId",
                        column: x => x.AuditId,
                        principalTable: "EhsAudits",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EhsAuditOutsiders_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsAuditOutsiders_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_EhsAuditOutsiders_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_EhsInspections_Kind_Status_DueDate",
                table: "EhsInspections",
                columns: new[] { "Kind", "Status", "DueDate" });

            migrationBuilder.CreateIndex(
                name: "IX_EhsAuditMembers_AuditId_UserId",
                table: "EhsAuditMembers",
                columns: new[] { "AuditId", "UserId" },
                unique: true,
                filter: "\"DeletedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_EhsAuditMembers_CreatedById",
                table: "EhsAuditMembers",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsAuditMembers_LastDeletedById",
                table: "EhsAuditMembers",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsAuditMembers_LastUpdatedById",
                table: "EhsAuditMembers",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsAuditMembers_UserId",
                table: "EhsAuditMembers",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_EhsAuditOutsiders_AuditId",
                table: "EhsAuditOutsiders",
                column: "AuditId");

            migrationBuilder.CreateIndex(
                name: "IX_EhsAuditOutsiders_CreatedById",
                table: "EhsAuditOutsiders",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsAuditOutsiders_LastDeletedById",
                table: "EhsAuditOutsiders",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsAuditOutsiders_LastUpdatedById",
                table: "EhsAuditOutsiders",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsAudits_CreatedById",
                table: "EhsAudits",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsAudits_InspectionId",
                table: "EhsAudits",
                column: "InspectionId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EhsAudits_LastDeletedById",
                table: "EhsAudits",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_EhsAudits_LastUpdatedById",
                table: "EhsAudits",
                column: "LastUpdatedById");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Without its kind an audit would be shown as an inspection to people who may not see it.
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT 1 FROM "EhsInspections" WHERE "Kind" = 1) THEN RAISE EXCEPTION 'EHS audits exist, so this migration cannot be undone.'; END IF; END $$;""");

            migrationBuilder.DropTable(
                name: "EhsAuditMembers");

            migrationBuilder.DropTable(
                name: "EhsAuditOutsiders");

            migrationBuilder.DropTable(
                name: "EhsAudits");

            migrationBuilder.DropIndex(
                name: "IX_EhsInspections_Kind_Status_DueDate",
                table: "EhsInspections");

            migrationBuilder.DropColumn(
                name: "AuditorsNotResponsible",
                table: "EhsRules");

            migrationBuilder.DropColumn(
                name: "Kind",
                table: "EhsInspections");

            migrationBuilder.DropColumn(
                name: "Version",
                table: "EhsInspectionQuestions");

            migrationBuilder.DropColumn(
                name: "UsedFor",
                table: "EhsChecklists");

            migrationBuilder.CreateIndex(
                name: "IX_EhsInspections_Status_DueDate",
                table: "EhsInspections",
                columns: new[] { "Status", "DueDate" });
        }
    }
}
