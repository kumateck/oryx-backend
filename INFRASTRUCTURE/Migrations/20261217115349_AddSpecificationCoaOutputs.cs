using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class AddSpecificationCoaOutputs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SpecificationCoaOutputs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductSpecificationId = table.Column<Guid>(type: "uuid", nullable: true),
                    MaterialSpecificationId = table.Column<Guid>(type: "uuid", nullable: true),
                    FormFieldId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReportedOutputKeysJson = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    ComparedOutputKey = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    ComparedUnit = table.Column<int>(type: "integer", nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    SavedById = table.Column<Guid>(type: "uuid", nullable: false),
                    SavedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SpecificationCoaOutputs", x => x.Id);
                    table.CheckConstraint("CK_SpecificationCoaOutputs_OneSpecification", "(\"MaterialSpecificationId\" IS NULL) <> (\"ProductSpecificationId\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_SpecificationCoaOutputs_FormFields_FormFieldId",
                        column: x => x.FormFieldId,
                        principalTable: "FormFields",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SpecificationCoaOutputs_MaterialSpecifications_MaterialSpec~",
                        column: x => x.MaterialSpecificationId,
                        principalTable: "MaterialSpecifications",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_SpecificationCoaOutputs_ProductSpecifications_ProductSpecif~",
                        column: x => x.ProductSpecificationId,
                        principalTable: "ProductSpecifications",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_SpecificationCoaOutputs_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_SpecificationCoaOutputs_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_SpecificationCoaOutputs_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_SpecificationCoaOutputs_CreatedById",
                table: "SpecificationCoaOutputs",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_SpecificationCoaOutputs_FormFieldId",
                table: "SpecificationCoaOutputs",
                column: "FormFieldId");

            migrationBuilder.CreateIndex(
                name: "IX_SpecificationCoaOutputs_LastDeletedById",
                table: "SpecificationCoaOutputs",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_SpecificationCoaOutputs_LastUpdatedById",
                table: "SpecificationCoaOutputs",
                column: "LastUpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_SpecificationCoaOutputs_MaterialSpecificationId_FormFieldId",
                table: "SpecificationCoaOutputs",
                columns: new[] { "MaterialSpecificationId", "FormFieldId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SpecificationCoaOutputs_ProductSpecificationId_FormFieldId",
                table: "SpecificationCoaOutputs",
                columns: new[] { "ProductSpecificationId", "FormFieldId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SpecificationCoaOutputs");
        }
    }
}
