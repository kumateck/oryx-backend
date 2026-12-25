using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class AddEhsCertificates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_EhsFiles_OneOwner",
                table: "EhsFiles");

            migrationBuilder.AddColumn<string>(
                name: "DocumentNumber",
                table: "TrainingRecords",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IssuedBy",
                table: "TrainingRecords",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsSafetyCertificate",
                table: "Skills",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "UsuallyIssuedBy",
                table: "Skills",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "TrainingRecordId",
                table: "EhsFiles",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_EhsFiles_TrainingRecordId",
                table: "EhsFiles",
                column: "TrainingRecordId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_EhsFiles_OneOwner",
                table: "EhsFiles",
                sql: "num_nonnulls(\"ReportId\", \"InspectionId\", \"FindingId\", \"ActionId\", \"RegulationId\", \"AssessmentId\", \"LicenceTermId\", \"TrainingRecordId\") = 1");

            migrationBuilder.AddForeignKey(
                name: "FK_EhsFiles_TrainingRecords_TrainingRecordId",
                table: "EhsFiles",
                column: "TrainingRecordId",
                principalTable: "TrainingRecords",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_EhsFiles_TrainingRecords_TrainingRecordId",
                table: "EhsFiles");

            migrationBuilder.DropIndex(
                name: "IX_EhsFiles_TrainingRecordId",
                table: "EhsFiles");

            migrationBuilder.DropCheckConstraint(
                name: "CK_EhsFiles_OneOwner",
                table: "EhsFiles");

            migrationBuilder.DropColumn(
                name: "DocumentNumber",
                table: "TrainingRecords");

            migrationBuilder.DropColumn(
                name: "IssuedBy",
                table: "TrainingRecords");

            migrationBuilder.DropColumn(
                name: "IsSafetyCertificate",
                table: "Skills");

            migrationBuilder.DropColumn(
                name: "UsuallyIssuedBy",
                table: "Skills");

            migrationBuilder.DropColumn(
                name: "TrainingRecordId",
                table: "EhsFiles");

            migrationBuilder.AddCheckConstraint(
                name: "CK_EhsFiles_OneOwner",
                table: "EhsFiles",
                sql: "num_nonnulls(\"ReportId\", \"InspectionId\", \"FindingId\", \"ActionId\", \"RegulationId\", \"AssessmentId\", \"LicenceTermId\") = 1");
        }
    }
}
