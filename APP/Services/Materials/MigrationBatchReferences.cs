using DOMAIN.Entities.Materials.StockMigrations;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;

namespace APP.Services.Materials;

/// <summary>Corrections override displayed references while source receipts remain unchanged.</summary>
public static class MigrationBatchReferences
{
    internal static IQueryable<DOMAIN.Entities.Materials.Batch.MigrationRetestDateChange> ApplicableCorrections(ApplicationDbContext context) =>
        context.MigrationRetestDateChanges.Where(c => c.NewArNumber != null
                && !context.MaterialSamplings.Any(s => s.MaterialBatchId == c.MaterialBatchId && s.CreatedAt > c.OccurredAt));

    public static IQueryable<string> Corrections(ApplicationDbContext context, Guid batchId) =>
        ApplicableCorrections(context).Where(c => c.MaterialBatchId == batchId)
            .OrderByDescending(c => c.OccurredAt).ThenByDescending(c => c.Id).Select(c => c.NewArNumber);

    public static IQueryable<string> SourceReferences(ApplicationDbContext context, Guid batchId) =>
        context.StockMigrationLines.Where(l => l.ImportedBatchId == batchId
                && l.StockMigration.Status == StockMigrationStatus.Approved && l.ArNumber != null && l.ArNumber != "")
            .Select(l => l.ArNumber).Distinct().OrderBy(ar => ar);

    internal static IQueryable<DOMAIN.Entities.MaterialSampling.MaterialSampling> NumberedSamples(ApplicationDbContext context) =>
        context.MaterialSamplings.Where(row => row.ArNumber != null && row.ArNumber.Trim() != "")
            .OrderByDescending(row => row.CreatedAt).ThenByDescending(row => row.Id);

    internal static async Task<Dictionary<Guid, string>> CurrentByBatch(
        ApplicationDbContext context, IEnumerable<Guid> batchIds)
    {
        var ids = batchIds.Distinct().ToArray();
        if (ids.Length == 0) return [];

        var corrections = await ApplicableCorrections(context).AsNoTracking().Where(row => ids.Contains(row.MaterialBatchId))
            .OrderByDescending(row => row.OccurredAt).ThenByDescending(row => row.Id)
            .Select(row => new { row.MaterialBatchId, ArNumber = row.NewArNumber }).ToListAsync();
        var samples = await NumberedSamples(context).AsNoTracking()
            .Where(row => ids.Contains(row.MaterialBatchId))
            .Select(row => new { row.MaterialBatchId, row.ArNumber }).ToListAsync();
        var imported = await context.StockMigrationLines.AsNoTracking()
            .Where(row => row.ImportedBatchId.HasValue && ids.Contains(row.ImportedBatchId.Value)
                && row.StockMigration.Status == StockMigrationStatus.Approved && row.ArNumber != null && row.ArNumber.Trim() != "")
            .Select(row => new { MaterialBatchId = row.ImportedBatchId.Value, row.ArNumber })
            .Distinct().OrderBy(row => row.ArNumber).ToListAsync();
        var importedByBatch = imported.GroupBy(row => row.MaterialBatchId)
            .ToDictionary(group => group.Key, group => string.Join(", ", group.Select(row => row.ArNumber)));
        return corrections.Concat(samples)
            .Select(row => new KeyValuePair<Guid, string>(row.MaterialBatchId, row.ArNumber))
            .Concat(importedByBatch).DistinctBy(row => row.Key).ToDictionary(row => row.Key, row => row.Value);
    }

    public static async Task<string> Current(ApplicationDbContext context, Guid batchId) =>
        await Corrections(context, batchId).FirstOrDefaultAsync()
        ?? await NumberedSamples(context).Where(s => s.MaterialBatchId == batchId).Select(s => s.ArNumber).FirstOrDefaultAsync()
        ?? string.Join(", ", await SourceReferences(context, batchId).ToListAsync());
}
