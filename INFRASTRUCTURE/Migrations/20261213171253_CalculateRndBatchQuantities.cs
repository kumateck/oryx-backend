using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class CalculateRndBatchQuantities : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PrescribedQuantity",
                table: "RndFormulationItems");

            migrationBuilder.AlterColumn<decimal>(
                name: "PrescribedQuantity",
                table: "RndTrialFormulaLines",
                type: "numeric",
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric");

            migrationBuilder.AddColumn<string>(
                name: "PrescribedUnit",
                table: "RndTrialFormulaLines",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PrescribedUnit",
                table: "RndTrialFormulaLines");

            migrationBuilder.AlterColumn<decimal>(
                name: "PrescribedQuantity",
                table: "RndTrialFormulaLines",
                type: "numeric",
                nullable: false,
                defaultValue: 0m,
                oldClrType: typeof(decimal),
                oldType: "numeric",
                oldNullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PrescribedQuantity",
                table: "RndFormulationItems",
                type: "numeric",
                nullable: false,
                defaultValue: 0m);
        }
    }
}
