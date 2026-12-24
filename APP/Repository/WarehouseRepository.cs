using APP.Services.Reviews;
using APP.Services.Approvals;
using DOMAIN.Entities.Approvals;
using System.Data;
using APP.Extensions;
using APP.IRepository;
using APP.Services.Authorization;
using APP.Utils;
using AutoMapper;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.BinCards;
using DOMAIN.Entities.Checklists;
using DOMAIN.Entities.Forms;
using DOMAIN.Entities.Grns;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.MaterialSampling;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.Requisitions;
using DOMAIN.Entities.Users;
using DOMAIN.Entities.Warehouses;
using DOMAIN.Entities.Warehouses.Request;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SHARED;

namespace APP.Repository;

public class WarehouseRepository(
    ApplicationDbContext context,
    IMapper mapper,
    IMaterialRepository materialRepository,
    ILogger<WarehouseRepository> logger
) : IWarehouseRepository
{
    public async Task<Result<Guid>> CreateWarehouse(CreateWarehouseRequest request)
    {
        var warehouse = mapper.Map<Warehouse>(request);
        await context.Warehouses.AddAsync(warehouse);
        await context.SaveChangesAsync();

        return warehouse.Id;
    }

    public async Task<Result<WarehouseDto>> GetWarehouse(Guid warehouseId)
    {
        var warehouse = await context
            .Warehouses.Include(w => w.Locations)
                .ThenInclude(wl => wl.Racks)
                    .ThenInclude(r => r.Shelves)
                        .ThenInclude(s => s.MaterialBatches)
                            .ThenInclude(smb => smb.MaterialBatch)
                                .ThenInclude(mb => mb.Material)
            .Include(w => w.Locations)
                .ThenInclude(wl => wl.Racks)
                    .ThenInclude(r => r.Shelves)
                        .ThenInclude(s => s.MaterialBatches)
                            .ThenInclude(smb => smb.MaterialBatch)
                                .ThenInclude(mb => mb.Checklist)
            .FirstOrDefaultAsync(w => w.Id == warehouseId);

        return warehouse is null
            ? Error.NotFound("Warehouse.NotFound", "Warehouse not found")
            : mapper.Map<WarehouseDto>(warehouse);
    }

    public async Task<Result<List<WarehouseDto>>> GetWarehousesByDepartment(Guid departmentId)
    {
        var department = await context
            .Departments.IgnoreAutoIncludes()
            .FirstOrDefaultAsync(d => d.Id == departmentId);
        if (department is null)
            return Error.NotFound("Department.NotFound", "Department not found");

        var warehouses = await context
            .Warehouses.AsSplitQuery()
            .IgnoreQueryFilters()
            .Include(w => w.Locations)
                .ThenInclude(wl => wl.Racks)
                    .ThenInclude(r => r.Shelves)
                        .ThenInclude(s => s.MaterialBatches)
                            .ThenInclude(smb => smb.MaterialBatch)
                                .ThenInclude(mb => mb.Material)
            .Include(w => w.Locations)
                .ThenInclude(wl => wl.Racks)
                    .ThenInclude(r => r.Shelves)
                        .ThenInclude(s => s.MaterialBatches)
                            .ThenInclude(smb => smb.MaterialBatch)
                                .ThenInclude(mb => mb.Checklist)
            .Where(w => w.DepartmentId == departmentId)
            .ToListAsync();

        if (department.Division == Division.BetaLactam)
        {
            var betaWarehouse = await context
                .Warehouses.AsSplitQuery()
                .IgnoreQueryFilters()
                .Include(w => w.Locations)
                    .ThenInclude(wl => wl.Racks)
                        .ThenInclude(r => r.Shelves)
                            .ThenInclude(s => s.MaterialBatches)
                                .ThenInclude(smb => smb.MaterialBatch)
                                    .ThenInclude(mb => mb.Material)
                .Include(w => w.Locations)
                    .ThenInclude(wl => wl.Racks)
                        .ThenInclude(r => r.Shelves)
                            .ThenInclude(s => s.MaterialBatches)
                                .ThenInclude(smb => smb.MaterialBatch)
                                    .ThenInclude(mb => mb.Checklist)
                .FirstOrDefaultAsync(w =>
                    !w.DepartmentId.HasValue && w.Division == Division.BetaLactam
                );
            warehouses.Add(betaWarehouse);
        }
        else
        {
            var nonBetaWarehouse = await context
                .Warehouses.AsSplitQuery()
                .IgnoreQueryFilters()
                .Include(w => w.Locations)
                    .ThenInclude(wl => wl.Racks)
                        .ThenInclude(r => r.Shelves)
                            .ThenInclude(s => s.MaterialBatches)
                                .ThenInclude(smb => smb.MaterialBatch)
                                    .ThenInclude(mb => mb.Material)
                .Include(w => w.Locations)
                    .ThenInclude(wl => wl.Racks)
                        .ThenInclude(r => r.Shelves)
                            .ThenInclude(s => s.MaterialBatches)
                                .ThenInclude(smb => smb.MaterialBatch)
                                    .ThenInclude(mb => mb.Checklist)
                .FirstOrDefaultAsync(w =>
                    !w.DepartmentId.HasValue && w.Division == Division.NonBetaLactam
                );
            warehouses.Add(nonBetaWarehouse);
        }

        return mapper.Map<List<WarehouseDto>>(warehouses);
    }

    public async Task<Result<Paginateable<IEnumerable<WarehouseDto>>>> GetWarehouses(
        Guid roleId,
        Guid departmentId,
        int page,
        int pageSize,
        string searchQuery,
        WarehouseType? type
    )
    {
        var role = await context.Roles.FirstOrDefaultAsync(r => r.Id == roleId);
        if (role is null)
            return Error.NotFound("Role.NotFound", "Role not found");

        var department = await context.Departments.FirstOrDefaultAsync(d => d.Id == departmentId);
        if (department is null)
            return Error.NotFound("Department.NotFound", "Department not found");

        var query = context
            .Warehouses.IgnoreQueryFilters()
            .AsSplitQuery()
            .Include(w => w.Locations)
                .ThenInclude(wl => wl.Racks)
                    .ThenInclude(r => r.Shelves)
                        .ThenInclude(s => s.MaterialBatches)
                            .ThenInclude(smb => smb.MaterialBatch)
                                .ThenInclude(mb => mb.Material)
            .Include(w => w.Locations)
                .ThenInclude(wl => wl.Racks)
                    .ThenInclude(r => r.Shelves)
                        .ThenInclude(s => s.MaterialBatches)
                            .ThenInclude(smb => smb.MaterialBatch)
                                .ThenInclude(mb => mb.Checklist)
            .Where(w => w.Type != WarehouseType.Production)
            .AsQueryable();

        if (role.Type == DepartmentType.Production)
        {
            query = query.Where(w =>
                w.DepartmentId == departmentId
                || (
                    w.Type == WarehouseType.FinishedGoodsStorage
                    && w.Division == department.Division
                )
            );
        }

        if (type.HasValue)
        {
            query = query.Where(q => q.Type == type);
        }

        if (!string.IsNullOrEmpty(searchQuery))
        {
            query = query.WhereSearch(searchQuery, w => w.Name, w => w.Description);
        }

        return await PaginationHelper.GetPaginatedResultAsync(
            query,
            page,
            pageSize,
            mapper.Map<WarehouseDto>
        );
    }

    public async Task<Result> UpdateWarehouse(
        CreateWarehouseRequest request,
        Guid warehouseId,
        Guid userId
    )
    {
        var existingWarehouse = await context.Warehouses.FirstOrDefaultAsync(w =>
            w.Id == warehouseId
        );
        if (existingWarehouse is null)
        {
            return Error.NotFound("Warehouse.NotFound", "Warehouse not found");
        }

        mapper.Map(request, existingWarehouse);
        existingWarehouse.LastUpdatedById = userId;

        context.Warehouses.Update(existingWarehouse);
        await context.SaveChangesAsync();
        return Result.Success();
    }

    // Delete Warehouse (soft delete)
    public async Task<Result> DeleteWarehouse(Guid warehouseId, Guid userId)
    {
        var warehouse = await context.Warehouses.FirstOrDefaultAsync(w => w.Id == warehouseId);
        if (warehouse is null)
        {
            return Error.NotFound("Warehouse.NotFound", "Warehouse not found");
        }

        warehouse.DeletedAt = DateTime.UtcNow;
        warehouse.LastDeletedById = userId;

        context.Warehouses.Update(warehouse);
        await context.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<Result<Guid>> CreateWarehouseLocation(
        CreateWarehouseLocationRequest request,
        Guid warehouseId,
        Guid userId
    )
    {
        var warehouse = await context.Warehouses.FirstOrDefaultAsync(w => w.Id == warehouseId);

        if (warehouse == null)
        {
            return Error.NotFound("Warehouse.NotFound", "Warehouse not found");
        }

        var existingLocation = await context.WarehouseLocations.AnyAsync(w =>
            w.WarehouseId == warehouseId
            && w.FloorName == request.FloorName
            && w.Name == request.Name
        );

        if (existingLocation)
            return Error.Conflict(
                "WarehouseLocation.AlreadyExists",
                "Warehouse location already exists"
            );

        var location = mapper.Map<WarehouseLocation>(request);
        location.WarehouseId = warehouseId;
        location.CreatedById = userId;

        await context.WarehouseLocations.AddAsync(location);
        await context.SaveChangesAsync();

        return location.Id;
    }

    public async Task<Result<WarehouseLocationRackDto>> GetWarehouseLocation(Guid locationId)
    {
        var rack = await context
            .WarehouseLocations.AsSplitQuery()
            .Include(r => r.Warehouse)
            .Include(wl => wl.Racks)
                .ThenInclude(r => r.Shelves)
                    .ThenInclude(s => s.MaterialBatches)
                        .ThenInclude(smb => smb.MaterialBatch)
                            .ThenInclude(mb => mb.Material)
            .Include(wl => wl.Racks)
                .ThenInclude(r => r.Shelves)
                    .ThenInclude(s => s.MaterialBatches)
                        .ThenInclude(smb => smb.MaterialBatch)
                            .ThenInclude(mb => mb.Checklist)
            .FirstOrDefaultAsync(r => r.Id == locationId);

        return rack is null
            ? Error.NotFound("WarehouseLocation.NotFound", "Warehouse location not found")
            : mapper.Map<WarehouseLocationRackDto>(rack);
    }

    public async Task<
        Result<Paginateable<IEnumerable<WarehouseLocationDto>>>
    > GetWarehouseLocations(int page, int pageSize, string searchQuery, MaterialKind? kind = null)
    {
        var query = context
            .WarehouseLocations.AsSplitQuery()
            .Include(r => r.Warehouse)
            .Include(wl => wl.Racks)
                .ThenInclude(r => r.Shelves)
                    .ThenInclude(s => s.MaterialBatches)
                        .ThenInclude(smb => smb.MaterialBatch)
                            .ThenInclude(mb => mb.Material)
            .Include(wl => wl.Racks)
                .ThenInclude(r => r.Shelves)
                    .ThenInclude(s => s.MaterialBatches)
                        .ThenInclude(smb => smb.MaterialBatch)
                            .ThenInclude(mb => mb.Checklist)
            .AsQueryable();

        if (!string.IsNullOrEmpty(searchQuery))
        {
            query = query.WhereSearch(searchQuery, w => w.Name);
        }

        if (kind.HasValue)
        {
            var warehouseType =
                kind == MaterialKind.Raw
                    ? WarehouseType.RawMaterialStorage
                    : WarehouseType.PackagedStorage;

            query = query.Where(q => q.Warehouse.Type == warehouseType);
        }

        return await PaginationHelper.GetPaginatedResultAsync(
            query,
            page,
            pageSize,
            mapper.Map<WarehouseLocationDto>
        );
    }

    public async Task<Result<List<WarehouseLocationDto>>> GetWarehouseLocations()
    {
        return mapper.Map<List<WarehouseLocationDto>>(
            await context
                .WarehouseLocations.AsSplitQuery()
                .Include(r => r.Warehouse)
                .Include(wl => wl.Racks)
                    .ThenInclude(r => r.Shelves)
                        .ThenInclude(s => s.MaterialBatches)
                            .ThenInclude(smb => smb.MaterialBatch)
                                .ThenInclude(mb => mb.Material)
                .Include(wl => wl.Racks)
                    .ThenInclude(r => r.Shelves)
                        .ThenInclude(s => s.MaterialBatches)
                            .ThenInclude(smb => smb.MaterialBatch)
                                .ThenInclude(mb => mb.Checklist)
                .ToListAsync()
        );
    }

    public async Task<Result> UpdateWarehouseLocation(
        CreateWarehouseLocationRequest request,
        Guid locationId,
        Guid userId
    )
    {
        var location = await context.WarehouseLocations.FirstOrDefaultAsync(l =>
            l.Id == locationId
        );

        if (location is null)
        {
            return Error.NotFound("WarehouseLocation.NotFound", "Warehouse location not found");
        }

        mapper.Map(request, location);
        location.LastUpdatedById = userId;

        context.WarehouseLocations.Update(location);
        await context.SaveChangesAsync();

        return Result.Success();
    }

    public async Task<Result> DeleteWarehouseLocation(Guid locationId, Guid userId)
    {
        var location = await context.WarehouseLocations.FirstOrDefaultAsync(l =>
            l.Id == locationId
        );

        if (location is null)
        {
            return Error.NotFound("WarehouseLocation.NotFound", "Warehouse location not found");
        }

        location.DeletedAt = DateTime.UtcNow;
        location.LastDeletedById = userId;

        context.WarehouseLocations.Update(location);
        await context.SaveChangesAsync();

        return Result.Success();
    }

    public async Task<Result<Guid>> CreateWarehouseLocationRack(
        CreateWarehouseLocationRackRequest request,
        Guid warehouseLocationId,
        Guid userId
    )
    {
        var location = await context.WarehouseLocations.FirstOrDefaultAsync(w =>
            w.Id == warehouseLocationId
        );

        if (location == null)
        {
            return Error.NotFound("WarehouseLocation.NotFound", "Warehouse location not found");
        }

        var existingWarehouseLocationRacks =
            await context.WarehouseLocationRacks.FirstOrDefaultAsync(lr =>
                lr.Name == request.Name && lr.WarehouseLocationId == warehouseLocationId
            );

        if (existingWarehouseLocationRacks != null)
        {
            return Error.Conflict(
                "WarehouseLocationRack.AlreadyExists",
                "Warehouse location rack already exists"
            );
        }

        var rack = mapper.Map<WarehouseLocationRack>(request);
        rack.WarehouseLocationId = warehouseLocationId;
        rack.CreatedById = userId;

        await context.WarehouseLocationRacks.AddAsync(rack);
        await context.SaveChangesAsync();

        return rack.Id;
    }

    public async Task<Result<WarehouseLocationRackDto>> GetWarehouseLocationRack(Guid rackId)
    {
        var rack = await context
            .WarehouseLocationRacks.AsSplitQuery()
            .Include(r => r.WarehouseLocation)
            .Include(r => r.Shelves)
                .ThenInclude(s => s.MaterialBatches)
                    .ThenInclude(smb => smb.MaterialBatch)
                        .ThenInclude(mb => mb.Material)
            .Include(r => r.Shelves)
                .ThenInclude(s => s.MaterialBatches)
                    .ThenInclude(smb => smb.MaterialBatch.Checklist)
            .FirstOrDefaultAsync(r => r.Id == rackId);

        return rack is null
            ? Error.NotFound("WarehouseLocationRack.NotFound", "Warehouse location rack not found")
            : mapper.Map<WarehouseLocationRackDto>(rack);
    }

    public async Task<
        Result<Paginateable<IEnumerable<WarehouseLocationRackDto>>>
    > GetWarehouseLocationRacks(
        int page,
        int pageSize,
        string searchQuery,
        MaterialKind? kind = null
    )
    {
        var query = context
            .WarehouseLocationRacks.AsSplitQuery()
            .Include(r => r.WarehouseLocation)
                .ThenInclude(r => r.Warehouse)
            .Include(r => r.Shelves)
                .ThenInclude(s => s.MaterialBatches)
                    .ThenInclude(smb => smb.MaterialBatch)
                        .ThenInclude(mb => mb.Material)
            .Include(r => r.Shelves)
                .ThenInclude(s => s.MaterialBatches)
                    .ThenInclude(smb => smb.MaterialBatch)
                        .ThenInclude(mb => mb.Checklist)
            .AsQueryable();

        if (kind.HasValue)
        {
            var warehouseType =
                kind == MaterialKind.Raw
                    ? WarehouseType.RawMaterialStorage
                    : WarehouseType.PackagedStorage;

            query = query.Where(q => q.WarehouseLocation.Warehouse.Type == warehouseType);
        }

        if (!string.IsNullOrEmpty(searchQuery))
        {
            query = query.WhereSearch(searchQuery, r => r.Name, r => r.Description);
        }

        return await PaginationHelper.GetPaginatedResultAsync(
            query,
            page,
            pageSize,
            mapper.Map<WarehouseLocationRackDto>
        );
    }

    public async Task<Result<List<WarehouseLocationRackDto>>> GetWarehouseLocationRacks(
        MaterialKind kind,
        Guid userId
    )
    {
        var user = await context
            .Users.IgnoreQueryFilters()
            .FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null)
            return UserErrors.NotFound(userId);

        var warehouse =
            kind == MaterialKind.Raw
                ? user.GetUserRawWarehouse()
                : user.GetUserPackagingWarehouse();

        if (warehouse is null)
            return UserErrors.WarehouseNotFound(kind);

        // .IgnoreAutoIncludes() is required here: Material.Batches, and
        // MaterialBatch.Events/ReservedQuantities/UoM/ShelfMaterialBatches are
        // all globally configured as AutoInclude() (see ApplicationDbContext).
        // Without suppressing that, loading a shelf's MaterialBatch->Material
        // recursively pulls in every batch that material has ever had, system
        // -wide, plus each of those batches' own auto-included collections --
        // an unbounded fan-out that turned this endpoint into a ~1 minute load
        // for warehouses with even a few hundred shelf placements. Only the
        // navigations actually needed by WarehouseLocationRackDto are restored
        // explicitly below (Material.Batches.ShelfMaterialBatches is kept
        // because MaterialDto.TotalStock is computed from it).
        var racks = await context
            .WarehouseLocationRacks.IgnoreQueryFilters()
            .IgnoreAutoIncludes()
            .AsSplitQuery()
            .Include(r => r.WarehouseLocation)
            .Include(r => r.Shelves)
                .ThenInclude(s => s.MaterialBatches)
                    .ThenInclude(smb => smb.MaterialBatch)
                        .ThenInclude(mb => mb.Material)
                            .ThenInclude(m => m.Batches)
                                .ThenInclude(b => b.ShelfMaterialBatches)
            .Include(r => r.Shelves)
                .ThenInclude(s => s.MaterialBatches)
                    .ThenInclude(smb => smb.MaterialBatch)
                        .ThenInclude(mb => mb.UoM)
            .Include(r => r.Shelves)
                .ThenInclude(s => s.MaterialBatches)
                    .ThenInclude(smb => smb.MaterialBatch)
                        .ThenInclude(mb => mb.Checklist)
                            .ThenInclude(c => c.Supplier)
            .Include(r => r.Shelves)
                .ThenInclude(s => s.MaterialBatches)
                    .ThenInclude(smb => smb.MaterialBatch)
                        .ThenInclude(mb => mb.Checklist)
                            .ThenInclude(c => c.Manufacturer)
            .Where(r => r.WarehouseLocation.WarehouseId == warehouse.Id)
            .ToListAsync();

        // These four resolvers (SupplierName/ManufacturerName already short-
        // circuited by the Checklist includes above; ArNumber/SampledBy and
        // the two Material-level resolvers below) otherwise fire 1-2 separate
        // DB round trips PER shelf-batch / PER distinct material -- the other
        // dominant cost alongside the auto-include fan-out. Bulk-load once and
        // hand them through via mapper Items instead.
        var materialBatchIds = racks
            .SelectMany(r => r.Shelves)
            .SelectMany(s => s.MaterialBatches)
            .Select(smb => smb.MaterialBatchId)
            .Distinct()
            .ToList();

        var materialIds = racks
            .SelectMany(r => r.Shelves)
            .SelectMany(s => s.MaterialBatches)
            .Select(smb => smb.MaterialBatch.MaterialId)
            .Distinct()
            .ToList();

        var samplings = await context
            .MaterialSamplings.IgnoreQueryFilters()
            .Include(s => s.CreatedBy)
            .Where(s => materialBatchIds.Contains(s.MaterialBatchId))
            .ToListAsync();

        var specificationsByMaterialId = await context
            .MaterialSpecifications.IgnoreQueryFilters()
            .Where(s => materialIds.Contains(s.MaterialId))
            .GroupBy(s => s.MaterialId)
            .ToDictionaryAsync(g => g.Key, g => g.First());

        // Live holds only, as every stock screen counts them (see StoreStock).
        var reservedQuantitiesByMaterialId = await ProductionMaterialAllocator.UnissuedReservations(context)
            .Where(r => materialIds.Contains(r.MaterialBatch.MaterialId))
            .GroupBy(r => r.MaterialBatch.MaterialId)
            .Select(g => new { MaterialId = g.Key, Total = g.Sum(r => r.Quantity) })
            .ToDictionaryAsync(x => x.MaterialId, x => x.Total);

        return mapper.Map<List<WarehouseLocationRackDto>>(
            racks,
            opts =>
            {
                opts.Items["Samplings"] = samplings;
                opts.Items["MaterialSpecifications"] = specificationsByMaterialId;
                opts.Items["ReservedQuantities"] = reservedQuantitiesByMaterialId;
            }
        );
    }

    // Lean, projection-based sibling of GetWarehouseLocationRacks(kind, userId).
    // A plain .Select() into the DTO shape never touches the AutoInclude-heavy
    // Material/MaterialBatch navigations (Include-based entity materialization
    // is what triggers those, not a projection), and it never invokes the
    // AutoMapper resolvers that were firing per-row DB queries for
    // specification/reserved-stock/supplier/manufacturer/sampling details --
    // none of which this summary shape exposes. Use this unless a caller
    // specifically needs the full WarehouseLocationRackDto detail.
    public async Task<Result<List<WarehouseLocationRackSummaryDto>>> GetWarehouseLocationRackSummaries(
        MaterialKind kind,
        Guid userId
    )
    {
        var user = await context
            .Users.IgnoreQueryFilters()
            .FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null)
            return UserErrors.NotFound(userId);

        var warehouse =
            kind == MaterialKind.Raw
                ? user.GetUserRawWarehouse()
                : user.GetUserPackagingWarehouse();

        if (warehouse is null)
            return UserErrors.WarehouseNotFound(kind);

        var racks = await context
            .WarehouseLocationRacks.IgnoreQueryFilters()
            .Where(r => r.WarehouseLocation.WarehouseId == warehouse.Id && !r.DeletedAt.HasValue)
            .Select(r => new WarehouseLocationRackSummaryDto
            {
                Id = r.Id,
                Name = r.Name,
                Description = r.Description,
                WarehouseLocation = new CollectionItemDto
                {
                    Id = r.WarehouseLocation.Id,
                    Name = r.WarehouseLocation.Name,
                },
                Shelves = r
                    .Shelves.Where(s => !s.DeletedAt.HasValue)
                    .Select(s => new WarehouseLocationShelfSummaryDto
                    {
                        Id = s.Id,
                        Code = s.Code,
                        Name = s.Name,
                        MaterialBatches = s
                            .MaterialBatches.Where(smb => !smb.DeletedAt.HasValue)
                            .Select(smb => new ShelfMaterialBatchSummaryDto
                            {
                                Id = smb.Id,
                                MaterialBatchId = smb.MaterialBatchId,
                                MaterialId = smb.MaterialBatch.MaterialId,
                                MaterialCode = smb.MaterialBatch.Material.Code,
                                MaterialName = smb.MaterialBatch.Material.Name,
                                BatchNumber = smb.MaterialBatch.BatchNumber,
                                Quantity = smb.Quantity,
                                UoM = new CollectionItemDto
                                {
                                    Id = smb.MaterialBatch.UoM.Id,
                                    Name = smb.MaterialBatch.UoM.Name,
                                    Symbol = smb.MaterialBatch.UoM.Symbol,
                                },
                                ExpiryDate = smb.MaterialBatch.ExpiryDate,
                                Status = smb.MaterialBatch.Status,
                            })
                            .ToList(),
                    })
                    .ToList(),
            })
            .ToListAsync();

        return racks;
    }

    public async Task<Result> UpdateWarehouseLocationRack(
        CreateWarehouseLocationRackRequest request,
        Guid rackId,
        Guid userId
    )
    {
        var rack = await context.WarehouseLocationRacks.FirstOrDefaultAsync(r => r.Id == rackId);

        if (rack is null)
        {
            return Error.NotFound(
                "WarehouseLocationRack.NotFound",
                "Warehouse location rack not found"
            );
        }

        mapper.Map(request, rack);
        rack.LastUpdatedById = userId;

        context.WarehouseLocationRacks.Update(rack);
        await context.SaveChangesAsync();

        return Result.Success();
    }

    public async Task<Result> DeleteWarehouseLocationRack(Guid rackId, Guid userId)
    {
        var rack = await context.WarehouseLocationRacks.FirstOrDefaultAsync(r => r.Id == rackId);

        if (rack is null)
        {
            return Error.NotFound(
                "WarehouseLocationRack.NotFound",
                "Warehouse location rack not found"
            );
        }

        rack.DeletedAt = DateTime.UtcNow;
        rack.LastDeletedById = userId;

        context.WarehouseLocationRacks.Update(rack);
        await context.SaveChangesAsync();

        return Result.Success();
    }

    public async Task<Result<Guid>> CreateWarehouseLocationShelf(
        CreateWarehouseLocationShelfRequest request,
        Guid warehouseLocationRackId,
        Guid userId
    )
    {
        var rack = await context.WarehouseLocationRacks.FirstOrDefaultAsync(r =>
            r.Id == warehouseLocationRackId
        );

        if (rack == null)
        {
            return Error.NotFound(
                "WarehouseLocationRack.NotFound",
                "Warehouse location rack not found"
            );
        }

        var existingShelf = await context.WarehouseLocationShelves.FirstOrDefaultAsync(s =>
            s.Name == request.Name && s.WarehouseLocationRackId == warehouseLocationRackId
        );
        if (existingShelf != null)
        {
            return Error.Conflict(
                "WarehouseLocationShelf.AlreadyExists",
                "Warehouse location shelf already exists"
            );
        }

        var shelf = mapper.Map<WarehouseLocationShelf>(request);
        shelf.WarehouseLocationRackId = warehouseLocationRackId;
        shelf.CreatedById = userId;

        await context.WarehouseLocationShelves.AddAsync(shelf);
        await context.SaveChangesAsync();

        return shelf.Id;
    }

    public async Task<Result<WarehouseLocationShelfDto>> GetWarehouseLocationShelf(Guid shelfId)
    {
        var shelf = await context
            .WarehouseLocationShelves.AsSplitQuery()
            .Include(s => s.WarehouseLocationRack)
                .ThenInclude(s => s.WarehouseLocation)
            .Include(w => w.MaterialBatches)
                .ThenInclude(smb => smb.MaterialBatch)
                    .ThenInclude(mb => mb.Material)
            .Include(w => w.MaterialBatches)
                .ThenInclude(smb => smb.MaterialBatch)
                    .ThenInclude(mb => mb.Checklist)
            .FirstOrDefaultAsync(s => s.Id == shelfId);

        return shelf is null
            ? Error.NotFound(
                "WarehouseLocationShelf.NotFound",
                "Warehouse location shelf not found"
            )
            : mapper.Map<WarehouseLocationShelfDto>(shelf);
    }

    public async Task<
        Result<Paginateable<IEnumerable<WarehouseLocationShelfDto>>>
    > GetWarehouseLocationShelves(
        int page,
        int pageSize,
        string searchQuery,
        MaterialKind? kind = null
    )
    {
        // List rows only render shelf, rack, location, and warehouse metadata. Ignoring the
        // model-wide auto-includes prevents this read from expanding every warehouse location,
        // shelf batch, material batch, event, reservation, and checklist for each page row.
        var query = context
            .WarehouseLocationShelves.AsNoTracking()
            .IgnoreAutoIncludes()
            .Include(s => s.WarehouseLocationRack)
                .ThenInclude(s => s.WarehouseLocation)
                    .ThenInclude(s => s.Warehouse)
            .AsQueryable();

        if (!string.IsNullOrEmpty(searchQuery))
        {
            query = query.WhereSearch(
                searchQuery,
                s => s.Code,
                s => s.Name,
                s => s.Description,
                s => s.WarehouseLocationRack.Name,
                s => s.WarehouseLocationRack.WarehouseLocation.Name,
                s => s.WarehouseLocationRack.WarehouseLocation.Warehouse.Name
            );
        }

        if (kind.HasValue)
        {
            var warehouseType =
                kind == MaterialKind.Raw
                    ? WarehouseType.RawMaterialStorage
                    : WarehouseType.PackagedStorage;

            query = query.Where(q =>
                q.WarehouseLocationRack.WarehouseLocation.Warehouse.Type == warehouseType
            );
        }

        return await PaginationHelper.GetPaginatedResultAsync(
            query,
            page,
            pageSize,
            mapper.Map<WarehouseLocationShelfDto>
        );
    }

    public async Task<Result<List<WarehouseLocationShelfDto>>> GetWarehouseLocationShelves(
        MaterialKind kind,
        Guid userId
    )
    {
        var user = await context.Users.FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null)
            return UserErrors.NotFound(userId);

        var warehouse =
            kind == MaterialKind.Raw
                ? user.GetUserRawWarehouse()
                : user.GetUserPackagingWarehouse();

        if (warehouse is null)
            return UserErrors.WarehouseNotFound(kind);

        var query = await context
            .WarehouseLocationShelves.AsSplitQuery()
            .Include(s => s.WarehouseLocationRack)
                .ThenInclude(s => s.WarehouseLocation)
                    .ThenInclude(s => s.Warehouse)
            .Include(w => w.MaterialBatches)
                .ThenInclude(smb => smb.MaterialBatch)
                    .ThenInclude(mb => mb.Material)
            .Include(w => w.MaterialBatches)
                .ThenInclude(smb => smb.MaterialBatch)
                    .ThenInclude(mb => mb.Checklist)
            .Where(s => s.WarehouseLocationRack.WarehouseLocation.WarehouseId == warehouse.Id)
            .ToListAsync();

        return mapper.Map<List<WarehouseLocationShelfDto>>(query);
    }

    public async Task<Result> UpdateWarehouseLocationShelf(
        CreateWarehouseLocationShelfRequest request,
        Guid shelfId,
        Guid userId
    )
    {
        var shelf = await context.WarehouseLocationShelves.FirstOrDefaultAsync(s =>
            s.Id == shelfId
        );

        if (shelf is null)
        {
            return Error.NotFound(
                "WarehouseLocationShelf.NotFound",
                "Warehouse location shelf not found"
            );
        }

        mapper.Map(request, shelf);
        shelf.LastUpdatedById = userId;

        context.WarehouseLocationShelves.Update(shelf);
        await context.SaveChangesAsync();

        return Result.Success();
    }

    public async Task<Result> DeleteWarehouseLocationShelf(Guid shelfId, Guid userId)
    {
        var shelf = await context.WarehouseLocationShelves.FirstOrDefaultAsync(s =>
            s.Id == shelfId
        );

        if (shelf is null)
        {
            return Error.NotFound(
                "WarehouseLocationShelf.NotFound",
                "Warehouse location shelf not found"
            );
        }

        shelf.DeletedAt = DateTime.UtcNow;
        shelf.LastDeletedById = userId;

        context.WarehouseLocationShelves.Update(shelf);
        await context.SaveChangesAsync();

        return Result.Success();
    }

    public async Task<Result<WarehouseArrivalLocationDto>> GetArrivalLocationDetails(
        Guid warehouseId
    )
    {
        var warehouse = await context
            .Warehouses.AsSplitQuery()
            .Include(w => w.ArrivalLocation)
                .ThenInclude(al => al.DistributedRequisitionMaterials)
                    .ThenInclude(drm => drm.ShipmentInvoice)
            .Include(w => w.ArrivalLocation)
                .ThenInclude(al => al.DistributedRequisitionMaterials)
                    .ThenInclude(drm => drm.Material)
            .Include(w => w.ArrivalLocation)
                .ThenInclude(al => al.DistributedRequisitionMaterials)
                    .ThenInclude(ss => ss.MaterialItemDistributions)
            .Include(w => w.ArrivalLocation)
                .ThenInclude(al => al.DistributedRequisitionMaterials)
            .Include(w => w.ArrivalLocation)
                .ThenInclude(al => al.DistributedRequisitionMaterials)
                    .ThenInclude(sr => sr.CheckLists)
                        .ThenInclude(cl => cl.MaterialBatches)
            .FirstOrDefaultAsync(w => w.Id == warehouseId);

        if (warehouse == null || warehouse.ArrivalLocation == null)
        {
            return Error.NotFound(
                "Warehouse.ArrivalLocationNotFound",
                "Arrival location not found for the specified warehouse."
            );
        }

        var arrivalLocationDto = mapper.Map<WarehouseArrivalLocationDto>(warehouse.ArrivalLocation);
        return Result.Success(arrivalLocationDto);
    }

    public async Task<
        Result<DistributedRequisitionMaterialDto>
    > GetDistributedRequisitionMaterialById(Guid id)
    {
        var distributedMaterial = await context
            .DistributedRequisitionMaterials.AsSplitQuery()
            .Include(m => m.WarehouseArrivalLocation)
                .ThenInclude(m => m.Warehouse)
                    .ThenInclude(m => m.Department)
            .Include(drm => drm.ShipmentInvoice)
            .Include(drm => drm.Material)
            .Include(drm => drm.WarehouseArrivalLocation)
            .Include(drm => drm.MaterialItemDistributions)
            .Include(sr => sr.CheckLists)
                .ThenInclude(cl => cl.MaterialBatches)
            .FirstOrDefaultAsync(drm => drm.Id == id);

        if (distributedMaterial == null)
        {
            return Error.NotFound(
                "DistributedRequisitionMaterial.NotFound",
                "Distributed requisition material not found"
            );
        }

        return mapper.Map<DistributedRequisitionMaterialDto>(distributedMaterial);
    }

    public async Task<Result<Guid>> CreateArrivalLocation(CreateArrivalLocationRequest request)
    {
        var warehouse = await context.Warehouses.FirstOrDefaultAsync(w =>
            w.Id == request.WarehouseId
        );
        if (warehouse == null)
        {
            return Error.NotFound("Warehouse.NotFound", "Warehouse not found");
        }

        var arrivalLocation = mapper.Map<WarehouseArrivalLocation>(request);
        arrivalLocation.WarehouseId = request.WarehouseId;

        await context.WarehouseArrivalLocations.AddAsync(arrivalLocation);
        await context.SaveChangesAsync();

        return Result.Success(arrivalLocation.Id);
    }

    public async Task<Result> UpdateArrivalLocation(UpdateArrivalLocationRequest request)
    {
        var arrivalLocation = await context.WarehouseArrivalLocations.FirstOrDefaultAsync(al =>
            al.Id == request.Id
        );
        if (arrivalLocation == null)
        {
            return Error.NotFound(
                "WarehouseArrivalLocation.NotFound",
                "Arrival location not found"
            );
        }

        mapper.Map(request, arrivalLocation);
        context.WarehouseArrivalLocations.Update(arrivalLocation);
        await context.SaveChangesAsync();

        return Result.Success();
    }

    public async Task<Result> ConfirmArrival(Guid distributedMaterialId)
    {
        var distributedMaterial = await context.DistributedRequisitionMaterials.FirstOrDefaultAsync(
            dm => dm.Id == distributedMaterialId
        );

        if (distributedMaterial == null)
        {
            return Error.NotFound("DistributedMaterial.NotFound", "Distributed material not found");
        }

        distributedMaterial.Status = DistributedRequisitionMaterialStatus.Arrived;
        distributedMaterial.ArrivedAt = DateTime.UtcNow;

        context.DistributedRequisitionMaterials.Update(distributedMaterial);
        await context.SaveChangesAsync();

        return Result.Success();
    }

    public async Task<Result<Guid>> CreateChecklist(CreateChecklistRequest request, Guid userId)
    {
        if (request.MaterialBatches.Count == 0)
            return Error.Validation("Material.Batches", "Must have at least one batch.");

        var preparedReceipts = await APP.Services.Procurement.ShortageReceiptPreparation.Prepare(
            context, request, userId);
        if (preparedReceipts.IsFailure) return preparedReceipts.Error;
        await using var transaction = context.Database.IsRelational()
            ? await context.Database.BeginTransactionAsync() : null;

        var checklist = mapper.Map<Checklist>(request);
        checklist.CreatedById = userId;
        await context.Checklists.AddAsync(checklist);

        request.MaterialBatches.ForEach(mb => mb.ChecklistId = checklist.Id);
        var result = await materialRepository.CreateMaterialBatchWithoutBatchMovement(
            request.MaterialBatches,
            userId
        );
        if (result.IsFailure)
            return result.Error;

        var distributedMaterial = await context.DistributedRequisitionMaterials.FirstOrDefaultAsync(
            dm => dm.Id == request.DistributedRequisitionMaterialId
        );

        if (distributedMaterial == null)
        {
            return Error.NotFound("DistributedMaterial.NotFound", "Distributed material not found");
        }

        distributedMaterial.Status = DistributedRequisitionMaterialStatus.Checked;
        distributedMaterial.CheckedAt = DateTime.UtcNow;
        foreach (var receipt in preparedReceipts.Value)
        {
            receipt.ChecklistId = checklist.Id;
            context.ShipmentShortageReceipts.Add(receipt);
        }
        await context.SaveChangesAsync();

        if (transaction is not null) await transaction.CommitAsync();

        return Result.Success(checklist.Id);
    }

    public async Task<Result<List<MaterialBatchDto>>> GetMaterialBatchByDistributedMaterial(
        Guid distributedMaterialId
    )
    {
        var checklist = await context
            .Checklists.AsSplitQuery()
            .Include(c => c.MaterialBatches)
                .ThenInclude(mb => mb.Checklist)
                    .ThenInclude(cl => cl.Manufacturer)
            .Include(c => c.MaterialBatches)
                .ThenInclude(mb => mb.Checklist)
                    .ThenInclude(cl => cl.Supplier)
            .Include(c => c.MaterialBatches)
                .ThenInclude(mb => mb.Checklist)
                    .ThenInclude(cl => cl.ShipmentInvoice)
            .Include(c => c.MaterialBatches)
                .ThenInclude(mb => mb.Checklist)
                    .ThenInclude(cl => cl.Material)
            .Include(c => c.MaterialBatches)
                .ThenInclude(mb => mb.Checklist)
                    .ThenInclude(cl => cl.DistributedRequisitionMaterial)
            .FirstOrDefaultAsync(c => c.DistributedRequisitionMaterialId == distributedMaterialId);

        if (checklist == null)
        {
            return Error.NotFound(
                "Checklist.NotFound",
                "Checklist not found for the specified distributed requisition material."
            );
        }

        var materialBatches = checklist.MaterialBatches.ToList();

        var materialBatchDto = mapper.Map<List<MaterialBatchDto>>(materialBatches);
        return Result.Success(materialBatchDto);
    }

    public async Task<Result<ChecklistDto>> GetChecklistByDistributedMaterialId(
        Guid distributedMaterialId
    )
    {
        var checklist = await context
            .Checklists.AsSplitQuery()
            .Include(c => c.MaterialBatches)
                .ThenInclude(mb => mb.SampleWeights)
            .Include(c => c.MaterialBatches)
                .ThenInclude(mb => mb.Material)
            .Include(c => c.Manufacturer)
            .Include(c => c.Supplier)
            .Include(c => c.ShipmentInvoice)
            .FirstOrDefaultAsync(c => c.DistributedRequisitionMaterialId == distributedMaterialId);

        if (checklist == null)
        {
            return Error.NotFound(
                "Checklist.NotFound",
                "Checklist not found for the specified distributed requisition material."
            );
        }

        var dto = mapper.Map<ChecklistDto>(checklist);
        dto.Signers = await DocumentSigners.Of(context, checklist);
        return Result.Success(dto);
    }

    public async Task<Result<List<MaterialBatchDto>>> GetMaterialBatchByDistributedMaterials(
        List<Guid> distributedMaterialIds
    )
    {
        var checklists = await context
            .Checklists.AsSplitQuery()
            .Include(c => c.MaterialBatches)
                .ThenInclude(mb => mb.Checklist)
                    .ThenInclude(cl => cl.Manufacturer)
            .Include(c => c.MaterialBatches)
                .ThenInclude(mb => mb.Checklist)
                    .ThenInclude(cl => cl.Supplier)
            .Include(c => c.MaterialBatches)
                .ThenInclude(mb => mb.Checklist)
                    .ThenInclude(cl => cl.ShipmentInvoice)
            .Include(c => c.MaterialBatches)
                .ThenInclude(mb => mb.Checklist)
                    .ThenInclude(cl => cl.Material)
            .Include(c => c.MaterialBatches)
                .ThenInclude(mb => mb.Checklist)
                    .ThenInclude(cl => cl.DistributedRequisitionMaterial)
            .Where(c => distributedMaterialIds.Contains(c.DistributedRequisitionMaterialId))
            .ToListAsync();

        if (checklists.Count == 0)
        {
            return Error.NotFound(
                "Checklist.NotFound",
                "Checklists not found for the specified distributed requisition materials."
            );
        }

        var materialBatches = checklists.SelectMany(c => c.MaterialBatches).ToList();

        var materialBatchDto = mapper.Map<List<MaterialBatchDto>>(materialBatches);
        return Result.Success(materialBatchDto);
    }

    public async Task<Result<ChecklistDto>> GetChecklist(Guid id)
    {
        var checklist = await context
            .Checklists.AsSplitQuery()
            .Include(c => c.MaterialBatches)
                .ThenInclude(mb => mb.SampleWeights)
            .FirstOrDefaultAsync(c => c.Id == id);

        if (checklist == null)
        {
            return Error.NotFound("Checklist.NotFound", "Checklist not found");
        }

        var checklistDto = mapper.Map<ChecklistDto>(checklist);
        checklistDto.Signers = await DocumentSigners.Of(context, checklist);
        return Result.Success(checklistDto);
    }

    public async Task<Result<Guid>> CreateGrn(CreateGrnRequest request, List<Guid> materialBatchIds)
    {
        // The GRN and its batches' move to quarantine are saved together or not at all.
        await using var transaction = context.Database.IsRelational() && context.Database.CurrentTransaction is null
            ? await context.Database.BeginTransactionAsync()
            : null;

        var materialBatches = await context
            .MaterialBatches.Where(mb => materialBatchIds.Contains(mb.Id))
            .Include(mb => mb.Checklist.DistributedRequisitionMaterial)
            .ToListAsync();

        if (materialBatches.Count != materialBatchIds.Count)
        {
            return Error.NotFound(
                "MaterialBatch.NotFound",
                "One or more material batches not found"
            );
        }

        var grn = mapper.Map<Grn>(request);
        await context.Grns.AddAsync(grn);
        await context.SaveChangesAsync();

        foreach (var batch in materialBatches)
        {
            batch.GrnId = grn.Id;
            batch.Status = BatchStatus.Quarantine;
            batch.Checklist.DistributedRequisitionMaterial.Status =
                DistributedRequisitionMaterialStatus.GrnGenerated;
            batch.Checklist.DistributedRequisitionMaterial.GrnGeneratedAt = DateTime.UtcNow;
        }

        context.MaterialBatches.UpdateRange(materialBatches);
        await context.SaveChangesAsync();

        if (transaction is not null) await transaction.CommitAsync();

        return Result.Success(grn.Id);
    }

    public async Task<Result<GrnDto>> GetGrn(Guid id)
    {
        var grn = await context
            .Grns.IgnoreQueryFilters()
            .AsSplitQuery()
            .Include(c => c.MaterialBatches)
                .ThenInclude(mb => mb.Checklist)
                    .ThenInclude(cl => cl.Manufacturer)
            .Include(c => c.MaterialBatches)
                .ThenInclude(mb => mb.Checklist)
                    .ThenInclude(cl => cl.Supplier)
            .Include(c => c.MaterialBatches)
                .ThenInclude(mb => mb.Checklist)
                    .ThenInclude(cl => cl.ShipmentInvoice)
            .Include(c => c.MaterialBatches)
                .ThenInclude(mb => mb.Checklist)
                    .ThenInclude(cl => cl.Material)
            .Include(c => c.MaterialBatches)
                .ThenInclude(mb => mb.Checklist)
                    .ThenInclude(mb => mb.DistributedRequisitionMaterial)
            .Include(mb => mb.CreatedBy)
            .FirstOrDefaultAsync(g => g.Id == id);

        if (grn is null)
        {
            return Error.NotFound("Grn.NotFound", "GRN not found");
        }

        var dto = (await MapGrnDtos<GrnDto>([grn])).First();
        dto.Signers = await DocumentSigners.Of(context, grn);
        return dto;
    }

    public Task<Result<Paginateable<IEnumerable<GrnSummaryDto>>>> GetGrns(
        int page, int pageSize, string searchQuery, MaterialKind? kind, Status? status
    ) => new APP.Services.Grns.GrnListReader(context).Read(page, pageSize, searchQuery, kind, status);

    public async Task<Result<Paginateable<IEnumerable<GrnListDto>>>> GetGrnsForQc(
        int page,
        int pageSize,
        string searchQuery,
        MaterialKind? kind,
        Status? status,
        bool? onlyApproved
    )
    {
        var query = context
            .Grns.AsSplitQuery()
            .IgnoreQueryFilters()
            .Include(c => c.MaterialBatches)
                .ThenInclude(mb => mb.Checklist)
                    .ThenInclude(cl => cl.Supplier)
            .Include(c => c.MaterialBatches)
                .ThenInclude(mb => mb.Checklist)
                    .ThenInclude(cl => cl.Manufacturer)
            .Include(c => c.MaterialBatches)
                .ThenInclude(b => b.IssuedBy)
            .Include(c => c.CreatedBy)
            .OrderByDescending(g => g.CreatedAt)
            .AsQueryable();

        if (kind.HasValue)
        {
            query = query.Where(q => q.MaterialBatches.Any(b => b.Material.Kind == kind));
        }

        if (status.HasValue)
        {
            query = query.Where(q => q.MaterialBatches.Any(b => b.Grn.Status == status));
        }

        if (!string.IsNullOrEmpty(searchQuery))
        {
            query = query.WhereSearch(searchQuery, w => w.GrnNumber, w => w.CarrierName);
        }

        if (onlyApproved.HasValue)
        {
            if (onlyApproved.Value)
            {
                query = query.Where(q =>
                    q.MaterialBatches.All(m =>
                        m.Status == BatchStatus.Approved || m.Status == BatchStatus.Available
                    )
                );
            }
        }
        else
        {
            query = query.Where(q =>
                !q.MaterialBatches.All(m =>
                    m.Status == BatchStatus.Approved || m.Status == BatchStatus.Available
                )
            );
        }

        var paginatedResult = await PaginationHelper.GetPaginatedResultAsync(query, page, pageSize);
        var grns = await paginatedResult.Data.ToListAsync();
        var dtos = await MapGrnDtos<GrnListDto>(grns);

        return Result.Success(
            new Paginateable<IEnumerable<GrnListDto>>
            {
                Data = dtos,
                PageIndex = paginatedResult.PageIndex,
                PageCount = paginatedResult.PageCount,
                TotalRecordCount = paginatedResult.TotalRecordCount,
                NumberOfPagesToShow = paginatedResult.NumberOfPagesToShow,
                StartPageIndex = paginatedResult.StartPageIndex,
                StopPageIndex = paginatedResult.StopPageIndex,
            }
        );
    }

    private async Task<IEnumerable<T>> MapGrnDtos<T>(List<Grn> grns)
        where T : class
    {
        var batchIds = grns.SelectMany(g => g.MaterialBatches.Select(mb => mb.Id)).ToList();

        var samplings = await context
            .MaterialSamplings.AsNoTracking()
            .AsSplitQuery()
            .Where(s => batchIds.Contains(s.MaterialBatchId))
            .Include(s => s.CreatedBy)
            .OrderByDescending(item => item.SampleDate).ThenByDescending(item => item.CreatedAt)
            .ToListAsync();

        var formAssignees = await context
            .FormAssignees.AsNoTracking()
            .AsSplitQuery()
            .Where(b => b.MaterialBatchId.HasValue && batchIds.Contains(b.MaterialBatchId.Value) && !b.DeletedAt.HasValue)
            .Include(f => f.FieldAssignees)
                .ThenInclude(fa => fa.Assignee)
            .OrderByDescending(item => item.CreatedAt).ThenByDescending(item => item.Id)
            .ToListAsync();

        return grns.Select(grn =>
        {
            var dto = mapper.Map<T>(grn);
            if (dto is IGrnEnrichedDto enrichedDto)
            {
                PopulateGrnEnrichedData(enrichedDto, grn, samplings, formAssignees);
            }

            if (dto is GrnDto grnDto)
            {
                for (int i = 0; i < grn.MaterialBatches.Count; i++)
                {
                    var batch = grn.MaterialBatches[i];
                    var batchDto = grnDto.MaterialBatches[i];
                    PopulateBatchEnrichedData(batchDto, batch, samplings, formAssignees);
                }
            }
            return dto;
        });
    }

    private void PopulateBatchEnrichedData(
        IGrnEnrichedDto dto,
        MaterialBatch batch,
        List<MaterialSampling> samplings,
        List<FormAssignee> formAssignees
    )
    {
        dto.SupplierName = batch.Checklist?.Supplier?.Name;
        dto.ManufacturerName = batch.Checklist?.Manufacturer?.Name;

        var sampling = samplings.FirstOrDefault(s => s.MaterialBatchId == batch.Id);
        if (sampling != null)
        {
            dto.ArNumber = sampling.ArNumber;
            dto.SampledBy =
                sampling.CreatedBy != null
                    ? $"{sampling.CreatedBy.FirstName} {sampling.CreatedBy.LastName}"
                    : null;
            dto.SampledOn = sampling.SampleDate;
            dto.SampleQuantity = sampling.SampleQuantity;
        }

        var sampleId = sampling?.ChemicalArdId.HasValue == true ? sampling.Id : (Guid?)null;
        var formAssignee = formAssignees.FirstOrDefault(item =>
            item.MaterialBatchId == batch.Id && item.MaterialSamplingId == sampleId);
        if (formAssignee != null)
        {
            dto.AnalysedBy = string.Join(
                ",",
                formAssignee.FieldAssignees.Where(field => field.Assignee is not null && !field.DeletedAt.HasValue)
                    .Select(field => field.Assignee)
                    .DistinctBy(analyst => analyst.Id)
                    .Select(analyst => $"{analyst.FirstName} {analyst.LastName}".Trim())
            );
            dto.AnalysedDate = formAssignee.CreatedAt;
        }
    }

    private void PopulateGrnEnrichedData(
        IGrnEnrichedDto dto,
        Grn grn,
        List<MaterialSampling> samplings,
        List<FormAssignee> formAssignees
    )
    {
        var firstBatch = grn.MaterialBatches.FirstOrDefault();
        if (firstBatch != null)
        {
            PopulateBatchEnrichedData(dto, firstBatch, samplings, formAssignees);
        }
    }

    /// <summary>
    /// The material's bin card in the department's store warehouses for its kind, newest first. Balances are replayed
    /// from every posted row in date order (see <see cref="MaterialStoreLedger"/>), so a search or a late-posted row never
    /// shows a balance the ledger does not support. Quantities are in the department's receiving unit.
    /// </summary>
    public async Task<Result<BinCardPage>> GetBinCardInformation(
        int page,
        int pageSize,
        string searchQuery,
        DateTime? date,
        Guid materialId,
        Guid departmentId
    )
    {
        page = Math.Clamp(page, 1, int.MaxValue / 500);
        pageSize = Math.Clamp(pageSize, 1, 500);
        await using var snapshot = context.Database.IsRelational() && context.Database.CurrentTransaction is null
            ? await context.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead) : null;
        var material = await context.Materials.AsNoTracking().Where(row => row.Id == materialId && row.DeletedAt == null)
            .Select(row => new { row.Kind }).SingleOrDefaultAsync();
        if (material is null) return MaterialErrors.NotFound(materialId);
        var loaded = await MaterialStoreLedger.Load(context, materialId, material.Kind, departmentId);
        if (loaded.IsFailure) return loaded.Error;
        var ledger = loaded.Value;

        IEnumerable<MaterialStoreLedger.Entry> visible = ledger.Entries;
        if (!string.IsNullOrWhiteSpace(searchQuery) || date.HasValue)
        {
            var ids = ledger.Entries.Select(row => row.Id).ToList();
            var matching = context.BinCardInformation.IgnoreQueryFilters().AsNoTracking().Where(row => ids.Contains(row.Id));
            if (!string.IsNullOrWhiteSpace(searchQuery))
                matching = matching.WhereSearch(searchQuery,
                    b => b.Description ?? "", b => b.ArNumber ?? "", b => b.MaterialBatch.BatchNumber ?? "",
                    b => b.MaterialBatch.Material.Name ?? "", b => b.MaterialBatch.Material.Code ?? "",
                    b => b.RequisitionCode ?? "", b => b.ProductBatchNumber ?? "", b => b.Product.Name ?? "");
            if (date.HasValue)
            {
                var day = DateTime.SpecifyKind(date.Value.Date, DateTimeKind.Utc);
                matching = matching.Where(row => row.CreatedAt >= day && row.CreatedAt < day.AddDays(1));
            }
            var keep = (await matching.Select(row => row.Id).ToListAsync()).ToHashSet();
            visible = visible.Where(row => keep.Contains(row.Id));
        }
        var newestFirst = visible.Reverse().ToList();
        var pageEntries = newestFirst.Skip((page - 1) * pageSize).Take(pageSize).ToList();
        var pageIds = pageEntries.Select(row => row.Id).ToList();
        var cards = await context.BinCardInformation.AsSplitQuery().IgnoreQueryFilters()
            .Include(bci => bci.MaterialBatch).ThenInclude(mb => mb.Material)
            .Include(bci => bci.MaterialBatch).ThenInclude(mb => mb.Checklist).ThenInclude(c => c.Supplier)
            .Include(bci => bci.MaterialBatch).ThenInclude(mb => mb.Checklist).ThenInclude(c => c.Manufacturer)
            .Include(bci => bci.Product)
            .Include(bci => bci.Warehouse)
            .Where(bci => pageIds.Contains(bci.Id))
            .ToDictionaryAsync(bci => bci.Id);
        var unit = ledger.Unit is null ? null : mapper.Map<UnitOfMeasureDto>(ledger.Unit);
        var rows = pageEntries.Select(entry =>
        {
            var dto = mapper.Map<BinCardInformationDto>(cards[entry.Id]);
            dto.QuantityReceived = entry.Received; dto.QuantityIssued = entry.Issued; dto.BalanceQuantity = entry.Balance; dto.UoM = unit;
            return dto;
        }).ToList();

        var shelves = await context.ShelfMaterialBatches.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking()
            .Where(row => row.DeletedAt == null && row.Quantity != 0 && row.MaterialBatch.MaterialId == materialId
                && ledger.Stores.Contains(row.WarehouseLocationShelf.WarehouseLocationRack.WarehouseLocation.WarehouseId))
            .Select(row => new { row.Quantity, Unit = row.MaterialBatch.UoM.Symbol }).ToListAsync();
        var shelfStock = 0m;
        foreach (var shelf in shelves)
        {
            var converted = MaterialDensity.Convert(shelf.Quantity, shelf.Unit, ledger.Unit?.Symbol, ledger.Density);
            if (converted is null)
                return Error.Conflict("StockLedger.Unit", "Some shelf stock cannot be converted to this department's unit. Record the material's verified density or reconcile the units.");
            shelfStock += converted.Value;
        }

        var paged = PaginationHelper.Page(rows, page, pageSize, newestFirst.Count);
        if (snapshot is not null) await snapshot.CommitAsync();
        return new BinCardPage
        {
            Data = paged.Data, PageIndex = paged.PageIndex, PageCount = paged.PageCount, TotalRecordCount = paged.TotalRecordCount,
            NumberOfPagesToShow = paged.NumberOfPagesToShow, StartPageIndex = paged.StartPageIndex, StopPageIndex = paged.StopPageIndex,
            Unit = unit, Received = ledger.Received, Issued = ledger.Issued, Closing = ledger.Closing,
            ShelfStock = shelfStock, Difference = Math.Round(ledger.Closing - shelfStock, 6),
        };
    }

    public async Task<
        Result<Paginateable<IEnumerable<ProductBinCardInformationDto>>>
    > GetProductBinCardInformation(int page, int pageSize, string searchQuery, Guid productId, Guid? batchId = null)
    {
        var query = context
            .ProductBinCardInformation
            .IgnoreQueryFilters()
            .AsSplitQuery()
            .Include(bci => bci.Batch)
                .ThenInclude(bci => bci.ProductionScheduleProduct)
                    .ThenInclude(p => p.Product)
            .Include(bci => bci.UoM)
            .Where(bci =>
                bci.Batch.ProductionScheduleProduct.ProductId == productId
                && !bci.DeletedAt.HasValue
                && (batchId == null || bci.BatchId == batchId)
            )
            // Newest first: the latest movement carries the balance in stock now.
            .OrderByDescending(b => b.CreatedAt).ThenByDescending(b => b.Id)
            .AsQueryable();

        if (!string.IsNullOrEmpty(searchQuery))
        {
            query = query.WhereSearch(searchQuery, b => b.Description, b => b.WayBill, b => b.Batch.BatchNumber);
        }

        return await PaginationHelper.GetPaginatedResultAsync(
            query,
            page,
            pageSize,
            mapper.Map<ProductBinCardInformationDto>
        );
    }

    public async Task<
        Result<Paginateable<IEnumerable<WarehouseLocationShelfDto>>>
    > GetShelvesByMaterialId(
        int page,
        int pageSize,
        string searchQuery,
        Guid warehouseId,
        Guid materialId
    )
    {
        var query = context
            .WarehouseLocationShelves.AsSplitQuery()
            .Include(s => s.WarehouseLocationRack)
                .ThenInclude(r => r.WarehouseLocation)
            .Include(s => s.MaterialBatches)
                .ThenInclude(smb => smb.MaterialBatch)
                    .ThenInclude(mb => mb.Material)
            .Where(s =>
                s.WarehouseLocationRack.WarehouseLocation.WarehouseId == warehouseId
                && s.MaterialBatches.Any(mb => mb.MaterialBatch.MaterialId == materialId)
            )
            .AsQueryable();

        if (!string.IsNullOrEmpty(searchQuery))
        {
            query = query.WhereSearch(searchQuery, b => b.Description);
        }

        return await PaginationHelper.GetPaginatedResultAsync(
            query,
            page,
            pageSize,
            mapper.Map<WarehouseLocationShelfDto>
        );
    }

    public async Task<
        Result<Paginateable<IEnumerable<WarehouseLocationShelfDto>>>
    > GetShelvesByRackId(int page, int pageSize, string searchQuery, Guid rackId)
    {
        var query = context
            .WarehouseLocationShelves.AsSplitQuery()
            .Include(s => s.WarehouseLocationRack)
                .ThenInclude(r => r.WarehouseLocation)
            .Include(s => s.MaterialBatches)
                .ThenInclude(smb => smb.MaterialBatch)
                    .ThenInclude(mb => mb.Material)
            .Where(s => s.WarehouseLocationRackId == rackId)
            .AsQueryable();

        if (!string.IsNullOrEmpty(searchQuery))
        {
            query = query.WhereSearch(searchQuery, s => s.Name, s => s.Description);
        }

        return await PaginationHelper.GetPaginatedResultAsync(
            query,
            page,
            pageSize,
            mapper.Map<WarehouseLocationShelfDto>
        );
    }

    public async Task<
        Result<Paginateable<IEnumerable<WarehouseLocationShelfDto>>>
    > GetShelvesByMaterialBatchId(
        int page,
        int pageSize,
        string searchQuery,
        Guid warehouseId,
        Guid materialBatchId
    )
    {
        var query = context
            .WarehouseLocationShelves.AsSplitQuery()
            .Include(s => s.WarehouseLocationRack)
                .ThenInclude(r => r.WarehouseLocation)
            .Include(s => s.MaterialBatches)
                .ThenInclude(smb => smb.MaterialBatch)
                    .ThenInclude(mb => mb.Material)
            .Where(s =>
                s.WarehouseLocationRack.WarehouseLocation.WarehouseId == warehouseId
                && s.MaterialBatches.Any(mb => mb.MaterialBatchId == materialBatchId)
            )
            .AsQueryable();

        if (!string.IsNullOrEmpty(searchQuery))
        {
            query = query.WhereSearch(searchQuery, b => b.Description);
        }

        return await PaginationHelper.GetPaginatedResultAsync(
            query,
            page,
            pageSize,
            mapper.Map<WarehouseLocationShelfDto>
        );
    }

    public async Task<Result<Paginateable<IEnumerable<WarehouseLocationShelfDto>>>> GetAllShelves(
        int page,
        int pageSize,
        string searchQuery,
        Guid warehouseId
    )
    {
        var query = context
            .WarehouseLocationShelves.AsSplitQuery()
            .Include(s => s.WarehouseLocationRack)
                .ThenInclude(r => r.WarehouseLocation)
            .Include(s => s.MaterialBatches)
                .ThenInclude(smb => smb.MaterialBatch)
                    .ThenInclude(mb => mb.Material)
            .Where(s => s.WarehouseLocationRack.WarehouseLocation.WarehouseId == warehouseId)
            .AsQueryable();

        if (!string.IsNullOrEmpty(searchQuery))
        {
            query = query.WhereSearch(searchQuery, b => b.Description);
        }

        return await PaginationHelper.GetPaginatedResultAsync(
            query,
            page,
            pageSize,
            mapper.Map<WarehouseLocationShelfDto>
        );
    }

    public async Task<
        Result<Paginateable<IEnumerable<DistributedRequisitionMaterialDto>>>
    > GetDistributedRequisitionMaterials(
        int page,
        int pageSize,
        string searchQuery,
        MaterialKind kind,
        DistributedRequisitionMaterialStatus? status,
        Guid userId
    )
    {
        var user = await context.Users.AsSplitQuery().FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null)
            return UserErrors.NotFound(userId);

        var warehouses = await context
            .Warehouses.IgnoreQueryFilters()
            .AsSplitQuery()
            .Where(w => w.DepartmentId == user.DepartmentId)
            .ToListAsync();

        var rawMaterialWarehouse = warehouses.FirstOrDefault(w =>
            w.Type == WarehouseType.RawMaterialStorage
        );

        if (rawMaterialWarehouse is null)
            return Error.NotFound(
                "Warehouse.Raw",
                "This user has no raw material configured for his department"
            );

        var packageMaterialWarehouse = warehouses.FirstOrDefault(w =>
            w.Type == WarehouseType.PackagedStorage
        );

        if (packageMaterialWarehouse is null)
            return Error.NotFound(
                "Warehouse.Package",
                "This user has no packaging material configured for his department"
            );

        var query = context
            .DistributedRequisitionMaterials.AsSplitQuery()
            .Include(m => m.WarehouseArrivalLocation)
                .ThenInclude(m => m.Warehouse)
                    .ThenInclude(m => m.Department)
            .Include(drm => drm.ShipmentInvoice)
            .Include(drm => drm.Material)
            .Include(drm => drm.UoM)
            .Include(drm => drm.WarehouseArrivalLocation)
            .Include(drm => drm.MaterialItemDistributions)
            .Include(sr => sr.CheckLists)
                .ThenInclude(cl => cl.MaterialBatches)
            .Where(drm => !drm.Status.Equals(DistributedRequisitionMaterialStatus.GrnGenerated))
            .OrderByDescending(s => s.CreatedAt)
            .AsQueryable();

        query =
            kind == MaterialKind.Raw
                ? query.Where(q =>
                    q.WarehouseArrivalLocation.WarehouseId == rawMaterialWarehouse.Id
                )
                : query.Where(q =>
                    q.WarehouseArrivalLocation.WarehouseId == packageMaterialWarehouse.Id
                );

        if (!string.IsNullOrEmpty(searchQuery))
        {
            query = query.WhereSearch(
                searchQuery,
                drm => drm.Material.Name,
                drm => drm.Material.Code
            );
        }

        if (status.HasValue)
        {
            query = query.Where(q => q.Status == status.Value);
        }

        return await PaginationHelper.GetPaginatedResultAsync(
            query,
            page,
            pageSize,
            mapper.Map<DistributedRequisitionMaterialDto>
        );
    }

    public async Task<
        Result<DistributedRequisitionMaterialDto>
    > GetDistributedRequisitionMaterialsById(Guid distributedMaterialId)
    {
        return mapper.Map<DistributedRequisitionMaterialDto>(
            await context
                .DistributedRequisitionMaterials.AsSplitQuery()
                .Include(m => m.WarehouseArrivalLocation)
                    .ThenInclude(m => m.Warehouse)
                        .ThenInclude(m => m.Department)
                .Include(drm => drm.ShipmentInvoice)
                .Include(drm => drm.Material)
                .Include(drm => drm.WarehouseArrivalLocation)
                .Include(drm => drm.MaterialItemDistributions)
                .Include(sr => sr.CheckLists)
                    .ThenInclude(cl => cl.MaterialBatches)
                .FirstOrDefaultAsync(drm => drm.Id == distributedMaterialId)
        );
    }

    public async Task<
        Result<Paginateable<IEnumerable<DistributedFinishedProductDto>>>
    > GetFinishedGoodsDetails(int page, int pageSize, string searchQuery, Guid userId)
    {
        var user = await context.Users.FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null)
            return UserErrors.NotFound(userId);

        var warehouses = await context
            .Warehouses.Where(w => w.DepartmentId == user.DepartmentId)
            .ToListAsync();

        var finishedGoodsWarehouse = warehouses.FirstOrDefault(w =>
            w.Type == WarehouseType.FinishedGoodsStorage
        );

        if (finishedGoodsWarehouse is null)
            return Error.NotFound(
                "Warehouse.FinishedGoods",
                "This user has no finished goods configured for his department"
            );

        var query = context
            .DistributedFinishedProducts.AsSplitQuery()
            .Include(drm => drm.BatchManufacturingRecord)
            .Include(drm => drm.Product)
            .AsQueryable();

        query = query.Where(q =>
            q.WarehouseArrivalLocation.WarehouseId == finishedGoodsWarehouse.Id
        );

        if (!string.IsNullOrEmpty(searchQuery))
        {
            query = query.WhereSearch(searchQuery, drm => drm.Product.Name, drm => drm.Product.Code);
        }

        return await PaginationHelper.GetPaginatedResultAsync(
            query,
            page,
            pageSize,
            mapper.Map<DistributedFinishedProductDto>
        );
    }

    public async Task<Result<Paginateable<IEnumerable<MaterialBatchDto>>>> GetStockTransferDetails(
        int page,
        int pageSize,
        string searchQuery,
        MaterialKind kind,
        Guid userId
    )
    {
        var user = await context.Users.FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null)
            return UserErrors.NotFound(userId);

        var warehouses = await context
            .Warehouses.Where(w => w.DepartmentId == user.DepartmentId)
            .ToListAsync();

        var rawMaterialWarehouse = warehouses.FirstOrDefault(w =>
            w.Type == WarehouseType.RawMaterialStorage
        );

        if (rawMaterialWarehouse is null)
            return Error.NotFound(
                "Warehouse.Raw",
                "This user has no raw material configured for his department"
            );

        var packageMaterialWarehouse = warehouses.FirstOrDefault(w =>
            w.Type == WarehouseType.PackagedStorage
        );

        if (packageMaterialWarehouse is null)
            return Error.NotFound(
                "Warehouse.Package",
                "This user has no packaging material configured for his department"
            );

        var query = context
            .Warehouses.AsSplitQuery()
            .Include(w => w.ArrivalLocation)
                .ThenInclude(al => al.DistributedStockTransferBatches)
                    .ThenInclude(sb => sb.StockTransfer)
                        .ThenInclude(sts => sts.Sources)
            .Include(w => w.ArrivalLocation)
                .ThenInclude(al => al.DistributedStockTransferBatches)
                    .ThenInclude(sb => sb.Material)
            .AsQueryable();

        query =
            kind == MaterialKind.Raw
                ? query.Where(w =>
                    w.ArrivalLocation.DistributedStockTransferBatches.Any(sb =>
                        sb.Material.Kind == MaterialKind.Raw
                    )
                )
                : query.Where(w =>
                    w.ArrivalLocation.DistributedStockTransferBatches.Any(sb =>
                        sb.Material.Kind == MaterialKind.Package
                    )
                );

        if (!string.IsNullOrEmpty(searchQuery))
        {
            query = query.WhereSearch(searchQuery, drm => drm.Department.Name);
        }

        return await PaginationHelper.GetPaginatedResultAsync(
            query,
            page,
            pageSize,
            mapper.Map<MaterialBatchDto>
        );
    }

    public async Task<Result> CreateSwapRequest(CreateSwapRequest request, Guid userId)
    {
        if (context.Database.IsRelational() && context.Database.CurrentTransaction is null)
            return await ProductionMaterialTransaction.Run(context, () => CreateSwapRequest(request, userId));
        if (request.FirstSwapShelfMaterialBatches.Count == 0 || request.SecondSwapShelfMaterialBatches.Count == 0
            || request.FirstSwapShelfMaterialBatches.Concat(request.SecondSwapShelfMaterialBatches).Any(line => line.Quantity <= 0))
            return Error.Validation("Swap.Selection", "Choose stock with a positive quantity for both sides of the swap.");

        var allocation = await ProductionMaterialSwapRules.Validate(context, request);
        if (allocation.IsFailure) return allocation;
        // Validate warehouse existence
        var warehouses = await context
            .Warehouses.IgnoreQueryFilters()
            .Where(w => w.Id == request.FirstWarehouseId || w.Id == request.SecondWarehouseId)
            .ToListAsync();

        if (warehouses.Count != 2)
            return Error.NotFound("Warehouse.NotFound", "One or both warehouses do not exist.");

        // Prevent duplicate pending swap request
        var pendingSwaps = await context
            .SwapRequests.IgnoreQueryFilters()
            .Where(s =>
                s.Status == SwapRequestStatus.Pending
                && (
                    (
                        s.FirstWarehouseId == request.FirstWarehouseId
                        && s.SecondWarehouseId == request.SecondWarehouseId
                    )
                    || (
                        s.FirstWarehouseId == request.SecondWarehouseId
                        && s.SecondWarehouseId == request.FirstWarehouseId
                    )
                )
            )
            .Include(s => s.FirstSwapShelfMaterialBatches)
            .Include(s => s.SecondSwapShelfMaterialBatches)
            .ToListAsync();

        var duplicateExists = pendingSwaps.Any(s =>
        {
            var isSameOrder = s.FirstWarehouseId == request.FirstWarehouseId;
            var reqFirst = isSameOrder
                ? request.FirstSwapShelfMaterialBatches
                : request.SecondSwapShelfMaterialBatches;
            var reqSecond = isSameOrder
                ? request.SecondSwapShelfMaterialBatches
                : request.FirstSwapShelfMaterialBatches;

            return s.FirstSwapShelfMaterialBatches.Count == reqFirst.Count
                && s.SecondSwapShelfMaterialBatches.Count == reqSecond.Count
                && s.FirstSwapShelfMaterialBatches.All(b =>
                    reqFirst.Any(r =>
                        r.ShelfMaterialBatchId == b.ShelfMaterialBatchId && r.Quantity == b.Quantity
                    )
                )
                && s.SecondSwapShelfMaterialBatches.All(b =>
                    reqSecond.Any(r =>
                        r.ShelfMaterialBatchId == b.ShelfMaterialBatchId && r.Quantity == b.Quantity
                    )
                );
        });

        if (duplicateExists)
            return Error.Validation(
                "Swap.Duplicate",
                "A pending swap request with the same batches already exists between these warehouses."
            );

        if (request.StockRequisitionId.HasValue)
        {
            var stockRequisition = await context.Requisitions.FirstOrDefaultAsync(r =>
                r.Id == request.StockRequisitionId.Value
            );
            if (stockRequisition == null)
                return Error.NotFound(
                    "StockRequisition.NotFound",
                    "The source requisition does not exist."
                );

            if (stockRequisition.Status == RequestStatus.Completed)
                return Error.Validation(
                    "StockRequisition.Issued",
                    "The source requisition has already been issued."
                );
        }

        // Validate that both warehouses are of the same type
        var firstWarehouse = warehouses.First(w => w.Id == request.FirstWarehouseId);
        var secondWarehouse = warehouses.First(w => w.Id == request.SecondWarehouseId);

        if (firstWarehouse.Type != secondWarehouse.Type)
            return Error.Validation(
                "Swap.WarehouseTypeMismatch",
                "Both warehouses must be of the same type to create a swap request."
            );

        // Validate shelf material batches exist
        var allShelfBatchIds = request
            .FirstSwapShelfMaterialBatches.Select(m => m.ShelfMaterialBatchId)
            .Concat(request.SecondSwapShelfMaterialBatches.Select(m => m.ShelfMaterialBatchId))
            .ToList();

        var existingShelfBatches = await SwapShelves(allShelfBatchIds);
        if (existingShelfBatches.Count != allShelfBatchIds.Count)
            return Error.Validation("Swap.InvalidBatch", "Some provided shelf material batches could not be found.");
        if (request.FirstSwapShelfMaterialBatches.Count != request.SecondSwapShelfMaterialBatches.Count)
            return Error.Validation("Swap.CountMismatch", "The number of batches to swap must be equal on both sides.");

        var checkedShelves = ValidateSwapShelves(request, existingShelfBatches);
        if (checkedShelves.IsFailure) return checkedShelves;
        var balance = ProductionMaterialSwapRules.ValidateBalance(request, existingShelfBatches);
        if (balance.IsFailure) return balance;

        // Create entity
        var swapRequest = new SwapRequest
        {
            FirstWarehouseId = request.FirstWarehouseId,
            SecondWarehouseId = request.SecondWarehouseId,
            StockRequisitionId = request.StockRequisitionId,
            ProductionScheduleProductId = request.ProductionScheduleProductId,
            FirstSwapShelfMaterialBatches = request
                .FirstSwapShelfMaterialBatches.Select(m => new SwapShelfMaterialBatch
                {
                    ShelfMaterialBatchId = m.ShelfMaterialBatchId,
                    WarehouseLocationShelfId = existingShelfBatches[m.ShelfMaterialBatchId].WarehouseLocationShelfId,
                    MaterialBatchId = m.MaterialBatchId,
                    UoMId = m.UoMId,
                    Quantity = m.Quantity,
                })
                .ToList(),
            SecondSwapShelfMaterialBatches = request
                .SecondSwapShelfMaterialBatches.Select(m => new SwapShelfMaterialBatch
                {
                    ShelfMaterialBatchId = m.ShelfMaterialBatchId,
                    WarehouseLocationShelfId = existingShelfBatches[m.ShelfMaterialBatchId].WarehouseLocationShelfId,
                    MaterialBatchId = m.MaterialBatchId,
                    UoMId = m.UoMId,
                    Quantity = m.Quantity,
                })
                .ToList(),
        };

        if (!await CanWriteSwap(userId, existingShelfBatches.Values.Select(shelf => shelf.MaterialBatch.Material.Kind)))
            return Error.Forbidden("Swap.Permission", "You do not have permission to swap this material.");

        await context.SwapRequests.AddAsync(swapRequest);
        var awaitingApproval = await DirectApprovals.AnnounceSubmissions(context, DirectApprovalTypes.BatchSwap, [swapRequest.Id], userId);
        await context.SaveChangesAsync();

        return awaitingApproval ? Result.Success() : await ApproveSwap(swapRequest.Id, userId, bySystem: true);
    }

    public async Task<Result<Paginateable<IEnumerable<SwapRequestDto>>>> GetSwapRequests(
        GetSwapRequestsFilter request
    )
    {
        var query = context
            .SwapRequests.AsSplitQuery()
            .IgnoreQueryFilters()
            .Include(s => s.FirstWarehouse)
            .Include(s => s.SecondWarehouse)
            .Include(s => s.FirstSwapShelfMaterialBatches)
                .ThenInclude(b => b.MaterialBatch)
                    .ThenInclude(b => b.Material)
            .Include(s => s.FirstSwapShelfMaterialBatches)
                .ThenInclude(b => b.UoM)
            .Include(s => s.FirstSwapShelfMaterialBatches)
                .ThenInclude(b => b.WarehouseLocationShelf)
                    .ThenInclude(shelf => shelf.WarehouseLocationRack)
            .Include(s => s.SecondSwapShelfMaterialBatches)
                .ThenInclude(b => b.MaterialBatch)
                    .ThenInclude(b => b.Material)
            .Include(s => s.SecondSwapShelfMaterialBatches)
                .ThenInclude(b => b.UoM)
            .Include(s => s.SecondSwapShelfMaterialBatches)
                .ThenInclude(b => b.WarehouseLocationShelf)
                    .ThenInclude(shelf => shelf.WarehouseLocationRack)
            .Include(b => b.ActionedBy)
            .AsQueryable();

        if (request.DepartmentId.HasValue)
        {
            if (request.Direction.HasValue)
            {
                if (request.Direction == SwapRequestDirection.Incoming)
                {
                    query = query.Where(s =>
                        s.SecondWarehouse.DepartmentId == request.DepartmentId
                    );
                }
                else
                {
                    query = query.Where(s => s.FirstWarehouse.DepartmentId == request.DepartmentId);
                }
            }
            else
            {
                query = query.Where(s =>
                    s.FirstWarehouse.DepartmentId == request.DepartmentId
                    || s.SecondWarehouse.DepartmentId == request.DepartmentId
                );
            }
        }

        if (request.Status.HasValue)
        {
            query = query.Where(s => s.Status == request.Status.Value);
        }

        if (!string.IsNullOrEmpty(request.SearchQuery))
        {
            query = query.WhereSearch(
                request.SearchQuery,
                s => s.FirstWarehouse.Name,
                s => s.SecondWarehouse.Name
            );
        }

        return await PaginationHelper.GetPaginatedResultAsync(
            query.OrderByDescending(s => s.CreatedAt),
            request.Page,
            request.PageSize,
            mapper.Map<SwapRequestDto>
        );
    }

    public async Task<Result<SwapRequestDto>> GetSwapRequestDetails(Guid swapRequestId)
    {
        var swapRequest = await context
            .SwapRequests.AsSplitQuery()
            .IgnoreQueryFilters()
            .Include(s => s.FirstWarehouse)
            .Include(s => s.SecondWarehouse)
            .Include(s => s.FirstSwapShelfMaterialBatches)
                .ThenInclude(b => b.MaterialBatch)
                    .ThenInclude(b => b.Material)
            .Include(s => s.FirstSwapShelfMaterialBatches)
                .ThenInclude(b => b.UoM)
            .Include(s => s.FirstSwapShelfMaterialBatches)
                .ThenInclude(b => b.WarehouseLocationShelf)
                    .ThenInclude(shelf => shelf.WarehouseLocationRack)
            .Include(s => s.SecondSwapShelfMaterialBatches)
                .ThenInclude(b => b.MaterialBatch)
                    .ThenInclude(b => b.Material)
            .Include(s => s.SecondSwapShelfMaterialBatches)
                .ThenInclude(b => b.UoM)
            .Include(s => s.SecondSwapShelfMaterialBatches)
                .ThenInclude(b => b.WarehouseLocationShelf)
                    .ThenInclude(shelf => shelf.WarehouseLocationRack)
            .Include(b => b.ActionedBy)
            .FirstOrDefaultAsync(s => s.Id == swapRequestId && !s.DeletedAt.HasValue);

        if (swapRequest is null)
            return Error.NotFound("Swap.NotFound", "The requested swap could not be found.");

        return mapper.Map<SwapRequestDto>(swapRequest);
    }

    public Task<Result> ApproveSwapRequest(Guid swapRequestId, Guid approverId) => ApproveSwap(swapRequestId, approverId, bySystem: false);

    /// <param name="bySystem">No workflow is set up, so the swap is approved as it is asked for, and no person is named as approver.</param>
    private async Task<Result> ApproveSwap(Guid swapRequestId, Guid approverId, bool bySystem)
    {
        await using var transaction = await ProductionMaterialTransaction.Begin(context);
        var swapRequest = await context
            .SwapRequests.IgnoreQueryFilters()
            .AsSplitQuery()
            .Include(s => s.FirstWarehouse)
            .Include(s => s.SecondWarehouse)
            .Include(s => s.FirstSwapShelfMaterialBatches)
                .ThenInclude(swapShelfMaterialBatch => swapShelfMaterialBatch.MaterialBatch)
                    .ThenInclude(materialBatch => materialBatch.Material)
            .Include(s => s.SecondSwapShelfMaterialBatches)
                .ThenInclude(swapShelfMaterialBatch => swapShelfMaterialBatch.MaterialBatch)
                    .ThenInclude(materialBatch => materialBatch.Material)
            .Include(s => s.StockRequisition)
            .FirstOrDefaultAsync(s => s.Id == swapRequestId);

        if (swapRequest is null)
            return Error.NotFound("Swap.NotFound", "Swap request not found.");

        if (swapRequest.Status == SwapRequestStatus.Approved)
            return Error.Validation(
                "Swap.AlreadyApproved",
                "This swap request has already been approved."
            );
        if (swapRequest.Status != SwapRequestStatus.Pending)
            return Error.Conflict("Swap.Final", "This swap has already been decided and cannot be approved.");
        var firstLines = swapRequest.FirstSwapShelfMaterialBatches;
        var secondLines = swapRequest.SecondSwapShelfMaterialBatches;
        var lines = firstLines.Concat(secondLines).ToList();
        if (firstLines.Count == 0 || firstLines.Count != secondLines.Count || lines.Any(line => line.Quantity <= 0))
            return Error.Conflict("Swap.Incomplete", "This swap has incomplete quantity records and cannot be approved.");

        var request = new CreateSwapRequest
        {
            StockRequisitionId = swapRequest.StockRequisitionId, ProductionScheduleProductId = swapRequest.ProductionScheduleProductId,
            FirstWarehouseId = swapRequest.FirstWarehouseId,
            SecondWarehouseId = swapRequest.SecondWarehouseId,
            FirstSwapShelfMaterialBatches = swapRequest.FirstSwapShelfMaterialBatches.Select(item => new CreateSwapShelfMaterialBatch
            { ShelfMaterialBatchId = item.ShelfMaterialBatchId, MaterialBatchId = item.MaterialBatchId, UoMId = item.UoMId, Quantity = item.Quantity }).ToList(),
            SecondSwapShelfMaterialBatches = swapRequest.SecondSwapShelfMaterialBatches.Select(item => new CreateSwapShelfMaterialBatch
            { ShelfMaterialBatchId = item.ShelfMaterialBatchId, MaterialBatchId = item.MaterialBatchId, UoMId = item.UoMId, Quantity = item.Quantity }).ToList(),
        };
        var allocation = await ProductionMaterialSwapRules.Validate(context, request);
        if (allocation.IsFailure) return allocation;

        // Load both source shelves before any of their stock rows is removed.
        var shelfBatches = await SwapShelves(lines.Select(line => line.ShelfMaterialBatchId).ToList());
        var checkedShelves = ValidateSwapShelves(request, shelfBatches);
        if (checkedShelves.IsFailure) return checkedShelves;
        var balance = ProductionMaterialSwapRules.ValidateBalance(request, shelfBatches);
        if (balance.IsFailure) return balance;

        if (!await CanWriteSwap(approverId, lines.Select(line => line.MaterialBatch.Material.Kind)))
            return Error.Forbidden("Swap.Permission", "You do not have permission to approve this swap.");
        if (bySystem)
            await DirectApprovals.Automatic(context, DirectApprovalTypes.BatchSwap, swapRequestId, approverId);
        else
        {
            var decided = await DirectApprovals.Decide(context, DirectApprovalTypes.BatchSwap, swapRequestId, approverId, ApprovalStatus.Approved);
            if (decided.IsFailure) return decided.Error;
            if (!decided.Value)
            {
                await context.SaveChangesAsync();
                await transaction.CommitAsync();
                return Result.Success();
            }
        }

        try
        {
            string firstWarehouseName = swapRequest.FirstWarehouse?.Name ?? "Unknown Warehouse";
            string secondWarehouseName = swapRequest.SecondWarehouse?.Name ?? "Unknown Warehouse";

            // --- Process First Warehouse → Second Warehouse
            foreach (var batch in firstLines)
            {
                var shelfBatch = shelfBatches[batch.ShelfMaterialBatchId];
                if (shelfBatch.Quantity < batch.Quantity)
                    return Error.Validation(
                        "Swap.InsufficientQuantity",
                        $"Not enough stock in shelf batch {shelfBatch.Id}"
                    );

                shelfBatch.Quantity -= batch.Quantity;
                if (shelfBatch.Quantity == 0)
                {
                    context.ShelfMaterialBatches.Remove(shelfBatch);
                }
                else
                {
                    context.ShelfMaterialBatches.Update(shelfBatch);
                }

                //  Match by MaterialId to find target shelf in the second warehouse side
                var target = secondLines.FirstOrDefault(line => line.MaterialBatch.MaterialId == batch.MaterialBatch.MaterialId);
                var targetShelfId = target is null ? (Guid?)null : shelfBatches[target.ShelfMaterialBatchId].WarehouseLocationShelfId;

                if (targetShelfId == null)
                    return Error.Validation(
                        "Swap.MissingTargetShelf",
                        $"No matching shelf found in second warehouse "
                            + $"for material batch {batch.MaterialBatchId}"
                    );

                var existingShelfMaterialBatch =
                    await context.ShelfMaterialBatches.FirstOrDefaultAsync(m =>
                        m.WarehouseLocationShelfId == targetShelfId
                        && m.MaterialBatchId == batch.MaterialBatchId
                    );

                if (existingShelfMaterialBatch != null)
                {
                    if (existingShelfMaterialBatch.UoMId != batch.UoMId)
                        return Error.Conflict("Swap.DestinationUnit", "The incoming lot uses a different unit on the destination shelf.");
                    existingShelfMaterialBatch.Quantity += batch.Quantity;
                    existingShelfMaterialBatch.Note =
                        $"{existingShelfMaterialBatch.Note}. "
                        + $"Swapped {batch.Quantity} from {firstWarehouseName} → {secondWarehouseName}";
                }
                else
                {
                    await context.ShelfMaterialBatches.AddAsync(
                        new ShelfMaterialBatch
                        {
                            WarehouseLocationShelfId = targetShelfId.Value,
                            MaterialBatchId = batch.MaterialBatchId,
                            Quantity = batch.Quantity,
                            UoMId = batch.UoMId,
                            Note = $"Swapped from {firstWarehouseName} → {secondWarehouseName}",
                        }
                    );
                }
            }

            // --- Process Second Warehouse → First Warehouse
            foreach (var batch in secondLines)
            {
                var shelfBatch = shelfBatches[batch.ShelfMaterialBatchId];
                if (shelfBatch.Quantity < batch.Quantity)
                    return Error.Validation(
                        "Swap.InsufficientQuantity",
                        $"Not enough stock in shelf batch {shelfBatch.Id}"
                    );

                shelfBatch.Quantity -= batch.Quantity;
                if (shelfBatch.Quantity == 0)
                {
                    context.ShelfMaterialBatches.Remove(shelfBatch);
                }
                else
                {
                    context.ShelfMaterialBatches.Update(shelfBatch);
                }

                //  Match by MaterialBatchId to find target shelf in the first warehouse side
                var target = firstLines.FirstOrDefault(line => line.MaterialBatch.MaterialId == batch.MaterialBatch.MaterialId);
                var targetShelfId = target is null ? (Guid?)null : shelfBatches[target.ShelfMaterialBatchId].WarehouseLocationShelfId;

                if (targetShelfId == null)
                    return Error.Validation(
                        "Swap.MissingTargetShelf",
                        $"No matching shelf found in first warehouse for material batch {batch.MaterialBatchId}"
                    );

                var existingShelfMaterialBatch =
                    await context.ShelfMaterialBatches.FirstOrDefaultAsync(m =>
                        m.WarehouseLocationShelfId == targetShelfId
                        && m.MaterialBatchId == batch.MaterialBatchId
                    );

                if (existingShelfMaterialBatch != null)
                {
                    if (existingShelfMaterialBatch.UoMId != batch.UoMId)
                        return Error.Conflict("Swap.DestinationUnit", "The incoming lot uses a different unit on the destination shelf.");
                    existingShelfMaterialBatch.Quantity += batch.Quantity;
                    existingShelfMaterialBatch.Note =
                        $"{existingShelfMaterialBatch.Note}. "
                        + $"Swapped {batch.Quantity} from {firstWarehouseName} → {secondWarehouseName}";
                }
                else
                {
                    await context.ShelfMaterialBatches.AddAsync(
                        new ShelfMaterialBatch
                        {
                            WarehouseLocationShelfId = targetShelfId.Value,
                            MaterialBatchId = batch.MaterialBatchId,
                            Quantity = batch.Quantity,
                            UoMId = batch.UoMId,
                            Note = $"Swapped from {secondWarehouseName} → {firstWarehouseName}",
                        }
                    );
                }
            }

            // The batch whose reservation moves: the requisition's, or the started batch the swap was raised for.
            var swappedBatchId = swapRequest.StockRequisition?.ProductionScheduleProductId ?? swapRequest.ProductionScheduleProductId;
            if (swappedBatchId.HasValue)
            {
                var productionScheduleProductId = swappedBatchId;

                if (productionScheduleProductId.HasValue)
                {
                    // --- Update reservations on First Warehouse side
                    foreach (var firstBatch in swapRequest.FirstSwapShelfMaterialBatches)
                    {
                        var reservation = await context
                            .MaterialBatchReservedQuantities.IgnoreQueryFilters()
                            .FirstOrDefaultAsync(r =>
                                r.DeletedAt == null && r.ReleasedAt == null
                                && r.ProductionScheduleProductId == productionScheduleProductId.Value
                                && r.MaterialBatchId == firstBatch.MaterialBatchId
                                && r.WarehouseLocationShelfId == shelfBatches[firstBatch.ShelfMaterialBatchId].WarehouseLocationShelfId
                            );

                        if (reservation != null)
                        {
                            var matchingSecondBatch =
                                swapRequest.SecondSwapShelfMaterialBatches.FirstOrDefault(x =>
                                    x.MaterialBatch.MaterialId
                                    == firstBatch.MaterialBatch.MaterialId
                                );

                            if (matchingSecondBatch is null) continue;
                            var density = reservation.DensityGramsPerMilliliter;
                            if (firstBatch.UoMId != matchingSecondBatch.UoMId
                                && UomConverter.Convert(1, shelfBatches[firstBatch.ShelfMaterialBatchId].UoM?.Symbol,
                                    shelfBatches[matchingSecondBatch.ShelfMaterialBatchId].UoM?.Symbol) is null)
                            {
                                var verified = firstBatch.MaterialBatch.Material.DensityGramsPerMilliliter;
                                if (density is > 0 && verified != density)
                                    return Error.Conflict("Swap.DensityChanged", "The verified density differs from the allocation. Reconcile the reservation before swapping.");
                                density = verified;
                            }

                            if (reservation.Quantity > firstBatch.Quantity)
                            {
                                // A partial swap: the hold keeps the rest on its own lot, and the swapped quantity is held
                                // on the replacement lot, on the same shelf and for the same production batch.
                                reservation.Quantity -= firstBatch.Quantity;
                                context.MaterialBatchReservedQuantities.Add(new MaterialBatchReservedQuantity
                                {
                                    MaterialBatchId = matchingSecondBatch.MaterialBatchId, Quantity = matchingSecondBatch.Quantity, UoMId = matchingSecondBatch.UoMId,
                                    WarehouseId = reservation.WarehouseId, WarehouseLocationShelfId = reservation.WarehouseLocationShelfId,
                                    ProductionScheduleProductId = reservation.ProductionScheduleProductId,
                                    DensityGramsPerMilliliter = density
                                });
                            }
                            else
                            {
                                reservation.MaterialBatchId = matchingSecondBatch.MaterialBatchId;
                                reservation.Quantity = matchingSecondBatch.Quantity;
                                reservation.UoMId = matchingSecondBatch.UoMId;
                                reservation.DensityGramsPerMilliliter = density;
                                context.MaterialBatchReservedQuantities.Update(reservation);
                            }
                        }
                    }
                }
            }

            // --- Mark as approved
            swapRequest.Status = SwapRequestStatus.Approved;
            swapRequest.ActionedById = bySystem ? null : approverId;
            if (bySystem) swapRequest.ActionNote = DirectApprovals.SystemReason;
            swapRequest.ActionedAt = DateTime.UtcNow;

            if (!await CanWriteSwap(approverId, lines.Select(line => line.MaterialBatch.Material.Kind)))
                return Error.Forbidden("Swap.Permission", "You do not have permission to approve this swap.");

            await context.SaveChangesAsync();
            await transaction.CommitAsync();

            return Result.Success();
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync();
            logger.LogError(ex, "Failed to approve swap request {SwapRequestId}", swapRequestId);
            return Error.Failure("Swap.ApproveFailed", ex.Message);
        }
    }

    private Task<Dictionary<Guid, ShelfMaterialBatch>> SwapShelves(IReadOnlyCollection<Guid> shelfIds) =>
        context.ShelfMaterialBatches.IgnoreQueryFilters().IgnoreAutoIncludes()
            .Include(shelf => shelf.UoM)
            .Include(shelf => shelf.MaterialBatch).ThenInclude(batch => batch.Material)
            .Include(shelf => shelf.WarehouseLocationShelf).ThenInclude(position => position.WarehouseLocationRack)
                .ThenInclude(rack => rack.WarehouseLocation)
            .Where(shelf => shelfIds.Contains(shelf.Id) && shelf.DeletedAt == null && shelf.MaterialBatch.DeletedAt == null)
            .ToDictionaryAsync(shelf => shelf.Id);

    private static Result ValidateSwapShelves(CreateSwapRequest request, IReadOnlyDictionary<Guid, ShelfMaterialBatch> shelves)
    {
        foreach (var (lines, warehouseId) in new[]
        {
            (request.FirstSwapShelfMaterialBatches, request.FirstWarehouseId),
            (request.SecondSwapShelfMaterialBatches, request.SecondWarehouseId),
        })
        {
            foreach (var line in lines)
            {
                if (!shelves.TryGetValue(line.ShelfMaterialBatchId, out var shelf)
                    || shelf.MaterialBatchId != line.MaterialBatchId || shelf.UoMId != line.UoMId
                    || shelf.MaterialBatch.UoMId != line.UoMId
                    || shelf.WarehouseLocationShelf.WarehouseLocationRack.WarehouseLocation.WarehouseId != warehouseId)
                    return Error.Conflict("Swap.InvalidBatch", "A selected lot, shelf or unit no longer matches its shelf stock.");
            }
        }
        return Result.Success();
    }

    private async Task<bool> CanWriteSwap(Guid actor, IEnumerable<MaterialKind> kinds)
    {
        var grants = await CurrentPermissionSet.Load(context, actor);
        return kinds.Distinct().All(kind => grants.Contains(kind == MaterialKind.Raw
            ? PermissionKeys.CanIssueRawMaterialRequisitions
            : PermissionKeys.CanIssuePackagingMaterialRequisitions));
    }

    public async Task<Result> RejectSwapRequest(
        Guid swapRequestId,
        Guid approverId,
        string reason = null
    )
    {
        await using var transaction = await ProductionMaterialTransaction.Begin(context);
        var swapRequest = await context.SwapRequests.FirstOrDefaultAsync(s =>
            s.Id == swapRequestId
        );

        if (swapRequest is null)
            return Error.NotFound("Swap.NotFound", "Swap request not found.");

        if (swapRequest.Status == SwapRequestStatus.Approved)
            return Error.Validation(
                "Swap.AlreadyApproved",
                "Cannot reject an already approved swap request."
            );

        if (swapRequest.Status == SwapRequestStatus.Rejected)
            return Error.Validation(
                "Swap.AlreadyRejected",
                "This swap request has already been rejected."
            );

        var decided = await DirectApprovals.Decide(context, DirectApprovalTypes.BatchSwap, swapRequestId, approverId, ApprovalStatus.Rejected, reason);
        if (decided.IsFailure) return decided.Error;

        swapRequest.Status = SwapRequestStatus.Rejected;
        swapRequest.ActionedById = approverId;
        swapRequest.ActionedAt = DateTime.UtcNow;
        swapRequest.ActionNote = reason ?? "No reason provided.";

        try
        {
            await context.SaveChangesAsync();
            await transaction.CommitAsync();
            return Result.Success();
        }
        catch (Exception ex)
        {
            return Error.Failure("Swap.RejectFailed", ex.Message);
        }
    }
}
