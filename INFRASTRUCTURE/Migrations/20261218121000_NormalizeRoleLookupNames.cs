using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace INFRASTRUCTURE.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261218121000_NormalizeRoleLookupNames")]
public class NormalizeRoleLookupNames : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Older edits stored Name.Normalize() without Identity's invariant uppercase conversion.
        // Limit SQL repair to ASCII, where C casing matches Identity. Never choose between duplicates.
        migrationBuilder.Sql("""
            UPDATE roles AS r
            SET "NormalizedName" = upper(r."Name" COLLATE "C")
            WHERE r."DeletedAt" IS NULL
              AND r."Name" COLLATE "C" ~ '^[ -~]+$'
              AND r."NormalizedName" = r."Name"
              AND r."NormalizedName" <> upper(r."Name" COLLATE "C")
              AND NOT EXISTS (
                  SELECT 1 FROM roles AS other
                  WHERE other."Id" <> r."Id"
                    AND (other."NormalizedName" = upper(r."Name" COLLATE "C")
                         OR upper(other."Name" COLLATE "C") = upper(r."Name" COLLATE "C"))
              );
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Previously valid lookup names cannot be distinguished from repaired ones.
    }
}
