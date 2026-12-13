using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <summary>
    /// Stages for the documents that are decided on their own page, the two review alerts, and an approval key for a service
    /// provider's proforma invoice. It used the key for creating service purchase orders, so roles holding that get the new one.
    /// </summary>
    public partial class CentralizeRemainingApprovals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DocumentApprovals",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ModelType = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    ModelId = table.Column<Guid>(type: "uuid", nullable: false),
                    Round = table.Column<int>(type: "integer", nullable: false),
                    ApprovalId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: true),
                    RoleId = table.Column<Guid>(type: "uuid", nullable: true),
                    Required = table.Column<bool>(type: "boolean", nullable: false),
                    Order = table.Column<int>(type: "integer", nullable: false),
                    StageStartTime = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    ApprovalTime = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ApprovedById = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ActivatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Comments = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DocumentApprovals", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DocumentApprovals_Approvals_ApprovalId",
                        column: x => x.ApprovalId,
                        principalTable: "Approvals",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DocumentApprovals_roles_RoleId",
                        column: x => x.RoleId,
                        principalTable: "roles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DocumentApprovals_users_ApprovedById",
                        column: x => x.ApprovedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DocumentApprovals_users_UserId",
                        column: x => x.UserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DocumentApprovals_ApprovalId",
                table: "DocumentApprovals",
                column: "ApprovalId");

            migrationBuilder.CreateIndex(
                name: "IX_DocumentApprovals_ApprovedById",
                table: "DocumentApprovals",
                column: "ApprovedById");

            migrationBuilder.CreateIndex(
                name: "IX_DocumentApprovals_ModelType_ModelId_Round_Order",
                table: "DocumentApprovals",
                columns: new[] { "ModelType", "ModelId", "Round", "Order" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DocumentApprovals_RoleId",
                table: "DocumentApprovals",
                column: "RoleId");

            migrationBuilder.CreateIndex(
                name: "IX_DocumentApprovals_UserId",
                table: "DocumentApprovals",
                column: "UserId");

            migrationBuilder.Sql("""
                INSERT INTO "Alerts" ("Id", "Title", "NotificationType", "AlertTypes", "TimeFrame", "IsConfigurable", "IsDisabled", "CreatedAt")
                SELECT gen_random_uuid(), alert.title, alert.type, ARRAY[1], INTERVAL '0', TRUE, FALSE, now()
                FROM (VALUES ('Record waiting for review', 31), ('Record returned for correction', 32)) AS alert (title, type)
                WHERE NOT EXISTS (SELECT 1 FROM "Alerts" WHERE "NotificationType" = alert.type);
                """);
            migrationBuilder.Sql(GrantProductSectionPermissions.Grant("CanApproveServiceProformaInvoice", "CanCreateServicesPurchaseOrder"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DELETE FROM "PermissionTypes" WHERE "Key" = 'CanApproveServiceProformaInvoice';
                DELETE FROM "roleclaims" WHERE "ClaimType" = 'permission' AND "ClaimValue" = 'CanApproveServiceProformaInvoice';
                DELETE FROM "Alerts" WHERE "NotificationType" IN (31, 32);
                """);

            migrationBuilder.DropTable(
                name: "DocumentApprovals");
        }
    }
}
