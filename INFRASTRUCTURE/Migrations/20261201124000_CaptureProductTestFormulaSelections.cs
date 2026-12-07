using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace INFRASTRUCTURE.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261201124000_CaptureProductTestFormulaSelections")]
public sealed class CaptureProductTestFormulaSelections : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "FormulaSelectionsJson",
            table: "AnalyticalTestRequests",
            type: "jsonb",
            nullable: true);

        migrationBuilder.Sql("""
            CREATE FUNCTION protect_product_test_formula_selections() RETURNS trigger
            LANGUAGE plpgsql AS $formula_selections$
            BEGIN
                IF OLD."FormulaSelectionsJson" IS NOT NULL AND
                   NEW."FormulaSelectionsJson" IS DISTINCT FROM OLD."FormulaSelectionsJson" THEN
                    RAISE EXCEPTION 'Product test formula selections cannot be changed after start.'
                        USING ERRCODE = 'check_violation';
                END IF;
                RETURN NEW;
            END;
            $formula_selections$;

            CREATE TRIGGER product_test_formula_selections_immutable
            BEFORE UPDATE OF "FormulaSelectionsJson" ON "AnalyticalTestRequests"
            FOR EACH ROW EXECUTE FUNCTION protect_product_test_formula_selections();
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DROP TRIGGER product_test_formula_selections_immutable ON "AnalyticalTestRequests";
            DROP FUNCTION protect_product_test_formula_selections();
            """);
        migrationBuilder.DropColumn(name: "FormulaSelectionsJson", table: "AnalyticalTestRequests");
    }
}
