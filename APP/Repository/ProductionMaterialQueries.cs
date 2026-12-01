using AutoMapper;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.Products.Production;
using DOMAIN.Entities.ProductionSchedules;
using DOMAIN.Entities.Requisitions;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

internal static class ProductionMaterialQueries
{
    private sealed record Row(ProductionMaterialRequirement Requirement, Material Material, Material Parent,
        Material Direct, MaterialDepartment Department, UnitOfMeasure Unit, UnitOfMeasure BaseUnit, decimal OnHand,
        decimal Reserved, decimal ReservedAll, decimal Consumed, decimal Extra, MaterialRequisitionStatus Status,
        List<MaterialStockLotDto> FreeLots, List<MaterialStockLotDto> ReservedLots);

    internal static async Task<Result<List<ProductionScheduleProcurementDto>>> Raw(ApplicationDbContext context,
        IMapper mapper, ProductionMaterialConfiguration configuration, MaterialRequisitionStatus? status)
    {
        var result = await Read(context, configuration);
        if (result.IsFailure) return result.Error;
        return result.Value.Where(row => !status.HasValue || row.Status == status).Select(row => new ProductionScheduleProcurementDto
        {
            Material = mapper.Map<MaterialDto>(row.Material), BaseUoM = mapper.Map<UnitOfMeasureDto>(row.BaseUnit),
            BaseQuantity = row.Requirement.BaseQuantity, PrescribedQuantity = row.Requirement.PrescribedQuantity,
            QuantityNeeded = row.Requirement.Quantity, QuantityOnHand = row.OnHand, Status = row.Status,
            StorageWarehouseId = configuration.StorageWarehouseId, ProductionWarehouseId = configuration.ProductionWarehouseId,
            MaterialDepartment = Department(mapper, row), FrozenQuantity = row.Reserved, TotalFrozenQuantity = row.ReservedAll,
            ConsumedQuantity = row.Consumed, ExtraQuantity = row.Extra, IsSubstitute = row.Parent is not null,
            FreeLots = row.FreeLots, ReservedLots = row.ReservedLots,
            ParentMaterial = mapper.Map<MaterialDto>(row.Parent)
        }).ToList();
    }

    internal static async Task<Result<List<ProductionScheduleProcurementPackageDto>>> Packaging(ApplicationDbContext context,
        IMapper mapper, ProductionMaterialConfiguration configuration, MaterialRequisitionStatus? status)
    {
        var result = await Read(context, configuration);
        if (result.IsFailure) return result.Error;
        return result.Value.Where(row => !status.HasValue || row.Status == status).Select(row => new ProductionScheduleProcurementPackageDto
        {
            Material = mapper.Map<MaterialDto>(row.Material), DirectLinkMaterial = mapper.Map<MaterialDto>(row.Direct),
            BaseQuantity = row.Requirement.BaseQuantity, PrescribedQuantity = row.Requirement.PrescribedQuantity,
            QuantityNeeded = row.Requirement.Quantity, QuantityOnHand = row.OnHand, Status = row.Status,
            UnitCapacity = row.Requirement.UnitCapacity, PackingExcessMargin = row.Requirement.Allowance,
            StorageWarehouseId = configuration.StorageWarehouseId, ProductionWarehouseId = configuration.ProductionWarehouseId,
            MaterialDepartment = Department(mapper, row), FrozenQuantity = row.Reserved, TotalFrozenQuantity = row.ReservedAll,
            ConsumedQuantity = row.Consumed, ExtraQuantity = row.Extra, IsSubstitute = row.Parent is not null,
            FreeLots = row.FreeLots, ReservedLots = row.ReservedLots,
            ParentMaterial = mapper.Map<MaterialDto>(row.Parent)
        }).ToList();
    }

    private static MaterialDepartmentDetails Department(IMapper mapper, Row row) => new()
    {
        Department = mapper.Map<CollectionItemDto>(row.Department?.Department), UoM = mapper.Map<UnitOfMeasureDto>(row.Unit),
        Density = row.Requirement.DensityGramsPerMilliliter > 0 ? row.Requirement.DensityGramsPerMilliliter : row.Material.DensityGramsPerMilliliter ?? row.Department?.Density ?? 0,
        ReOrderLevel = row.Department?.ReOrderLevel ?? 0,
        MinimumStockLevel = row.Department?.MinimumStockLevel ?? 0, MaximumStockLevel = row.Department?.MaximumStockLevel ?? 0
    };

    private static async Task<Result<List<Row>>> Read(ApplicationDbContext context, ProductionMaterialConfiguration configuration)
    {
        var requirements = await ProductionMaterialSources.Requirements(context, configuration.RequirementsJson);
        var ids = requirements.SelectMany(item => new[] { item.MaterialId, item.SourceMaterialId, item.DirectLinkMaterialId.GetValueOrDefault() }).Distinct().ToList();
        var materials = await context.Materials.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking().AsSplitQuery().Include(item => item.MaterialCategory)
            .Include(item => item.Batches.Where(batch => batch.DeletedAt == null))
                .ThenInclude(batch => batch.ReservedQuantities.Where(item => item.DeletedAt == null && item.ReleasedAt == null))
            .Where(item => ids.Contains(item.Id)).ToDictionaryAsync(item => item.Id);
        var units = await context.UnitOfMeasures.IgnoreQueryFilters().AsNoTracking().ToDictionaryAsync(item => item.Id);
        var departments = await context.MaterialDepartments.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking().Include(item => item.Department)
            .Where(item => ids.Contains(item.MaterialId) && item.DepartmentId == configuration.DepartmentId && item.DeletedAt == null).ToListAsync();
        // Free stock in the store follows the one stock rule (StoreStock), as the warehouse's approved-materials page does:
        // usable, in-date lots less live holds (capped at their shelf). Issued holds and holds for cancelled batches
        // do not count, and a lot whose unit cannot be converted is unavailable rather than failing the whole list.
        var stockUnits = requirements.GroupBy(item => item.MaterialId).ToDictionary(group => group.Key, group =>
            ((string?)group.First().Unit, group.First().DensityGramsPerMilliliter > 0 ? (decimal?)group.First().DensityGramsPerMilliliter : null));
        var lots = await ProductionScheduleStockLots.Read(context, configuration.ProductionScheduleProductId,
            configuration.StorageWarehouseId, configuration.ProductionWarehouseId, stockUnits);
        var reservations = await context.MaterialBatchReservedQuantities.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking().Include(item => item.MaterialBatch)
            .Where(item => ids.Contains(item.MaterialBatch.MaterialId) && item.ProductionScheduleProductId == configuration.ProductionScheduleProductId
                && item.WarehouseId == configuration.ProductionWarehouseId && item.ReleasedAt == null).ToListAsync();
        var activeRequestIds = APP.Services.Production.StockRequisitionState.Active(context).Select(r => r.Id);
        var items = await context.RequisitionItems.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking().Include(item => item.Requisition)
            .Where(item => item.Requisition.ProductionScheduleProductId == configuration.ProductionScheduleProductId
                && activeRequestIds.Contains(item.RequisitionId) && item.Requisition.RequisitionType == RequisitionType.Stock && item.Requisition.Status != RequestStatus.Rejected && item.DeletedAt == null && item.Requisition.DeletedAt == null).ToListAsync();
        var extras = await context.ProductionExtraPackings.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking()
            .Where(item => item.ProductionScheduleProductId == configuration.ProductionScheduleProductId && item.DeletedAt == null
                && item.Status == ProductionExtraPackingStatus.Approved).ToListAsync();
        var result = new List<Row>();
        foreach (var requirement in requirements)
        {
            if (!materials.TryGetValue(requirement.MaterialId, out var material) || !units.TryGetValue(requirement.UnitId, out var unit))
                return Error.Validation("Production.Configuration", "The applied material or unit cannot be read. Reconcile this batch's configuration.");
            if (!string.Equals(unit.Symbol?.Trim(), requirement.Unit.Trim(), StringComparison.OrdinalIgnoreCase))
                return Error.Validation("Production.Units", "The applied stock unit's definition changed. Reconcile the units before continuing.");
            decimal? Sum(IEnumerable<(decimal Quantity, Guid Unit)> values)
            {
                var converted = values.Select(value => MaterialDensity.Convert(value.Quantity, units.GetValueOrDefault(value.Unit)?.Symbol, requirement.Unit, requirement.DensityGramsPerMilliliter)).ToList();
                return converted.Any(value => !value.HasValue) ? null : converted.Sum(value => value.GetValueOrDefault());
            }
            var own = reservations.Where(item => item.MaterialBatch.MaterialId == requirement.MaterialId
                && item.ProductionScheduleProductId == configuration.ProductionScheduleProductId).ToList();
            var level = lots.Stock.GetValueOrDefault(requirement.MaterialId, StoreStockLevel.None);
            // On hand is what can be issued (usable); held is every live hold on it, so on hand less held is the free stock.
            decimal? onHand = level.Usable, all = level.Held;
            var reserved = Sum(own.Where(item => item.DeletedAt == null).Select(item => (item.Quantity, item.UoMId)));
            var consumed = Sum(own.Where(item => item.DeletedAt.HasValue).Select(item => (item.Quantity, item.UoMId)));
            var extra = Sum(extras.Where(item => item.MaterialId == requirement.MaterialId).Select(item => (item.Quantity, item.UoMId)));
            if (reserved is null || consumed is null || extra is null)
            {
                var stray = own.Select(item => item.UoMId).Concat(extras.Where(item => item.MaterialId == requirement.MaterialId).Select(item => item.UoMId))
                    .Select(id => units.GetValueOrDefault(id)?.Symbol ?? "no unit").Distinct()
                    .Where(symbol => MaterialDensity.Convert(1, symbol, requirement.Unit, requirement.DensityGramsPerMilliliter) is null);
                return Error.Validation("Production.Units",
                    $"{material.Code} {material.Name}: this batch's holds or extra requests are recorded in {string.Join(", ", stray)}, which cannot be converted to the batch's unit {requirement.Unit}"
                    + (requirement.DensityGramsPerMilliliter > 0 ? "." : " without a verified density. Record the material's density, or reconcile this batch's configuration."));
            }
            var requested = items.Where(item => item.MaterialId == requirement.MaterialId).ToList();
            var state = consumed > 0 ? MaterialRequisitionStatus.Supplied
                : requested.Any(item => item.Status == RequestStatus.Completed || item.Requisition.Status == RequestStatus.Completed) ? MaterialRequisitionStatus.Issued
                : requested.Count > 0 ? MaterialRequisitionStatus.StockRequisition
                : reserved + Math.Max(0, onHand.Value - all.Value) >= requirement.Quantity ? MaterialRequisitionStatus.InHouse : MaterialRequisitionStatus.None;
            result.Add(new Row(requirement, material, requirement.SourceMaterialId != requirement.MaterialId ? materials.GetValueOrDefault(requirement.SourceMaterialId) : null,
                materials.GetValueOrDefault(requirement.DirectLinkMaterialId.GetValueOrDefault()), departments.FirstOrDefault(item => item.MaterialId == requirement.MaterialId),
                unit, units.GetValueOrDefault(requirement.BaseUnitId) ?? unit, onHand.Value, reserved.Value, all.Value, consumed.Value, extra.Value, state,
                lots.Free[requirement.MaterialId].ToList(), lots.Reserved[requirement.MaterialId].ToList()));
        }
        return result;
    }
}
