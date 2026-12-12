using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class RecordSelfAssessmentForOthers : Migration
    {
        /// <summary>Whoever runs the performance cycles may enter a self-assessment for an employee.</summary>
        public static readonly (string Existing, string Granted)[] Grants = [("CanManagePerformanceCycles", "CanRecordSelfAssessment")];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "SelfAssessmentRecordedById",
                table: "PerformanceReviews",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_PerformanceReviews_SelfAssessmentRecordedById",
                table: "PerformanceReviews",
                column: "SelfAssessmentRecordedById");

            migrationBuilder.AddForeignKey(
                name: "FK_PerformanceReviews_users_SelfAssessmentRecordedById",
                table: "PerformanceReviews",
                column: "SelfAssessmentRecordedById",
                principalTable: "users",
                principalColumn: "Id");

            foreach (var (existing, granted) in Grants)
            {
                migrationBuilder.Sql($"""
                    INSERT INTO "roleclaims" ("RoleId", "ClaimType", "ClaimValue")
                    SELECT DISTINCT source."RoleId", 'permission', '{granted}'
                    FROM "roleclaims" source
                    WHERE source."ClaimType" = 'permission' AND source."ClaimValue" = '{existing}'
                      AND NOT EXISTS (
                          SELECT 1 FROM "roleclaims" target
                          WHERE target."RoleId" = source."RoleId" AND target."ClaimType" = 'permission'
                            AND target."ClaimValue" = '{granted}');

                    INSERT INTO "PermissionTypes" ("Id", "Key", "RoleClaimId", "Type")
                    SELECT DISTINCT ON (target."Id", held."Type") gen_random_uuid(), '{granted}', target."Id", held."Type"
                    FROM "roleclaims" source
                    JOIN "PermissionTypes" held ON held."RoleClaimId" = source."Id"
                    JOIN "roleclaims" target ON target."RoleId" = source."RoleId" AND target."ClaimType" = 'permission'
                         AND target."ClaimValue" = '{granted}'
                    WHERE source."ClaimType" = 'permission' AND source."ClaimValue" = '{existing}'
                      AND NOT EXISTS (
                          SELECT 1 FROM "PermissionTypes" current
                          WHERE current."RoleClaimId" = target."Id" AND current."Type" = held."Type");
                    """);
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var (_, granted) in Grants)
            {
                migrationBuilder.Sql($"""
                    DELETE FROM "PermissionTypes" WHERE "Key" = '{granted}';
                    DELETE FROM "roleclaims" WHERE "ClaimType" = 'permission' AND "ClaimValue" = '{granted}';
                    """);
            }

            migrationBuilder.DropForeignKey(
                name: "FK_PerformanceReviews_users_SelfAssessmentRecordedById",
                table: "PerformanceReviews");

            migrationBuilder.DropIndex(
                name: "IX_PerformanceReviews_SelfAssessmentRecordedById",
                table: "PerformanceReviews");

            migrationBuilder.DropColumn(
                name: "SelfAssessmentRecordedById",
                table: "PerformanceReviews");
        }
    }
}
