using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <inheritdoc />
    public partial class AddProductPackingRevisions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "CurrentRevisionNumber",
                table: "ProductPackings",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.CreateTable(
                name: "ProductPackingRevisions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductPackingId = table.Column<Guid>(type: "uuid", nullable: false),
                    RevisionNumber = table.Column<int>(type: "integer", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: true),
                    Description = table.Column<string>(type: "text", nullable: true),
                    PackPerShipper = table.Column<int>(type: "integer", nullable: false),
                    BasePackingUomId = table.Column<Guid>(type: "uuid", nullable: true),
                    BasePackingUomName = table.Column<string>(type: "text", nullable: true),
                    BasePackingUomSymbol = table.Column<string>(type: "text", nullable: true),
                    BasePackingQuantity = table.Column<decimal>(type: "numeric", nullable: false),
                    ExpectedYield = table.Column<decimal>(type: "numeric", nullable: false),
                    IsDefault = table.Column<bool>(type: "boolean", nullable: false),
                    UnitRows = table.Column<string>(type: "jsonb", nullable: false),
                    UnitsPerPack = table.Column<decimal>(type: "numeric", nullable: true),
                    ChangedById = table.Column<Guid>(type: "uuid", nullable: true),
                    ChangedByName = table.Column<string>(type: "text", nullable: true),
                    ChangedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductPackingRevisions", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ProductPackingRevisions_ProductId",
                table: "ProductPackingRevisions",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_ProductPackingRevisions_ProductPackingId_RevisionNumber",
                table: "ProductPackingRevisions",
                columns: new[] { "ProductPackingId", "RevisionNumber" },
                unique: true);

            // Baseline reproduces PackConversion using the unit metadata available at migration time.
            migrationBuilder.Sql("""
                WITH RECURSIVE counted AS (
                    SELECT row."ProductPackingId", row."Quantity",
                           row_number() OVER (PARTITION BY row."ProductPackingId" ORDER BY
                               CASE WHEN lower(trim(unit."Name")) LIKE 'shipper%' THEN 0 ELSE 1 END,
                               row."Order", row."Id") AS level
                    FROM "ProductPackingList" row
                    JOIN "ProductPackings" style ON style."Id" = row."ProductPackingId"
                    LEFT JOIN "UnitOfMeasures" unit ON unit."Id" = row."UomId"
                    WHERE row."UomId" IS DISTINCT FROM style."BasePackingUomId"
                      AND lower(trim(coalesce(unit."Symbol", ''))) NOT IN ('mg', 'g', 'kg', 'mcg', 'µg', 'ug', 'ml', 'l', 'cl', 'dl')
                ), walk AS (
                    SELECT style."Id", style."PackPerShipper", 0::bigint AS level, 1::numeric AS prefix,
                           NULL::numeric AS units_per_pack, false AS invalid
                    FROM "ProductPackings" style
                    UNION ALL
                    SELECT walk."Id", walk."PackPerShipper", row.level, walk.prefix * row."Quantity",
                           CASE
                               WHEN walk.units_per_pack IS NOT NULL THEN walk.units_per_pack * row."Quantity"
                               WHEN walk.prefix * row."Quantity" = walk."PackPerShipper" THEN 1::numeric
                           END,
                           walk.invalid OR row."Quantity" <= 0
                    FROM walk
                    JOIN counted row ON row."ProductPackingId" = walk."Id" AND row.level = walk.level + 1
                ), final AS (
                    SELECT DISTINCT ON ("Id") "Id",
                           CASE WHEN level = 0 THEN 1::numeric
                                WHEN NOT invalid AND "PackPerShipper" > 0 THEN units_per_pack
                           END AS units_per_pack
                    FROM walk
                    ORDER BY "Id", level DESC
                ), unit_rows AS (
                    SELECT row."ProductPackingId", jsonb_agg(jsonb_build_object(
                        'uomId', row."UomId", 'name', unit."Name", 'symbol', unit."Symbol",
                        'quantity', row."Quantity", 'order', row."Order") ORDER BY row."Order", row."Id") AS snapshot
                    FROM "ProductPackingList" row
                    LEFT JOIN "UnitOfMeasures" unit ON unit."Id" = row."UomId"
                    GROUP BY row."ProductPackingId"
                )
                INSERT INTO "ProductPackingRevisions" (
                    "Id", "ProductId", "ProductPackingId", "RevisionNumber", "Name", "Description", "PackPerShipper",
                    "BasePackingUomId", "BasePackingUomName", "BasePackingUomSymbol", "BasePackingQuantity",
                    "ExpectedYield", "IsDefault", "UnitRows", "UnitsPerPack", "ChangedAt", "Reason")
                SELECT gen_random_uuid(), style."ProductId", style."Id", 1, style."Name", style."Description", style."PackPerShipper",
                       style."BasePackingUomId", base."Name", base."Symbol", style."BasePackingQuantity",
                       style."ExpectedYield", style."IsDefault", coalesce(unit_rows.snapshot, '[]'::jsonb),
                       final.units_per_pack, CURRENT_TIMESTAMP, 'Baseline'
                FROM "ProductPackings" style
                JOIN final ON final."Id" = style."Id"
                LEFT JOIN "UnitOfMeasures" base ON base."Id" = style."BasePackingUomId"
                LEFT JOIN unit_rows ON unit_rows."ProductPackingId" = style."Id";
                """);

            migrationBuilder.Sql("""
                CREATE FUNCTION refuse_product_packing_revision_change() RETURNS trigger
                LANGUAGE plpgsql AS $packing_history$
                BEGIN
                    RAISE EXCEPTION 'Packing style revisions are append-only'
                        USING ERRCODE = 'check_violation';
                END;
                $packing_history$;

                CREATE TRIGGER product_packing_revisions_append_only
                BEFORE UPDATE OR DELETE OR TRUNCATE ON "ProductPackingRevisions"
                FOR EACH STATEMENT EXECUTE FUNCTION refuse_product_packing_revision_change();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ProductPackingRevisions");

            migrationBuilder.Sql("DROP FUNCTION refuse_product_packing_revision_change();");

            migrationBuilder.DropColumn(
                name: "CurrentRevisionNumber",
                table: "ProductPackings");
        }
    }
}
