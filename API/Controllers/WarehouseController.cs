using API.Authorization;
using API.Filters;
using APP.Extensions;
using APP.IRepository;
using APP.Services.Authorization;
using APP.Utils;
using DOMAIN.Entities.BinCards;
using DOMAIN.Entities.Checklists;
using DOMAIN.Entities.Grns;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.Warehouses;
using DOMAIN.Entities.Warehouses.Request;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SHARED;

namespace API.Controllers;

[Route("api/v{version:apiVersion}/warehouse")]
[ApiController]
public class WarehouseController(IWarehouseRepository repository) : ControllerBase
{
    #region Warehouse CRUD

    /// <summary>
    /// Creates a new warehouse.
    /// </summary>
    [HttpPost]
    [Authorize(PermissionKeys.CanCreateWarehouse)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> CreateWarehouse([FromBody] CreateWarehouseRequest request)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.CreateWarehouse(request);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves the details of a specific warehouse by its ID.
    /// </summary>
    [HttpGet("{warehouseId}")]
    [AnyPermission("CanViewLocations", "CanViewRacks", "CanViewShelves", "CanViewWarehouses")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(WarehouseDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetWarehouse(Guid warehouseId)
    {
        var result = await repository.GetWarehouse(warehouseId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves warehouses by department id
    /// </summary>
    [HttpGet("department/{departmentId}")]
    [AnyPermission("CanViewActiveEmployee", "CanViewDepartmentEmployee", "CanViewEmployeeDetails", "CanViewInactiveEmployee", "CanViewNewEmployee")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<WarehouseDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetWarehousesByDepartment([FromRoute] Guid departmentId)
    {
        var result = await repository.GetWarehousesByDepartment(departmentId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a paginated list of warehouses based on search criteria.
    /// </summary>
    [ReportHistory(PermissionKeys.CanViewHumanResourcesReport, PermissionKeys.CanViewWarehouseReport, PermissionKeys.CanViewQcAndQaReport, PermissionKeys.CanViewStoreAndInventoryReport, PermissionKeys.CanViewFgtnReport, PermissionKeys.CanViewProcurementReport, PermissionKeys.CanViewAttendanceReportUpload, OrAnyHubReport = true, NeedsReader = true)]
    [HttpGet]
    [AnyPermission("CanViewActiveEmployee", "CanViewDepartmentEmployee", "CanViewEmployeeDetails", "CanViewFgtnReport", "CanViewHumanResourcesReport", "CanViewInactiveEmployee", "CanViewLocations", "CanViewNewEmployee", "CanViewProcurementReport", "CanViewQcAndQaReport", "CanViewStoreAndInventoryReport", "CanViewWarehouseReport", "CanViewWarehouses", OrAnyHubReport = true)]
    [Authorize]
    [ProducesResponseType(
        StatusCodes.Status200OK,
        Type = typeof(Paginateable<IEnumerable<WarehouseDto>>)
    )]
    public async Task<IResult> GetWarehouses(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] string searchQuery = null,
        [FromQuery] WarehouseType? type = null
    )
    {
        var departmentId = (string)HttpContext.Items["Department"];
        if (string.IsNullOrEmpty(departmentId))
            return TypedResults.Unauthorized();

        var roleIds = (List<Guid>)HttpContext.Items["Roles"];

        var result = await repository.GetWarehouses(
            roleIds[0],
            Guid.Parse(departmentId),
            page,
            pageSize,
            searchQuery,
            type,
            HttpContext.Items[LiveReader.Key] as Result<LiveReader>
        );
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Updates the details of an existing warehouse.
    /// </summary>
    [HttpPut("{warehouseId}")]
    [Authorize(PermissionKeys.CanEditWarehouse)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> UpdateWarehouse(
        [FromBody] CreateWarehouseRequest request,
        Guid warehouseId
    )
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.UpdateWarehouse(request, warehouseId, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Deletes a specific warehouse by its ID.
    /// </summary>
    [HttpDelete("{warehouseId}")]
    [Authorize(PermissionKeys.CanDeleteWarehouse)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> DeleteWarehouse(Guid warehouseId)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.DeleteWarehouse(warehouseId, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    #endregion

    #region Warehouse Location CRUD

    /// <summary>
    /// Creates a new location within a warehouse.
    /// </summary>
    [HttpPost("{warehouseId}/location")]
    [Authorize(PermissionKeys.CanAddNewLocation)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    public async Task<IResult> CreateWarehouseLocation(
        [FromBody] CreateWarehouseLocationRequest request,
        Guid warehouseId
    )
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.CreateWarehouseLocation(
            request,
            warehouseId,
            Guid.Parse(userId)
        );
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves details of a specific warehouse location.
    /// </summary>
    [HttpGet("location/{locationId}")]
    [AnyPermission("CanViewLocations", "CanViewRacks", "CanViewShelves", "CanViewWarehouses")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(WarehouseLocationDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetWarehouseLocation(Guid locationId)
    {
        var result = await repository.GetWarehouseLocation(locationId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a paginated list of warehouse locations.
    /// </summary>
    [HttpGet("location")]
    [AnyPermission("CanViewLocations", "CanViewRacks", "CanViewShelves", "CanViewWarehouses")]
    [Authorize]
    [ProducesResponseType(
        StatusCodes.Status200OK,
        Type = typeof(Paginateable<IEnumerable<WarehouseLocationDto>>)
    )]
    public async Task<IResult> GetWarehouseLocations(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] string searchQuery = null,
        [FromQuery] MaterialKind? materialKind = null
    )
    {
        var result = await repository.GetWarehouseLocations(
            page,
            pageSize,
            searchQuery,
            materialKind
        );
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Updates an existing warehouse location.
    /// </summary>
    [HttpPut("location/{locationId}")]
    [Authorize(PermissionKeys.CanEditLocation)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> UpdateWarehouseLocation(
        [FromBody] CreateWarehouseLocationRequest request,
        Guid locationId
    )
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.UpdateWarehouseLocation(
            request,
            locationId,
            Guid.Parse(userId)
        );
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Deletes a specific warehouse location.
    /// </summary>
    [HttpDelete("location/{locationId}")]
    [Authorize(PermissionKeys.CanDeleteLocation)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> DeleteWarehouseLocation(Guid locationId)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.DeleteWarehouseLocation(locationId, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    #endregion

    #region Warehouse Location Rack CRUD

    /// <summary>
    /// Creates a new rack within a warehouse location.
    /// </summary>
    [HttpPost("{locationId}/rack")]
    [Authorize(PermissionKeys.CanAddNewRack)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    public async Task<IResult> CreateWarehouseLocationRack(
        [FromBody] CreateWarehouseLocationRackRequest request,
        Guid locationId
    )
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.CreateWarehouseLocationRack(
            request,
            locationId,
            Guid.Parse(userId)
        );
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves details of a specific warehouse location rack.
    /// </summary>
    [HttpGet("rack/{rackId}")]
    [AnyPermission("CanViewPackagingMaterialLocationChartList", "CanViewRawMaterialLocationChartList")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(WarehouseLocationRackDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetWarehouseLocationRack(Guid rackId)
    {
        var result = await repository.GetWarehouseLocationRack(rackId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a paginated list of racks in warehouse locations.
    /// </summary>
    [HttpGet("rack")]
    [AnyPermission("CanViewLocations", "CanViewRacks", "CanViewShelves", "CanViewWarehouses")]
    [Authorize]
    [ProducesResponseType(
        StatusCodes.Status200OK,
        Type = typeof(Paginateable<IEnumerable<WarehouseLocationRackDto>>)
    )]
    public async Task<IResult> GetWarehouseLocationRacks(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] string searchQuery = null,
        [FromQuery] MaterialKind? kind = null
    )
    {
        var result = await repository.GetWarehouseLocationRacks(page, pageSize, searchQuery, kind);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a list of racks in warehouse locations for logged-in user.
    /// </summary>
    [HttpGet("rack/by-department")]
    [AnyPermission("CanViewLocations", "CanViewRacks", "CanViewShelves", "CanViewWarehouses")]
    [Authorize]
    [ProducesResponseType(
        StatusCodes.Status200OK,
        Type = typeof(IEnumerable<WarehouseLocationRackDto>)
    )]
    public async Task<IResult> GetWarehouseLocationRacks([FromQuery] MaterialKind kind)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.GetWarehouseLocationRacks(kind, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a list of racks in warehouse locations for the logged-in user's
    /// department, as a lean summary (material name/code, batch number,
    /// quantity, expiry, status) without specification/reserved-stock/
    /// supplier/manufacturer/sampling detail. Prefer this over
    /// <c>rack/by-department</c> unless you specifically need that extra detail.
    /// </summary>
    [HttpGet("rack/by-department/summary")]
    [AnyPermission("CanViewPackagingMaterialLocationChartList", "CanViewRawMaterialLocationChartList")]
    [Authorize]
    [ProducesResponseType(
        StatusCodes.Status200OK,
        Type = typeof(IEnumerable<WarehouseLocationRackSummaryDto>)
    )]
    public async Task<IResult> GetWarehouseLocationRackSummaries([FromQuery] MaterialKind kind)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.GetWarehouseLocationRackSummaries(kind, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Updates an existing warehouse location rack.
    /// </summary>
    [HttpPut("rack/{rackId}")]
    [Authorize(PermissionKeys.CanEditRack)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> UpdateWarehouseLocationRack(
        [FromBody] CreateWarehouseLocationRackRequest request,
        Guid rackId
    )
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.UpdateWarehouseLocationRack(
            request,
            rackId,
            Guid.Parse(userId)
        );
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Deletes a specific warehouse location rack.
    /// </summary>
    [HttpDelete("rack/{rackId}")]
    [Authorize(PermissionKeys.CanDeleteRack)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> DeleteWarehouseLocationRack(Guid rackId)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.DeleteWarehouseLocationRack(rackId, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    #endregion

    #region Warehouse Location Shelf CRUD

    /// <summary>
    /// Creates a new shelf within a warehouse location rack.
    /// </summary>
    [HttpPost("{rackId}/shelf")]
    [Authorize(PermissionKeys.CanAddNewShelf)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    public async Task<IResult> CreateWarehouseLocationShelf(
        [FromBody] CreateWarehouseLocationShelfRequest request,
        Guid rackId
    )
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.CreateWarehouseLocationShelf(
            request,
            rackId,
            Guid.Parse(userId)
        );
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves details of a specific warehouse location shelf.
    /// </summary>
    [HttpGet("shelf/{shelfId}")]
    [AnyPermission("CanViewRacks", "CanViewShelves")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(WarehouseLocationShelfDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetWarehouseLocationShelf(Guid shelfId)
    {
        var result = await repository.GetWarehouseLocationShelf(shelfId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a lean paginated list of shelves in warehouse locations.
    /// </summary>
    /// <remarks>
    /// Material batches are omitted from list rows. Use GET shelf/{shelfId} when batch details
    /// are required.
    /// </remarks>
    [HttpGet("shelf")]
    [AnyPermission("CanViewRacks", "CanViewShelves")]
    [Authorize]
    [ProducesResponseType(
        StatusCodes.Status200OK,
        Type = typeof(Paginateable<IEnumerable<WarehouseLocationShelfDto>>)
    )]
    public async Task<IResult> GetWarehouseLocationShelves(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] string searchQuery = null,
        [FromQuery] MaterialKind? materialKind = null
    )
    {
        var result = await repository.GetWarehouseLocationShelves(
            page,
            pageSize,
            searchQuery,
            materialKind
        );
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a list of shelves in warehouse locations by department.
    /// </summary>
    [HttpGet("shelf/by-department")]
    [AnyPermission("CanUploadOpeningBalances", "CanViewOpeningBalances")]
    [Authorize]
    [ProducesResponseType(
        StatusCodes.Status200OK,
        Type = typeof(IEnumerable<WarehouseLocationShelfDto>)
    )]
    public async Task<IResult> GetWarehouseLocationShelves([FromQuery] MaterialKind kind)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.GetWarehouseLocationShelves(kind, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Updates an existing warehouse location shelf.
    /// </summary>
    [HttpPut("shelf/{shelfId}")]
    [Authorize(PermissionKeys.CanEditShelf)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> UpdateWarehouseLocationShelf(
        [FromBody] CreateWarehouseLocationShelfRequest request,
        Guid shelfId
    )
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.UpdateWarehouseLocationShelf(
            request,
            shelfId,
            Guid.Parse(userId)
        );
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Deletes a specific warehouse location shelf.
    /// </summary>
    [HttpDelete("shelf/{shelfId}")]
    [Authorize(PermissionKeys.CanDeleteShelf)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> DeleteWarehouseLocationShelf(Guid shelfId)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.DeleteWarehouseLocationShelf(shelfId, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a paginated list of shelves in a warehouse by material ID.
    /// </summary>
    [HttpGet("{warehouseId}/shelves/by-material/{materialId}")]
    [AnyPermission("CanReassignPackagingMaterialStock", "CanReassignRawMaterialStock", "CanViewPackagingMaterialLocationList", "CanViewRawMaterialLocationList", "CanViewShelves")]
    [Authorize]
    [ProducesResponseType(
        StatusCodes.Status200OK,
        Type = typeof(Paginateable<IEnumerable<WarehouseLocationShelfDto>>)
    )]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> GetShelvesByMaterialId(
        Guid warehouseId,
        Guid materialId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] string searchQuery = null
    )
    {
        var result = await repository.GetShelvesByMaterialId(
            page,
            pageSize,
            searchQuery,
            warehouseId,
            materialId
        );
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a paginated list of shelves in a warehouse by material batch ID.
    /// </summary>
    [HttpGet("{warehouseId}/shelves/by-materialbatch/{materialBatchId}")]
    [AnyPermission("CanReassignPackagingMaterialStock", "CanReassignRawMaterialStock", "CanViewPackagingMaterialLocationList", "CanViewRawMaterialLocationList", "CanViewShelves")]
    [Authorize]
    [ProducesResponseType(
        StatusCodes.Status200OK,
        Type = typeof(Paginateable<IEnumerable<WarehouseLocationShelfDto>>)
    )]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> GetShelvesByMaterialBatchId(
        Guid warehouseId,
        Guid materialBatchId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] string searchQuery = null
    )
    {
        var result = await repository.GetShelvesByMaterialBatchId(
            page,
            pageSize,
            searchQuery,
            warehouseId,
            materialBatchId
        );
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a paginated list of shelves in a warehouse location rack.
    /// </summary>
    [HttpGet("rack/{rackId}/shelves")]
    [AnyPermission("CanViewLocations", "CanViewRacks", "CanViewShelves", "CanViewWarehouses")]
    [Authorize]
    [ProducesResponseType(
        StatusCodes.Status200OK,
        Type = typeof(Paginateable<IEnumerable<WarehouseLocationShelfDto>>)
    )]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> GetShelvesByRackId(
        Guid rackId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] string searchQuery = null
    )
    {
        var result = await repository.GetShelvesByRackId(page, pageSize, searchQuery, rackId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a paginated list of all shelves in a warehouse.
    /// </summary>
    [HttpGet("{warehouseId}/shelves")]
    [AnyPermission("CanViewLocations", "CanViewRacks", "CanViewShelves", "CanViewWarehouses")]
    [Authorize]
    [ProducesResponseType(
        StatusCodes.Status200OK,
        Type = typeof(Paginateable<IEnumerable<WarehouseLocationShelfDto>>)
    )]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> GetAllShelves(
        Guid warehouseId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] string searchQuery = null
    )
    {
        var result = await repository.GetAllShelves(page, pageSize, searchQuery, warehouseId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    #endregion

    #region Arrival Location CRUD
    /// <summary>
    /// Retrieves the arrival location details of a specific warehouse by its ID.
    /// </summary>
    [HttpGet("{warehouseId}/arrival-location")]
    [AnyPermission("CanConfirmMaterialArrival", "CanCreateArrivalLocation", "CanEditArrivalLocation", "CanViewLocations", "CanViewRacks", "CanViewShelves", "CanViewWarehouses")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(WarehouseArrivalLocationDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetArrivalLocationDetails(Guid warehouseId)
    {
        var result = await repository.GetArrivalLocationDetails(warehouseId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /*/// <summary>
    /// Retrieves a paginated list of distributed requisition materials for a specific warehouse.
    /// </summary>
    [HttpGet("{warehouseId}/distributed-requisition-materials")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<DistributedRequisitionMaterialDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetDistributedRequisitionMaterials( Guid warehouseId,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 10, [FromQuery] string searchQuery = null)
    {
        var result = await repository.GetDistributedRequisitionMaterials(warehouseId, page, pageSize, searchQuery);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }*/

    /// <summary>
    /// Retrieves a paginated list of distributed requisition materials for a specific warehouse.
    /// </summary>
    [HttpGet("distributed-requisition-materials")]
    [AnyPermission("CanCreateChecklistForPackagingMaterials", "CanCreateChecklistForRawMaterials", "CanViewPackagingMaterialsItems", "CanViewRawMaterialsItems")]
    [Authorize]
    [ProducesResponseType(
        StatusCodes.Status200OK,
        Type = typeof(Paginateable<IEnumerable<DistributedRequisitionMaterialDto>>)
    )]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetDistributedRequisitionMaterials(
        [FromQuery] MaterialKind kind,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] string searchQuery = null,
        [FromQuery] DistributedRequisitionMaterialStatus? status = null
    )
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.GetDistributedRequisitionMaterials(
            page,
            pageSize,
            searchQuery,
            kind,
            status,
            Guid.Parse(userId)
        );
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves the finished goods details of a specific warehouse by its ID.
    /// </summary>
    [HttpGet("finished-goods-details")]
    [AnyPermission("CanViewApprovedProducts", "CanViewFgtn")]
    [Authorize]
    [ProducesResponseType(
        StatusCodes.Status200OK,
        Type = typeof(Paginateable<IEnumerable<DistributedFinishedProductDto>>)
    )]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinishedGoodsDetails(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] string searchQuery = null
    )
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.GetFinishedGoodsDetails(
            page,
            pageSize,
            searchQuery,
            Guid.Parse(userId)
        );
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves the stock transfer details of a specific warehouse by its ID.
    /// </summary>
    [HttpGet("stock-transfer-details")]
    [AnyPermission("CanViewIncomingStockTransferRequests", "CanViewOutgoingStockTransferRequests", "CanViewPackagingMaterialTransferList", "CanViewRawMaterialTransferList")]
    [ProducesResponseType(
        StatusCodes.Status200OK,
        Type = typeof(Paginateable<IEnumerable<MaterialBatchDto>>)
    )]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [Authorize]
    public async Task<IResult> GetStockTransferDetails(
        [FromQuery] MaterialKind kind,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] string searchQuery = null
    )
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.GetStockTransferDetails(
            page,
            pageSize,
            searchQuery,
            kind,
            Guid.Parse(userId)
        );
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /*/// <summary>
    /// Retrieves a distributed requisition material by its id
    /// </summary>
    [HttpGet("distributed-requisition-materials/{id}")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(DistributedRequisitionMaterialDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetDistributedRequisitionMaterials(Guid id)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null) return TypedResults.Unauthorized();
        
        var result = await repository.GetDistributedRequisitionMaterialById(id);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }*/

    /// <summary>
    /// Retrieves the details of a specific distributed requisition material by its ID.
    /// </summary>
    /// <param name="id"></param>
    /// <returns></returns>
    [HttpGet("distributed-material/{id}")]
    [AnyPermission("CanCreateChecklistForPackagingMaterials", "CanCreateChecklistForRawMaterials", "CanViewPackagingMaterialsItems", "CanViewRawMaterialsItems")]
    [Authorize]
    [ProducesResponseType(
        StatusCodes.Status200OK,
        Type = typeof(DistributedRequisitionMaterialDto)
    )]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetDistributedRequisitionMaterialById(Guid id)
    {
        var result = await repository.GetDistributedRequisitionMaterialById(id);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Creates a new arrival location for a warehouse.
    /// </summary>
    [HttpPost("arrival-location")]
    [Authorize(PermissionKeys.CanCreateArrivalLocation)]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> CreateArrivalLocation(
        [FromBody] CreateArrivalLocationRequest request
    )
    {
        var result = await repository.CreateArrivalLocation(request);
        return result.IsSuccess
            ? TypedResults.Created(
                $"/api/v1/warehouse/arrival-location/{result.Value}",
                result.Value
            )
            : result.ToProblemDetails();
    }

    /// <summary>
    /// Updates an existing arrival location.
    /// </summary>
    [HttpPut("arrival-location")]
    [Authorize(PermissionKeys.CanEditArrivalLocation)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> UpdateArrivalLocation(
        [FromBody] UpdateArrivalLocationRequest request
    )
    {
        var result = await repository.UpdateArrivalLocation(request);
        return result.IsSuccess ? TypedResults.Ok() : result.ToProblemDetails();
    }

    /// <summary>
    /// Confirms the arrival of a distributed material.
    /// </summary>
    [HttpPost("confirm-arrival/{distributedMaterialId}")]
    [Authorize(PermissionKeys.CanConfirmMaterialArrival)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> ConfirmArrival(Guid distributedMaterialId)
    {
        var result = await repository.ConfirmArrival(distributedMaterialId);
        return result.IsSuccess ? TypedResults.Ok() : result.ToProblemDetails();
    }
    #endregion

    #region Checklist CRUD

    /// <summary>
    /// Creates a new checklist.
    /// </summary>
    [HttpPost("checklist")]
    [MaterialKindPermission(PermissionKeys.CanCreateChecklistForRawMaterials, PermissionKeys.CanCreateChecklistForPackagingMaterials)]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> CreateChecklist([FromBody] CreateChecklistRequest request)
    {
        if (!ModelState.IsValid)
        {
            return TypedResults.BadRequest(ModelState);
        }
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.CreateChecklist(request, Guid.Parse(userId));

        return result.IsSuccess
            ? TypedResults.Created($"/api/v1/warehouse/checklist/{result.Value}", result.Value)
            : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves the details of a specific checklist by its ID.
    /// </summary>
    [HttpGet("checklist/{id}")]
    [AnyPermission("CanCreateChecklistForPackagingMaterials", "CanCreateChecklistForRawMaterials", "CanViewPackagingMaterialGoodsReceiptNotes", "CanViewPackagingMaterialsItems", "CanViewRawMaterialGoodsReceiptNotes", "CanViewRawMaterialsItems")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(ChecklistDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetChecklist(Guid id)
    {
        var result = await repository.GetChecklist(id);

        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    #region MaterialBatch by DistributedRequisitionMaterial

    /// <summary>
    /// Retrieves the material batch details by distributed requisition material ID.
    /// </summary>
    [HttpGet("distributed-material/{distributedMaterialId}/material-batch")]
    [AnyPermission("CanAssignPackagingMaterialsStockToShelves", "CanAssignRawMaterialsStockToShelves", "CanViewDistributedPackagingMaterials", "CanViewDistributedRawMaterials")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<MaterialBatchDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetMaterialBatchByDistributedMaterial(Guid distributedMaterialId)
    {
        var result = await repository.GetMaterialBatchByDistributedMaterial(distributedMaterialId);

        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves the material batch details by distributed requisition material IDs.
    /// </summary>
    [HttpPost("distributed-material/material-batch")]
    [AnyPermission("CanCreateGrnForPackagingMaterials", "CanCreateGrnForRawMaterials", "CanViewPackagingMaterialsItems", "CanViewRawMaterialsItems")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<MaterialBatchDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetMaterialBatchByDistributedMaterials(
        [FromBody] List<Guid> distributedMaterialIds
    )
    {
        var result = await repository.GetMaterialBatchByDistributedMaterials(
            distributedMaterialIds
        );

        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves the checklist details by distributed material ID.
    /// </summary>
    [HttpGet("distributed-material/{distributedMaterialId}/checklist")]
    [AnyPermission("CanCreateChecklistForPackagingMaterials", "CanCreateChecklistForRawMaterials", "CanViewPackagingMaterialsItems", "CanViewRawMaterialsItems")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(ChecklistDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetChecklistByDistributedMaterialId(Guid distributedMaterialId)
    {
        var result = await repository.GetChecklistByDistributedMaterialId(distributedMaterialId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    #endregion

    #region GRN CRUD
    /// <summary>
    /// Creates a new GRN and assigns it to the specified material batches.
    /// </summary>
    [HttpPost("grn")]
    [MaterialKindPermission(PermissionKeys.CanCreateGrnForRawMaterials, PermissionKeys.CanCreateGrnForPackagingMaterials)]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> CreateGrn([FromBody] CreateGrnRequest request)
    {
        if (!ModelState.IsValid)
        {
            return TypedResults.BadRequest(ModelState);
        }

        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.CreateGrn(request, request.MaterialBatchIds);

        return result.IsSuccess
            ? TypedResults.Created($"/api/v1/warehouse/grn/{result.Value}", result.Value)
            : result.ToProblemDetails();
    }

    /// <summary>
    /// Gets a GRN by its ID.
    /// </summary>
    [HttpGet("grn/{id}")]
    [AnyPermission("CanCheckPackagingMaterialTestResult", "CanCheckRawMaterialTestResult", "CanCreateChecklistForPackagingMaterials", "CanCreateChecklistForRawMaterials", "CanReassignPackagingMaterialTest", "CanReassignRawMaterialTest", "CanStartPackagingMaterialTest", "CanStartRawMaterialTest", "CanViewPackagingMaterialGoodsReceiptNotes", "CanViewPackagingMaterialsItems", "CanViewQuarantinePackagingMaterials", "CanViewQuarantineRawMaterials", "CanViewRawMaterialGoodsReceiptNotes", "CanViewRawMaterialsItems")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(GrnDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetGrn(Guid id)
    {
        var result = await repository.GetGrn(id);

        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a paginated list of GRNs based on search criteria.
    /// </summary>
    [HttpGet("grns")]
    [AnyPermission("CanCreateChecklistForPackagingMaterials", "CanCreateChecklistForRawMaterials", "CanViewPackagingMaterialsItems", "CanViewQuarantinePackagingMaterials", "CanViewQuarantineRawMaterials", "CanViewRawMaterialsItems")]
    [Authorize]
    [ProducesResponseType(
        StatusCodes.Status200OK,
        Type = typeof(Paginateable<IEnumerable<GrnSummaryDto>>)
    )]
    public async Task<IResult> GetGrns(
        [FromQuery] Status? status,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] string searchQuery = null,
        [FromQuery] MaterialKind? kind = null
    )
    {
        var result = await repository.GetGrns(page, pageSize, searchQuery, kind, status);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a paginated list of GRNs based on search criteria.
    /// </summary>
    [HttpGet("grns/qc")]
    [AnyPermission("CanCheckPackagingMaterialTestResult", "CanCheckRawMaterialTestResult", "CanReassignPackagingMaterialTest", "CanReassignRawMaterialTest", "CanStartPackagingMaterialTest", "CanStartRawMaterialTest", "CanViewPackagingMaterialGoodsReceiptNotes", "CanViewRawMaterialGoodsReceiptNotes")]
    [Authorize]
    [ProducesResponseType(
        StatusCodes.Status200OK,
        Type = typeof(Paginateable<IEnumerable<GrnListDto>>)
    )]
    public async Task<IResult> GetGrnsForQc(
        [FromQuery] Status? status,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] string searchQuery = null,
        [FromQuery] MaterialKind? kind = null,
        [FromQuery] bool? onlyApproved = null
    )
    {
        var result = await repository.GetGrnsForQc(
            page,
            pageSize,
            searchQuery,
            kind,
            status,
            onlyApproved
        );
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    #endregion

    #region BinCardInformation

    [HttpGet("bincardinformation/{materialId:guid}/{departmentId:guid}")]
    [AnyPermission(PermissionKeys.CanViewApprovedPackagingMaterials, PermissionKeys.CanViewApprovedRawMaterials, PermissionKeys.CanViewExpiredMaterials)]
    [Authorize(PermissionKeys.CanViewMaterialBinCard)]
    [ProducesResponseType(
        StatusCodes.Status200OK,
        Type = typeof(BinCardPage)
    )]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> GetBinCardInformation(
        [FromRoute] Guid materialId,
        [FromRoute] Guid departmentId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] string searchQuery = null,
        [FromQuery] DateTime? date = null
    )
    {
        var result = await repository.GetBinCardInformation(
            page,
            pageSize,
            searchQuery,
            date,
            materialId,
            departmentId
        );
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Stock movements of a finished product, newest first, for every batch or for one.</summary>
    [HttpGet("bincardinformation/{productId}/product")]
    [AnyPermission("CanViewApprovedProducts")]
    [Authorize]
    [ProducesResponseType(
        StatusCodes.Status200OK,
        Type = typeof(Paginateable<IEnumerable<ProductBinCardInformationDto>>)
    )]
    public async Task<IResult> GetProductBinCardInformation(
        [FromRoute] Guid productId,
        [FromQuery] int page,
        [FromQuery] int pageSize,
        [FromQuery] string searchQuery,
        [FromQuery] Guid? batchId
    )
    {
        var result = await repository.GetProductBinCardInformation(
            page,
            pageSize,
            searchQuery,
            productId,
            batchId
        );
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    #endregion


    #endregion

    /// <summary>
    /// Creates a new warehouse swap request.
    /// </summary>
    /// <param name="request">The swap request details.</param>
    /// <returns>A result indicating success or failure of the operation.</returns>
    [HttpPost("swap")]
    [MaterialKindPermission(PermissionKeys.CanIssueRawMaterialRequisitions, PermissionKeys.CanIssuePackagingMaterialRequisitions)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> CreateSwapRequest([FromBody] CreateSwapRequest request)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.CreateSwapRequest(request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a paginated list of all swap requests with optional filtering.
    /// </summary>
    /// <remarks>
    /// The filter parameters:
    /// - SearchQuery: Optional string to search by warehouse names.
    /// - DepartmentId: Optional ID to filter requests by department.
    /// - Direction: Optional. If DepartmentId is provided:
    ///     - Incoming (0): Requests where the department's warehouse is the receiver (SecondWarehouse).
    ///     - Outgoing (1): Requests where the department's warehouse is the initiator (FirstWarehouse).
    ///     - If null: Requests where the department's warehouse is either the initiator or receiver.
    /// </remarks>
    /// <param name="request">Filter parameters for the swap requests.</param>
    /// <returns>A paginated list of swap requests.</returns>
    [HttpGet("swap")]
    [AnyPermission("CanIssuePackagingMaterialRequisitions", "CanIssueRawMaterialRequisitions", "CanViewPackagingMaterialRequisitions", "CanViewRawMaterialRequisitions")]
    [Authorize]
    [ProducesResponseType(
        StatusCodes.Status200OK,
        Type = typeof(Paginateable<IEnumerable<SwapRequestDto>>)
    )]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> GetAllSwapRequests([FromQuery] GetSwapRequestsFilter request)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.GetSwapRequests(request);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves the details of a specific swap request.
    /// </summary>
    /// <param name="id">The unique identifier of the swap request.</param>
    /// <returns>The swap request details.</returns>
    [HttpGet("swap/{id:guid}")]
    [AnyPermission("CanIssuePackagingMaterialRequisitions", "CanIssueRawMaterialRequisitions")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(SwapRequestDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> GetSwapRequestById([FromRoute] Guid id)
    {
        var result = await repository.GetSwapRequestDetails(id);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Approves a warehouse swap request.
    /// </summary>
    /// <param name="id">The unique identifier of the swap request to approve.</param>
    /// <returns>A result indicating success or failure of the operation.</returns>
    [HttpPut("swap/{id}/approve")]
    [MaterialKindPermission(PermissionKeys.CanIssueRawMaterialRequisitions, PermissionKeys.CanIssuePackagingMaterialRequisitions, IdIsSwapRequest = true)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> ApproveSwapRequest([FromRoute] Guid id)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.ApproveSwapRequest(id, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Rejects a warehouse swap request.
    /// </summary>
    /// <param name="id">The unique identifier of the swap request to reject.</param>
    /// <param name="reason">An optional reason for rejection.</param>
    /// <returns>A result indicating success or failure of the operation.</returns>
    [HttpPut("swap/{id}/reject")]
    [MaterialKindPermission(PermissionKeys.CanIssueRawMaterialRequisitions, PermissionKeys.CanIssuePackagingMaterialRequisitions, IdIsSwapRequest = true)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> RejectSwapRequest([FromRoute] Guid id, [FromQuery] string reason)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.RejectSwapRequest(id, Guid.Parse(userId), reason);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }
}
