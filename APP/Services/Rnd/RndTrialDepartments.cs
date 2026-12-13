using DOMAIN.Entities.RndTrialBatches;
using DOMAIN.Entities.Warehouses;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Rnd;

/// <summary>R&amp;D has no store of its own. A trial is supplied by a department that keeps raw or packaging material.</summary>
internal static class RndTrialDepartments
{
    internal static readonly Error Unknown = Error.Validation("RndTrialBatch.Department", "Choose a department that has a raw or packaging material store.");

    /// <summary>The department that makes the project's product comes first.</summary>
    internal static async Task<List<RndTrialDepartmentDto>> List(ApplicationDbContext context, Guid projectId)
    {
        var maker = await context.RndProjects.IgnoreQueryFilters().Where(item => item.Id == projectId && item.ProductId != null).Select(item => (Guid?)item.Product.DepartmentId).SingleOrDefaultAsync();
        // The ordinary filters show people only their own department's products and stores. The R&D department that earlier
        // releases created by themselves is not offered: R&D is supplied by a working department.
        var stores = await context.Warehouses.IgnoreQueryFilters().AsNoTracking()
            .Where(item => item.DeletedAt == null && item.Department.DeletedAt == null && item.Department.Type != DepartmentType.RnD && (item.Type == WarehouseType.RawMaterialStorage || item.Type == WarehouseType.PackagedStorage))
            .Select(item => new { item.Department.Id, item.Department.Name, item.Type }).ToListAsync();
        return stores.GroupBy(item => (item.Id, item.Name)).Select(item => new RndTrialDepartmentDto
        {
            Id = item.Key.Id, Name = item.Key.Name, HasRawStore = item.Any(store => store.Type == WarehouseType.RawMaterialStorage),
            HasPackagingStore = item.Any(store => store.Type == WarehouseType.PackagedStorage), MakesProduct = item.Key.Id == maker,
        }).OrderByDescending(item => item.MakesProduct).ThenBy(item => item.Name).ToList();
    }
}
