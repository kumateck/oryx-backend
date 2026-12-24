using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class LinkArdsToSpecifications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ProductSpecificationId",
                table: "ProductAnalyticalRawData",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "MaterialSpecificationId",
                table: "MaterialAnalyticalRawData",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProductAnalyticalRawData_ProductSpecificationId",
                table: "ProductAnalyticalRawData",
                column: "ProductSpecificationId");

            migrationBuilder.CreateIndex(
                name: "IX_MaterialAnalyticalRawData_MaterialSpecificationId",
                table: "MaterialAnalyticalRawData",
                column: "MaterialSpecificationId");

            migrationBuilder.AddForeignKey(
                name: "FK_MaterialAnalyticalRawData_MaterialSpecifications_MaterialSp~",
                table: "MaterialAnalyticalRawData",
                column: "MaterialSpecificationId",
                principalTable: "MaterialSpecifications",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_ProductAnalyticalRawData_ProductSpecifications_ProductSpeci~",
                table: "ProductAnalyticalRawData",
                column: "ProductSpecificationId",
                principalTable: "ProductSpecifications",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            // Link each worksheet to its product stage's or material's specification: first by the number it carried,
            // then, where that number was wrong, by the only specification there is. Ambiguous records stay unlinked.
            // SpecNumber is left as it was, as the record of what each worksheet carried before the link.
            migrationBuilder.Sql("""
            UPDATE "ProductAnalyticalRawData" AS ard SET "ProductSpecificationId" = match.spec
            FROM (
                SELECT a."Id" AS ard, min(s."Id"::text)::uuid AS spec
                FROM "ProductAnalyticalRawData" a
                JOIN "ProductStandardTestProcedures" p ON p."Id" = a."StpId"
                JOIN "ProductSpecifications" s ON s."ProductId" = p."ProductId" AND s."TestStage" = a."Stage" AND s."DeletedAt" IS NULL
                WHERE a."DeletedAt" IS NULL AND a."ProductSpecificationId" IS NULL AND trim(s."SpecificationNumber") = trim(a."SpecNumber")
                GROUP BY a."Id" HAVING count(*) = 1
            ) AS match WHERE match.ard = ard."Id";
            UPDATE "ProductAnalyticalRawData" AS ard SET "ProductSpecificationId" = match.spec
            FROM (
                SELECT a."Id" AS ard, min(s."Id"::text)::uuid AS spec
                FROM "ProductAnalyticalRawData" a
                JOIN "ProductStandardTestProcedures" p ON p."Id" = a."StpId"
                JOIN "ProductSpecifications" s ON s."ProductId" = p."ProductId" AND s."TestStage" = a."Stage" AND s."DeletedAt" IS NULL
                WHERE a."DeletedAt" IS NULL AND a."ProductSpecificationId" IS NULL
                GROUP BY a."Id" HAVING count(*) = 1
            ) AS match WHERE match.ard = ard."Id";
            UPDATE "MaterialAnalyticalRawData" AS ard SET "MaterialSpecificationId" = match.spec
            FROM (
                SELECT a."Id" AS ard, min(s."Id"::text)::uuid AS spec
                FROM "MaterialAnalyticalRawData" a
                JOIN "MaterialStandardTestProcedures" p ON p."Id" = a."StpId"
                JOIN "MaterialSpecifications" s ON s."MaterialId" = p."MaterialId" AND s."DeletedAt" IS NULL
                WHERE a."DeletedAt" IS NULL AND a."MaterialSpecificationId" IS NULL AND trim(s."SpecificationNumber") = trim(a."SpecNumber")
                GROUP BY a."Id" HAVING count(*) = 1
            ) AS match WHERE match.ard = ard."Id";
            UPDATE "MaterialAnalyticalRawData" AS ard SET "MaterialSpecificationId" = match.spec
            FROM (
                SELECT a."Id" AS ard, min(s."Id"::text)::uuid AS spec
                FROM "MaterialAnalyticalRawData" a
                JOIN "MaterialStandardTestProcedures" p ON p."Id" = a."StpId"
                JOIN "MaterialSpecifications" s ON s."MaterialId" = p."MaterialId" AND s."DeletedAt" IS NULL
                WHERE a."DeletedAt" IS NULL AND a."MaterialSpecificationId" IS NULL
                GROUP BY a."Id" HAVING count(*) = 1
            ) AS match WHERE match.ard = ard."Id";
            """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_MaterialAnalyticalRawData_MaterialSpecifications_MaterialSp~",
                table: "MaterialAnalyticalRawData");

            migrationBuilder.DropForeignKey(
                name: "FK_ProductAnalyticalRawData_ProductSpecifications_ProductSpeci~",
                table: "ProductAnalyticalRawData");

            migrationBuilder.DropIndex(
                name: "IX_ProductAnalyticalRawData_ProductSpecificationId",
                table: "ProductAnalyticalRawData");

            migrationBuilder.DropIndex(
                name: "IX_MaterialAnalyticalRawData_MaterialSpecificationId",
                table: "MaterialAnalyticalRawData");

            migrationBuilder.DropColumn(
                name: "ProductSpecificationId",
                table: "ProductAnalyticalRawData");

            migrationBuilder.DropColumn(
                name: "MaterialSpecificationId",
                table: "MaterialAnalyticalRawData");
        }
    }
}
