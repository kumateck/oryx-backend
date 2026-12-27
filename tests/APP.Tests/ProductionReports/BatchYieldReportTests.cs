using APP.Services.Production.Reports;
using APP.Tests.Costing;
using APP.Utils;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Products.Production;
using DOMAIN.Entities.ProductionSchedules.Packing;
using DOMAIN.Entities.Reports.Production;
using Xunit;

namespace APP.Tests.ProductionReports;

/// <summary>Every expected figure here was worked out by hand first; the sums are in the comments.</summary>
public sealed class BatchYieldReportTests : ProductionReportWorld
{
    private static BatchYieldFilter Autumn => new() { From = new(2026, 10, 1), To = new(2026, 11, 30) };
    private Task<BatchYieldReportDto> Yields(Guid reader, BatchYieldFilter filter = null) => Read(() => new BatchYieldReport(Db, Source()).Get(filter ?? Autumn, reader));

    private async Task Batches()
    {
        await Base();
        // Bulk for 98,000 of 100,000; 97,000 packed; 350 samples leave 96,650 = 966 boxes and 50 loose.
        var spilled = await Plan("P-1", Painkiller, Boxes, At(2026, 10, 5));
        await Pack(spilled, Boxes, At(2026, 10, 5, 9), 97_000, 50, 98_000, 96_600, 100, 200, 50, " Spill ");
        Db.Add(new PackingDeviation { Id = Guid.NewGuid(), BatchId = spilled, StepId = Guid.NewGuid(), DepartmentId = Tablets.Id, RequestedAt = At(2026, 10, 5), RequestJson = "{}", Status = ApprovalStatus.Approved, Comments = "Accepted once" });
        // Half a batch should give 50,000.
        await Pack(await Plan("P-2", Painkiller, Boxes, At(2026, 10, 20), half: true), Boxes, At(2026, 10, 20, 9), 49_500, 25, 50_500, 49_500);
        // After the style changed: 112,200 of 110,000 is exactly 2% more. An older record without the bulk count, whose boxes leave 1,200 loose.
        var rejected = await Plan("P-3", Painkiller, Boxes, At(2026, 11, 15));
        await Pack(rejected, Boxes, At(2026, 11, 15, 9), 112_200, 40, 0, 111_000);
        Db.Add(new BatchManufacturingRecord { Id = Guid.NewGuid(), ProductionScheduleProductId = rejected, ProductionActivityStepId = Guid.NewGuid(), BatchNumber = "BMR-3", Status = BatchManufacturingStatus.Rejected });
        // Half a batch of syrup should give 1,000 bottles. The record holds the full 2,000.
        await Pack(await Plan("S-1", Syrup, Bottles, At(2026, 11, 20), half: true), Bottles, At(2026, 11, 20, 9), 1_050, 0, 2_000, 1_050);

        // None of these count: an older duplicate, a deleted record, a cancelled batch, and one packed after the last day.
        await Pack(spilled, Boxes, At(2026, 10, 4), 1, 50, 98_000);
        (await Pack(await Plan("X-1", Painkiller, Boxes, At(2026, 10, 6)), Boxes, At(2026, 10, 6), 2)).DeletedAt = At(2026, 10, 7);
        await Pack(await Plan("X-2", Painkiller, Boxes, At(2026, 10, 6), cancelled: "Stopped"), Boxes, At(2026, 10, 6), 3);
        await Pack(await Plan("X-3", Painkiller, Boxes, At(2026, 10, 6)), Boxes, At(2026, 12, 1), 4);
        await Db.SaveChangesAsync();
    }

    private static BatchYieldRowDto Row(BatchYieldReportDto report, string number) => Assert.Single(report.Rows, row => row.BatchNumber == number);

    private static void Check(BatchYieldReportDto report)
    {
        Assert.Equal(["S-1", "BMR-3", "P-2", "P-1"], report.Rows.Select(row => row.BatchNumber));
        var first = Row(report, "P-1");
        Assert.Equal((100_000m, 98_000m, 97_000m, "tab"), (first.Expected, first.BulkUnits, first.Packed, first.Unit));
        Assert.Equal((-2_000m, -1_000m, -3_000m), (first.BeforePacking, first.InPacking, first.Difference));
        // 97,000 ÷ 98,000 = 98.9796%
        Assert.Equal((97m, 98.98m, true), (first.YieldPercent, first.PackingPercent, first.OutsideLimit));
        Assert.Equal((96_650m, 50m, false), (first.AfterSamples, first.Loose, first.CountsDisagree));
        Assert.Equal(("Spill", BatchYieldReview.Accepted, "Accepted once", false), (first.Reason, first.Review, first.ReviewComment, first.Rejected));
        var half = Row(report, "P-2");
        // 49,500 ÷ 50,500 = 98.0198%
        Assert.Equal((true, 50_000m, 500m, -1_000m, -500m, 99m, 98.02m, false), (half.HalfBatch, half.Expected, half.BeforePacking, half.InPacking, half.Difference, half.YieldPercent, half.PackingPercent, half.OutsideLimit));
        Assert.Equal((BatchYieldReview.None, null), (half.Review, half.Reason));
        var older = Row(report, "BMR-3");
        Assert.Equal((110_000m, BatchYieldBulk.NotRecorded, null, null, null, 2_200m, 102m, false), (older.Expected, older.Bulk, older.BulkUnits, older.BeforePacking, older.InPacking, older.Difference, older.YieldPercent, older.OutsideLimit));
        Assert.Equal((true, true, null), (older.Rejected, older.CountsDisagree, older.Loose));
        var syrup = Row(report, "S-1");
        Assert.Equal((1_000m, "btl", BatchYieldBulk.NotWeighed, null, 105m, true), (syrup.Expected, syrup.Unit, syrup.Bulk, syrup.BeforePacking, syrup.YieldPercent, syrup.OutsideLimit));

        // Yields 97, 99, 102 and 105: the middle is 100.5. Packing 98.02 and 98.98: 98.5.
        var totals = report.Totals;
        Assert.Equal((4, 4, 100.5m, 98.5m), (totals.Batches, totals.Compared, totals.MedianYieldPercent, totals.MedianPackingPercent));
        Assert.Equal((2, 1, 2, 1), (totals.OutsideLimit, totals.Rejected, totals.NotSplit, totals.CountsDisagree));
        Assert.Equal([(new DateOnly(2026, 10, 1), 2, 98m, 1), (new DateOnly(2026, 11, 1), 2, 103.5m, 1)], report.Months.Select(month => (month.Month, month.Batches, month.MedianYieldPercent!.Value, month.OutsideLimit)));

        // 97,000 + 49,500 + 112,200 = 258,700 of 260,000 = 99.5%. The two weighed batches: −2,000 + 500 and −1,000 − 1,000.
        var product = Assert.Single(report.ByProduct, item => item.ProductName == "Painkiller");
        Assert.Equal((3, 3, 260_000m, 258_700m, -1_300m, 99.5m), (product.Batches, product.Compared, product.Expected, product.Packed, product.Difference, product.YieldPercent));
        Assert.Equal((97m, 102m, 2, -1_500m, -2_000m), (product.LowestPercent, product.HighestPercent, product.Split, product.BeforePacking, product.InPacking));
        Assert.Equal((1, 1, 112_200m), (product.OutsideLimit, product.Rejected, product.RejectedPacked));
    }

    [Fact]
    public async Task Packed_batches_are_compared_with_the_yield_expected_when_they_were_packed()
    {
        await Batches();
        Check(await Yields(await Person(Office, PermissionKeys.CanViewBatchYieldReport)));
    }

    [CostingPostgresFact]
    public Task The_same_figures_come_from_PostgreSQL() => OnPostgres(async () =>
    {
        await Batches();
        Check(await Yields(await Person(Office, PermissionKeys.CanViewBatchYieldReport)));
        Assert.Equal(3, (await Yields(await Person(Tablets, PermissionKeys.CanViewBatchYieldReport))).Rows.Count);
    });

    [Fact]
    public async Task Missing_figures_stay_missing()
    {
        await Base();
        Boxes.ExpectedYield = 0;
        await Pack(await Plan("NO-COUNT", Painkiller, Boxes, At(2026, 10, 5)), Boxes, At(2026, 10, 5), 0, 50, 98_000);
        await Pack(await Plan("NO-STYLE", Painkiller, null, At(2026, 10, 6)), null, At(2026, 10, 6), 900, 50, 1_000);
        var report = await Yields(await Person(Tablets, PermissionKeys.CanViewBatchYieldReport));
        var uncounted = Row(report, "NO-COUNT");
        Assert.Equal((null, null, null, null, false), (uncounted.Packed, uncounted.AfterSamples, uncounted.Difference, uncounted.YieldPercent, uncounted.OutsideLimit));
        var unknown = Row(report, "NO-STYLE");
        Assert.Equal((null, null, -100m, null, 90m), (unknown.Expected, unknown.BeforePacking, unknown.InPacking, unknown.YieldPercent, unknown.PackingPercent));
        Assert.Equal((2, 0, null, 0), (report.Totals.Batches, report.Totals.Compared, report.Totals.MedianYieldPercent, report.Totals.NotSplit));
        Assert.All(report.ByProduct, item => Assert.Equal((null, null, null), (item.Expected, item.Packed, item.YieldPercent)));
    }

    [Fact]
    public async Task A_department_a_product_and_a_limit_can_be_chosen()
    {
        await Batches();
        var office = await Person(Office, PermissionKeys.CanViewBatchYieldReport);
        Assert.Equal("S-1", Assert.Single((await Yields(office, new() { From = Autumn.From, To = Autumn.To, DepartmentId = Liquids.Id })).Rows).BatchNumber);
        var one = await Yields(office, new() { From = Autumn.From, To = Autumn.To, ProductId = Syrup.Id, Limit = 5 });
        // 5% is the limit, so 105% is not outside it. Every product of the period stays in the list to choose from.
        Assert.Equal((1, 0, "Cough syrup", 2), (one.Rows.Count, one.Totals.OutsideLimit, one.ProductName, one.Products.Count));
        Assert.Equal("BatchYield.Limit", (await new BatchYieldReport(Db, Source()).Get(new() { Limit = 0 }, office)).Error.Code);
    }

    [Fact]
    public async Task Only_the_key_and_the_own_department_open_it()
    {
        await Base();
        await CheckAccess(PermissionKeys.CanViewBatchYieldReport, (filter, person) => new BatchYieldReport(Db, Source()).Get(new() { From = filter.From, To = filter.To, DepartmentId = filter.DepartmentId }, person));
    }
}
