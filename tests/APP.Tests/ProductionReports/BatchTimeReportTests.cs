using System.Reflection;
using API.Controllers;
using APP.Services.Production.Reports;
using APP.Tests.Costing;
using APP.Utils;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Products.Production;
using DOMAIN.Entities.Reports;
using DOMAIN.Entities.Reports.Production;
using Microsoft.AspNetCore.Authorization;
using Xunit;

namespace APP.Tests.ProductionReports;

/// <summary>Every expected figure here was worked out by hand first; the sums are in the comments.</summary>
public sealed class BatchTimeReportTests : ProductionReportWorld
{
    private readonly Operation dispensing = new() { Id = Guid.NewGuid(), Name = "Dispensing" }, mixing = new() { Id = Guid.NewGuid(), Name = "Mixing" }, packing = new() { Id = Guid.NewGuid(), Name = "Packing" }, release = new() { Id = Guid.NewGuid(), Name = "Release" };

    private static ProductionReportFilter September => new() { From = new(2026, 9, 1), To = new(2026, 9, 30) };
    private Task<BatchTimeReportDto> Times(Guid reader, ProductionReportFilter filter = null) => Read(() => new BatchTimeReport(Db, Source()).Get(filter ?? September, reader));

    private async Task Run(Guid batch, DateTime started, DateTime? completed, ProductionStatus status, params (Operation Operation, DateTime? Start, DateTime? End, ProductionStatus Status)[] steps)
    {
        Db.Add(new ProductionActivity
        {
            Id = Guid.NewGuid(), ProductionScheduleProductId = batch, StartedAt = started, CompletedAt = completed, Status = status,
            Steps = steps.Select((step, index) => new ProductionActivityStep { Id = Guid.NewGuid(), OperationId = step.Operation.Id, Order = index + 1, StartedAt = step.Start, CompletedAt = step.End, Status = step.Status }).ToList(),
        });
        await Db.SaveChangesAsync();
    }

    private async Task Runs()
    {
        await Base();
        Db.AddRange(dispensing, mixing, packing, release);
        const ProductionStatus done = ProductionStatus.Completed;
        await Run(await Plan("SLOW", Painkiller, Boxes, At(2026, 9, 1)), At(2026, 9, 1, 8), At(2026, 9, 2, 4), done,
            (dispensing, At(2026, 9, 1, 8), At(2026, 9, 1, 10), done), (mixing, At(2026, 9, 1, 14), At(2026, 9, 1, 18), done), (packing, null, At(2026, 9, 2), done), (release, At(2026, 9, 2, 3), At(2026, 9, 2, 4), done));
        await Run(await Plan("FAST", Painkiller, Boxes, At(2026, 9, 3), half: true), At(2026, 9, 3), At(2026, 9, 3, 10), done,
            (dispensing, At(2026, 9, 3), At(2026, 9, 3, 3), done), (mixing, At(2026, 9, 3, 2), At(2026, 9, 3, 5), done), (packing, At(2026, 9, 3, 5), null, done), (release, At(2026, 9, 3, 8), At(2026, 9, 3, 10), done));
        var now = DateTime.UtcNow;
        await Run(await Plan("STANDING", Painkiller, Boxes, At(2026, 9, 9)), now.AddHours(-10), null, ProductionStatus.InProgress, (dispensing, now.AddHours(-10), now.AddHours(-6), done), (mixing, null, null, ProductionStatus.New));
        await Run(await Plan("RUNNING", Painkiller, Boxes, At(2026, 9, 9)), now.AddHours(-10), null, ProductionStatus.InProgress, (dispensing, now.AddHours(-9), now.AddHours(-6), done), (mixing, now.AddHours(-2), null, ProductionStatus.InProgress));
        // Stock from the old system, a cancelled batch, and one that ended after the last day.
        await Run(await Plan("OLD-STOCK", Painkiller, Boxes, At(2026, 9, 5), schedule: "IMPORT-1"), At(2026, 9, 5), At(2026, 9, 5), done, (dispensing, At(2026, 9, 5), At(2026, 9, 5), done));
        await Run(await Plan("STOPPED", Painkiller, Boxes, At(2026, 9, 5), cancelled: "Stopped"), At(2026, 9, 5), null, ProductionStatus.InProgress, (dispensing, At(2026, 9, 5), null, ProductionStatus.InProgress));
        await Run(await Plan("LATER", Painkiller, Boxes, At(2026, 9, 5)), At(2026, 9, 5), At(2026, 10, 1), done, (dispensing, At(2026, 9, 5), At(2026, 10, 1), done));
    }

    private static void Check(BatchTimeReportDto report)
    {
        Assert.Equal(["SLOW", "FAST"], report.Rows.Select(row => row.BatchNumber));
        // 08:00 to 04:00 is 20 hours: waits of 4 and 3, running 2 + 4 + 1, and 6 hours before the end of packing, whose start is missing.
        var slow = report.Rows[0];
        Assert.Equal((20m, 7m, 7m, 6m, "Mixing", 4m), (slow.Hours, slow.WaitingHours, slow.RunningHours, slow.NotSplitHours, slow.LongestWaitBefore, slow.LongestWaitHours));
        Assert.Equal([(0m, 2m, null), (4m, 4m, null), (null, null, 6m), (3m, 1m, null)], slow.Steps.Select(step => (step.WaitingHours, step.RunningHours, step.NotSplitHours)));
        // Mixing began before dispensing ended, so 1 of its 3 hours is counted already. Packing has no end: 05:00 to 10:00 cannot be split.
        var fast = report.Rows[1];
        Assert.Equal((true, 10m, 0m, 5m, 5m, null), (fast.HalfBatch, fast.Hours, fast.WaitingHours, fast.RunningHours, fast.NotSplitHours, fast.LongestWaitBefore));
        Assert.Equal([(0m, 3m, null), (0m, 2m, null), (null, null, null), (null, null, 5m)], fast.Steps.Select(step => (step.WaitingHours, step.RunningHours, step.NotSplitHours)));
        Assert.Equal((BatchTimeRecord.NoStart, BatchTimeRecord.NoEnd), (slow.Steps[2].Record, fast.Steps[2].Record));

        // Of 30 hours: 7 waiting, 12 running, 11 not split.
        var totals = report.Totals;
        Assert.Equal((2, 15m, 23.33m, 40m, 36.67m, 2, 2), (totals.Batches, totals.MedianHours, totals.WaitingPercent, totals.RunningPercent, totals.NotSplitPercent, totals.Incomplete, totals.Open));
        Assert.Equal(["Mixing", "Release", "Dispensing", "Packing"], report.ByOperation.Select(item => item.Operation));
        var mix = report.ByOperation[0];
        // Waits 4 and 0, running 4 and 2. 4 of 7 hours of waiting.
        Assert.Equal((2, 2, 2m, 4m, 3m, 57.14m), (mix.Steps, mix.Split, mix.MedianWaitingHours, mix.LongestWaitingHours, mix.MedianRunningHours, mix.ShareOfWaitingPercent));
        Assert.Equal((2, 1, 3m, 5m, 42.86m), (report.ByOperation[1].Steps, report.ByOperation[1].Split, report.ByOperation[1].MedianWaitingHours, report.ByOperation[1].NotSplitHours, report.ByOperation[1].ShareOfWaitingPercent));
        Assert.Equal((2, 0, null, null, 6m), (report.ByOperation[3].Steps, report.ByOperation[3].Split, report.ByOperation[3].MedianWaitingHours, report.ByOperation[3].MedianRunningHours, report.ByOperation[3].NotSplitHours));

        Assert.Equal([("STANDING", false, "Mixing", 2, 2), ("RUNNING", true, "Mixing", 2, 2)], report.Open.Select(row => (row.BatchNumber, row.Running, row.Operation, row.Step, row.Steps)));
        Assert.InRange(report.Open[0].HoursInStep, 6m, 6.1m);
        Assert.InRange(report.Open[1].HoursInStep, 2m, 2.1m);
        Assert.InRange(report.Open[1].HoursInProduction, 10m, 10.1m);
    }

    [Fact]
    public async Task Time_is_split_into_waiting_and_running_and_adds_up()
    {
        await Runs();
        Check(await Times(await Person(Tablets, PermissionKeys.CanViewBatchTimeReport)));
    }

    [CostingPostgresFact]
    public Task The_same_figures_come_from_PostgreSQL() => OnPostgres(async () =>
    {
        await Runs();
        Check(await Times(await Person(Tablets, PermissionKeys.CanViewBatchTimeReport)));
        Check(await Times(await Person(Office, PermissionKeys.CanViewBatchTimeReport)));
    });

    [Fact]
    public async Task Without_batches_nothing_is_shown_as_zero_hours()
    {
        await Base();
        var report = await Times(await Person(Tablets, PermissionKeys.CanViewBatchTimeReport));
        Assert.Equal((0, null, null, null, 0), (report.Totals.Batches, report.Totals.MedianHours, report.Totals.WaitingPercent, report.Totals.NotSplitPercent, report.Totals.Open));
    }

    [Fact]
    public async Task Only_the_key_and_the_own_department_open_it()
    {
        await Base();
        await CheckAccess(PermissionKeys.CanViewBatchTimeReport, (filter, person) => new BatchTimeReport(Db, Source()).Get(filter, person));
    }

    [Theory]
    [InlineData(nameof(ProductionReportsController.GetBatchYieldReport), PermissionKeys.CanViewBatchYieldReport)]
    [InlineData(nameof(ProductionReportsController.GetPlannedOutputReport), PermissionKeys.CanViewPlannedOutputReport)]
    [InlineData(nameof(ProductionReportsController.GetPackagingUseReport), PermissionKeys.CanViewPackagingUseReport)]
    [InlineData(nameof(ProductionReportsController.GetBatchTimeReport), PermissionKeys.CanViewBatchTimeReport)]
    public void Each_address_asks_for_its_own_key_which_is_registered_once_and_opens_nothing_else(string name, string key)
    {
        var method = typeof(ProductionReportsController).GetMethod(name)!;
        Assert.Equal(key, Assert.Single(method.GetCustomAttributes<AuthorizeAttribute>()).Policy);
        Assert.Null(method.GetCustomAttribute<AllowAnonymousAttribute>());
        var permission = Assert.Single(PermissionUtils.GeneratePermissions(), item => item.Key == key);
        Assert.Equal((PermissionModules.Reports, PermissionSubmodules.ProductionReports), (permission.Module, permission.SubModule));
        Assert.DoesNotContain(key, ReportPermissions.Hub);
    }
}
