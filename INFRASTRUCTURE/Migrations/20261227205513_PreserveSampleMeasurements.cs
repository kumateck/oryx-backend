using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class PreserveSampleMeasurements : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "SampleAsTaken",
                table: "ProductSamplings",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SampleAsTaken",
                table: "MaterialSamplings",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SampleAsTaken",
                table: "MaterialRetestRequests",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SampleAsTaken",
                table: "ProductSamplings");

            migrationBuilder.DropColumn(
                name: "SampleAsTaken",
                table: "MaterialSamplings");

            migrationBuilder.DropColumn(
                name: "SampleAsTaken",
                table: "MaterialRetestRequests");
        }
    }
}
