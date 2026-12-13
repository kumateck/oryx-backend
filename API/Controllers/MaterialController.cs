using API.Authorization;
using APP.Services.Authorization;
using API.Filters;
using APP.Extensions;
using APP.IRepository;
using APP.Utils;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.QualityRoutines;
using DOMAIN.Entities.Reports.Warehouse;
using DOMAIN.Entities.Warehouses;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SHARED;

namespace API.Controllers;

[Route("api/v{version:apiVersion}/material")]
[ApiController]
[Authorize]
public class MaterialController(IMaterialRepository repository) : ControllerBase
{
    /// <summary>Current physical stock for printable count sheets, scoped to the current account's department.</summary>
    [ReportDepartmentScope]
    [HttpGet("batches/stock-report")]
    [AnyPermission(PermissionKeys.CanViewStockCountSheetReport, PermissionKeys.CanViewExpiredStockReport)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(MaterialStockReportDto))]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IResult> GetMaterialStockReport([FromQuery] MaterialStockReportFilter filter)
    {
        if (!Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor)) return TypedResults.Unauthorized();
        var result = await repository.GetMaterialStockReport(filter, actor);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Corrects the manufacture date, expiry date, and receipt reference of approved opening stock.</summary>
    [HttpPut("batch/{batchId:guid}/migration-details")]
    [Authorize(PermissionKeys.CanUpdateMigrationBatchDetails)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> UpdateMigrationBatchDetails(Guid batchId, [FromBody] UpdateMigrationBatchDetails request)
    {
        if (!Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor)) return TypedResults.Unauthorized();
        var result = await repository.UpdateMigrationBatchDetails(batchId, request, actor);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Corrects the retest extension of an approved raw-material opening balance, without a QC retest.</summary>
    [HttpPut("batch/{batchId:guid}/migration-retest-date")]
    [Authorize(PermissionKeys.CanUpdateMigrationRetestDate)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> UpdateMigrationRetestDate(Guid batchId, [FromBody] UpdateMigrationRetestDate request)
    {
        if (!Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor)) return TypedResults.Unauthorized();
        var result = await repository.UpdateMigrationRetestDate(batchId, request, actor);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Creates a new material.
    /// </summary>
    /// <param name="request">The CreateMaterialRequest object.</param>
    /// <returns>Returns the ID of the created material.</returns>
    [HttpPost]
    [MaterialPermission(MaterialTask.Create)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> CreateMaterial([FromBody] CreateMaterialRequest request)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.CreateMaterial(request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a specific material by its ID.
    /// </summary>
    /// <param name="materialId">The ID of the material.</param>
    /// <returns>Returns the material details.</returns>
    [HttpGet("{materialId}")]
    [AnyPermission("CanViewApprovedPackagingMaterials", "CanViewApprovedRawMaterials", "CanViewExpiredMaterials", "CanViewLinkedPackagingMaterials", "CanViewLinkedRawMaterials", "CanViewPackagingMaterialLocationList", "CanViewPackagingMaterials", "CanViewRawMaterialLocationList", "CanViewRawMaterials", "CanViewResponseReworkTaskDetail", "CanViewResponseReworkTasks", "CanViewUnlinkedPackagingMaterials", "CanViewUnlinkedRawMaterials")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(MaterialDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ReportHistory(PermissionKeys.CanViewQcAndQaReport, PermissionKeys.CanViewWarehouseReport, PermissionKeys.CanViewProcurementReport, OrAnyHubReport = true)]
    public async Task<IResult> GetMaterial(Guid materialId)
    {
        var result = await repository.GetMaterial(materialId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a paginated list of materials.
    /// </summary>
    /// <param name="kind">The kind of material being requested</param>
    /// <param name="page">The current page number.</param>
    /// <param name="pageSize">The number of items per page.</param>
    /// <param name="searchQuery">Search query for filtering results.</param>
    /// <returns>Returns a paginated list of materials.</returns>
    [HttpGet]
    [AnyPermission("CanCreateManufacturer", "CanCreateMaterialStockAdjustment", "CanCreateProductionProduct", "CanCreateRndAnalyticalMethod", "CanCreateRndFormulation", "CanCreateVendor", "CanEditRndAnalyticalMethod", "CanEditRndFormulation", "CanManageSupplierContracts", "CanUpdateManufacturerDetails", "CanUpdateVendorDetails", "CanViewFgtnReport", "CanViewHumanResourcesReport", "CanViewLinkedPackagingMaterials", "CanViewLinkedRawMaterials", "CanViewManufacturers", "CanViewMaterialStockAdjustment", "CanViewPackagingMaterials", "CanViewProcurementReport", "CanViewProductionProductArds", "CanViewProductionProductBom", "CanViewProductionProductInfo", "CanViewProductionProductPackingMaterials", "CanViewProductionProductPackingOrder", "CanViewProductionProductPackingStyles", "CanViewProductionProductProcedure", "CanViewProductionProductSpecifications", "CanViewProductionProductStps", "CanViewProductionProducts", "CanViewQaProductArds", "CanViewQaProductBom", "CanViewQaProductInfo", "CanViewQaProductPackingMaterials", "CanViewQaProductPackingOrder", "CanViewQaProductPackingStyles", "CanViewQaProductProcedure", "CanViewQaProductSpecifications", "CanViewQaProductStps", "CanViewQaProducts", "CanViewQcAndQaReport", "CanViewRawMaterials", "CanViewRoutineSetup", "CanViewRoutineTests", "CanViewStoreAndInventoryReport", "CanViewSupplierCertifications", "CanViewSupplierPerformance", "CanViewSupplierSpend", "CanViewUnlinkedPackagingMaterials", "CanViewUnlinkedRawMaterials", "CanViewVendors", "CanViewWarehouseReport", "CanViewWaterQuality", OrAnyHubReport = true)]
    [ProducesResponseType(
        StatusCodes.Status200OK,
        Type = typeof(Paginateable<IEnumerable<MaterialDto>>)
    )]
    [ReportHistory(PermissionKeys.CanViewQcAndQaReport, PermissionKeys.CanViewWarehouseReport, PermissionKeys.CanViewProcurementReport, OrAnyHubReport = true)]
    public async Task<IResult> GetMaterials(
        [FromQuery] MaterialKind kind,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] string searchQuery = null
    )
    {
        var result = await repository.GetMaterials(page, pageSize, searchQuery, kind);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a paginated list of materials not linked to ARDs.
    /// </summary>
    /// <param name="kind">The kind of material being requested</param>
    /// <param name="page">The current page number.</param>
    /// <param name="pageSize">The number of items per page.</param>
    /// <param name="searchQuery">Search query for filtering results.</param>
    /// <param name="analysisType">The analysis type the ARD is being created for.</param>
    /// <returns>Returns a paginated list of materials.</returns>
    [HttpGet("not-linked-to-ards")]
    [AnyPermission("CanViewPackagingMaterialArds", "CanViewRawMaterialArds")]
    [ProducesResponseType(
        StatusCodes.Status200OK,
        Type = typeof(Paginateable<IEnumerable<MaterialDto>>)
    )]
    public async Task<IResult> GetMaterialsNotLinkedToArd(
        [FromQuery] MaterialKind kind,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] string searchQuery = null,
        [FromQuery] AnalysisType analysisType = AnalysisType.Chemical
    )
    {
        var result = await repository.GetMaterialsNotLinkedToArd(
            page, pageSize, searchQuery, kind, analysisType
        );
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a list of all material categories.
    /// </summary>
    /// <param name="materialKind">The kind of material being requested</param>
    /// <returns>Returns a paginated list of material categories.</returns>
    [HttpGet("category")]
    [AnyPermission("CanViewPackageCategories", "CanViewPackagingMaterials", "CanViewRawCategories", "CanViewRawMaterials")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<MaterialCategoryDto>))]
    public async Task<IResult> GetMaterialCategories([FromQuery] MaterialKind? materialKind = null)
    {
        var result = await repository.GetMaterialCategories(materialKind);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a list of all materials.
    /// </summary>
    /// <returns>Returns a paginated list of materials.</returns>
    [HttpGet("all")]
    [AnyPermission("CanCreateManufacturer", "CanCreateMaterialStockAdjustment", "CanCreateProductionProduct", "CanCreateVendor", "CanManageSupplierContracts", "CanUpdateManufacturerDetails", "CanUpdateVendorDetails", "CanViewFgtnReport", "CanViewHumanResourcesReport", "CanViewLinkedPackagingMaterials", "CanViewLinkedRawMaterials", "CanViewManufacturers", "CanViewMaterialStockAdjustment", "CanViewPackagingMaterials", "CanViewProcurementReport", "CanViewProductionProductArds", "CanViewProductionProductBom", "CanViewProductionProductInfo", "CanViewProductionProductPackingMaterials", "CanViewProductionProductPackingOrder", "CanViewProductionProductPackingStyles", "CanViewProductionProductProcedure", "CanViewProductionProductSpecifications", "CanViewProductionProductStps", "CanViewProductionProducts", "CanViewQaProductArds", "CanViewQaProductBom", "CanViewQaProductInfo", "CanViewQaProductPackingMaterials", "CanViewQaProductPackingOrder", "CanViewQaProductPackingStyles", "CanViewQaProductProcedure", "CanViewQaProductSpecifications", "CanViewQaProductStps", "CanViewQaProducts", "CanViewQcAndQaReport", "CanViewRawMaterials", "CanViewRoutineSetup", "CanViewRoutineTests", "CanViewStoreAndInventoryReport", "CanViewSupplierCertifications", "CanViewSupplierPerformance", "CanViewSupplierSpend", "CanViewUnlinkedPackagingMaterials", "CanViewUnlinkedRawMaterials", "CanViewVendors", "CanViewWarehouseReport", "CanViewWaterQuality", OrAnyHubReport = true)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<MaterialDto>))]
    [ReportHistory(PermissionKeys.CanViewQcAndQaReport, PermissionKeys.CanViewWarehouseReport, PermissionKeys.CanViewProcurementReport, OrAnyHubReport = true)]
    public async Task<IResult> GetMaterials()
    {
        var result = await repository.GetMaterials();
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Updates a specific material by its ID.
    /// </summary>
    /// <param name="request">The UpdateMaterialRequest object containing updated material data.</param>
    /// <param name="materialId">The ID of the material to be updated.</param>
    /// <returns>Returns a success or failure result.</returns>
    [HttpPut("{materialId}")]
    [MaterialPermission(MaterialTask.Edit)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> UpdateMaterial(
        [FromBody] CreateMaterialRequest request,
        Guid materialId
    )
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.UpdateMaterial(request, materialId, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Updates the ReOrderLevel of a specific material by its ID.
    /// </summary>
    /// <param name="materialId">The ID of the material to be updated.</param>
    /// <param name="reOrderLevel">The new ReOrderLevel value.</param>
    /// <returns>Returns a success or failure result.</returns>
    [HttpPut("{materialId}/reorder-level")]
    [MaterialPermission(MaterialTask.Edit)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> UpdateReOrderLevel(
        [FromRoute] Guid materialId,
        [FromBody] UpdateReOrderLevelRequest reOrderLevel
    )
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.UpdateReOrderLevel(
            materialId,
            reOrderLevel.ReOrderLevel,
            Guid.Parse(userId)
        );
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Deletes a specific material by its ID.
    /// </summary>
    /// <param name="materialId">The ID of the material to be deleted.</param>
    /// <returns>Returns a success or failure result.</returns>
    [HttpDelete("{materialId:guid}")]
    [MaterialPermission(MaterialTask.Delete)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> DeleteMaterial([FromRoute] Guid materialId)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.DeleteMaterial(materialId, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Checks the stock level of a specific material by its ID.
    /// </summary>
    /// <param name="materialId">The ID of the material.</param>
    /// <returns>Returns the current stock level of the material.</returns>
    [HttpGet("{materialId}/stock-level")]
    [AnyPermission("CanViewApprovedPackagingMaterials", "CanViewApprovedRawMaterials", "CanViewPackagingMaterials", "CanViewPackingMaterialStock", "CanViewRawMaterialStock", "CanViewRawMaterials")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(int))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> CheckStockLevel(Guid materialId)
    {
        var result = await repository.CheckStockLevel(materialId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a list of material batches by material ID.
    /// </summary>
    /// <param name="materialId">The ID of the material.</param>
    /// <returns>Returns a list of material batches.</returns>
    [HttpGet("{materialId}/batches")]
    [AnyPermission("CanViewApprovedPackagingMaterials", "CanViewApprovedRawMaterials", "CanViewPackagingMaterials", "CanViewPackingMaterialStock", "CanViewRawMaterialStock", "CanViewRawMaterials")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<MaterialBatchDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetMaterialBatchesByMaterialId(Guid materialId)
    {
        var result = await repository.GetMaterialBatchesByMaterialId(materialId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves the stock of materials in transit.
    /// </summary>
    /// <param name="materialId">The ID of the material.</param>
    /// <returns>Returns the stock of material in transit.</returns>
    [HttpGet("{materialId}/in-transit")]
    [AnyPermission("CanViewApprovedPackagingMaterials", "CanViewApprovedRawMaterials", "CanViewPackagingMaterials", "CanViewPackingMaterialStock", "CanViewRawMaterialStock", "CanViewRawMaterials")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(decimal))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetMaterialsInTransit(Guid materialId)
    {
        var result = await repository.GetMaterialsInTransit(materialId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Creates a new material batch.
    /// </summary>
    /// <param name="request">The CreateMaterialBatchRequest object.</param>
    /// <returns>Returns the ID of the created material batch.</returns>
    [HttpPost("batch")]
    [Authorize(PermissionKeys.CanCreateMaterialBatch)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> CreateMaterialBatch(
        [FromBody] List<CreateMaterialBatchRequest> request
    )
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.CreateMaterialBatch(request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a specific material batch by its ID.
    /// </summary>
    /// <param name="batchId">The ID of the material batch.</param>
    /// <returns>Returns the material batch details.</returns>
    [HttpGet("batch/{batchId}")]
    [AnyPermission("CanCheckPackagingMaterialTestResult", "CanCheckRawMaterialTestResult", "CanCreateUnscheduledQcTestRequest", "CanLinkMaterialRetestTestRequest", "CanReassignPackagingMaterialTest", "CanReassignRawMaterialTest", "CanStartPackagingMaterialTest", "CanStartRawMaterialTest", "CanViewExpiredMaterials", "CanViewMaterialRetestDetail", "CanViewMaterialRetests", "CanViewPackagingMaterialGoodsReceiptNotes", "CanViewQcCertificate", "CanViewQcEquipment", "CanViewQcOosCases", "CanViewQcSpecifications", "CanViewQcTestRequests", "CanViewRawMaterialGoodsReceiptNotes", "CanViewResponseReworkTaskDetail", "CanViewResponseReworkTasks")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(MaterialBatchDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetMaterialBatch(Guid batchId)
    {
        var result = await repository.GetMaterialBatch(batchId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a paginated list of material batches.
    /// </summary>
    /// <param name="page">The current page number.</param>
    /// <param name="pageSize">The number of items per page.</param>
    /// <param name="searchQuery">Search query for filtering results.</param>
    /// <returns>Returns a paginated list of material batches.</returns>
    [HttpGet("batch")]
    [AnyPermission("CanViewFgtnReport", "CanViewHumanResourcesReport", "CanViewProcurementReport", "CanViewQcAndQaReport", "CanViewStoreAndInventoryReport", "CanViewWarehouseReport")]
    [ProducesResponseType(
        StatusCodes.Status200OK,
        Type = typeof(Paginateable<IEnumerable<MaterialBatchDto>>)
    )]
    public async Task<IResult> GetMaterialBatches(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] string searchQuery = null
    )
    {
        var result = await repository.GetMaterialBatches(page, pageSize, searchQuery);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Moves a material batch from one location to another.
    /// </summary>
    /// <param name="request">The move material to location request object</param>
    /// <returns>Returns a success or failure result.</returns>
    [HttpPost("batch/move")]
    [Authorize(PermissionKeys.CanMoveMaterialBatch)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> MoveMaterialBatch([FromBody] MoveMaterialBatchRequest request)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.MoveMaterialBatchByMaterial(request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    [HttpPut("batch/{batchId}/approve")]
    [Authorize(PermissionKeys.CanApproveMaterialBatch)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> ApproveMaterialBatch(Guid batchId)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.ApproveMaterialBatch(batchId, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves the total stock of a material in a specific warehouse.
    /// </summary>
    /// <param name="materialId">The ID of the material.</param>
    /// <param name="warehouseId">The ID of the warehouse.</param>
    /// <returns>Returns the total stock quantity of the material in the specified warehouse.</returns>
    [HttpGet("{materialId}/stock/{warehouseId}")]
    [AnyPermission("CanViewApprovedPackagingMaterials", "CanViewApprovedRawMaterials", "CanViewPackagingMaterials", "CanViewPackingMaterialStock", "CanViewRawMaterialStock", "CanViewRawMaterials")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(int))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetWarehouseStock(Guid materialId, Guid warehouseId)
    {
        // Free shelf stock by the store-stock rule, the same figure every stock screen shows.
        var result = await repository.GetUsableShelfMaterialStockInWarehouse(materialId, warehouseId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Consumes a specified quantity of a material at a location.
    /// </summary>
    [HttpPost("batch/consume")]
    [Authorize(PermissionKeys.CanConsumeMaterialAtLocation)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> ConsumeMaterialAtLocation(
        Guid batchId,
        Guid locationId,
        int quantity
    )
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.ConsumeMaterialAtLocation(
            batchId,
            locationId,
            quantity,
            Guid.Parse(userId)
        );
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves the stock levels across all warehouses for a specific material.
    /// </summary>
    /// <param name="materialId"> The id of the material</param>
    /// <returns></returns>
    [HttpGet("{materialId}/stock/across-warehouses")]
    [AnyPermission("CanAddProductsToProductSchedule", "CanCreateProductSchedule", "CanEditProductSchedule", "CanIssueBmr", "CanRemoveProductsFromProductSchedule", "CanViewApprovedPackagingMaterials", "CanViewApprovedRawMaterials", "CanViewIssuedBmrBprs", "CanViewPackageMaterialRequisitionsForCreation", "CanViewPackagingMaterials", "CanViewPackingMaterialStock", "CanViewPlannedProducts", "CanViewProductSchedules", "CanViewRawMaterialRequisitionsForCreation", "CanViewRawMaterialStock", "CanViewRawMaterials")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<WarehouseStockDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetMaterialStockAcrossWarehouses(Guid materialId, [FromQuery] Guid? uomId = null)
    {
        // Without a unit, every store is shown in the caller's department unit for the material.
        if (!uomId.HasValue && Guid.TryParse(HttpContext.Items["Sub"] as string, out var userId))
            uomId = await repository.DepartmentUnitOfCaller(materialId, userId);
        var result = await repository.GetMaterialStockAcrossWarehouses(materialId, uomId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves active procurement pipeline quantities for a material.
    /// Quantities already allocated to warehouse shelves are excluded.
    /// </summary>
    [HttpGet("{materialId}/stock/pipeline")]
    [AnyPermission("CanAddProductsToProductSchedule", "CanCreateProductSchedule", "CanEditProductSchedule", "CanIssueBmr", "CanRemoveProductsFromProductSchedule", "CanViewApprovedPackagingMaterials", "CanViewApprovedRawMaterials", "CanViewIssuedBmrBprs", "CanViewPackageMaterialRequisitionsForCreation", "CanViewPackagingMaterials", "CanViewPackingMaterialStock", "CanViewPlannedProducts", "CanViewProductSchedules", "CanViewRawMaterialRequisitionsForCreation", "CanViewRawMaterialStock", "CanViewRawMaterials")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<MaterialPipelineStockDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetMaterialPipelineStock(Guid materialId)
    {
        var result = await repository.GetMaterialPipelineStock(materialId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves the stock levels across all warehouses for a specific material.
    /// </summary>
    /// <param name="materialId"> The id of the material</param>
    /// <param name="quantity">The minimum quantity of the stock the department should have.</param>
    /// <param name="uomId">The unit the quantity is in; defaults to the caller's department unit for the material. Each department's free stock is converted to it with the material's verified density.</param>
    /// <returns></returns>
    [HttpGet("{materialId}/department-stock/{quantity}")]
    [AnyPermission("CanViewPackageMaterialRequisitionsForCreation", "CanViewRawMaterialRequisitionsForCreation")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<DepartmentDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetDepartmentsWithEnoughStock(Guid materialId, decimal quantity, [FromQuery] Guid? uomId = null)
    {
        // Without a unit the quantity is in the caller's department unit for the material, as the request form sends it.
        if (!uomId.HasValue && Guid.TryParse(HttpContext.Items["Sub"] as string, out var userId))
            uomId = await repository.DepartmentUnitOfCaller(materialId, userId);
        var result = await repository.GetDepartmentsWithEnoughStock(materialId, quantity, uomId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Imports materials from an Excel file.
    /// </summary>
    /// <param name="file">The uploaded Excel file containing materials.</param>
    /// <param name="kind">The kind of materials being imported.</param>
    /// <returns>Returns a success or failure result.</returns>
    [HttpPost("upload")]
    [MaterialPermission(MaterialTask.Create)]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> UploadMaterials(IFormFile file, [FromQuery] MaterialKind kind)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.ImportMaterialsFromExcel(file, kind);

        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Updates the batch status of the specified material batches.
    /// </summary>
    /// <param name="request">The UpdateBatchStatusRequest object.</param>
    /// <returns>Returns a success or failure result.</returns>
    [HttpPut("batch/status")]
    [Authorize(PermissionKeys.CanChangeMaterialBatchStatus)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> UpdateBatchStatus([FromBody] UpdateBatchStatusRequest request)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.UpdateBatchStatus(request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Requests a retest for a material batch.
    /// </summary>
    [HttpPost("batch/{batchId:guid}/request-retest")]
    [Authorize(PermissionKeys.CanRequestMaterialBatchRetest)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> RequestRetest([FromRoute] Guid batchId, [FromBody] RequestRetestDto request)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.RequestRetest(batchId, request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Completes a retest by extending the expiry date.
    /// </summary>
    [HttpPost("batch/{batchId:guid}/complete-retest")]
    [Authorize(PermissionKeys.CanCompleteMaterialBatchRetest)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> CompleteRetest([FromRoute] Guid batchId, [FromBody] CompleteRetestDto request)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.CompleteRetest(batchId, request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Supplies a material batch to warehouse shelves.
    /// </summary>
    /// <param name="request">The SupplyMaterialBatchRequest object.</param>
    /// <returns>Returns a success or failure result.</returns>
    [HttpPost("batch/supply")]
    [MaterialKindPermission(PermissionKeys.CanAssignRawMaterialsStockToShelves, PermissionKeys.CanAssignPackagingMaterialsStockToShelves)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> SupplyMaterialBatchToWarehouse(
        [FromBody] SupplyMaterialBatchRequest request
    )
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.SupplyMaterialBatchToWarehouse(request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.Ok() : result.ToProblemDetails();
    }

    /// <summary>
    /// Moves a shelf material batch from one shelf to another.
    /// </summary>
    /// <param name="request">The MoveShelfMaterialBatchRequest object.</param>
    /// <returns>Returns a success or failure result.</returns>
    [HttpPost("batch/move/v2")]
    [MaterialKindPermission(PermissionKeys.CanReassignRawMaterialStock, PermissionKeys.CanReassignPackagingMaterialStock)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> MoveMaterialBatchV2([FromBody] MoveShelfMaterialBatchRequest request)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.MoveMaterialBatchV2(request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.Ok() : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a paginated list of approved materials for a specific warehouse.
    /// </summary>
    /// <param name="kind">The kind of material needed.</param>
    /// <param name="page">The current page number.</param>
    /// <param name="pageSize">The number of items per page.</param>
    /// <param name="searchQuery">Search query for filtering results.</param>
    /// <returns>Returns a paginated list of approved raw materials.</returns>
    [HttpGet("approved-materials")]
    [AnyPermission("CanViewApprovedPackagingMaterials", "CanViewApprovedRawMaterials", "CanViewExpiredMaterials")]
    [ProducesResponseType(
        StatusCodes.Status200OK,
        Type = typeof(Paginateable<IEnumerable<MaterialDetailsDto>>)
    )]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetApprovedRawMaterials(
        [FromQuery] MaterialKind kind,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] string searchQuery = null
    )
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.GetApprovedMaterials(
            page,
            pageSize,
            searchQuery,
            kind,
            Guid.Parse(userId)
        );
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a paginated list of approved materials for a specific warehouse.
    /// </summary>
    /// <param name="kind">The kind of material needed.</param>
    /// <param name="page">The current page number.</param>
    /// <param name="pageSize">The number of items per page.</param>
    /// <param name="searchQuery">Search query for filtering results.</param>
    /// <param name="warehouseId">The warehouse id for filtering results.</param>
    /// <param name="departmentId">The department id for filtering results.</param>
    /// <returns>Returns a paginated list of approved raw materials.</returns>
    [HttpGet("department/approved-materials")]
    [AnyPermission("CanViewApprovedPackagingMaterials", "CanViewApprovedRawMaterials", "CanViewPackagingMaterials", "CanViewPackingMaterialStock", "CanViewRawMaterialStock", "CanViewRawMaterials")]
    [ProducesResponseType(
        StatusCodes.Status200OK,
        Type = typeof(Paginateable<IEnumerable<MaterialDetailsDto>>)
    )]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetApprovedRawMaterialsByDepartment(
        [FromQuery] Guid warehouseId,
        [FromQuery] Guid departmentId,
        [FromQuery] MaterialKind kind,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] string searchQuery = null
    )
    {
        var result = await repository.GetApprovedMaterialsByDepartment(
            page,
            pageSize,
            searchQuery,
            kind,
            warehouseId,
            departmentId
        );
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a paginated list of approved materials for a specific warehouse.
    /// </summary>
    /// <param name="kind">The kind of material needed.</param>
    /// <param name="materialCategoryId">The material category id.</param>
    /// <param name="departmentId">The department id for filtering results.</param>
    /// <returns>Returns a paginated list of approved raw materials.</returns>
    [ReportHistory(PermissionKeys.CanViewMaterialsPerDepartmentReport)]
    [ReportDepartmentScope]
    [HttpGet("department/approved-materials/v2")]
    [AnyPermission("CanViewApprovedPackagingMaterials", "CanViewApprovedRawMaterials", "CanViewPackagingMaterials", "CanViewPackingMaterialStock", "CanViewRawMaterialStock", "CanViewRawMaterials", "CanViewMaterialsPerDepartmentReport")]
    [ProducesResponseType(
        StatusCodes.Status200OK,
        Type = typeof(Paginateable<IEnumerable<MaterialDetailsDto>>)
    )]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetApprovedRawMaterialsByDepartment(
        [FromQuery] Guid? departmentId,
        [FromQuery] MaterialKind? kind,
        [FromQuery] Guid? materialCategoryId
    )
    {
        var result = await repository.GetApprovedMaterialsByDepartmentV2(
            kind,
            departmentId,
            materialCategoryId
        );
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a paginated list of material batches by material ID for a specific warehouse.
    /// </summary>
    /// <param name="materialId">The ID of the material.</param>
    /// <param name="departmentId"></param>
    /// <param name="page">The current page number.</param>
    /// <param name="pageSize">The number of items per page.</param>
    /// <param name="searchQuery">Search material</param>
    /// <returns>Returns a paginated list of material batches.</returns>
    [HttpGet("{materialId:guid}/batches/v2/{departmentId:guid}")]
    [AnyPermission("CanViewApprovedPackagingMaterials", "CanViewApprovedRawMaterials", "CanViewExpiredMaterials")]
    [ProducesResponseType(
        StatusCodes.Status200OK,
        Type = typeof(Paginateable<List<ShelfMaterialBatchDto>>)
    )]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetMaterialBatchesByMaterialIdV2(
        [FromRoute] Guid materialId,
        [FromRoute] Guid departmentId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] string searchQuery = null
    )
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.GetMaterialBatchesByMaterialIdV2(
            page,
            pageSize,
            materialId,
            departmentId,
            Guid.Parse(userId),
            searchQuery
        );
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves the stock of a material in different warehouses.
    /// </summary>
    /// <param name="materialId">The ID of the material.</param>
    /// <returns>Returns the stock of the material in all warehouses.</returns>
    [HttpGet("{materialId}/stock/warehouses")]
    [AnyPermission("CanViewApprovedPackagingMaterials", "CanViewApprovedRawMaterials", "CanViewPackagingMaterials", "CanViewPackingMaterialStock", "CanViewRawMaterialStock", "CanViewRawMaterials")]
    [ProducesResponseType(
        StatusCodes.Status200OK,
        Type = typeof(List<MaterialStockByWarehouseDto>)
    )]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetStockByWarehouse(Guid materialId)
    {
        var result = await repository.GetStockByWarehouse(materialId);
        return result is not null ? TypedResults.Ok(result) : TypedResults.NotFound();
    }

    /// <summary>
    /// Retrieves the stock of a material in different departments.
    /// </summary>
    /// <param name="materialId">The ID of the material.</param>
    /// <returns>Returns the stock of the material in all departments.</returns>
    [HttpGet("{materialId}/stock/departments")]
    [AnyPermission("CanViewApprovedPackagingMaterials", "CanViewApprovedRawMaterials", "CanViewPackagingMaterials", "CanViewPackingMaterialStock", "CanViewRawMaterialStock", "CanViewRawMaterials")]
    [ProducesResponseType(
        StatusCodes.Status200OK,
        Type = typeof(List<MaterialStockByDepartmentDto>)
    )]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetStockByDepartment(Guid materialId)
    {
        var result = await repository.GetStockByDepartment(materialId);
        return result is not null ? TypedResults.Ok(result) : TypedResults.NotFound();
    }

    /// <summary>
    /// Creates a new material department.
    /// </summary>
    /// <param name="materialDepartments">The list of material departments to create.</param>
    /// <returns>Returns the result of the creation process.</returns>
    [HttpPost("department")]
    [MaterialPermission(MaterialTask.Link)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> CreateMaterialDepartment(
        [FromBody] List<CreateMaterialDepartment> materialDepartments
    )
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.CreateMaterialDepartment(
            materialDepartments,
            Guid.Parse(userId)
        );
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Deletes a new material department.
    /// </summary>
    /// <param name="materialId">The material you want to unlink from your department</param>
    /// <returns>Returns the result of the creation process.</returns>
    [HttpDelete("department")]
    [MaterialPermission(MaterialTask.Unlink)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> RemoveMaterialDepartment([FromQuery] Guid materialId)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.RemoveMaterialDepartment(Guid.Parse(userId), materialId);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Returns a list of materials that have not been linked.
    /// </summary>
    /// <param name="page">The current page number.</param>
    /// <param name="pageSize">The number of items per page.</param>
    /// <param name="searchQuery">Search material</param>
    /// <param name="kind">The material kind to filter</param>
    /// <returns>Returns the materials that have not been linked.</returns>
    [HttpGet("department/not-linked")]
    [AnyPermission("CanViewLinkedPackagingMaterials", "CanViewLinkedRawMaterials", "CanViewPackagingMaterials", "CanViewRawMaterials", "CanViewUnlinkedPackagingMaterials", "CanViewUnlinkedRawMaterials")]
    [ProducesResponseType(
        StatusCodes.Status200OK,
        Type = typeof(Paginateable<IEnumerable<MaterialWithWarehouseStockDto>>)
    )]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> GetNotLinkedMaterials(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 5,
        [FromQuery] string searchQuery = null,
        [FromQuery] MaterialKind? kind = null
    )
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.GetMaterialsThatHaveNotBeenLinked(
            page,
            pageSize,
            searchQuery,
            kind,
            Guid.Parse(userId)
        );
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a paginated list of material departments.
    /// </summary>
    /// <param name="page">The current page number.</param>
    /// <param name="pageSize">The number of items per page.</param>
    /// <param name="searchQuery">Search query for filtering results.</param>
    /// <param name="kind">The material kind to filter</param>
    /// <param name="materialCategoryId">The material category</param>
    /// <param name="sortLabel">The label to which to sort by. Options are 'materialcode' 'categoryname'
    /// and 'materialname' "</param>
    /// <param name="sortDirection">The direction to sort the results. 1 for Ascending, 2 for Descending</param>
    /// <returns>Returns a paginated list of material departments.</returns>
    [HttpGet("department")]
    [AnyPermission("CanCreateProductionProduct", "CanUploadOpeningBalances", "CanViewLinkedPackagingMaterials", "CanViewLinkedRawMaterials", "CanViewOpeningBalances", "CanViewPackageMaterialRequisitionsForCreation", "CanViewPackagingMaterialLocationList", "CanViewPackagingMaterials", "CanViewProductionProductArds", "CanViewProductionProductBom", "CanViewProductionProductInfo", "CanViewProductionProductPackingMaterials", "CanViewProductionProductPackingOrder", "CanViewProductionProductPackingStyles", "CanViewProductionProductProcedure", "CanViewProductionProductSpecifications", "CanViewProductionProductStps", "CanViewProductionProducts", "CanViewQaProductArds", "CanViewQaProductBom", "CanViewQaProductInfo", "CanViewQaProductPackingMaterials", "CanViewQaProductPackingOrder", "CanViewQaProductPackingStyles", "CanViewQaProductProcedure", "CanViewQaProductSpecifications", "CanViewQaProductStps", "CanViewQaProducts", "CanViewRawMaterialLocationList", "CanViewRawMaterialRequisitionsForCreation", "CanViewRawMaterials", "CanViewUnlinkedPackagingMaterials", "CanViewUnlinkedRawMaterials")]
    [ProducesResponseType(
        StatusCodes.Status200OK,
        Type = typeof(Paginateable<IEnumerable<MaterialDepartmentWithWarehouseStockDto>>)
    )]
    public async Task<IResult> GetMaterialDepartments(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] string searchQuery = null,
        [FromQuery] MaterialKind? kind = null,
        [FromQuery] Guid? materialCategoryId = null,
        [FromQuery] string sortLabel = "",
        [FromQuery] SortDirection? sortDirection = null,
        [FromQuery] Guid? productId = null,
        [FromQuery] string context = null
    )
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.GetMaterialDepartments(
            page,
            pageSize,
            searchQuery,
            kind,
            materialCategoryId,
            sortLabel,
            sortDirection,
            Guid.Parse(userId),
            productId,
            ProductPermissions.Parse(context)
        );
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Return the uom associated with the material
    /// </summary>
    /// <param name="materialId">The material Id for which you need the uom</param>
    /// <returns>Returns the materials that have not been linked.</returns>
    [HttpGet("{materialId}/uom")]
    [AnyPermission("CanCreateProductionProduct", "CanViewProductionProductArds", "CanViewProductionProductBom", "CanViewProductionProductInfo", "CanViewProductionProductPackingMaterials", "CanViewProductionProductPackingOrder", "CanViewProductionProductPackingStyles", "CanViewProductionProductProcedure", "CanViewProductionProductSpecifications", "CanViewProductionProductStps", "CanViewProductionProducts", "CanViewQaProductArds", "CanViewQaProductBom", "CanViewQaProductInfo", "CanViewQaProductPackingMaterials", "CanViewQaProductPackingOrder", "CanViewQaProductPackingStyles", "CanViewQaProductProcedure", "CanViewQaProductSpecifications", "CanViewQaProductStps", "CanViewQaProducts")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<UnitOfMeasureDto>))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> GetUoMForMaterial(Guid materialId, [FromQuery] Guid? productId = null, [FromQuery] string context = null)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.GetUnitOfMeasureForMaterialDepartment(
            materialId,
            Guid.Parse(userId),
            productId,
            ProductPermissions.Parse(context)
        );
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a paginated list of holding materials
    /// </summary>
    /// <param name="withProcessed">Filter to include transferred holding materials</param>
    /// <param name="page">The current page number.</param>
    /// <param name="pageSize">The number of items per page.</param>
    /// <param name="searchQuery">Search query for filtering results.</param>
    /// <param name="kind">The material kind you want</param>
    /// <returns>Returns a paginated list of material departments.</returns>
    [HttpGet("holding")]
    [AnyPermission("CanIssuePackagingMaterialStockTransfers", "CanIssueRawMaterialStockTransfers", "CanViewPackagingMaterialTransferList", "CanViewRawMaterialTransferList")]
    [ProducesResponseType(
        StatusCodes.Status200OK,
        Type = typeof(Paginateable<IEnumerable<HoldingMaterialTransferDto>>)
    )]
    public async Task<IResult> GetMaterialDepartments(
        [FromQuery] bool withProcessed = false,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] string searchQuery = null,
        [FromQuery] MaterialKind? kind = null
    )
    {
        var departmentId = (string)HttpContext.Items["Department"];
        if (string.IsNullOrEmpty(departmentId))
            return TypedResults.Unauthorized();

        var result = await repository.GetHoldingMaterialTransfers(
            page,
            pageSize,
            searchQuery,
            withProcessed,
            Guid.Parse(departmentId),
            kind
        );
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Moves a shelf material batch from one shelf to another when being held.
    /// </summary>
    /// <param name="request">The MoveShelfMaterialBatchRequest object.</param>
    /// <returns>Returns a success or failure result.</returns>
    [HttpPost("holding/move")]
    [MaterialKindPermission(PermissionKeys.CanAssignRawMaterialStockTransfers, PermissionKeys.CanAssignPackagingMaterialStockTransfers)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> MoveMaterialBatchToWarehouseFromHolding(
        [FromBody] SupplyMaterialBatchFromHoldingRequest request
    )
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.MoveMaterialBatchToWarehouseFromHolding(
            request,
            Guid.Parse(userId)
        );
        return result.IsSuccess ? TypedResults.Ok() : result.ToProblemDetails();
    }

    [HttpPost("batches/import")]
    [Authorize(PermissionKeys.CanImportMaterialBatches)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> ImportMaterialBatchesFromCsv(IFormFile file)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.ImportMaterialBatchesFromExcel(file, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a  list of material batches that have expired
    /// </summary>
    /// <returns>Returns a paginated list of material departments.</returns>
    [HttpGet("batches/expired")]
    [Authorize(PermissionKeys.CanViewExpiredMaterials)]
    [ProducesResponseType(
        StatusCodes.Status200OK,
        Type = typeof(Paginateable<IEnumerable<MaterialBatchDto>>)
    )]
    public async Task<IResult> GetExpiredMaterialBatches([FromQuery] MaterialFilter filter)
    {
        if (!Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor)) return TypedResults.Unauthorized();
        var result = await repository.GetExpiredMaterialBatches(filter, actor);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a  list of material batches that are about to expire
    /// </summary>
    /// <returns>Returns a paginated list of material departments.</returns>
    [HttpGet("batches/about-to-expire")]
    [Authorize(PermissionKeys.CanViewAboutToExpireMaterials)]
    [ProducesResponseType(
        StatusCodes.Status200OK,
        Type = typeof(Paginateable<IEnumerable<MaterialBatchDto>>)
    )]
    public async Task<IResult> GetAboutToExpireMaterialBatches([FromQuery] MaterialFilter filter)
    {
        if (!Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor)) return TypedResults.Unauthorized();
        var result = await repository.GetAboutToExpireMaterialBatches(filter, actor);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    [HttpGet("material-specs/not-linked")]
    [AnyPermission("CanViewPackagingMaterialSpecifications", "CanViewRawMaterialSpecifications")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<MaterialDto>))]
    public async Task<IResult> GetMaterialsNotLinkedToSpec(
        [FromQuery] MaterialKind materialKind = 0
    )
    {
        var result = await repository.GetMaterialsNotLinkedToSpec(materialKind);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    [HttpGet("rejects")]
    [AnyPermission("CanViewRejectedPackagingMaterials", "CanViewRejectedRawMaterials")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<MaterialDto>))]
    public async Task<IResult> GetMaterialRejects(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] string searchQuery = null,
        [FromQuery] MaterialKind? materialKind = null
    )
    {
        var result = await repository.GetMaterialRejected(
            page,
            pageSize,
            searchQuery,
            materialKind
        );
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves the total stock of a material in a specific warehouse.
    /// </summary>
    /// <param name="materialId">The ID of the material.</param>
    /// <param name="departmentId">Optional department Id</param>
    /// <param name="onlyAboutToExpire">Flag to include if only about to expire </param>
    /// <returns>Returns the total stock quantity of the material in the specified warehouse.</returns>
    [HttpGet("{materialId}/shelf")]
    [AnyPermission("CanCreateMaterialStockAdjustment", "CanIssuePackagingMaterialRequisitions", "CanIssueRawMaterialRequisitions", "CanViewMaterialStockAdjustment", "CanViewPackagingMaterialLocationList", "CanViewPackagingMaterialRequisitions", "CanViewRawMaterialLocationList", "CanViewRawMaterialRequisitions")]
    [ProducesResponseType(
        StatusCodes.Status200OK,
        Type = typeof(IEnumerable<ShelfMaterialBatchDto>)
    )]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetShelfMaterialsAcrossWarehouses(
        [FromRoute] Guid materialId,
        [FromQuery] Guid? departmentId = null,
        [FromQuery] bool? onlyAboutToExpire = null
    )
    {
        var result = await repository.GetShelfMaterialsAcrossWarehouses(
            materialId,
            departmentId,
            onlyAboutToExpire
        );
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves the shelf material in stock
    /// </summary>
    /// <returns>Returns the total stock quantity of the material in the specified warehouse.</returns>
    [HttpGet("shelf")]
    [AnyPermission("CanRecordStockDiscrepancy", "CanViewStockDiscrepancy")]
    [ProducesResponseType(
        StatusCodes.Status200OK,
        Type = typeof(IEnumerable<ShelfMaterialBatchDto>)
    )]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetShelfMaterialsAcrossWarehouses([FromQuery] string searchQuery)
    {
        var departmentId = (string)HttpContext.Items["Department"];
        if (string.IsNullOrEmpty(departmentId))
            return TypedResults.Unauthorized();

        var result = await repository.GetShelfMaterialsAcrossWarehouses(
            searchQuery,
            Guid.Parse(departmentId)
        );
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Moves a material batch into the warehouse from a distributed material.
    /// </summary>
    /// <param name="request">The request containing batch supply details.</param>
    /// <returns>Returns success or failure.</returns>
    [HttpPost("distribute-material/move-batch")]
    [MaterialKindPermission(PermissionKeys.CanAssignRawMaterialsStockToShelves, PermissionKeys.CanAssignPackagingMaterialsStockToShelves)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> MoveMaterialBatchToWarehouseFromDistribute(
        [FromBody] SupplyMaterialBatchFromHMaterialDistribute request
    )
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.MoveMaterialBatchToWarehouseFromDistribute(
            request,
            Guid.Parse(userId)
        );
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a list of reserved material quantities. If departmentId is passed you should expect only one item
    /// in the response
    /// </summary>
    /// <returns>Returns a paginated list of material departments.</returns>
    [HttpGet("{materialId}/reserved")]
    [AnyPermission("CanViewApprovedPackagingMaterials", "CanViewApprovedRawMaterials", "CanViewExpiredMaterials")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<ReservedMaterialReportDto>))]
    public async Task<IResult> GetMaterialReservedQuantity(
        [FromRoute] Guid materialId,
        [FromQuery] Guid? departmentId = null
    )
    {
        var result = await repository.GetReservedQuantitiesForMaterial(materialId, departmentId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Legacy direct stock import is disabled. Use stock-migrations to save a draft,
    /// correct its rows and approve opening balances with the separate permissions.
    /// </summary>
    /// <param name="file">The uploaded Excel file containing materials.</param>
    /// <returns>Returns a success or failure result.</returns>
    [HttpPost("upload/stock")]
    [Authorize(PermissionKeys.CanViewOpeningBalances)]
    [Authorize(PermissionKeys.CanUploadOpeningBalances)]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public IResult UploadMaterialStock(IFormFile file)
    {
        return Result.Failure(Error.Validation("Stock.DraftRequired",
            "Upload material stock as a draft in Upload Center, correct and verify the rows, then approve it as opening balances. Direct stock uploads are disabled.")).ToProblemDetails();
    }

    /// <summary>
    /// Downloads material stock to an Excel file.
    /// </summary>
    /// <returns>Returns the Excel file containing material stock.</returns>
    [HttpGet("download/stock")]
    [AnyPermission("CanUploadOpeningBalances", "CanViewOpeningBalances", "CanViewWarehouseReport")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(byte[]))]
    public async Task<IResult> DownloadMaterialStock(
        [FromQuery] Guid? departmentId,
        [FromQuery] MaterialKind? kind
    )
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.ExportMaterialStockToExcel(
            Guid.Parse(userId),
            departmentId,
            kind
        );
        if (!result.IsSuccess)
            return result.ToProblemDetails();

        return TypedResults.File(
            result.Value,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            "MaterialStock.xlsx"
        );
    }

    /// <summary>
    /// Gets the number of distinct material batches in a warehouse
    /// </summary>
    /// <param name="warehouseId">The warehouse Id.</param>
    /// <param name="materialId"></param>
    /// <param name="materialKind"></param>
    /// <param name="departmentId"></param>
    /// <returns>Returns a success or failure result.</returns>
    [HttpGet("batches/distinct/{warehouseId:guid}")]
    [AnyPermission("CanViewApprovedPackagingMaterials", "CanViewApprovedRawMaterials", "CanViewPackagingMaterials", "CanViewPackingMaterialStock", "CanViewRawMaterialStock", "CanViewRawMaterials")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(MaterialBatchCountDto))]
    public async Task<IResult> GetMaterialBatchCount(
        [FromRoute] Guid warehouseId,
        [FromQuery] Guid materialId,
        [FromQuery] MaterialKind materialKind,
        [FromQuery] Guid departmentId
    )
    {
        var result = await repository.GetMaterialBatchCount(
            warehouseId,
            materialId,
            materialKind,
            departmentId
        );
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a paginated list of approved materials for a specific warehouse.
    /// </summary>
    /// <param name="kind">The kind of material needed.</param>
    /// <param name="page">The current page number.</param>
    /// <param name="pageSize">The number of items per page.</param>
    /// <param name="searchQuery">Search query for filtering results.</param>
    /// <param name="departmentId">The department id for filtering results.</param>
    /// <returns>Returns a paginated list of materials with their batches and production departments.</returns>
    [HttpGet("batches/departments")]
    [AnyPermission("CanViewApprovedPackagingMaterials", "CanViewApprovedRawMaterials", "CanViewPackagingMaterials", "CanViewPackingMaterialStock", "CanViewRawMaterialStock", "CanViewRawMaterials")]
    [ProducesResponseType(
        StatusCodes.Status200OK,
        Type = typeof(Paginateable<IEnumerable<MaterialBatchDepartmentDto>>)
    )]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetApprovedRawMaterialsByDepartment(
        [FromQuery] Guid? departmentId,
        [FromQuery] MaterialKind? kind,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] string searchQuery = null
    )
    {
        var result = await repository.GetMaterialsWithBatchesAndDepartments(
            page,
            pageSize,
            searchQuery,
            kind,
            departmentId
        );
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Gets a report of inconsistencies between batch aggregates and ledger records.
    /// </summary>
    [HttpGet("diagnostics/inconsistencies")]
    [AnyPermission("CanFixStockInconsistencies")]
    [ProducesResponseType(
        StatusCodes.Status200OK,
        Type = typeof(IEnumerable<BatchInconsistencyReport>)
    )]
    public async Task<IResult> GetInconsistencyReport()
    {
        var result = await repository.GetInconsistencyReport();
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Resolves inconsistencies by syncing batch aggregates with ledger records.
    /// </summary>
    [HttpPost("maintenance/fix-inconsistencies")]
    [Authorize(PermissionKeys.CanFixStockInconsistencies)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IResult> ResolveInconsistencies()
    {
        var result = await repository.ResolveInconsistencies();
        return result.IsSuccess ? TypedResults.Ok() : result.ToProblemDetails();
    }
}
