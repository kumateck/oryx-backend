using APP.Utils;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Reports.Production;
using DOMAIN.Entities.Requisitions;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Production.Reports;

/// <summary>What became of the packaging material of packed batches, beside the store's own records. See docs/packaging-use-report.md.</summary>
public sealed class PackagingUseReport(ApplicationDbContext db, ProductionReportSource source)
{
    private sealed record Moved(Guid BatchId, Guid MaterialId, decimal Quantity, string Unit);

    public async Task<Result<PackagingUseReportDto>> Get(PackagingUseFilter filter, Guid actor)
    {
        if (filter.Limit is < 0 or > 50) return Error.Validation("PackagingUse.Limit", "Choose a limit from 0 to 50 percent.");
        await using var moment = await source.Moment();
        var report = new PackagingUseReportDto { Limit = filter.Limit };
        if (await source.Open(report, filter, actor, PermissionKeys.CanViewPackagingUseReport) is { } refused) return refused;

        var (from, until) = ProductionReportSource.Period(report);
        var packed = (await db.FinalPackings.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking()
                .Where(item => item.DeletedAt == null && item.CreatedAt >= from && item.CreatedAt < until && !item.ProductionScheduleProduct.Cancelled
                    && (report.DepartmentId == null || item.ProductionScheduleProduct.Product.DepartmentId == report.DepartmentId))
                .Select(item => new
                {
                    item.Id, item.CreatedAt, BatchId = item.ProductionScheduleProductId, item.ProductionScheduleProduct.ProductId, item.ProductionScheduleProduct.Product.Code,
                    item.ProductionScheduleProduct.Product.Name, Department = item.ProductionScheduleProduct.Product.Department.Name, item.ProductionScheduleProduct.BatchNumber,
                }).ToListAsync())
            .GroupBy(item => item.BatchId).Select(group => group.OrderByDescending(item => item.CreatedAt).First()).ToList();
        packed = ProductionReportSource.Choose(report, filter, packed, item => (item.ProductId, item.Name));

        var ids = packed.Select(item => item.BatchId).ToList();
        var packingIds = packed.Select(item => item.Id).ToList();
        var records = await source.Records(ids);
        var lines = (await db.FinalPackingMaterials.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking().Where(item => item.DeletedAt == null && packingIds.Contains(item.FinalPackingId))
            .Select(item => new
            {
                item.FinalPackingId, item.MaterialId, item.Material.Code, item.Material.Name, item.ReceivedQuantity, item.SubsequentDeliveredQuantity, item.TotalReceivedQuantity, item.PackedQuantity,
                item.RejectedQuantity, item.SampledQuantity, item.ReturnedQuantity, item.PercentageVarianceDescription,
            }).ToListAsync()).ToLookup(item => item.FinalPackingId);
        var requested = (await db.RequisitionItems.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking()
            .Where(item => item.DeletedAt == null && item.RetiredByRepairId == null && item.Requisition.DeletedAt == null && item.Requisition.RequisitionType == RequisitionType.Stock
                && item.Requisition.Status != RequestStatus.Rejected && item.Requisition.ProductionScheduleProductId != null && ids.Contains(item.Requisition.ProductionScheduleProductId.Value)
                && item.Material.Kind == MaterialKind.Package)
            .Select(item => new { BatchId = item.Requisition.ProductionScheduleProductId.Value, item.MaterialId, item.Quantity, Unit = item.UoM.Symbol, item.IssueAdjustmentReason }).ToListAsync())
            .ToLookup(item => (item.BatchId, item.MaterialId));
        var issued = (await (from card in db.BinCardInformation.IgnoreQueryFilters().AsNoTracking()
                join requisition in db.Requisitions.IgnoreQueryFilters().AsNoTracking() on card.RequisitionId equals requisition.Id
                where card.QuantityIssued > 0 && card.DeletedAt == null && requisition.RequisitionType == RequisitionType.Stock && requisition.ProductionScheduleProductId != null
                    && ids.Contains(requisition.ProductionScheduleProductId.Value)
                select new { BatchId = requisition.ProductionScheduleProductId.Value, card.MaterialBatch.MaterialId, card.QuantityIssued, Unit = card.UoM.Symbol }).ToListAsync())
            .Select(item => new Moved(item.BatchId, item.MaterialId, item.QuantityIssued, item.Unit)).ToLookup(item => (item.BatchId, item.MaterialId));
        var returned = (await db.MaterialReturnNotePartialReturns.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking()
                .Where(item => item.DeletedAt == null && item.MaterialReturnNote.DeletedAt == null && ids.Contains(item.MaterialReturnNote.ProductionScheduleProductId))
                .Select(item => new { BatchId = item.MaterialReturnNote.ProductionScheduleProductId, item.MaterialId, item.Quantity, Unit = item.UoM.Symbol ?? item.MaterialBatch.UoM.Symbol }).ToListAsync())
            .Select(item => new Moved(item.BatchId, item.MaterialId, item.Quantity, item.Unit)).ToLookup(item => (item.BatchId, item.MaterialId));

        report.Rows = packed.SelectMany(batch => lines[batch.Id].GroupBy(line => line.MaterialId).Select(group =>
        {
            var line = group.First();
            var key = (batch.BatchId, line.MaterialId);
            var asked = requested[key].ToList();
            var number = records.GetValueOrDefault(batch.BatchId).Number;
            var unit = asked.Select(item => item.Unit).Distinct().Count() == 1 ? asked[0].Unit : null;
            var row = new PackagingUseRowDto
            {
                BatchId = batch.BatchId, BatchNumber = string.IsNullOrWhiteSpace(number) ? batch.BatchNumber : number, ProductId = batch.ProductId, ProductCode = batch.Code, ProductName = batch.Name,
                DepartmentName = batch.Department, PackedAt = batch.CreatedAt, MaterialId = line.MaterialId, MaterialCode = line.Code, MaterialName = line.Name, Unit = Smallest(unit),
                Received = group.Sum(item => item.ReceivedQuantity), Extra = group.Sum(item => item.SubsequentDeliveredQuantity), Total = group.Sum(item => item.TotalReceivedQuantity),
                Used = group.Sum(item => item.PackedQuantity), Rejected = group.Sum(item => item.RejectedQuantity), Sampled = group.Sum(item => item.SampledQuantity), Returned = group.Sum(item => item.ReturnedQuantity),
                Reason = Joined(group.Select(item => item.PercentageVarianceDescription)), IssueReason = Joined(asked.Select(item => item.IssueAdjustmentReason)),
                Required = unit is null ? null : asked.Sum(item => item.Quantity), StoreIssued = Same(issued[key], unit),
                ReturnNote = returned[key].Any() ? Same(returned[key], unit) : unit is null ? null : 0,
            };
            Finish(row);
            row.OverLimit = row.Total > 0 && row.Rejected * 100 > row.Total * filter.Limit;
            row.StoreDifference = row.Received - row.StoreIssued;
            row.NotReturned = row.ReturnNote is { } note && row.Returned > note ? row.Returned - note : row.ReturnNote is null ? null : 0;
            return row;
        })).OrderByDescending(row => row.PackedAt).ThenBy(row => row.BatchNumber, StringComparer.Ordinal).ThenBy(row => row.MaterialName, StringComparer.OrdinalIgnoreCase).ThenBy(row => row.MaterialId).ToList();

        report.Totals = new PackagingUseTotalsDto
        {
            Batches = packed.Count, BatchesWithoutMaterials = packed.Count(item => !lines[item.Id].Any()), Lines = report.Rows.Count, OverLimit = report.Rows.Count(row => row.OverLimit),
            NotAccounted = report.Rows.Count(row => row.NotAccounted != 0), DiffersFromStore = report.Rows.Count(row => row.StoreDifference is { } difference && difference != 0),
            NotReturned = report.Rows.Count(row => row.NotReturned > 0),
        };
        // A material counted in two units has a line for each.
        report.ByMaterial = report.Rows.GroupBy(row => (row.MaterialId, row.Unit)).Select(group =>
        {
            var item = new PackagingUseMaterialDto
            {
                MaterialId = group.Key.MaterialId, MaterialCode = group.First().MaterialCode, MaterialName = group.First().MaterialName, Unit = group.Key.Unit, Batches = group.Count(), OverLimit = group.Count(row => row.OverLimit),
                Received = group.Sum(row => row.Received), Extra = group.Sum(row => row.Extra), Total = group.Sum(row => row.Total), Used = group.Sum(row => row.Used),
                Rejected = group.Sum(row => row.Rejected), Sampled = group.Sum(row => row.Sampled), Returned = group.Sum(row => row.Returned),
            };
            Finish(item);
            return item;
        }).OrderByDescending(item => item.RejectedPercent).ThenBy(item => item.MaterialName, StringComparer.OrdinalIgnoreCase).ThenBy(item => item.Unit, StringComparer.Ordinal).ToList();
        return report;
    }

    private static void Finish(PackagingUseFiguresDto item)
    {
        // Small remainders of decimals that were entered in kg or converted are not material.
        item.NotAccounted = Math.Round(item.Total - item.Used - item.Rejected - item.Sampled - item.Returned, 3, MidpointRounding.AwayFromZero);
        item.UsedPercent = ProductionReportSource.Percent(item.Used, item.Total);
        item.RejectedPercent = ProductionReportSource.Percent(item.Rejected, item.Total);
    }

    /// <summary>Quantities of a batch are kept in the smallest unit of a family, also when the line names a larger one.</summary>
    private static string Smallest(string unit) => unit?.Trim().ToLowerInvariant() switch { "kg" or "g" or "mg" => "mg", "l" or "ml" => "ml", _ => unit };

    /// <summary>
    /// The sum in the numbers of the requisition line, compared as issuing itself does: quantities with the same unit as they are, others
    /// converted. Null without lines, or when a unit cannot be converted.
    /// </summary>
    private static decimal? Same(IEnumerable<Moved> lines, string unit)
    {
        var values = lines.Select(line => UomConverter.Convert(line.Quantity, line.Unit, unit)).ToList();
        return values.Count == 0 || values.Any(value => value is null) ? null : Math.Round(values.Sum(value => value!.Value), 3, MidpointRounding.AwayFromZero);
    }

    private static string Joined(IEnumerable<string> values) => values.Where(value => !string.IsNullOrWhiteSpace(value)).Select(value => value.Trim()).Distinct().ToList() is { Count: > 0 } kept ? string.Join(" · ", kept) : null;
}
