using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class AddProductionStepPeopleAndReleaseTests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "CompletedById",
                table: "ProductionActivitySteps",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "StartedById",
                table: "ProductionActivitySteps",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ProductReleaseTestRevisions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductId = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    Intermediate = table.Column<bool>(type: "boolean", nullable: false),
                    Bulk = table.Column<bool>(type: "boolean", nullable: false),
                    Finished = table.Column<bool>(type: "boolean", nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    ChangedById = table.Column<Guid>(type: "uuid", nullable: false),
                    ChangedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductReleaseTestRevisions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ProductReleaseTestRevisions_Products_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProductReleaseTestRevisions_users_ChangedById",
                        column: x => x.ChangedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ProductionActivitySteps_CompletedById",
                table: "ProductionActivitySteps",
                column: "CompletedById");

            migrationBuilder.CreateIndex(
                name: "IX_ProductionActivitySteps_StartedById",
                table: "ProductionActivitySteps",
                column: "StartedById");

            migrationBuilder.CreateIndex(
                name: "IX_ProductReleaseTestRevisions_ChangedById",
                table: "ProductReleaseTestRevisions",
                column: "ChangedById");

            migrationBuilder.CreateIndex(
                name: "IX_ProductReleaseTestRevisions_ProductId_Number",
                table: "ProductReleaseTestRevisions",
                columns: new[] { "ProductId", "Number" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_ProductionActivitySteps_users_CompletedById",
                table: "ProductionActivitySteps",
                column: "CompletedById",
                principalTable: "users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ProductionActivitySteps_users_StartedById",
                table: "ProductionActivitySteps",
                column: "StartedById",
                principalTable: "users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ProductionActivitySteps_users_CompletedById",
                table: "ProductionActivitySteps");

            migrationBuilder.DropForeignKey(
                name: "FK_ProductionActivitySteps_users_StartedById",
                table: "ProductionActivitySteps");

            migrationBuilder.DropTable(
                name: "ProductReleaseTestRevisions");

            migrationBuilder.DropIndex(
                name: "IX_ProductionActivitySteps_CompletedById",
                table: "ProductionActivitySteps");

            migrationBuilder.DropIndex(
                name: "IX_ProductionActivitySteps_StartedById",
                table: "ProductionActivitySteps");

            migrationBuilder.DropColumn(
                name: "CompletedById",
                table: "ProductionActivitySteps");

            migrationBuilder.DropColumn(
                name: "StartedById",
                table: "ProductionActivitySteps");
        }
    }
}
