using APP.Utils;
using DOMAIN.Entities.ProductionSchedules;
using DOMAIN.Entities.Reports.Production;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Production.Reports;

/// <summary>Batches planned to end in a period: which were packed, when, how much is missing and why. See docs/planned-output-report.md.</summary>
public sealed class PlannedOutputReport(ApplicationDbContext db, ProductionReportSource source)
{
    /// <summary>Stock brought in from the old system stands under schedules with this code. They were never a plan.</summary>
    internal const string ImportedCode = "IMPORT-";

    public async Task<Result<PlannedOutputReportDto>> Get(ProductionReportFilter filter, Guid actor)
    {
        await using var moment = await source.Moment();
        var report = new PlannedOutputReportDto();
        if (await source.Open(report, filter, actor, PermissionKeys.CanViewPlannedOutputReport) is { } refused) return refused;
        report.AsOf = DateOnly.FromDateTime(report.GeneratedAt);

        var (from, until) = ProductionReportSource.Period(report);
        var planned = await db.ProductionScheduleProducts.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking()
            .Where(item => item.ProductionSchedule.DeletedAt == null && item.ProductionSchedule.ScheduledEndTime >= from && item.ProductionSchedule.ScheduledEndTime < until
                && !(item.ProductionSchedule.Code ?? "").StartsWith(ImportedCode) && (report.DepartmentId == null || item.Product.DepartmentId == report.DepartmentId))
            .Select(item => new
            {
                item.Id, item.ProductId, item.Product.Code, item.Product.Name, Department = item.Product.Department.Name, item.BatchNumber, item.BatchSize, item.ProductPackingId,
                Schedule = item.ProductionSchedule.Code, Start = item.ProductionSchedule.ScheduledStartTime, End = item.ProductionSchedule.ScheduledEndTime, item.Cancelled, item.ReasonForCancellation,
            }).ToListAsync();
        planned = ProductionReportSource.Choose(report, filter, planned, item => (item.ProductId, item.Name));

        var ids = planned.Select(item => item.Id).ToList();
        var records = await source.Records(ids);
        var starts = (await db.ProductionActivities.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking().Where(run => run.DeletedAt == null && ids.Contains(run.ProductionScheduleProductId))
                .Select(run => new { run.ProductionScheduleProductId, run.StartedAt }).ToListAsync())
            .GroupBy(run => run.ProductionScheduleProductId).ToDictionary(group => group.Key, group => group.Min(run => run.StartedAt));
        var packings = (await db.FinalPackings.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking().Where(item => item.DeletedAt == null && ids.Contains(item.ProductionScheduleProductId))
                .Select(item => new { item.ProductionScheduleProductId, item.CreatedAt, item.ProductPackingId, item.YieldTotalQuantityPacked }).ToListAsync())
            .GroupBy(item => item.ProductionScheduleProductId).ToDictionary(group => group.Key, group => group.OrderByDescending(item => item.CreatedAt).First());
        var standards = await source.Standards(planned.Select(item => item.ProductPackingId).Concat(packings.Values.Select(item => item.ProductPackingId)));

        report.Rows = planned.Select(item =>
        {
            var packing = packings.GetValueOrDefault(item.Id);
            var record = records.GetValueOrDefault(item.Id);
            var half = item.BatchSize == BatchSize.Half;
            var styleId = packing?.ProductPackingId ?? item.ProductPackingId;
            var style = standards.At(styleId, packing?.CreatedAt ?? report.GeneratedAt);
            var end = DateOnly.FromDateTime(item.End);
            var done = packing is null ? report.AsOf : DateOnly.FromDateTime(packing.CreatedAt);
            var row = new PlannedOutputRowDto
            {
                BatchId = item.Id, BatchNumber = string.IsNullOrWhiteSpace(record.Number) ? item.BatchNumber : record.Number, ScheduleCode = item.Schedule,
                ProductId = item.ProductId, ProductCode = item.Code, ProductName = item.Name, DepartmentName = item.Department, HalfBatch = half,
                PackingStyleId = styleId, PackingStyle = style?.Name, Unit = style?.Unit, PlannedStart = item.Start, PlannedEnd = item.End,
                StartedAt = starts.TryGetValue(item.Id, out var started) ? started : null, PackedAt = packing?.CreatedAt, Planned = style?.Expected(half),
                Made = packing?.YieldTotalQuantityPacked > 0 ? packing.YieldTotalQuantityPacked : null,
                // A batch that was packed counts as made, also when it was cancelled afterwards.
                State = packing is not null ? done > end ? PlannedOutputState.PackedLate : PlannedOutputState.PackedOnTime
                    : item.Cancelled ? PlannedOutputState.Cancelled : done > end ? PlannedOutputState.Overdue : PlannedOutputState.NotDue,
                CancelReason = item.Cancelled && !string.IsNullOrWhiteSpace(item.ReasonForCancellation) ? item.ReasonForCancellation.Trim() : null,
            };
            if (row.State is not (PlannedOutputState.NotDue or PlannedOutputState.Cancelled)) row.DaysLate = done.DayNumber - end.DayNumber;
            return row;
        }).OrderBy(row => row.PlannedEnd).ThenBy(row => row.ProductName, StringComparer.OrdinalIgnoreCase).ThenBy(row => row.BatchNumber, StringComparer.Ordinal).ThenBy(row => row.BatchId).ToList();

        int Count(PlannedOutputState state) => report.Rows.Count(row => row.State == state);
        report.Totals = new PlannedOutputTotalsDto
        {
            Batches = report.Rows.Count, PackedOnTime = Count(PlannedOutputState.PackedOnTime), PackedLate = Count(PlannedOutputState.PackedLate), Overdue = Count(PlannedOutputState.Overdue),
            OverdueNotStarted = report.Rows.Count(row => row.State == PlannedOutputState.Overdue && row.StartedAt is null), NotDue = Count(PlannedOutputState.NotDue), Cancelled = Count(PlannedOutputState.Cancelled),
            MedianDaysLate = ProductionReportSource.Median(report.Rows.Where(row => row.State is PlannedOutputState.PackedLate or PlannedOutputState.Overdue).Select(row => (decimal?)row.DaysLate)),
            NoPlannedQuantity = report.Rows.Count(row => row.Planned is null),
        };
        report.Totals.OnTimePercent = ProductionReportSource.Percent(report.Totals.PackedOnTime, report.Totals.PackedOnTime + report.Totals.PackedLate + report.Totals.Overdue);
        report.ByProduct = report.Rows.GroupBy(row => (row.ProductId, row.PackingStyleId)).Select(group => Product(group.ToList()))
            .OrderBy(item => item.ProductName, StringComparer.OrdinalIgnoreCase).ThenBy(item => item.PackingStyle, StringComparer.OrdinalIgnoreCase).ThenBy(item => item.PackingStyleId).ToList();
        return report;
    }

    private static bool Packed(PlannedOutputRowDto row) => row.PackedAt.HasValue;

    private static PlannedOutputProductDto Product(List<PlannedOutputRowDto> rows)
    {
        var latest = rows[^1];
        // Without a plan, or with a packing record that has no count, a batch would break the sum.
        var counted = rows.Where(row => row.Planned.HasValue && (!Packed(row) || row.Made.HasValue)).ToList();
        decimal? Quantity(PlannedOutputState state) => counted.Count == 0 ? null : counted.Where(row => row.State == state).Sum(row => row.Planned);
        var item = new PlannedOutputProductDto
        {
            ProductId = latest.ProductId, ProductCode = latest.ProductCode, ProductName = latest.ProductName, PackingStyleId = latest.PackingStyleId, PackingStyle = latest.PackingStyle, Unit = latest.Unit,
            Batches = rows.Count, Packed = rows.Count(Packed), Overdue = rows.Count(row => row.State == PlannedOutputState.Overdue), NotDue = rows.Count(row => row.State == PlannedOutputState.NotDue),
            Cancelled = rows.Count(row => row.State == PlannedOutputState.Cancelled), NotCounted = rows.Count - counted.Count,
            MissingOverdue = Quantity(PlannedOutputState.Overdue), StillToCome = Quantity(PlannedOutputState.NotDue), MissingCancelled = Quantity(PlannedOutputState.Cancelled),
        };
        if (counted.Count == 0) return item;
        item.Planned = counted.Sum(row => row.Planned);
        item.Made = counted.Sum(row => row.Made ?? 0);
        item.BelowPlan = counted.Where(Packed).Sum(row => row.Planned - row.Made);
        item.OutputPercent = ProductionReportSource.Percent(item.Made, item.Planned - item.StillToCome);
        return item;
    }
}
