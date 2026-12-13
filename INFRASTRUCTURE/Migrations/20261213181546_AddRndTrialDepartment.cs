using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class AddRndTrialDepartment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // The alerts that carry R&D work to the next person: QC, Production and Quality, and R&D itself.
            // The store is told by the ordinary stock requisition alert.
            migrationBuilder.Sql("""
                INSERT INTO "Alerts" ("Id", "Title", "NotificationType", "AlertTypes", "TimeFrame", "IsConfigurable", "IsDisabled", "CreatedAt")
                SELECT gen_random_uuid(), alert.title, alert.type, ARRAY[1], INTERVAL '0', TRUE, FALSE, now()
                FROM (VALUES ('R&D sample or result waits for QC', 33), ('Draft from R&D waits for a decision', 34), ('Answer to R&D work', 35)) AS alert (title, type)
                WHERE NOT EXISTS (SELECT 1 FROM "Alerts" WHERE "NotificationType" = alert.type);
                -- Reporting captures these tables with deferred triggers. Run them now: a table with waiting triggers cannot be altered.
                SET CONSTRAINTS ALL IMMEDIATE;
                SET CONSTRAINTS ALL DEFERRED;
                """);

            migrationBuilder.AddColumn<Guid>(
                name: "DepartmentId",
                table: "RndTrialBatches",
                type: "uuid",
                nullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "DepartmentId",
                table: "RndProjects",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<Guid>(
                name: "RequisitionId",
                table: "RndMaterialLots",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AlterColumn<Guid>(
                name: "ProductionScheduleProductId",
                table: "MaterialBatchReservedQuantities",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<Guid>(
                name: "RndMaterialLotId",
                table: "MaterialBatchReservedQuantities",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_RndTrialBatches_DepartmentId",
                table: "RndTrialBatches",
                column: "DepartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_RndMaterialLots_RequisitionId",
                table: "RndMaterialLots",
                column: "RequisitionId");

            migrationBuilder.CreateIndex(
                name: "IX_MaterialBatchReservedQuantities_RndMaterialLotId",
                table: "MaterialBatchReservedQuantities",
                column: "RndMaterialLotId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_MaterialBatchReservedQuantities_HeldFor",
                table: "MaterialBatchReservedQuantities",
                sql: "(\"ProductionScheduleProductId\" IS NULL) <> (\"RndMaterialLotId\" IS NULL)");

            migrationBuilder.AddForeignKey(
                name: "FK_MaterialBatchReservedQuantities_RndMaterialLots_RndMaterial~",
                table: "MaterialBatchReservedQuantities",
                column: "RndMaterialLotId",
                principalTable: "RndMaterialLots",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_RndMaterialLots_Requisitions_RequisitionId",
                table: "RndMaterialLots",
                column: "RequisitionId",
                principalTable: "Requisitions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_RndTrialBatches_Departments_DepartmentId",
                table: "RndTrialBatches",
                column: "DepartmentId",
                principalTable: "Departments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The earlier layout has no place for stock held for a trial, and wants a department on every project.
            migrationBuilder.Sql("""
                DELETE FROM "Alerts" WHERE "NotificationType" IN (33, 34, 35);
                DELETE FROM "MaterialBatchReservedQuantities" WHERE "RndMaterialLotId" IS NOT NULL;
                UPDATE "RndProjects" SET "DepartmentId" = (SELECT "Id" FROM "Departments" ORDER BY "Type" = 2 DESC, "CreatedAt" LIMIT 1) WHERE "DepartmentId" IS NULL;
                -- Reporting captures these tables with deferred triggers. Run them now: a table with waiting triggers cannot be altered.
                SET CONSTRAINTS ALL IMMEDIATE;
                SET CONSTRAINTS ALL DEFERRED;
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_MaterialBatchReservedQuantities_RndMaterialLots_RndMaterial~",
                table: "MaterialBatchReservedQuantities");

            migrationBuilder.DropForeignKey(
                name: "FK_RndMaterialLots_Requisitions_RequisitionId",
                table: "RndMaterialLots");

            migrationBuilder.DropForeignKey(
                name: "FK_RndTrialBatches_Departments_DepartmentId",
                table: "RndTrialBatches");

            migrationBuilder.DropIndex(
                name: "IX_RndTrialBatches_DepartmentId",
                table: "RndTrialBatches");

            migrationBuilder.DropIndex(
                name: "IX_RndMaterialLots_RequisitionId",
                table: "RndMaterialLots");

            migrationBuilder.DropIndex(
                name: "IX_MaterialBatchReservedQuantities_RndMaterialLotId",
                table: "MaterialBatchReservedQuantities");

            migrationBuilder.DropCheckConstraint(
                name: "CK_MaterialBatchReservedQuantities_HeldFor",
                table: "MaterialBatchReservedQuantities");

            migrationBuilder.DropColumn(
                name: "DepartmentId",
                table: "RndTrialBatches");

            migrationBuilder.DropColumn(
                name: "RequisitionId",
                table: "RndMaterialLots");

            migrationBuilder.DropColumn(
                name: "RndMaterialLotId",
                table: "MaterialBatchReservedQuantities");

            migrationBuilder.AlterColumn<Guid>(
                name: "DepartmentId",
                table: "RndProjects",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "ProductionScheduleProductId",
                table: "MaterialBatchReservedQuantities",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }
    }
}
