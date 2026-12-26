using APP.Utils;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.ProductionSchedules;
using DOMAIN.Entities.Reports.Production;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Production.Reports;

/// <summary>How long batches took and where they waited, from the times ORYX sets when a step starts and ends. See docs/batch-time-report.md.</summary>
public sealed class BatchTimeReport(ApplicationDbContext db, ProductionReportSource source)
{
    public async Task<Result<BatchTimeReportDto>> Get(ProductionReportFilter filter, Guid actor)
    {
        await using var moment = await source.Moment();
        var report = new BatchTimeReportDto();
        if (await source.Open(report, filter, actor, PermissionKeys.CanViewBatchTimeReport) is { } refused) return refused;

        var (from, until) = ProductionReportSource.Period(report);
        var runs = await db.ProductionActivities.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking()
            // Stock brought in from the old system has one moment for every step.
            .Where(run => run.DeletedAt == null && run.ProductionScheduleProduct.ProductionSchedule.DeletedAt == null && !(run.ProductionScheduleProduct.ProductionSchedule.Code ?? "").StartsWith(PlannedOutputReport.ImportedCode)
                && !run.ProductionScheduleProduct.Cancelled && run.Status != ProductionStatus.Cancelled
                && (run.CompletedAt == null ? run.Status != ProductionStatus.Completed : run.CompletedAt >= from && run.CompletedAt < until)
                && (report.DepartmentId == null || run.ProductionScheduleProduct.Product.DepartmentId == report.DepartmentId))
            .Select(run => new
            {
                run.Id, run.StartedAt, run.CompletedAt, BatchId = run.ProductionScheduleProductId, run.ProductionScheduleProduct.ProductId, run.ProductionScheduleProduct.Product.Code, run.ProductionScheduleProduct.Product.Name,
                Department = run.ProductionScheduleProduct.Product.Department.Name, run.ProductionScheduleProduct.BatchNumber, run.ProductionScheduleProduct.BatchSize,
            }).ToListAsync();
        runs = ProductionReportSource.Choose(report, filter, runs, item => (item.ProductId, item.Name));

        var runIds = runs.Select(run => run.Id).ToList();
        var records = await source.Records(runs.Select(run => run.BatchId).ToList());
        var steps = (await db.ProductionActivitySteps.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking().Where(step => step.DeletedAt == null && runIds.Contains(step.ProductionActivityId))
            .Select(step => new { step.Id, step.ProductionActivityId, step.Order, step.OperationId, Operation = step.Operation.Name, step.StartedAt, step.CompletedAt, step.Status }).ToListAsync())
            .ToLookup(step => step.ProductionActivityId);

        T Named<T>(T row, Guid batch, Guid product, string code, string name, string department, string number, BatchSize size) where T : ProductionReportBatchDto
        {
            var record = records.GetValueOrDefault(batch).Number;
            (row.BatchId, row.ProductId, row.ProductCode, row.ProductName, row.DepartmentName, row.HalfBatch) = (batch, product, code, name, department, size == BatchSize.Half);
            row.BatchNumber = string.IsNullOrWhiteSpace(record) ? number : record;
            return row;
        }

        foreach (var run in runs)
        {
            var own = steps[run.Id].OrderBy(step => step.Order).ThenBy(step => step.Id).ToList();
            var parts = own.Select(step => new BatchTimeStepDto { Order = step.Order, OperationId = step.OperationId, Operation = step.Operation, StartedAt = step.StartedAt, CompletedAt = step.CompletedAt }).ToList();
            var end = BatchTimeline.Split(run.StartedAt, parts);
            if (run.CompletedAt is { } completed)
            {
                var longest = parts.Where(step => step.WaitingHours > 0).OrderByDescending(step => step.WaitingHours).ThenBy(step => step.Order).FirstOrDefault();
                report.Rows.Add(Named(new BatchTimeRowDto
                {
                    StartedAt = run.StartedAt, CompletedAt = completed, Hours = BatchTimeline.Hours(end - run.StartedAt), WaitingHours = parts.Sum(step => step.WaitingHours ?? 0),
                    RunningHours = parts.Sum(step => step.RunningHours ?? 0), NotSplitHours = parts.Sum(step => step.NotSplitHours ?? 0), LongestWaitBefore = longest?.Operation, LongestWaitHours = longest?.WaitingHours, Steps = parts,
                }, run.BatchId, run.ProductId, run.Code, run.Name, run.Department, run.BatchNumber, run.BatchSize));
                continue;
            }
            // The board shows a batch at its first unfinished step.
            var current = own.FirstOrDefault(step => step.CompletedAt == null && step.Status != ProductionStatus.Completed);
            if (current is null) continue;
            var before = own.Where(step => step.Order < current.Order && step.CompletedAt.HasValue).Select(step => step.CompletedAt!.Value).DefaultIfEmpty(run.StartedAt).Max();
            var running = current.Status != ProductionStatus.New && current.StartedAt.HasValue;
            var since = running ? current.StartedAt!.Value : before;
            report.Open.Add(Named(new BatchTimeOpenDto
            {
                StartedAt = run.StartedAt, Step = own.IndexOf(current) + 1, Steps = own.Count, Operation = current.Operation, Running = running, Since = since,
                HoursInStep = BatchTimeline.Hours(report.GeneratedAt - since), HoursInProduction = BatchTimeline.Hours(report.GeneratedAt - run.StartedAt),
            }, run.BatchId, run.ProductId, run.Code, run.Name, run.Department, run.BatchNumber, run.BatchSize));
        }
        report.Rows = report.Rows.OrderByDescending(row => row.Hours).ThenBy(row => row.BatchNumber, StringComparer.Ordinal).ThenBy(row => row.BatchId).ToList();
        report.Open = report.Open.OrderByDescending(row => row.HoursInStep).ThenBy(row => row.BatchNumber, StringComparer.Ordinal).ThenBy(row => row.BatchId).ToList();

        var (all, waited) = (report.Rows.Sum(row => row.Hours), report.Rows.Sum(row => row.WaitingHours));
        report.Totals = new BatchTimeTotalsDto
        {
            Batches = report.Rows.Count, MedianHours = ProductionReportSource.Median(report.Rows.Select(row => (decimal?)row.Hours)), WaitingPercent = ProductionReportSource.Percent(waited, all),
            RunningPercent = ProductionReportSource.Percent(report.Rows.Sum(row => row.RunningHours), all), NotSplitPercent = ProductionReportSource.Percent(report.Rows.Sum(row => row.NotSplitHours), all),
            Incomplete = report.Rows.Count(row => row.Steps.Any(step => step.Record != BatchTimeRecord.Complete)), Open = report.Open.Count,
        };
        report.ByOperation = report.Rows.SelectMany(row => row.Steps).GroupBy(step => step.OperationId).Select(group =>
        {
            var split = group.Where(step => step.WaitingHours.HasValue).ToList();
            return new BatchTimeStepTotalDto
            {
                OperationId = group.Key, Operation = group.First().Operation, Steps = group.Count(), Split = split.Count,
                MedianWaitingHours = ProductionReportSource.Median(split.Select(step => step.WaitingHours)), LongestWaitingHours = split.Max(step => step.WaitingHours),
                MedianRunningHours = ProductionReportSource.Median(split.Select(step => step.RunningHours)), WaitingHours = split.Sum(step => step.WaitingHours ?? 0), RunningHours = split.Sum(step => step.RunningHours ?? 0),
                NotSplitHours = group.Sum(step => step.NotSplitHours ?? 0), ShareOfWaitingPercent = ProductionReportSource.Percent(split.Sum(step => step.WaitingHours ?? 0), waited),
            };
        }).OrderByDescending(item => item.WaitingHours).ThenBy(item => item.Operation, StringComparer.OrdinalIgnoreCase).ThenBy(item => item.OperationId).ToList();
        return report;
    }
}
