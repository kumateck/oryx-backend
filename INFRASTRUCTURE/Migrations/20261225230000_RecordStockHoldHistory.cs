using INFRASTRUCTURE.Context;
using INFRASTRUCTURE.Reporting;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace INFRASTRUCTURE.Migrations;

/// <summary>
/// Records the tables that decide whether a hold on a lot is still live, so the material stock reports can be read for a past date.
/// Their earlier states were never kept, so their history starts when this runs and is not backdated. Material stock before then
/// stays unavailable, with the start date in the message. Reports that do not read these tables keep their earlier start.
/// </summary>
[DbContext(typeof(ApplicationDbContext))]
[Migration("20261225230000_RecordStockHoldHistory")]
public class RecordStockHoldHistory : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(ReportHistorySchema.Install(["Requisitions", "RequisitionItems", "StockRequisitionIssues"]));
        // Materials last edited before IsWhitePlacebo was added cannot be read back without this.
        migrationBuilder.Sql(ReportHistorySchema.RecordAddedColumns);
    }

    // Recorded versions stay. The previous application opens history from the latest start of any table, so the starts added here go,
    // including those of the R&D tables that requisitions refer to.
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DELETE FROM "ReportHistoryCoverage"
        WHERE "TableName" IN ('Requisitions', 'RequisitionItems', 'StockRequisitionIssues', 'RndDocuments', 'RndTechnologyTransfers');
        """);
}
