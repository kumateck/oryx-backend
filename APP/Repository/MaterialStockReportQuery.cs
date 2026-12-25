using APP.Extensions;
using APP.Services.Materials;
using DOMAIN.Entities.Materials.Batch;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;

namespace APP.Repository;

internal static class MaterialStockReportQuery
{
    /// <summary>
    /// Where material stock is now: on a shelf, or issued to production and not used yet. Stock held for a batch but not issued is
    /// still on its shelf, so it is counted there only. See docs/expiry-report-departments.md.
    /// </summary>
    internal static IQueryable<MaterialStockPosition> Positions(ApplicationDbContext context)
    {
        var shelves = context.ShelfMaterialBatches.IgnoreQueryFilters().AsNoTracking()
            .Where(item => item.DeletedAt == null && item.Quantity > 0
                && item.WarehouseLocationShelf.WarehouseLocationRack.WarehouseLocation.Warehouse.DeletedAt == null
                && (item.WarehouseLocationShelf.WarehouseLocationRack.WarehouseLocation.Warehouse.Department == null || item.WarehouseLocationShelf.WarehouseLocationRack.WarehouseLocation.Warehouse.Department.DeletedAt == null))
            .Select(item => new MaterialStockPosition {
                MaterialBatchId = item.MaterialBatchId, DepartmentId = item.WarehouseLocationShelf.WarehouseLocationRack.WarehouseLocation.Warehouse.DepartmentId,
                DepartmentName = item.WarehouseLocationShelf.WarehouseLocationRack.WarehouseLocation.Warehouse.Department != null && item.WarehouseLocationShelf.WarehouseLocationRack.WarehouseLocation.Warehouse.Department.DeletedAt == null
                    ? item.WarehouseLocationShelf.WarehouseLocationRack.WarehouseLocation.Warehouse.Department.Name : null,
                WarehouseId = item.WarehouseLocationShelf.WarehouseLocationRack.WarehouseLocation.WarehouseId,
                WarehouseName = item.WarehouseLocationShelf.WarehouseLocationRack.WarehouseLocation.Warehouse.Name,
                UoMId = item.UoMId ?? item.MaterialBatch.UoMId,
                UoM = item.UoM != null ? item.UoM.Symbol : item.MaterialBatch.UoM.Symbol, Quantity = item.Quantity, IssuedToProduction = false,
            });
        var unissued = ProductionMaterialAllocator.UnissuedReservations(context);
        var reserved = context.MaterialBatchReservedQuantities.IgnoreQueryFilters().AsNoTracking()
            .Where(item => item.DeletedAt == null && item.ReleasedAt == null && item.Quantity > 0 && !unissued.Any(hold => hold.Id == item.Id) && item.Warehouse.DeletedAt == null
                && (item.Warehouse.Department == null || item.Warehouse.Department.DeletedAt == null))
            .Select(item => new MaterialStockPosition {
                MaterialBatchId = item.MaterialBatchId, DepartmentId = item.Warehouse.DepartmentId,
                DepartmentName = item.Warehouse.Department != null && item.Warehouse.Department.DeletedAt == null ? item.Warehouse.Department.Name : null,
                WarehouseId = item.WarehouseId, WarehouseName = item.Warehouse.Name,
                UoMId = item.UoM != null ? item.UoMId : item.MaterialBatch.UoMId,
                UoM = item.UoM != null ? item.UoM.Symbol : item.MaterialBatch.UoM.Symbol, Quantity = item.Quantity, IssuedToProduction = true,
            });
        return shelves.Concat(reserved);
    }

    internal static IQueryable<MaterialStockReportRow> Rows(ApplicationDbContext context, MaterialStockReportFilter filter, Guid? departmentId, DateTime now)
    {
        var positions = Positions(context);
        if (departmentId.HasValue) positions = positions.Where(item => item.DepartmentId == departmentId);
        var batches = context.MaterialBatches.IgnoreQueryFilters().AsNoTracking()
            .Where(batch => batch.DeletedAt == null && batch.Material.DeletedAt == null);
        if (filter.MaterialKind.HasValue) batches = batches.Where(batch => batch.Material.Kind == filter.MaterialKind);
        batches = filter.ExpiredOnly
            ? batches.WhereMaterialDate(batch => batch, date => date.HasValue && date.Value != DateTime.MinValue && date <= now)
            : batches.WhereMaterialDate(batch => batch, date => date == null || date == DateTime.MinValue || date > now);
        var corrections = MigrationBatchReferences.ApplicableCorrections(context);
        return from position in positions join batch in batches on position.MaterialBatchId equals batch.Id
            select new MaterialStockReportRow {
                BatchId = batch.Id, DepartmentId = position.DepartmentId, DepartmentName = position.DepartmentName,
                UoMId = position.UoMId, MaterialName = batch.Material.Name, MaterialCode = batch.Material.Code,
                BatchNumber = batch.BatchNumber,
                GrnNumber = batch.Grn != null ? batch.Grn.GrnNumber : batch.MigrationGrnNumber,
                ArNumber = corrections.Where(change => change.MaterialBatchId == batch.Id)
                    .OrderByDescending(change => change.OccurredAt).ThenByDescending(change => change.Id).Select(change => change.NewArNumber).FirstOrDefault()
                    ?? context.MaterialSamplings.Where(sample => sample.MaterialBatchId == batch.Id && sample.DeletedAt == null)
                        .OrderBy(sample => sample.CreatedAt).ThenBy(sample => sample.Id).Select(sample => sample.ArNumber).FirstOrDefault(),
                ManufacturerName = batch.Checklist != null && batch.Checklist.Manufacturer != null ? batch.Checklist.Manufacturer.Name : null,
                SupplierName = batch.Checklist != null && batch.Checklist.Supplier != null ? batch.Checklist.Supplier.Name : null,
                ManufacturingDate = batch.ManufacturingDate, ExpiryDate = batch.ExpiryDate, RetestDate = batch.RetestDate,
                Quantity = position.Quantity, UoM = position.UoM,
            };
    }
}

/// <summary>Part of a material batch in one place.</summary>
internal sealed class MaterialStockPosition
{
    public Guid MaterialBatchId { get; init; }
    public Guid? DepartmentId { get; init; }
    public string DepartmentName { get; init; }
    public Guid WarehouseId { get; init; }
    public string WarehouseName { get; init; }
    public Guid UoMId { get; init; }
    public string UoM { get; init; }
    public decimal Quantity { get; init; }
    public bool IssuedToProduction { get; init; }
}
