using APP.Services.Reviews;
using DOMAIN.Entities.Requisitions;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

internal static class ApprovalDocumentPolicy
{
    internal const string StockRequisition = ReviewDocumentTypes.StockRequisition;

    internal static async Task<string[]> ConfigurationTypesFor(ApplicationDbContext context, string modelType, Guid modelId)
    {
        if (modelType is not (ReviewDocumentTypes.RawStockRequisition or ReviewDocumentTypes.PackageStockRequisition))
            return [modelType];
        var department = await context.Requisitions.AsNoTracking().Where(row => row.Id == modelId && row.RequisitionType == RequisitionType.Stock)
            .Select(row => (Guid?)row.DepartmentId).SingleOrDefaultAsync();
        return department.HasValue
            ? [$"{modelType}:{department.Value:D}", modelType, StockRequisition]
            : [modelType, StockRequisition];
    }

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
