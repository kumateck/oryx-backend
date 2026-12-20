using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <summary>
    /// One Price List Master for every product: new revisions have no division. Schema only; no row is changed. Earlier
    /// Beta and Non-Beta revisions keep their division and remain the pricing history for their dates.
    /// </summary>
    public partial class AddConsolidatedPriceListMaster : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<int>(
                name: "Division",
                table: "CostingPriceLists",
                type: "integer",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "integer");

            migrationBuilder.CreateIndex(
                name: "IX_CostingPriceLists_MasterRevision",
                table: "CostingPriceLists",
                column: "RevisionNumber",
                unique: true,
                filter: "\"CorrectionOfId\" IS NULL AND \"Division\" IS NULL");

            // One draft or pending master revision at a time. EF cannot model a constant-expression unique index.
            migrationBuilder.Sql("""
                CREATE UNIQUE INDEX IF NOT EXISTS "IX_CostingPriceLists_OneOpenMaster" ON "CostingPriceLists" ((true))
                WHERE "Division" IS NULL AND "DeletedAt" IS NULL AND "Status" IN (0, 4);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Rolling back would turn master revisions into Beta-lactam lists. Refuse while any exist.
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM "CostingPriceLists" WHERE "Division" IS NULL) THEN
                        RAISE EXCEPTION 'Price List Master revisions exist; they cannot be given a division by rolling back.';
                    END IF;
                END $$;
                """);
            migrationBuilder.Sql("""DROP INDEX IF EXISTS "IX_CostingPriceLists_OneOpenMaster";""");
            migrationBuilder.DropIndex(
                name: "IX_CostingPriceLists_MasterRevision",
                table: "CostingPriceLists");

            migrationBuilder.AlterColumn<int>(
                name: "Division",
                table: "CostingPriceLists",
                type: "integer",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "integer",
                oldNullable: true);
        }
    }
}
