using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class AddSpecificationAcceptanceLimits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AcceptanceSnapshotJson",
                table: "Responses",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "SpecificationLimitRevisions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    MaterialSpecificationId = table.Column<Guid>(type: "uuid", nullable: true),
                    ProductSpecificationId = table.Column<Guid>(type: "uuid", nullable: true),
                    FormSectionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    LimitsJson = table.Column<string>(type: "text", nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    SavedById = table.Column<Guid>(type: "uuid", nullable: false),
                    SavedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SpecificationLimitRevisions", x => x.Id);
                    table.CheckConstraint("CK_SpecificationLimitRevisions_OneSpecification", "(\"MaterialSpecificationId\" IS NULL) <> (\"ProductSpecificationId\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_SpecificationLimitRevisions_FormSections_FormSectionId",
                        column: x => x.FormSectionId,
                        principalTable: "FormSections",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SpecificationLimitRevisions_MaterialSpecifications_Material~",
                        column: x => x.MaterialSpecificationId,
                        principalTable: "MaterialSpecifications",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SpecificationLimitRevisions_ProductSpecifications_ProductSp~",
                        column: x => x.ProductSpecificationId,
                        principalTable: "ProductSpecifications",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SpecificationLimitRevisions_users_SavedById",
                        column: x => x.SavedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SpecificationLimitRevisions_FormSectionId",
                table: "SpecificationLimitRevisions",
                column: "FormSectionId");

            migrationBuilder.CreateIndex(
                name: "IX_SpecificationLimitRevisions_MaterialSpecificationId_FormSec~",
                table: "SpecificationLimitRevisions",
                columns: new[] { "MaterialSpecificationId", "FormSectionId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SpecificationLimitRevisions_ProductSpecificationId_FormSect~",
                table: "SpecificationLimitRevisions",
                columns: new[] { "ProductSpecificationId", "FormSectionId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SpecificationLimitRevisions_SavedById",
                table: "SpecificationLimitRevisions",
                column: "SavedById");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SpecificationLimitRevisions");

            migrationBuilder.DropColumn(
                name: "AcceptanceSnapshotJson",
                table: "Responses");
        }
    }
}
