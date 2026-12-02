using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class AddExpiredMaterialDisposal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MaterialDisposals",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ShelfMaterialBatchId = table.Column<Guid>(type: "uuid", nullable: false),
                    MaterialBatchId = table.Column<Guid>(type: "uuid", nullable: false),
                    WarehouseId = table.Column<Guid>(type: "uuid", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    MaterialName = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    MaterialCode = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    BatchNumber = table.Column<string>(type: "text", nullable: true),
                    ArNumber = table.Column<string>(type: "text", nullable: true),
                    WarehouseName = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    ShelfName = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    UnitId = table.Column<Guid>(type: "uuid", nullable: false),
                    Unit = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Quantity = table.Column<decimal>(type: "numeric", nullable: false),
                    ExpiredAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    RequestedById = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    RequestReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ReviewedById = table.Column<Guid>(type: "uuid", nullable: true),
                    ReviewedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ReviewReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    DisposedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DisposedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DisposalReference = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MaterialDisposals", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MaterialDisposals_ShelfMaterialBatches_ShelfMaterialBatchId",
                        column: x => x.ShelfMaterialBatchId,
                        principalTable: "ShelfMaterialBatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MaterialDisposals_Kind_DepartmentId_Status",
                table: "MaterialDisposals",
                columns: new[] { "Kind", "DepartmentId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_MaterialDisposals_ShelfMaterialBatchId",
                table: "MaterialDisposals",
                column: "ShelfMaterialBatchId",
                unique: true,
                filter: "\"Status\" IN (0, 1)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MaterialDisposals");
        }
    }
}
