using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace INFRASTRUCTURE.Migrations
{
    /// <summary>
    /// Alert rules created in Settings were saved as system alerts, so nobody could edit or remove them.
    /// Those are the ones with a creator; the alerts installed with the system have none and stay fixed.
    /// Data only; the model is unchanged.
    /// </summary>
    [DbContext(typeof(ApplicationDbContext))]
    [Migration("20261213090000_UnlockAlertRulesPeopleCreated")]
    public partial class UnlockAlertRulesPeopleCreated : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                UPDATE "Alerts" SET "IsConfigurable" = TRUE
                WHERE NOT "IsConfigurable" AND "CreatedById" IS NOT NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The rules stay editable: which ones were locked by mistake is not recorded.
        }
    }
}
