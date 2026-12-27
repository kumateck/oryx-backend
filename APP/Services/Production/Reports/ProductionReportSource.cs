using System.Data;
using APP.Services.Authorization;
using DOMAIN.Entities.Reports.Production;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SHARED;

namespace APP.Services.Production.Reports;

/// <summary>Who may see which department, the days asked for, and the facts about batches that every production report reads the same way.</summary>
public sealed class ProductionReportSource(ApplicationDbContext db)
{
    public const int LongestDays = 366;

    /// <summary>One moment for all figures of a report, so a batch packed meanwhile is not half counted.</summary>
    public async Task<IDbContextTransaction> Moment() =>
        db.Database.IsRelational() && db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead) : null;

    /// <summary>
    /// Fills what every report starts with. Production users get their own department; others get any production department, or all.
    /// Returns why the report is refused, or null.
    /// </summary>
    public async Task<Error> Open(ProductionReportDto report, ProductionReportFilter filter, Guid actor, string key)
    {
        report.GeneratedAt = DateTime.UtcNow;
        var today = DateOnly.FromDateTime(report.GeneratedAt);
        report.To = filter.To ?? today;
        report.From = filter.From ?? new DateOnly(report.To.Year, report.To.Month, 1).AddMonths(-2);
        if (filter.From.HasValue != filter.To.HasValue || report.From > report.To || report.To.Year > 2200 || report.From.Year < 2000)
            return Error.Validation("ProductionReport.Days", "Choose a first and a last day, the first not after the last.");
        if (report.To.DayNumber - report.From.DayNumber >= LongestDays)
            return Error.Validation("ProductionReport.Days", $"Choose at most {LongestDays} days.");

        if (!(await CurrentPermissionSet.Load(db, actor)).Contains(key)) return Error.Forbidden("ProductionReport.Permission", $"You need {key} for this report.");
        var account = await db.Users.IgnoreAutoIncludes().AsNoTracking().Where(user => user.Id == actor && !user.IsDisabled)
            .Select(user => new { user.DepartmentId, Type = (DepartmentType?)user.Department.Type }).SingleOrDefaultAsync();
        if (account?.Type is null) return Error.Forbidden("ProductionReport.Department", "An assigned department is required.");
        report.OwnDepartmentOnly = account.Type == DepartmentType.Production;
        if (report.OwnDepartmentOnly && filter.DepartmentId.HasValue && filter.DepartmentId != account.DepartmentId)
            return Error.Forbidden("ProductionReport.Department", "Production users can only report on their own department.");
        report.DepartmentId = report.OwnDepartmentOnly ? account.DepartmentId : filter.DepartmentId;
        // Archived departments still have history.
        var departments = await db.Departments.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking().Where(item => item.Type == DepartmentType.Production)
            .Select(item => new { item.Id, item.Name, item.DeletedAt }).ToListAsync();
        report.DepartmentName = departments.FirstOrDefault(item => item.Id == report.DepartmentId)?.Name;
        if (report.DepartmentId.HasValue && departments.All(item => item.Id != report.DepartmentId)) return Error.NotFound("ProductionReport.Department", "The production department was not found.");
        report.Departments = departments.Where(item => item.Id == report.DepartmentId || !report.OwnDepartmentOnly && item.DeletedAt == null)
            .Select(item => new ProductionReportChoiceDto { Id = item.Id, Name = item.Name }).OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase).ToList();
        return null;
    }

    /// <summary>The products that have batches in the period can be chosen. Leaves the batches of the chosen one.</summary>
    public static List<T> Choose<T>(ProductionReportDto report, ProductionReportFilter filter, List<T> batches, Func<T, (Guid Id, string Name)> product)
    {
        report.Products = batches.Select(product).DistinctBy(item => item.Id).Select(item => new ProductionReportChoiceDto { Id = item.Id, Name = item.Name })
            .OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase).ToList();
        report.ProductId = filter.ProductId;
        report.ProductName = report.Products.FirstOrDefault(item => item.Id == filter.ProductId)?.Name;
        return filter.ProductId is { } wanted ? batches.Where(batch => product(batch).Id == wanted).ToList() : batches;
    }

    public static (DateTime From, DateTime Until) Period(ProductionReportDto report) =>
        (report.From.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc), report.To.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));

    /// <summary>The number on the issued batch record, or the planned one where none was issued yet.</summary>
    public async Task<Dictionary<Guid, (string Number, bool Rejected)>> Records(List<Guid> batches) =>
        (await db.BatchManufacturingRecords.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking()
            .Where(record => batches.Contains(record.ProductionScheduleProductId) && !record.DeletedAt.HasValue)
            .Select(record => new { record.ProductionScheduleProductId, record.BatchNumber, record.IssuedDate, record.CreatedAt, record.Status }).ToListAsync())
        .GroupBy(record => record.ProductionScheduleProductId)
        .ToDictionary(group => group.Key, group =>
        {
            var record = group.OrderByDescending(item => item.IssuedDate.HasValue).ThenByDescending(item => item.IssuedDate).ThenByDescending(item => item.CreatedAt).First();
            return (record.BatchNumber, record.Status == DOMAIN.Entities.Products.Production.BatchManufacturingStatus.Rejected);
        });

    /// <summary>The packing styles as they were on a day.</summary>
    public async Task<PackingStandards> Standards(IEnumerable<Guid?> styles)
    {
        var ids = styles.OfType<Guid>().Distinct().ToList();
        var revisions = await db.ProductPackingRevisions.AsNoTracking().Where(item => ids.Contains(item.ProductPackingId))
            .Select(item => new PackingStandard(item.ProductPackingId, item.Name, item.ExpectedYield, item.BasePackingUomSymbol ?? item.BasePackingUomName, item.UnitsPerPack, item.ChangedAt)).ToListAsync();
        var known = revisions.Select(item => item.StyleId).ToHashSet();
        var others = ids.Where(id => !known.Contains(id)).ToList();
        revisions.AddRange((await db.ProductPackings.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking().Where(item => others.Contains(item.Id))
            .Select(item => new { item.Id, item.Name, item.ExpectedYield, Unit = item.BasePackingUoM.Symbol ?? item.BasePackingUoM.Name }).ToListAsync())
            .Select(item => new PackingStandard(item.Id, item.Name, item.ExpectedYield, item.Unit, null, DateTime.MinValue)));
        return new PackingStandards(revisions);
    }

    /// <summary>The middle value, or the mean of the two in the middle. Null without values.</summary>
    public static decimal? Median(IEnumerable<decimal?> values)
    {
        var sorted = values.OfType<decimal>().Order().ToList();
        return sorted.Count == 0 ? null : Round((sorted[(sorted.Count - 1) / 2] + sorted[sorted.Count / 2]) / 2);
    }

    public static decimal? Percent(decimal? part, decimal? whole) => part.HasValue && whole > 0 ? Round(part.Value / whole.Value * 100) : null;
    public static decimal Round(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);
    /// <summary>A sum of nothing known is not known.</summary>
    public static decimal? Sum(IEnumerable<decimal?> values) => values.OfType<decimal>().ToList() is { Count: > 0 } known ? known.Sum() : null;
}

public sealed record PackingStandard(Guid StyleId, string Name, decimal ExpectedYield, string Unit, decimal? UnitsPerPack, DateTime ChangedAt)
{
    /// <summary>What a batch should give, or null when the style has no expected yield.</summary>
    public decimal? Expected(bool half) => ExpectedYield > 0 ? decimal.Round(half ? ExpectedYield / 2 : ExpectedYield, 0, MidpointRounding.AwayFromZero) : null;
}

public sealed class PackingStandards(IEnumerable<PackingStandard> revisions)
{
    private readonly Dictionary<Guid, List<PackingStandard>> styles = revisions.GroupBy(item => item.StyleId).ToDictionary(group => group.Key, group => group.OrderBy(item => item.ChangedAt).ToList());

    /// <summary>The version in force at a moment. Before the first version ORYX kept, the first one counts.</summary>
    public PackingStandard At(Guid? style, DateTime moment) =>
        style is { } id && styles.TryGetValue(id, out var versions) ? versions.LastOrDefault(item => item.ChangedAt <= moment) ?? versions[0] : null;
}
