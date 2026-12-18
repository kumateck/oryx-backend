using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class RecalculateWithApprovedFormula : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_LegacyFormulaRepairEvaluations_PinId_InputHash",
                table: "LegacyFormulaRepairEvaluations");

            migrationBuilder.AddColumn<string>(
                name: "BasisHash",
                table: "LegacyFormulaRepairEvaluations",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_LegacyFormulaRepairEvaluations_PinId_InputHash_BasisHash",
                table: "LegacyFormulaRepairEvaluations",
                columns: new[] { "PinId", "InputHash", "BasisHash" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_LegacyFormulaRepairEvaluations_PinId_InputHash_BasisHash",
                table: "LegacyFormulaRepairEvaluations");

            migrationBuilder.DropColumn(
                name: "BasisHash",
                table: "LegacyFormulaRepairEvaluations");

            migrationBuilder.CreateIndex(
                name: "IX_LegacyFormulaRepairEvaluations_PinId_InputHash",
                table: "LegacyFormulaRepairEvaluations",
                columns: new[] { "PinId", "InputHash" },
                unique: true);
        }
    }
}
