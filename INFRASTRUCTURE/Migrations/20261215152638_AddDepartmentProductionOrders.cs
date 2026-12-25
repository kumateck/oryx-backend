using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class AddDepartmentProductionOrders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DepartmentProductionOrders",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    GenerationId = table.Column<Guid>(type: "uuid", nullable: false),
                    GenerationCode = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    DepartmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    LastUpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastDeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DepartmentProductionOrders", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DepartmentProductionOrders_Departments_DepartmentId",
                        column: x => x.DepartmentId,
                        principalTable: "Departments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DepartmentProductionOrders_users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_DepartmentProductionOrders_users_LastDeletedById",
                        column: x => x.LastDeletedById,
                        principalTable: "users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_DepartmentProductionOrders_users_LastUpdatedById",
                        column: x => x.LastUpdatedById,
                        principalTable: "users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "DepartmentProductionOrderDemands",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DepartmentProductionOrderId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductionOrderId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductPackingId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DepartmentProductionOrderDemands", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DepartmentProductionOrderDemands_DepartmentProductionOrders~",
                        column: x => x.DepartmentProductionOrderId,
                        principalTable: "DepartmentProductionOrders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_DepartmentProductionOrderDemands_ProductPackings_ProductPac~",
                        column: x => x.ProductPackingId,
                        principalTable: "ProductPackings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DepartmentProductionOrderDemands_ProductionOrders_Productio~",
                        column: x => x.ProductionOrderId,
                        principalTable: "ProductionOrders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DepartmentProductionOrderDemands_Products_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DepartmentProductionOrderDemands_DepartmentProductionOrderId",
                table: "DepartmentProductionOrderDemands",
                column: "DepartmentProductionOrderId");

            migrationBuilder.CreateIndex(
                name: "IX_DepartmentProductionOrderDemands_ProductId",
                table: "DepartmentProductionOrderDemands",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_DepartmentProductionOrderDemands_ProductionOrderId_ProductI~",
                table: "DepartmentProductionOrderDemands",
                columns: new[] { "ProductionOrderId", "ProductId", "ProductPackingId" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "IX_DepartmentProductionOrderDemands_ProductPackingId",
                table: "DepartmentProductionOrderDemands",
                column: "ProductPackingId");

            migrationBuilder.CreateIndex(
                name: "IX_DepartmentProductionOrders_CreatedById",
                table: "DepartmentProductionOrders",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_DepartmentProductionOrders_DepartmentId",
                table: "DepartmentProductionOrders",
                column: "DepartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_DepartmentProductionOrders_GenerationId",
                table: "DepartmentProductionOrders",
                column: "GenerationId");

            migrationBuilder.CreateIndex(
                name: "IX_DepartmentProductionOrders_LastDeletedById",
                table: "DepartmentProductionOrders",
                column: "LastDeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_DepartmentProductionOrders_LastUpdatedById",
                table: "DepartmentProductionOrders",
                column: "LastUpdatedById");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DepartmentProductionOrderDemands");

            migrationBuilder.DropTable(
                name: "DepartmentProductionOrders");
        }
    }
}
