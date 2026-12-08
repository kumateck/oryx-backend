using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace INFRASTRUCTURE.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261208120000_ScopeStockAdjustmentsToDepartments")]
public sealed class ScopeStockAdjustmentsToDepartments : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>("DepartmentId", "StockAdjustments", type: "uuid", nullable: true);

        // The counted stock gives historical evidence of its owning department. Keep ambiguous counts unassigned.
        migrationBuilder.Sql("""
            WITH line_departments AS (
                SELECT line."StockAdjustmentId",
                    CASE adjustment."TargetType" WHEN 1 THEN shelf_warehouse."DepartmentId"
                         WHEN 2 THEN finished_warehouse."DepartmentId" END AS department_id
                FROM "StockAdjustmentLines" line
                JOIN "StockAdjustments" adjustment ON adjustment."Id" = line."StockAdjustmentId"
                LEFT JOIN "ShelfMaterialBatches" batch ON batch."Id" = line."ShelfMaterialBatchId"
                LEFT JOIN "WarehouseLocationShelves" shelf ON shelf."Id" = batch."WarehouseLocationShelfId"
                LEFT JOIN "WarehouseLocationRacks" rack ON rack."Id" = shelf."WarehouseLocationRackId"
                LEFT JOIN "WarehouseLocations" location ON location."Id" = rack."WarehouseLocationId"
                LEFT JOIN "Warehouses" shelf_warehouse ON shelf_warehouse."Id" = location."WarehouseId"
                LEFT JOIN "FinishedGoodsTransferNotes" note ON note."Id" = line."FinishedGoodsTransferNoteId"
                LEFT JOIN "Warehouses" finished_warehouse ON finished_warehouse."Id" = note."ToWarehouseId"
                WHERE adjustment."TargetType" IN (1, 2) AND line."DeletedAt" IS NULL
            ), single_department AS (
                SELECT "StockAdjustmentId", MIN(department_id::text)::uuid AS department_id
                FROM line_departments
                GROUP BY "StockAdjustmentId"
                HAVING COUNT(*) = COUNT(department_id) AND COUNT(DISTINCT department_id) = 1
            )
            UPDATE "StockAdjustments" adjustment
            SET "DepartmentId" = single_department.department_id
            FROM single_department
            WHERE adjustment."Id" = single_department."StockAdjustmentId";

            UPDATE "StockAdjustments" adjustment
            SET "DepartmentId" = creator."DepartmentId"
            FROM "users" creator
            WHERE adjustment."CreatedById" = creator."Id" AND adjustment."TargetType" = 0;
            """);

        migrationBuilder.CreateIndex("IX_StockAdjustments_DepartmentId", "StockAdjustments", "DepartmentId");
        migrationBuilder.AddForeignKey("FK_StockAdjustments_Departments_DepartmentId", "StockAdjustments", "DepartmentId",
            "Departments", principalColumn: "Id", onDelete: ReferentialAction.Restrict);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey("FK_StockAdjustments_Departments_DepartmentId", "StockAdjustments");
        migrationBuilder.DropIndex("IX_StockAdjustments_DepartmentId", "StockAdjustments");
        migrationBuilder.DropColumn("DepartmentId", "StockAdjustments");
    }
}
