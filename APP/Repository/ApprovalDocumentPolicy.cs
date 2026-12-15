using APP.Services.Reviews;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Requisitions;
using DOMAIN.Entities.StockAdjustments;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

internal static class ApprovalDocumentPolicy
{
    internal const string StockRequisition = ReviewDocumentTypes.StockRequisition;
    internal const string RawStockAdjustment = "RawStockAdjustment";
    internal const string PackageStockAdjustment = "PackageStockAdjustment";

    internal static bool AllowsAlternativeRoles(string itemType) =>
        itemType is RawStockAdjustment or PackageStockAdjustment;

    internal static async Task<string[]> ConfigurationTypesFor(ApplicationDbContext context, string modelType, Guid modelId)
    {
        if (modelType == nameof(StockAdjustment))
        {
            // Resolve the kind from the counted shelf stock, including shelf rows retired since submission.
            var kinds = await context.StockAdjustmentLines.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking()
                .Where(line => line.StockAdjustmentId == modelId && line.DeletedAt == null
                    && line.StockAdjustment.TargetType == StockAdjustmentTarget.Material)
                .Select(line => line.ShelfMaterialBatchId == null ? (MaterialKind?)null : line.ShelfMaterialBatch.MaterialBatch.Material.Kind)
                .Distinct().ToListAsync();
            if (kinds.Count == 1)
            {
                if (kinds[0] == MaterialKind.Raw) return [RawStockAdjustment, modelType];
                if (kinds[0] == MaterialKind.Package) return [PackageStockAdjustment, modelType];
            }
            return [modelType];
        }

        if (modelType is not (ReviewDocumentTypes.RawStockRequisition or ReviewDocumentTypes.PackageStockRequisition))
            return [modelType];
        var department = await context.Requisitions.AsNoTracking().Where(row => row.Id == modelId && row.RequisitionType == RequisitionType.Stock)
            .Select(row => (Guid?)row.DepartmentId).SingleOrDefaultAsync();
        return StockRequisitionTypes(modelType, department);
    }

    /// <summary>The workflows a raw or packaging stock requisition uses, most specific first: its department's, the kind's, then the default.</summary>
    internal static string[] StockRequisitionTypes(string modelType, Guid? department) => department.HasValue
        ? [$"{modelType}:{department.Value:D}", modelType, StockRequisition]
        : [modelType, StockRequisition];

    internal static async Task<Result> ValidateDepartmentOverride(ApplicationDbContext context, string itemType)
    {
        var parts = itemType.Split(':');
        if (parts[0] is not (ReviewDocumentTypes.RawStockRequisition or ReviewDocumentTypes.PackageStockRequisition) || parts.Length == 1)
            return Result.Success();
        if (parts.Length != 2 || !Guid.TryParseExact(parts[1], "D", out var department)
            || itemType != $"{parts[0]}:{department:D}"
            || !await context.Departments.AsNoTracking().AnyAsync(row => row.Id == department && row.Type == DepartmentType.Production))
            return Error.Validation("Approval.Department", "Choose a current production department for this stock approval workflow.");
        return Result.Success();
    }
}
