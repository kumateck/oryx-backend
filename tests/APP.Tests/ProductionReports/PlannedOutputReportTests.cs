using APP.Services.Production.Reports;
using APP.Tests.Costing;
using APP.Utils;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Products.Production;
using DOMAIN.Entities.Reports.Production;
using Xunit;

namespace APP.Tests.ProductionReports;

/// <summary>Every expected figure here was worked out by hand first; the sums are in the comments.</summary>
public sealed class PlannedOutputReportTests : ProductionReportWorld
{
    private static readonly DateTime Today = DateTime.UtcNow.Date;
    private static ProductionReportFilter Around => new() { From = DateOnly.FromDateTime(Today.AddDays(-20)), To = DateOnly.FromDateTime(Today.AddDays(20)) };
    private Task<PlannedOutputReportDto> Planned(Guid reader, ProductionReportFilter filter = null) => Read(() => new PlannedOutputReport(Db, Source()).Get(filter ?? Around, reader));

    private async Task Start(Guid batch, DateTime at)
    {
        Db.Add(new ProductionActivity { Id = Guid.NewGuid(), ProductionScheduleProductId = batch, StartedAt = at, Status = ProductionStatus.InProgress });
        await Db.SaveChangesAsync();
    }

    /// <summary>Bottles of syrup: 2,000 a batch, 1,000 for half a batch.</summary>
    private async Task Plans()
    {
        await Base();
        var onTime = await Plan("ON-TIME", Syrup, Bottles, Today.AddDays(-10));
        await Start(onTime, Today.AddDays(-13));
        // Packed in the evening of the last planned day is on time.
        await Pack(onTime, Bottles, Today.AddDays(-10).AddHours(20), 1_900);
        await Pack(await Plan("LATE", Syrup, Bottles, Today.AddDays(-9)), Bottles, Today.AddDays(-5).AddHours(3), 2_050);
        await Start(await Plan("STARTED", Syrup, Bottles, Today.AddDays(-7)), Today.AddDays(-8));
        await Plan("UNTOUCHED", Syrup, Bottles, Today.AddDays(-5), half: true);
        await Plan("COMING", Syrup, Bottles, Today.AddDays(3));
        await Plan("STOPPED", Syrup, Bottles, Today.AddDays(-6), cancelled: " No material ");
        await Pack(await Plan("NO-STYLE", Syrup, null, Today.AddDays(-4)), null, Today.AddDays(-6), 500);
        await Plan("OLD-STOCK", Syrup, Bottles, Today.AddDays(-4), schedule: "IMPORT-1");
        await Plan("EARLIER", Syrup, Bottles, Today.AddDays(-21));
    }

    private static void Check(PlannedOutputReportDto report)
    {
        Assert.Equal(["ON-TIME", "LATE", "STARTED", "STOPPED", "UNTOUCHED", "NO-STYLE", "COMING"], report.Rows.Select(row => row.BatchNumber));
        Assert.Equal([PlannedOutputState.PackedOnTime, PlannedOutputState.PackedLate, PlannedOutputState.Overdue, PlannedOutputState.Cancelled, PlannedOutputState.Overdue, PlannedOutputState.PackedOnTime, PlannedOutputState.NotDue], report.Rows.Select(row => row.State));
        Assert.Equal([0, 4, 7, null, 5, -2, null], report.Rows.Select(row => row.DaysLate));
        Assert.Equal([2_000m, 2_000m, 2_000m, 2_000m, 1_000m, null, 2_000m], report.Rows.Select(row => row.Planned));
        Assert.Equal([1_900m, 2_050m, null, null, null, 500m, null], report.Rows.Select(row => row.Made));
        Assert.Equal(("No material", Today.AddDays(-13)), (report.Rows[3].CancelReason, report.Rows[0].StartedAt));

        // 2 on time of 2 + 1 late + 2 overdue = 40%. Late by 4, 5 and 7 days: the middle is 5.
        var totals = report.Totals;
        Assert.Equal((7, 2, 1, 2, 1, 1, 1), (totals.Batches, totals.PackedOnTime, totals.PackedLate, totals.Overdue, totals.OverdueNotStarted, totals.NotDue, totals.Cancelled));
        Assert.Equal((40m, 5m, 1), (totals.OnTimePercent, totals.MedianDaysLate, totals.NoPlannedQuantity));

        // 11,000 planned = 3,950 made + 3,000 overdue + 2,000 to come + 2,000 cancelled + 50 below plan (100 less, 50 more).
        var bottles = Assert.Single(report.ByProduct, item => item.PackingStyle == "100 ml");
        Assert.Equal((6, 2, 2, 1, 1, 0, "btl"), (bottles.Batches, bottles.Packed, bottles.Overdue, bottles.NotDue, bottles.Cancelled, bottles.NotCounted, bottles.Unit));
        Assert.Equal((11_000m, 3_950m, 3_000m, 2_000m, 2_000m, 50m), (bottles.Planned, bottles.Made, bottles.MissingOverdue, bottles.StillToCome, bottles.MissingCancelled, bottles.BelowPlan));
        // 3,950 ÷ (11,000 − 2,000) = 43.8889%
        Assert.Equal(43.89m, bottles.OutputPercent);
        var unknown = Assert.Single(report.ByProduct, item => item.PackingStyle is null);
        Assert.Equal((1, 1, null, null, null, null), (unknown.Batches, unknown.NotCounted, unknown.Planned, unknown.Made, unknown.MissingOverdue, unknown.OutputPercent));
    }

    [Fact]
    public async Task Planned_batches_are_followed_to_what_was_packed_and_what_is_missing()
    {
        await Plans();
        Check(await Planned(await Person(Liquids, PermissionKeys.CanViewPlannedOutputReport)));
        Assert.Empty((await Planned(await Person(Tablets, PermissionKeys.CanViewPlannedOutputReport))).Rows);
    }

    [CostingPostgresFact]
    public Task The_same_figures_come_from_PostgreSQL() => OnPostgres(async () =>
    {
        await Plans();
        Check(await Planned(await Person(Liquids, PermissionKeys.CanViewPlannedOutputReport)));
        Check(await Planned(await Person(Office, PermissionKeys.CanViewPlannedOutputReport)));
    });

    [Fact]
    public async Task A_packed_batch_keeps_the_plan_of_the_style_in_force_then()
    {
        await Base();
        await Pack(await Plan("BEFORE", Painkiller, Boxes, At(2026, 11, 1)), Boxes, At(2026, 11, 2), 99_000);
        await Plan("NEVER", Painkiller, Boxes, At(2026, 11, 1));
        var report = await Planned(await Person(Tablets, PermissionKeys.CanViewPlannedOutputReport), new() { From = new(2026, 11, 1), To = new(2026, 11, 1) });
        Assert.Equal([100_000m, 110_000m], report.Rows.OrderBy(row => row.BatchNumber).Select(row => row.Planned!.Value));
    }

    [Fact]
    public async Task Only_the_key_and_the_own_department_open_it()
    {
        await Base();
        await CheckAccess(PermissionKeys.CanViewPlannedOutputReport, (filter, person) => new PlannedOutputReport(Db, Source()).Get(filter, person));
    }
}
