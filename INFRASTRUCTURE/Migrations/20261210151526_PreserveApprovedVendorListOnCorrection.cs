using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class PreserveApprovedVendorListOnCorrection : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ApprovedVendorListLines_ApprovedVendorListId_MaterialId_Man~",
                table: "ApprovedVendorListLines");

            migrationBuilder.AddColumn<string>(
                name: "PendingCorrectionAnnexureNumber",
                table: "ApprovedVendorLists",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsProposedCorrection",
                table: "ApprovedVendorListLines",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "ReviewSubmission",
                table: "ApprovedVendorListApprovals",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.CreateIndex(
                name: "IX_ApprovedVendorListLines_ListMaterialVendor",
                table: "ApprovedVendorListLines",
                columns: new[] { "ApprovedVendorListId", "MaterialId", "ManufacturerId", "SupplierId", "IsProposedCorrection" },
                unique: true,
                filter: "\"DeletedAt\" IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM "ApprovedVendorLists" WHERE "PendingCorrectionAnnexureNumber" IS NOT NULL)
                       OR EXISTS (SELECT 1 FROM "DocumentReviews" WHERE "ModelType" = 'ApprovedVendorList' AND "Submission" > 1) THEN
                        RAISE EXCEPTION 'Preserve the in-place vendor-list correction and its review history before reverting this migration.';
                    END IF;
                END $$;
                """);

            migrationBuilder.DropIndex(
                name: "IX_ApprovedVendorListLines_ListMaterialVendor",
                table: "ApprovedVendorListLines");

            migrationBuilder.DropColumn(
                name: "PendingCorrectionAnnexureNumber",
                table: "ApprovedVendorLists");

            migrationBuilder.DropColumn(
                name: "IsProposedCorrection",
                table: "ApprovedVendorListLines");

            migrationBuilder.DropColumn(
                name: "ReviewSubmission",
                table: "ApprovedVendorListApprovals");

            migrationBuilder.CreateIndex(
                name: "IX_ApprovedVendorListLines_ApprovedVendorListId_MaterialId_Man~",
                table: "ApprovedVendorListLines",
                columns: new[] { "ApprovedVendorListId", "MaterialId", "ManufacturerId", "SupplierId" },
                unique: true,
                filter: "\"DeletedAt\" IS NULL");
        }
    }
}
