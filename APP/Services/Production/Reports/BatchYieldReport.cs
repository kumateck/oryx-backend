using APP.Utils;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.ProductionSchedules;
using DOMAIN.Entities.Reports.Production;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Production.Reports;

/// <summary>What each packed batch gave against its expected yield, and where the difference arose. See docs/batch-yield-report.md.</summary>
public sealed class BatchYieldReport(ApplicationDbContext db, ProductionReportSource source)
{
    public async Task<Result<BatchYieldReportDto>> Get(BatchYieldFilter filter, Guid actor)
    {
        if (filter.Limit is < 0.1m or > 50) return Error.Validation("BatchYield.Limit", "Choose a limit from 0.1 to 50 percent.");
        await using var moment = await source.Moment();
        var report = new BatchYieldReportDto { Limit = filter.Limit };
        if (await source.Open(report, filter, actor, PermissionKeys.CanViewBatchYieldReport) is { } refused) return refused;

        var (from, until) = ProductionReportSource.Period(report);
        var packed = (await db.FinalPackings.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking()
                .Where(item => item.DeletedAt == null && item.CreatedAt >= from && item.CreatedAt < until && !item.ProductionScheduleProduct.Cancelled
                    && (report.DepartmentId == null || item.ProductionScheduleProduct.Product.DepartmentId == report.DepartmentId))
                .Select(item => new
                {
                    item.Id, item.CreatedAt, BatchId = item.ProductionScheduleProductId, Style = item.ProductPackingId ?? item.ProductionScheduleProduct.ProductPackingId,
                    item.ProductionScheduleProduct.ProductId, item.ProductionScheduleProduct.Product.Code, item.ProductionScheduleProduct.Product.Name,
                    Department = item.ProductionScheduleProduct.Product.Department.Name, item.ProductionScheduleProduct.BatchNumber, item.ProductionScheduleProduct.BatchSize,
                    item.ExpectedYield, item.TotalWeightReceived, item.YieldTotalQuantityPacked, item.QualityControlAnalyticalSample, item.RetainedSamples, item.StabilitySamples,
                    item.TotalQuantityPacked, item.PercentageVarianceDescription,
                }).ToListAsync())
            // A batch has one packing record; an old duplicate must not count twice.
            .GroupBy(item => item.BatchId).Select(group => group.OrderByDescending(item => item.CreatedAt).First()).ToList();
        packed = ProductionReportSource.Choose(report, filter, packed, item => (item.ProductId, item.Name));

        var ids = packed.Select(item => item.BatchId).ToList();
        var records = await source.Records(ids);
        var standards = await source.Standards(packed.Select(item => item.Style));
        var reviews = (await db.PackingDeviations.IgnoreAutoIncludes().AsNoTracking().Where(item => ids.Contains(item.BatchId))
                .Select(item => new { item.BatchId, item.RequestedAt, item.Status, item.Comments }).ToListAsync())
            .GroupBy(item => item.BatchId).ToDictionary(group => group.Key, group => group.OrderByDescending(item => item.RequestedAt).First());

        report.Rows = packed.Select(item =>
        {
            var style = standards.At(item.Style, item.CreatedAt);
            var record = records.GetValueOrDefault(item.BatchId);
            var review = reviews.GetValueOrDefault(item.BatchId);
            var half = item.BatchSize == BatchSize.Half;
            var row = new BatchYieldRowDto
            {
                BatchId = item.BatchId, BatchNumber = string.IsNullOrWhiteSpace(record.Number) ? item.BatchNumber : record.Number, Rejected = record.Rejected,
                ProductId = item.ProductId, ProductCode = item.Code, ProductName = item.Name, DepartmentName = item.Department, HalfBatch = half,
                PackingStyleId = item.Style, PackingStyle = style?.Name, Unit = style?.Unit, PackedAt = item.CreatedAt, Expected = style?.Expected(half),
                // Syrup is not weighed. Its recorded count is the packing style's own, for a full batch, so it is not a second measurement.
                Bulk = item.TotalWeightReceived <= 0 ? BatchYieldBulk.NotWeighed : item.ExpectedYield > 0 ? BatchYieldBulk.Weighed : BatchYieldBulk.NotRecorded,
                Packed = item.YieldTotalQuantityPacked > 0 ? item.YieldTotalQuantityPacked : null,
                QualitySamples = item.QualityControlAnalyticalSample, RetainedSamples = item.RetainedSamples, StabilitySamples = item.StabilitySamples,
                Reason = Text(item.PercentageVarianceDescription), ReviewComment = Text(review?.Comments),
                Review = review?.Status switch
                {
                    null => BatchYieldReview.None, ApprovalStatus.Approved => BatchYieldReview.Accepted, ApprovalStatus.Rejected => BatchYieldReview.Refused, _ => BatchYieldReview.Waiting,
                },
            };
            row.BulkUnits = row.Bulk == BatchYieldBulk.Weighed ? item.ExpectedYield : null;
            row.AfterSamples = row.Packed - row.QualitySamples - row.RetainedSamples - row.StabilitySamples;
            if (row.AfterSamples is { } rest)
            {
                // What did not go into whole packs has to be less than one pack.
                var loose = rest - item.TotalQuantityPacked;
                row.CountsDisagree = loose < 0 || style?.UnitsPerPack is { } pack && loose >= pack;
                if (!row.CountsDisagree && style?.UnitsPerPack != null) row.Loose = loose;
            }
            row.BeforePacking = row.BulkUnits - row.Expected;
            row.InPacking = row.Packed - row.BulkUnits;
            row.Difference = row.Packed - row.Expected;
            row.YieldPercent = ProductionReportSource.Percent(row.Packed, row.Expected);
            row.PackingPercent = ProductionReportSource.Percent(row.Packed, row.BulkUnits);
            row.OutsideLimit = row.Difference is { } difference && Math.Abs(difference) * 100 > row.Expected * filter.Limit;
            return row;
        }).OrderByDescending(row => row.PackedAt).ThenBy(row => row.BatchNumber, StringComparer.Ordinal).ThenBy(row => row.BatchId).ToList();

        report.Totals = new BatchYieldTotalsDto
        {
            Batches = report.Rows.Count, Compared = report.Rows.Count(row => row.YieldPercent.HasValue), MedianYieldPercent = ProductionReportSource.Median(report.Rows.Select(row => row.YieldPercent)),
            MedianPackingPercent = ProductionReportSource.Median(report.Rows.Select(row => row.PackingPercent)), OutsideLimit = report.Rows.Count(row => row.OutsideLimit),
            Rejected = report.Rows.Count(row => row.Rejected), NotSplit = report.Rows.Count(row => row.YieldPercent.HasValue && row.BeforePacking is null), CountsDisagree = report.Rows.Count(row => row.CountsDisagree),
        };
        report.Months = report.Rows.GroupBy(row => new DateOnly(row.PackedAt.Year, row.PackedAt.Month, 1)).OrderBy(group => group.Key).Select(group => new BatchYieldMonthDto
        {
            Month = group.Key, Batches = group.Count(), Compared = group.Count(row => row.YieldPercent.HasValue),
            MedianYieldPercent = ProductionReportSource.Median(group.Select(row => row.YieldPercent)), OutsideLimit = group.Count(row => row.OutsideLimit),
        }).ToList();
        report.ByProduct = report.Rows.GroupBy(row => (row.ProductId, row.PackingStyleId)).Select(group => Product(group.ToList()))
            .OrderBy(item => item.ProductName, StringComparer.OrdinalIgnoreCase).ThenBy(item => item.PackingStyle, StringComparer.OrdinalIgnoreCase).ThenBy(item => item.PackingStyleId).ToList();
        return report;
    }

    private static BatchYieldProductDto Product(List<BatchYieldRowDto> rows)
    {
        // Rows come newest first, so names and units are the latest ones.
        var latest = rows[0];
        var compared = rows.Where(row => row.YieldPercent.HasValue).ToList();
        var split = compared.Where(row => row.BeforePacking.HasValue).ToList();
        var item = new BatchYieldProductDto
        {
            ProductId = latest.ProductId, ProductCode = latest.ProductCode, ProductName = latest.ProductName, PackingStyleId = latest.PackingStyleId, PackingStyle = latest.PackingStyle, Unit = latest.Unit,
            Batches = rows.Count, Compared = compared.Count, Expected = ProductionReportSource.Sum(compared.Select(row => row.Expected)), Packed = ProductionReportSource.Sum(compared.Select(row => row.Packed)),
            LowestPercent = compared.Min(row => row.YieldPercent), HighestPercent = compared.Max(row => row.YieldPercent),
            Split = split.Count, BeforePacking = ProductionReportSource.Sum(split.Select(row => row.BeforePacking)), InPacking = ProductionReportSource.Sum(split.Select(row => row.InPacking)),
            OutsideLimit = rows.Count(row => row.OutsideLimit), Rejected = rows.Count(row => row.Rejected), RejectedPacked = rows.Where(row => row.Rejected).Sum(row => row.Packed ?? 0),
        };
        item.Difference = item.Packed - item.Expected;
        item.YieldPercent = ProductionReportSource.Percent(item.Packed, item.Expected);
        return item;
    }

    private static string Text(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
