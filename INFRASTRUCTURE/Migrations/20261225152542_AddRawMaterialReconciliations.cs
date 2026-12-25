using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class AddRawMaterialReconciliations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "RawMaterialReconciliations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductionActivityStepId = table.Column<Guid>(type: "uuid", nullable: false),
                    MaterialId = table.Column<Guid>(type: "uuid", nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric", nullable: false),
                    Unit = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    NumberOfContainers = table.Column<int>(type: "integer", nullable: false),
                    WeightCheckOk = table.Column<bool>(type: "boolean", nullable: true),
                    LabelCheckOk = table.Column<bool>(type: "boolean", nullable: false),
                    DocumentationCheckOk = table.Column<bool>(type: "boolean", nullable: false),
                    TransferredTo = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    Remarks = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ReceivedById = table.Column<Guid>(type: "uuid", nullable: false),
                    ReceivedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    SupervisorId = table.Column<Guid>(type: "uuid", nullable: true),
                    SupervisedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    SentBackReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RawMaterialReconciliations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RawMaterialReconciliations_Materials_MaterialId",
                        column: x => x.MaterialId,
                        principalTable: "Materials",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RawMaterialReconciliations_ProductionActivitySteps_Producti~",
                        column: x => x.ProductionActivityStepId,
                        principalTable: "ProductionActivitySteps",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RawMaterialReconciliations_users_ReceivedById",
                        column: x => x.ReceivedById,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RawMaterialReconciliations_users_SupervisorId",
                        column: x => x.SupervisorId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RawMaterialReconciliations_MaterialId",
                table: "RawMaterialReconciliations",
                column: "MaterialId");

            migrationBuilder.CreateIndex(
                name: "IX_RawMaterialReconciliations_ProductionActivityStepId_Materia~",
                table: "RawMaterialReconciliations",
                columns: new[] { "ProductionActivityStepId", "MaterialId" },
                unique: true,
                filter: "\"Status\" <> 2");

            migrationBuilder.CreateIndex(
                name: "IX_RawMaterialReconciliations_ReceivedById",
                table: "RawMaterialReconciliations",
                column: "ReceivedById");

            migrationBuilder.CreateIndex(
                name: "IX_RawMaterialReconciliations_SupervisorId",
                table: "RawMaterialReconciliations",
                column: "SupervisorId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RawMaterialReconciliations");
        }
    }
}
