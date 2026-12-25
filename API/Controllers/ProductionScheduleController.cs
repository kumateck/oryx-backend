using API.Authorization;
using APP.Extensions;
using APP.IRepository;
using APP.Utils;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.ProductionSchedules;
using DOMAIN.Entities.StepSigning;
using DOMAIN.Entities.ProductionSchedules.Packing;
using DOMAIN.Entities.ProductionSchedules.StockTransfers;
using DOMAIN.Entities.ProductionSchedules.StockTransfers.Request;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.Products.Production;
using DOMAIN.Entities.Requisitions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SHARED.Requests;

namespace API.Controllers;

[Route("api/v{version:apiVersion}/production-schedule")]
[ApiController]
public class ProductionScheduleController(IProductionScheduleRepository repository) : ControllerBase
{
    /// <summary>Read action evidence for a selected step, including completed production.</summary>
    [HttpGet("activity/{activityId:guid}/step/{stepId:guid}/records", Name = "GetProductionStepRecords")]
    [Authorize(PermissionKeys.CanViewPlannedProducts)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(ProductionStepRecordsDto))]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetProductionStepRecords(Guid activityId, Guid stepId, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(HttpContext.Items["Sub"] as string, out var actorId)) return TypedResults.Unauthorized();
        var result = await repository.GetProductionStepRecords(activityId, stepId, actorId, cancellationToken);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Records the check of the raw materials received at a stage, signed by the person who received them.</summary>
    [HttpPost("activity-step/{stepId:guid}/raw-material-reconciliation", Name = "RecordRawMaterialReconciliation")]
    [Authorize(PermissionKeys.CanRecordRawMaterialReconciliation)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<Guid>))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RecordRawMaterialReconciliation(Guid stepId, [FromBody] RecordRawMaterialReconciliationRequest request)
    {
        if (!Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor)) return TypedResults.Unauthorized();
        var result = await repository.RecordRawMaterialReconciliation(stepId, request, actor);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>The supervisor's signature. Never the person who received the materials.</summary>
    [HttpPut("activity-step/{stepId:guid}/raw-material-reconciliation/confirm", Name = "ConfirmRawMaterialReconciliation")]
    [Authorize(PermissionKeys.CanConfirmRawMaterialReconciliation)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ConfirmRawMaterialReconciliation(Guid stepId, [FromBody] ConfirmRawMaterialReconciliationRequest request)
    {
        if (!Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor)) return TypedResults.Unauthorized();
        var result = await repository.ConfirmRawMaterialReconciliation(stepId, request, actor);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Returns the reconciliation with a reason, so it is corrected and recorded again.</summary>
    [HttpPut("raw-material-reconciliation/{id:guid}/send-back", Name = "SendBackRawMaterialReconciliation")]
    [Authorize(PermissionKeys.CanSendBackRawMaterialReconciliation)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> SendBackRawMaterialReconciliation(Guid id, [FromBody] SendBackRawMaterialReconciliationRequest request)
    {
        if (!Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor)) return TypedResults.Unauthorized();
        var result = await repository.SendBackRawMaterialReconciliation(id, request.Reason, actor);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    #region Production Schedule

    /// <summary>
    /// Creates a new Production Schedule.
    /// </summary>
    /// <param name="request">The CreateProductionScheduleRequest object.</param>
    /// <returns>Returns the ID of the created Production Schedule.</returns>
    [HttpPost]
    [Authorize(PermissionKeys.CanCreateProductSchedule)]
    [ProducesResponseType(StatusCodes.Status201Created, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> CreateProductionSchedule([FromBody] CreateProductionScheduleRequest request)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null) return TypedResults.Unauthorized();

        var result = await repository.CreateProductionSchedule(request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Works out how many full batches give at least the packs wanted of each product, for planning a new
    /// schedule from production orders or a wanted quantity. Saves nothing.
    /// </summary>
    [HttpPost("batch-plan")]
    [Authorize(PermissionKeys.CanCreateProductSchedule)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<ScheduleBatchPlanLineDto>))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> PlanScheduleBatches([FromBody] ScheduleBatchPlanRequest request)
    {
        var result = await repository.PlanScheduleBatches(request);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a specific Production Schedule by its ID.
    /// </summary>
    /// <param name="scheduleId">The ID of the Production Schedule.</param>
    /// <returns>Returns the Production Schedule.</returns>
    [HttpGet("{scheduleId}")]
    [AnyPermission("CanAddProductsToProductSchedule", "CanCreateProductSchedule", "CanEditProductSchedule", "CanRemoveProductsFromProductSchedule", "CanViewPlannedProducts", "CanViewProductSchedules")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(ProductionScheduleDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetProductionSchedule(Guid scheduleId)
    {
        if (!Guid.TryParse(HttpContext.Items["Sub"] as string, out var userId)) return TypedResults.Unauthorized();
        var result = await repository.GetProductionSchedule(scheduleId, userId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a paginated list of Production Schedules.
    /// </summary>
    /// <param name="page">The current page number.</param>
    /// <param name="pageSize">The number of items per page.</param>
    /// <param name="searchQuery">Search query for filtering results.</param>
    /// <returns>Returns a paginated list of Production Schedules.</returns>
    [HttpGet]
    [AnyPermission("CanAddProductsToProductSchedule", "CanCreateProductSchedule", "CanEditProductSchedule", "CanRemoveProductsFromProductSchedule", "CanViewPlannedProducts", "CanViewProductSchedules")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, 
        Type = typeof(Paginateable<IEnumerable<ProductionScheduleDto>>))]
    public async Task<IResult> GetProductionSchedules([FromQuery] int page = 1, 
        [FromQuery] int pageSize = 10, 
        [FromQuery] string searchQuery = null)
    {
        if (!Guid.TryParse(HttpContext.Items["Sub"] as string, out var userId)) return TypedResults.Unauthorized();
        var result = await repository.GetProductionSchedules(userId, page, pageSize, searchQuery);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves the details of a specific product in a Production Schedule.
    /// </summary>
    /// <returns>Returns the details of the product in the Production Schedule.</returns>
    [HttpGet("production-schedule-product/{productionScheduleProductId}")]
    [AnyPermission("CanViewProductSchedules", "CanViewPlannedProducts")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(ProductionScheduleProductDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetProductDetailsInProductionSchedule([FromRoute] Guid productionScheduleProductId)
    {
        var result = await repository.GetProductDetailsInProductionSchedule(productionScheduleProductId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Updates a specific Production Schedule.
    /// </summary>
    /// <param name="request">The UpdateProductionScheduleRequest object containing updated data.</param>
    /// <param name="scheduleId">The ID of the Production Schedule to be updated.</param>
    /// <returns>Returns a success or failure result.</returns>
    [HttpPut("{scheduleId}")]
    [Authorize(PermissionKeys.CanEditProductSchedule)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> UpdateProductionSchedule([FromBody] UpdateProductionScheduleRequest request, [FromRoute] Guid scheduleId)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null) return TypedResults.Unauthorized();

        var result = await repository.UpdateProductionSchedule(request, scheduleId, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Adds more products to a specific Production Schedule.
    /// </summary>
    /// <param name="request">The AddProductsToScheduleRequest object.</param>
    /// <param name="scheduleId">The ID of the Production Schedule.</param>
    /// <returns>Returns a success or failure result.</returns>
    [HttpPut("{scheduleId}/add-products")]
    [Authorize(PermissionKeys.CanAddProductsToProductSchedule)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> AddProductToSchedule([FromBody] AddProductsToScheduleRequest request, Guid scheduleId)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null) return TypedResults.Unauthorized();

        var result = await repository.AddProductToSchedule(scheduleId, request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Removes a product from a Production Schedule if it has not started.
    /// </summary>
    /// <param name="productionScheduleProductId">The ID of the Production Schedule Product to be removed.</param>
    /// <returns>Returns a success or failure result.</returns>
    [HttpDelete("product/{productionScheduleProductId}")]
    [Authorize(PermissionKeys.CanRemoveProductsFromProductSchedule)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> RemoveProductFromSchedule(Guid productionScheduleProductId)
    {
        var result = await repository.RemoveProductFromSchedule(productionScheduleProductId);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Deletes a specific Production Schedule.
    /// </summary>
    /// <param name="scheduleId">The ID of the Production Schedule to be deleted.</param>
    /// <returns>Returns a success or failure result.</returns>
    [HttpDelete("{scheduleId}")]
    [Authorize(PermissionKeys.CanDeleteProductSchedule)]
    //[Authorize]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> DeleteProductionSchedule(Guid scheduleId)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null) return TypedResults.Unauthorized();

        var result = await repository.DeleteProductionSchedule(scheduleId, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Gets a list of all Production Status.
    /// </summary>
    /// <remarks>
    /// This endpoint returns a list of all available production status along with their integer values.
    /// </remarks>
    /// <returns>A list of Naming Types with their corresponding value and name.</returns>
    /// <response code="200">Returns the list of production status</response>
    [HttpGet("production-status")]
    [SignedInUser("The list of production statuses, a fixed reference list.")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<TypeResponse>))]
    public IResult GetQuestionValidationTypes()
    {
        var types = Enum.GetValues(typeof(ProductionStatus))
            .Cast<ProductionStatus>()
            .Select(qt => new TypeResponse
            {
                Value = (int)qt,
                Name = qt.ToString()
            })
            .ToList();

        return TypedResults.Ok(types);
    }

    /// <summary>
    /// Retrieves the details of a specific Production Schedule, including procurement information.
    /// </summary>
    /// <param name="scheduleId">The ID of the Production Schedule.</param>
    /// <returns>Returns the details of the Production Schedule, including procurement information.</returns>
    [HttpGet("{scheduleId}/details")]
    [AnyPermission("CanViewProductSchedules", "CanViewPlannedProducts")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<ProductionScheduleProcurementDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetProductionScheduleDetails(Guid scheduleId)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null) return TypedResults.Unauthorized();

        var result = await repository.GetProductionScheduleDetail(scheduleId, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    [HttpGet("material-stock/{productionScheduleProductId}")]
    [AnyPermission("CanAddProductsToProductSchedule", "CanCreateProductSchedule", "CanEditProductSchedule", "CanIssueBmr", "CanRecordFinalPacking", "CanRemoveProductsFromProductSchedule", "CanRequestExtraPacking", "CanReturnProductionMaterials", "CanViewIssuedBmrBprs", "CanViewPlannedProducts", "CanViewProductSchedules")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<ProductionScheduleProcurementDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetRequiredMaterialStock([FromRoute] Guid productionScheduleProductId, 
        [FromQuery] MaterialRequisitionStatus? status = null)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null) return TypedResults.Unauthorized();

        var result = await repository.CheckMaterialStockLevelsForProductionSchedule(productionScheduleProductId, status);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    [HttpGet("package-material-stock/{productionScheduleProductId}")]
    [AnyPermission("CanAddProductsToProductSchedule", "CanCreateProductSchedule", "CanEditProductSchedule", "CanIssueBmr", "CanRecordFinalPacking", "CanRemoveProductsFromProductSchedule", "CanRequestExtraPacking", "CanReturnProductionMaterials", "CanViewIssuedBmrBprs", "CanViewPlannedProducts", "CanViewProductSchedules")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<ProductionScheduleProcurementPackageDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetRequiredPackageMaterialStock(Guid productionScheduleProductId, [FromQuery] MaterialRequisitionStatus? status = null)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null) return TypedResults.Unauthorized();

        var result = await repository.CheckPackageMaterialStockLevelsForProductionSchedule(productionScheduleProductId, 
            status);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves materials with insufficient stock for a given production schedule and product.
    /// </summary>
    /// <param name="productionScheduleProductId">The production schedule product id</param>
    /// <returns>Returns a list of materials with insufficient stock.</returns>
    [HttpGet("{productionScheduleProductId}/materials-with-insufficient-stock")]
    [AnyPermission("CanViewProductSchedules", "CanViewPlannedProducts")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<ProductionScheduleProcurementDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetMaterialsWithInsufficientStock(Guid productionScheduleProductId)
    {
        var result = await repository.GetMaterialsWithInsufficientStock(productionScheduleProductId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves packaging materials with insufficient stock for a given production schedule and product.
    /// </summary>
    /// <param name="productionScheduleProductId">The production schdeule product Id</param>
    /// <returns>Returns a list of packaging materials with insufficient stock.</returns>
    [HttpGet("{productionScheduleProductId}/package-materials-with-insufficient-stock")]
    [AnyPermission("CanViewProductSchedules", "CanViewPlannedProducts")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<ProductionScheduleProcurementPackageDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetPackageMaterialsWithInsufficientStock([FromRoute] Guid productionScheduleProductId)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null) return TypedResults.Unauthorized();

        var result = await repository.GetPackageMaterialsWithInsufficientStock(productionScheduleProductId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }


    #endregion

    #region Production Activities

    /// <summary>
    /// Starts a Production Activity for a given Production Schedule and Product.
    /// </summary>
    /// <param name="productionScheduleProductId">the production schedule product id</param>
    /// <returns>Returns the ID of the started Production Activity.</returns>
    [HttpPost("activity/start/{productionScheduleProductId}")]
    [Authorize(PermissionKeys.CanStartProduction)]
    [ProducesResponseType(StatusCodes.Status201Created, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> StartProductionActivity([FromRoute] Guid productionScheduleProductId,
        [FromBody(EmptyBodyBehavior = Microsoft.AspNetCore.Mvc.ModelBinding.EmptyBodyBehavior.Allow)] StartProductionRequest request = null)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null) return TypedResults.Unauthorized();

        var choices = request?.MaterialChoices ?? [];
        if (choices.GroupBy(choice => choice.MaterialId).Any(group => group.Count() > 1))
            return SHARED.Result.Failure(SHARED.Error.Validation("Production.Substitute", "Choose one material per BOM line.")).ToProblemDetails();
        var result = await repository.StartProductionActivity(productionScheduleProductId, Guid.Parse(userId),
            choices.ToDictionary(choice => choice.MaterialId, choice => choice.UseMaterialId));
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Repairs one running batch from its product's current procedure. The active step and the steps
    /// still to do take the procedure's operation, work centres, resources, critical flag and responsible
    /// people with their instruction and analytical raw data. Completed steps are never changed.
    /// </summary>
    /// <param name="productionActivityId">The production activity (the batch's run) to repair.</param>
    [HttpPost("activity/{productionActivityId:guid}/repair-procedure")]
    [Authorize(Policy = PermissionKeys.CanRepairProcedure)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(ProductionProcedureRepairResult))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> RepairProductionProcedure(Guid productionActivityId)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null) return TypedResults.Unauthorized();

        var result = await repository.RepairProductionProcedure(productionActivityId, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Preview this batch's bom repair from the product's saved configuration. No writes.</summary>
    [HttpGet("activity/{activityId:guid}/repair-bom/preview", Name = "PreviewProductionBomRepair")]
    [Authorize(Policy = PermissionKeys.CanRepairBom)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(ProductionMaterialRepairPreview))]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> PreviewBomRepair(Guid activityId)
    {
        if (!Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor)) return TypedResults.Unauthorized();
        var result = await repository.PreviewMaterialRepair(activityId, actor, MaterialKind.Raw);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Apply an unchanged preview to this batch's unissued bom material only.</summary>
    [HttpPost("activity/{activityId:guid}/repair-bom", Name = "ApplyProductionBomRepair")]
    [Authorize(Policy = PermissionKeys.CanRepairBom)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(ProductionMaterialRepairResult))]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApplyBomRepair(Guid activityId, [FromBody] ApplyProductionMaterialRepair request)
    {
        if (!Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor)) return TypedResults.Unauthorized();
        var result = await repository.ApplyMaterialRepair(activityId, actor, MaterialKind.Raw, request);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Preview this batch's packaging repair from the product's saved configuration. No writes.</summary>
    [HttpGet("activity/{activityId:guid}/repair-packaging/preview", Name = "PreviewProductionPackagingRepair")]
    [Authorize(Policy = PermissionKeys.CanRepairPackaging)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(ProductionMaterialRepairPreview))]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> PreviewPackagingRepair(Guid activityId)
    {
        if (!Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor)) return TypedResults.Unauthorized();
        var result = await repository.PreviewMaterialRepair(activityId, actor, MaterialKind.Package);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Apply an unchanged preview to this batch's unissued packaging material only.</summary>
    [HttpPost("activity/{activityId:guid}/repair-packaging", Name = "ApplyProductionPackagingRepair")]
    [Authorize(Policy = PermissionKeys.CanRepairPackaging)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(ProductionMaterialRepairResult))]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApplyPackagingRepair(Guid activityId, [FromBody] ApplyProductionMaterialRepair request)
    {
        if (!Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor)) return TypedResults.Unauthorized();
        var result = await repository.ApplyMaterialRepair(activityId, actor, MaterialKind.Package, request);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a paginated list of Production Activities with optional filters.
    /// </summary>
    /// <param name="filter">Filter parameters for retrieving production activities.</param>
    /// <returns>Returns a paginated list of Production Activities.</returns>
    [HttpGet("activity")]
    [AnyPermission("CanViewPlannedProducts")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, 
        Type = typeof(Paginateable<IEnumerable<ProductionActivityDto>>))]
    public async Task<IResult> GetProductionActivities([FromQuery] ProductionFilter filter)
    {
        var result = await repository.GetProductionActivities(filter);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a specific Production Activity by its ID.
    /// </summary>
    /// <param name="productionActivityId">The ID of the Production Activity.</param>
    /// <returns>Returns the details of the Production Activity.</returns>
    [HttpGet("activity/{productionActivityId}")]
    [AnyPermission("CanRecordFinalPacking", "CanRequestExtraPacking", "CanReturnProductionMaterials", "CanViewPlannedProducts")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(ProductionActivityDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetProductionActivityById(Guid productionActivityId)
    {
        var result = await repository.GetProductionActivityById(productionActivityId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a specific Production Activity by production schedule id and product id.
    /// </summary>
    /// <param name="productionScheduleProductId">The production schedule prdocut</param>
    /// <returns>Returns the details of the Production Activity.</returns>
    [HttpGet("activity/product/{productionScheduleProductId}")]
    [AnyPermission("CanAddProductsToProductSchedule", "CanCreateProductSchedule", "CanEditProductSchedule", "CanRemoveProductsFromProductSchedule", "CanViewPlannedProducts", "CanViewProductSchedules", "CanViewRoutineSetup", "CanViewRoutineTests", "CanViewWaterQuality")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(ProductionActivityDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetProductionActivityByProductionScheduleAndProductId([FromRoute] Guid productionScheduleProductId)
    {
        var result = await repository.GetProductionActivityByProductionScheduleProduct(productionScheduleProductId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Groups Production Activities by their status.
    /// </summary>
    /// <returns>Returns a dictionary grouping Production Activities by their status.</returns>
    [HttpGet("activity/status-grouped")]
    [AnyPermission("CanViewPlannedProducts")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Dictionary<string, List<ProductionActivityDto>>))]
    public async Task<IResult> GetProductionActivityGroupedByStatus()
    {
        var result = await repository.GetProductionActivityGroupedByStatus();
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Groups Production Activities by their current step.
    /// </summary>
    /// <returns>Returns a dictionary grouping Production Activities by their status.</returns>
    [HttpGet("activity/operation-grouped")]
    [AnyPermission("CanRecordFinalPacking", "CanRequestExtraPacking", "CanReturnProductionMaterials", "CanViewPlannedProducts")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<ProductionActivityGroupResultDto>))]
    public async Task<IResult> GetProductionActivityGroupedByOperation([FromQuery] Guid? departmentId)
    {
        var result = await repository.GetProductionActivityGroupedByOperation(departmentId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    #endregion

    #region Production Activity Steps

    /// <summary>
    /// Updates the status of a specific Production Activity Step.
    /// </summary>
    /// <param name="productionStepId">The ID of the Production Step.</param>
    /// <param name="status">The new status to set.</param>
    /// <param name="request">The reason, when the step check asked for one. Otherwise leave the body empty.</param>
    /// <returns>Returns a success or failure result.</returns>
    [HttpPut("activity-step/{productionStepId}/status")]
    [Authorize(PermissionKeys.CanUpdateProductionStep)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> UpdateStatusOfProductionActivityStep(Guid productionStepId, [FromQuery] ProductionStatus status,
        [FromBody(EmptyBodyBehavior = Microsoft.AspNetCore.Mvc.ModelBinding.EmptyBodyBehavior.Allow)] SignStepRequest request = null)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null) return TypedResults.Unauthorized();

        var result = await repository.UpdateStatusOfProductionActivityStep(productionStepId, status, Guid.Parse(userId), request?.Reason);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a paginated list of Production Activity Steps with optional filters.
    /// </summary>
    /// <param name="filter">Filter parameters for retrieving production activity steps.</param>
    /// <returns>Returns a paginated list of Production Activity Steps.</returns>
    [HttpGet("activity-step")]
    [AnyPermission("CanViewPlannedProducts")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<ProductionActivityStepDto>>))]
    public async Task<IResult> GetProductionActivitySteps([FromQuery] ProductionFilter filter)
    {
        var result = await repository.GetProductionActivitySteps(filter);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a specific Production Activity Step by its ID.
    /// </summary>
    /// <param name="productionActivityStepId">The ID of the Production Activity Step.</param>
    /// <returns>Returns the details of the Production Activity Step.</returns>
    [HttpGet("activity-step/{productionActivityStepId}")]
    [AnyPermission("CanViewPlannedProducts")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(ProductionActivityStepDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetProductionActivityStepById(Guid productionActivityStepId)
    {
        var result = await repository.GetProductionActivityStepById(productionActivityStepId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Groups Production Activity Steps by their status.
    /// </summary>
    /// <returns>Returns a dictionary grouping Production Activity Steps by their status.</returns>
    [HttpGet("activity-step/status-grouped")]
    [AnyPermission("CanViewPlannedProducts")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Dictionary<string, List<ProductionActivityStepDto>>))]
    public async Task<IResult> GetProductionActivityStepsGroupedByStatus()
    {
        var result = await repository.GetProductionActivityStepsGroupedByStatus();
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Groups Production Activity Steps by their operation.
    /// </summary>
    /// <returns>Returns a dictionary grouping Production Activity Steps by their status.</returns>
    [HttpGet("activity-step/operation-grouped")]
    [AnyPermission("CanViewPlannedProducts")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Dictionary<string, List<ProductionActivityStepDto>>))]
    public async Task<IResult> GetProductionActivityStepsGroupedByOperation()
    {
        var result = await repository.GetProductionActivityStepsGroupedByOperation();
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    #endregion

    #region Manufacturing Record

    /// <summary>
    /// Creates a new batch manufacturing record.
    /// </summary>
    [HttpPost("manufacturing")]
    [Authorize(PermissionKeys.CanIssueBmr)]
    [ProducesResponseType(StatusCodes.Status201Created, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> CreateBatchManufacturingRecord([FromBody] CreateBatchManufacturingRecord request)
    {
        var result = await repository.CreateBatchManufacturingRecord(request);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    [HttpGet("manufacturing/product/{productionScheduleProductId}")]
    [AnyPermission("CanRecordFinalPacking", "CanRequestExtraPacking", "CanReturnProductionMaterials", "CanViewPlannedProducts")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(BatchManufacturingRecordDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetBatchManufacturingRecordByProductionAndScheduleId([FromRoute] Guid productionScheduleProductId)
    {
        var result = await repository.GetBatchManufacturingRecordByProductionAndScheduleId(productionScheduleProductId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    [HttpPost("finished-goods-transfer-note/quantity")]
    [Authorize(PermissionKeys.CanCreateFgtn)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> CreateFinishedGoodsTransferNoteQuantity(
        [FromBody] CreateFinishedGoodsTransferNoteQuantityRequest request)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null) return TypedResults.Unauthorized();

        var result = await repository.CreateFinishedGoodsTransferNoteQuantity(request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    [HttpGet("finished-goods-transfer-note/bmr-quantity/{batchManufacturingRecordId}")]
    [AnyPermission("CanViewFgtn", "CanCreateFgtn", "CanViewPlannedProducts")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status201Created, Type = typeof(decimal))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> GetRemainingQuantityOfBmrForFinishedGoodsNote(
        [FromRoute] Guid batchManufacturingRecordId)
    {
        return TypedResults.Ok(await repository
            .GetRemainderOfFinishedGoodsQuantityFromBmr(batchManufacturingRecordId));
    }

    [HttpPost("finished-goods-transfer-note")]
    [Authorize(PermissionKeys.CanCreateFgtn)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> CreateFinishedGoodsTransferNote([FromBody] CreateFinishedGoodsTransferNoteRequest request)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null) return TypedResults.Unauthorized();

        var result = await repository.CreateFinishedGoodsTransferNote(request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a paginated list of finished good transfer notes
    /// </summary>
    [HttpGet("finished-goods-transfer-note")]
    [AnyPermission("CanCreateMaterialStockAdjustment", "CanViewFgtn", "CanViewMaterialStockAdjustment")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<FinishedGoodsTransferNoteDto>>))]
    public async Task<IResult> GetFinishedGoodsTransferNotes(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery]string searchQuery = null,
        [FromQuery] Division? division = null,
        [FromQuery] bool? onlyApproved = null,
        [FromQuery] bool? partial = null,
        [FromQuery] bool? fulfilled = null,
        [FromQuery] Guid? productDepartmentId = null,
        [FromQuery] bool? returned = null
        )
    {
        var departmentId = (string)HttpContext.Items["Department"];
        if (string.IsNullOrEmpty(departmentId)) return TypedResults.Unauthorized();
        
        var roleIds = (List<Guid>)HttpContext.Items["Roles"];
        
        var result = await repository
            .GetFinishedGoodsTransferNote(roleIds[0], Guid.Parse(departmentId), 
                page, pageSize, searchQuery, division, onlyApproved, partial, fulfilled, productDepartmentId, returned);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves the details of a finished good transfer note
    /// </summary>
    [HttpGet("finished-goods-transfer-note/{id:guid}")]
    [AnyPermission("CanViewFgtn", "CanViewPayrollRuns", "CanViewPendingApprovals", "CanViewPerformanceReviews", "CanViewShipmentDiscrepancy", "CanViewStockDiscrepancy")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinishedGoodsTransferNoteDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinishedGoodsTransferNote([FromRoute] Guid id)
    {
        var result = await repository.GetFinishedGoodsTransferNote(id);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }
    
    /// <summary>
    /// Retrieves a list of finished goods transfer note by bmr id
    /// </summary>
    [HttpGet("finished-goods-transfer-note/bmr/{batchManufacturingRecordId:guid}")]
    [AnyPermission("CanRecordFinalPacking", "CanRequestExtraPacking", "CanReturnProductionMaterials", "CanViewPlannedProducts")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FinishedGoodsTransferNoteDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinishedGoodsTransferNoteByBmr([FromRoute] Guid batchManufacturingRecordId)
    {
        var result = await repository.GetFinishedGoodsTransferNotesByBmr(batchManufacturingRecordId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves the details of a finished good transfer note by product Id
    /// </summary>
    [HttpGet("finished-goods-transfer-note/{productId:guid}/product")]
    [AnyPermission("CanViewFgtn", "CanCreateFgtn", "CanViewPlannedProducts")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<FinishedGoodsTransferNoteDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinishedGoodsTransferNoteByProduct([FromRoute] Guid productId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] string searchQuery = null)
    {
        var departmentId = (string)HttpContext.Items["Department"];
        if (string.IsNullOrEmpty(departmentId)) return TypedResults.Unauthorized();

        var result = await repository.GetFinishedGoodsTransferNoteByProduct(Guid.Parse(departmentId), page, pageSize, searchQuery, productId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    [HttpPut("finished-goods-transfer-note/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFgtn)]
    public async Task<IResult> ApproveTransferNote([FromRoute] Guid id, 
        [FromBody] ApproveTransferNoteRequest quantityReceived)
    {
        var result = await repository.ApproveTransferNote(id, quantityReceived);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// "Adjust" a received transfer: the corrected physical count, damaged and unlabelled packs, and the reason.
    /// </summary>
    [HttpPut("finished-goods-transfer-note/{id:guid}/receipt")]
    [Authorize(PermissionKeys.CanAdjustFgtnReceipt)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> AdjustTransferNoteReceipt([FromRoute] Guid id, [FromBody] AdjustTransferNoteReceiptRequest request)
    {
        var result = await repository.AdjustTransferNoteReceipt(id, request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Sends a whole transfer back to the department because it was sent by mistake. Only before it is received.
    /// </summary>
    [HttpPut("finished-goods-transfer-note/{id:guid}/return")]
    [Authorize(PermissionKeys.CanReturnFgtn)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ReturnTransferNote([FromRoute] Guid id, [FromBody] DOMAIN.Entities.FinishedGoods.ReturnTransferNoteRequest request)
    {
        var result = await repository.ReturnTransferNote(id, request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Updates the details of a transfer note.
    /// </summary>
    [HttpPut("{id:guid}")]
    [Authorize(PermissionKeys.CanCreateFgtn)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> UpdateFinishedGoodsTransferNote([FromRoute] Guid id, 
        [FromBody] CreateFinishedGoodsTransferNoteRequest request)
    {
        var result = await repository.UpdateTransferNote(id, request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a paginated list of batch manufacturing records.
    /// </summary>
    [HttpGet("manufacturing")]
    [AnyPermission("CanIssueBmr", "CanViewIssuedBmrBprs", "CanViewRoutineSetup", "CanViewRoutineTests", "CanViewWaterQuality")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, 
        Type = typeof(Paginateable<IEnumerable<BatchManufacturingRecordDto>>))]
    public async Task<IResult> GetBatchManufacturingRecords([FromQuery] int page = 1, 
        [FromQuery] int pageSize = 10, 
        [FromQuery] string searchQuery = null)
    {
        var result = await repository.GetBatchManufacturingRecords(page, pageSize, searchQuery);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a specific batch manufacturing record by its ID.
    /// </summary>
    [HttpGet("manufacturing/{batchManufacturingRecordId:guid}")]
    [AnyPermission("CanIssueBmr", "CanViewIssuedBmrBprs", "CanViewPayrollRuns", "CanViewPendingApprovals", "CanViewPerformanceReviews", "CanViewShipmentDiscrepancy", "CanViewStockDiscrepancy")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(BatchManufacturingRecordDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetBatchManufacturingRecord(Guid batchManufacturingRecordId)
    {
        var result = await repository.GetBatchManufacturingRecord(batchManufacturingRecordId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Updates a specific batch manufacturing record by its ID.
    /// </summary>
    [HttpPut("manufacturing/{id}")]
    [Authorize(PermissionKeys.CanIssueBmr)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> UpdateBatchManufacturingRecord([FromBody] UpdateBatchManufacturingRecord request, Guid id)
    {
        var result = await repository.UpdateBatchManufacturingRecord(request, id);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Issues a specific batch manufacturing record by its ID.
    /// </summary>
    [HttpPut("manufacturing/issue/{id}")]
    [Authorize(PermissionKeys.CanIssueBmr)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> IssueBatchManufacturingRecord(Guid id)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null) return TypedResults.Unauthorized();

        var result = await repository.IssueBatchManufacturingRecord(id, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Creates a new batch packaging record.
    /// </summary>
    [HttpPost("packaging")]
    [Authorize(PermissionKeys.CanIssueBpr)]
    [ProducesResponseType(StatusCodes.Status201Created, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> CreateBatchPackagingRecord([FromBody] CreateBatchPackagingRecord request)
    {
        var result = await repository.CreateBatchPackagingRecord(request);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a paginated list of batch packaging records.
    /// </summary>
    [HttpGet("packaging")]
    [AnyPermission("CanViewIssuedBmrBprs", "CanIssueBpr")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<BatchPackagingRecordDto>>))]
    public async Task<IResult> GetBatchPackagingRecords([FromQuery] int page = 1, [FromQuery] int pageSize = 10, [FromQuery] string searchQuery = null)
    {
        var result = await repository.GetBatchPackagingRecords(page, pageSize, searchQuery);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a specific batch packaging record by its ID.
    /// </summary>
    [HttpGet("packaging/{id}")]
    [AnyPermission("CanViewIssuedBmrBprs", "CanIssueBpr")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(BatchPackagingRecordDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetBatchPackagingRecord(Guid id)
    {
        var result = await repository.GetBatchPackagingRecord(id);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Updates a specific batch packaging record by its ID.
    /// </summary>
    [HttpPut("packaging/{id}")]
    [Authorize(PermissionKeys.CanIssueBpr)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> UpdateBatchPackagingRecord([FromBody] UpdateBatchPackagingRecord request, Guid id)
    {
        var result = await repository.UpdateBatchPackagingRecord(request, id);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Issues a specific batch packing record by its ID.
    /// </summary>
    [HttpPut("packaging/issue/{id}")]
    [Authorize(PermissionKeys.CanIssueBpr)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> IssueBatchPackagingRecord(Guid id)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null) return TypedResults.Unauthorized();

        var result = await repository.IssueBatchPackagingRecord(id, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    #endregion

    #region Stock Transfer

    /// <summary>
    /// Creates a new Stock Transfer.
    /// </summary>
    [HttpPost("stock-transfer")]
    [MaterialKindPermission(PermissionKeys.CanCreateRawMaterialRequisitions, PermissionKeys.CanCreatePackageMaterialRequisitions)]
    [ProducesResponseType(StatusCodes.Status201Created, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> CreateStockTransfer([FromBody] CreateStockTransferRequest request)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null) return TypedResults.Unauthorized();

        var result = await repository.CreateStockTransfer(request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a list of Stock Transfers with optional filters.
    /// </summary>
    [HttpGet("stock-transfer")]
    [AnyPermission("CanViewIncomingStockTransferRequests", "CanViewOutgoingStockTransferRequests", "CanViewRawMaterialTransferList", "CanViewPackagingMaterialTransferList")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(IEnumerable<StockTransferDto>))]
    public async Task<IResult> GetStockTransfers([FromQuery] Guid? fromDepartmentId = null, [FromQuery] Guid? toDepartmentId = null, [FromQuery] Guid? materialId = null)
    {
        var result = await repository.GetStockTransfers(fromDepartmentId, toDepartmentId, materialId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a list of Stock Transfers with optional filters.
    /// </summary>
    [HttpGet("stock-transfer/user")]
    [AnyPermission("CanViewIncomingStockTransferRequests", "CanViewOutgoingStockTransferRequests")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<StockTransferDto>>))]
    public async Task<IResult> GetStockTransfersForUserDepartment([FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] string searchQuery = null,
        [FromQuery] StockTransferStatus? status = null,
        [FromQuery] Guid? toDepartmentId = null)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null) return TypedResults.Unauthorized();

        var result = await repository.GetStockTransfersForUserDepartment(Guid.Parse(userId), page, pageSize, searchQuery, status);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a list of Stock Transfers with optional filters.
    /// </summary>
    [HttpGet("stock-transfer/in-bound")]
    [AnyPermission("CanIssuePackagingMaterialStockTransfers", "CanIssueRawMaterialStockTransfers", "CanViewIncomingStockTransferRequests", "CanViewOutgoingStockTransferRequests", "CanViewPackagingMaterialTransferList", "CanViewRawMaterialTransferList")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<DepartmentStockTransferDto>>))]
    public async Task<IResult> GetInBoundStockTransfers([FromQuery] int page = 1, [FromQuery] int pageSize = 10,
        [FromQuery] string searchQuery = null,
        [FromQuery] StockTransferStatus? status = null,
        [FromQuery] Guid? toDepartmentId = null)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null) return TypedResults.Unauthorized();

        var result = await repository.GetIncomingStockTransferRequestForUserDepartment(Guid.Parse(userId), page, pageSize, searchQuery, status, toDepartmentId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a list of Stock Transfers with optional filters.
    /// </summary>
    [HttpGet("stock-transfer/out-bound")]
    [AnyPermission("CanIssuePackagingMaterialStockTransfers", "CanIssueRawMaterialStockTransfers", "CanViewIncomingStockTransferRequests", "CanViewOutgoingStockTransferRequests", "CanViewPackagingMaterialTransferList", "CanViewRawMaterialTransferList")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<DepartmentStockTransferDto>>))]
    public async Task<IResult> GetOutBoundStockTransfers([FromQuery] int page = 1, [FromQuery] int pageSize = 10,
        [FromQuery] string searchQuery = null,
        [FromQuery] StockTransferStatus? status = null,
        [FromQuery] Guid? fromDepartmentId = null)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null) return TypedResults.Unauthorized();

        var result = await repository.GetOutgoingStockTransferRequestForUserDepartment(Guid.Parse(userId), page, pageSize, searchQuery, status, fromDepartmentId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Get a Stock Transfer by ID.
    /// </summary>
    [HttpGet("stock-transfer/{stockTransferId}")]
    [AnyPermission("CanIssuePackagingMaterialStockTransfers", "CanIssueRawMaterialStockTransfers", "CanViewIncomingStockTransferRequests", "CanViewOutgoingStockTransferRequests", "CanViewPackagingMaterialTransferList", "CanViewRawMaterialTransferList")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(DepartmentStockTransferDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> GetStockTransfer(Guid stockTransferId)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null) return TypedResults.Unauthorized();

        var result = await repository.GetStockTransferSource(stockTransferId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Approves a Stock Transfer.
    /// </summary>
    [HttpPut("stock-transfer/approve/{stockTransferId}")]
    [Authorize(PermissionKeys.CanApproveIncomingStockTransferRequest)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> ApproveStockTransfer(Guid stockTransferId)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null) return TypedResults.Unauthorized();

        var result = await repository.ApproveStockTransfer(stockTransferId, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Rejects a Stock Transfer.
    /// </summary>
    [HttpPut("stock-transfer/reject/{stockTransferId}")]
    [Authorize(PermissionKeys.CanRejectIncomingStockTransferRequest)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> RejectStockTransfer(Guid stockTransferId, [FromBody] RejectStockTransferRequest request)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null) return TypedResults.Unauthorized();

        var result = await repository.RejectStockTransfer(stockTransferId, Guid.Parse(userId), request?.Reason);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Gets a list of material batches to fulfill a Stock Transfer.
    /// </summary>
    [HttpGet("stock-transfer/batch/{stockTransferId}")]
    [AnyPermission("CanIssuePackagingMaterialStockTransfers", "CanIssueRawMaterialStockTransfers", "CanViewPackagingMaterialTransferList", "CanViewRawMaterialTransferList")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<BatchToSupply>))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> BatchesForStockTransfer(Guid stockTransferId)
    {
        var result = await repository.BatchesToSupplyForStockTransfer(stockTransferId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Issues a Stock Transfer with batch selection.
    /// </summary>
    [HttpPut("stock-transfer/issue/{stockTransferId}")]
    [MaterialKindPermission(PermissionKeys.CanIssueRawMaterialStockTransfers, PermissionKeys.CanIssuePackagingMaterialStockTransfers)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> IssueStockTransfer(Guid stockTransferId, [FromBody] List<BatchTransferRequest> batches)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null) return TypedResults.Unauthorized();

        var result = await repository.IssueStockTransfer(stockTransferId, batches, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    #endregion

    #region Final Packing

    [HttpGet("packing-deviations/batch/{batchId:guid}", Name = "GetPackingDeviationStatus")]
    [Authorize(PermissionKeys.CanViewPackingDeviationStatus)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(PackingDeviationDto))]
    public async Task<IResult> GetPackingDeviationStatus(Guid batchId)
    {
        if (!Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor)) return TypedResults.Unauthorized();
        var result = await repository.GetPackingDeviationStatus(batchId, actor);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    [HttpGet("packing-deviations/{id:guid}", Name = "GetQaPackingDeviation")]
    [Authorize(PermissionKeys.CanViewQaPackingDeviations)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(PackingDeviationDto))]
    public async Task<IResult> GetQaPackingDeviation(Guid id)
    {
        if (!Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor)) return TypedResults.Unauthorized();
        var result = await repository.GetQaPackingDeviation(id, actor);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    [HttpPost("packing-deviations/{id:guid}/approve", Name = "ApprovePackingDeviation")]
    [Authorize(PermissionKeys.CanApproveQaPackingDeviation)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IResult> ApprovePackingDeviation(Guid id, [FromBody] PackingDeviationDecision request)
    {
        if (!Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor)) return TypedResults.Unauthorized();
        var result = await repository.DecidePackingDeviation(id, actor, true, request.Comments);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    [HttpPost("packing-deviations/{id:guid}/reject", Name = "RejectPackingDeviation")]
    [Authorize(PermissionKeys.CanRejectQaPackingDeviation)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IResult> RejectPackingDeviation(Guid id, [FromBody] PackingDeviationDecision request)
    {
        if (!Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor)) return TypedResults.Unauthorized();
        var result = await repository.DecidePackingDeviation(id, actor, false, request.Comments);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Creates a new Final Packing entry.
    /// </summary>
    /// <param name="request">The CreateFinalPacking object.</param>
    /// <returns>Returns the ID of the created Final Packing entry.</returns>
    [HttpPost("final-packing")]
    [Authorize(PermissionKeys.CanRecordFinalPacking)]
    [ProducesResponseType(StatusCodes.Status201Created, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> CreateFinalPacking([FromBody] CreateFinalPacking request)
    {
        if (!Guid.TryParse(HttpContext.Items["Sub"] as string, out var userId)) return TypedResults.Unauthorized();

        var result = await repository.CreateFinalPacking(request, userId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a specific Final Packing by its ID.
    /// </summary>
    /// <param name="finalPackingId">The ID of the Final Packing.</param>
    /// <returns>Returns the Final Packing details.</returns>
    [HttpGet("final-packing/{finalPackingId}")]
    [AnyPermission("CanViewPlannedProducts", "CanRecordFinalPacking")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinalPackingDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinalPacking(Guid finalPackingId)
    {
        var result = await repository.GetFinalPacking(finalPackingId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a Final Packing using Production Schedule ID and Product ID.
    /// </summary>
    /// <param name="productionScheduleProductId">The production schedule product id</param>
    /// <returns>Returns the Final Packing details.</returns>
    [HttpGet("final-packing/product/{productionScheduleProductId}")]
    [AnyPermission("CanRecordFinalPacking", "CanRequestExtraPacking", "CanReturnProductionMaterials", "CanViewPlannedProducts")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinalPackingDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinalPackingByScheduleAndProduct(Guid productionScheduleProductId)
    {
        var result = await repository.GetFinalPackingByScheduleProduct(productionScheduleProductId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a paginated list of Final Packing entries.
    /// </summary>
    /// <param name="page">The current page number.</param>
    /// <param name="pageSize">The number of items per page.</param>
    /// <param name="searchQuery">Search query for filtering results.</param>
    /// <returns>Returns a paginated list of Final Packing entries.</returns>
    [HttpGet("final-packing")]
    [AnyPermission("CanViewPlannedProducts", "CanRecordFinalPacking")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<FinalPackingDto>>))]
    public async Task<IResult> GetFinalPackings([FromQuery] int page = 1, [FromQuery] int pageSize = 10, [FromQuery] string searchQuery = null)
    {
        var result = await repository.GetFinalPackings(page, pageSize, searchQuery);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Updates an existing Final Packing entry.
    /// </summary>
    /// <param name="request">The CreateFinalPacking object containing updated data.</param>
    /// <param name="finalPackingId">The ID of the Final Packing to be updated.</param>
    /// <returns>Returns a success or failure result.</returns>
    [HttpPut("final-packing/{finalPackingId}")]
    [Authorize(PermissionKeys.CanRecordFinalPacking)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> UpdateFinalPacking([FromBody] CreateFinalPacking request, Guid finalPackingId)
    {
        var result = await repository.UpdateFinalPacking(request, finalPackingId);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Deletes a specific Final Packing entry.
    /// </summary>
    /// <param name="finalPackingId">The ID of the Final Packing to be deleted.</param>
    /// <returns>Returns a success or failure result.</returns>
    [HttpDelete("final-packing/{finalPackingId}")]
    [Authorize(PermissionKeys.CanRecordFinalPacking)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> DeleteFinalPacking(Guid finalPackingId)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null) return TypedResults.Unauthorized();

        var result = await repository.DeleteFinalPacking(finalPackingId, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a Stock Requisition for Packaging based on Production Schedule and Product ID.
    /// </summary>
    /// <param name="productionScheduleProductId">The production schedule product id</param>
    /// <returns>Returns the Stock Requisition for Packaging.</returns>
    [HttpGet("stock-requisition/raw/{productionScheduleProductId}")]
    [AnyPermission("CanRecordFinalPacking", "CanRequestExtraPacking", "CanReturnProductionMaterials", "CanViewPlannedProducts")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(RequisitionDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetStockRequisitionForRaw(Guid productionScheduleProductId)
    {
        var result = await repository.GetStockRequisitionForRaw(productionScheduleProductId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a Stock Requisition for Packaging based on Production Schedule and Product ID.
    /// </summary>
    /// <param name="productionScheduleProductId">The production schedule prdouct id</param>
    /// <returns>Returns the Stock Requisition for Packaging.</returns>
    [HttpGet("stock-requisition/package/{productionScheduleProductId}")]
    [AnyPermission("CanRecordFinalPacking", "CanRequestExtraPacking", "CanReturnProductionMaterials", "CanViewPlannedProducts")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(RequisitionDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetStockRequisitionForPackaging(Guid productionScheduleProductId)
    {
        var result = await repository.GetStockRequisitionForPackaging(productionScheduleProductId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    #endregion

    #region Material Return Note

    /// <summary>
    /// Returns unused materials before production begins.
    /// </summary>
    /// <param name="productionScheduleProductId">The prdocution schedlue product id</param>
    /// <param name="reason">The reason for cancelling the production</param>
    /// <returns>Returns a success result if materials were returned successfully.</returns>
    [HttpPost("return-before-production")]
    [Authorize(PermissionKeys.CanReturnProductionMaterials)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> ReturnBeforeProduction([FromQuery] Guid productionScheduleProductId, [FromQuery] string reason)
    {
        var result = await repository.ReturnStockBeforeProductionBegins(productionScheduleProductId, reason);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Returns leftover materials after production ends.
    /// </summary>
    /// <param name="productionScheduleProductId">The production schedule product id</param>
    /// <param name="returns">The list of partially used materials to return.</param>
    /// <returns>Returns a success result if leftovers were recorded successfully.</returns>
    [HttpPost("return-after-production")]
    [Authorize(PermissionKeys.CanReturnProductionMaterials)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> ReturnAfterProduction([FromQuery] Guid productionScheduleProductId, [FromBody] List<PartialMaterialToReturn> returns)
    {
        var result = await repository.ReturnLeftOverStockAfterProductionEnds(productionScheduleProductId, returns);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a paginated list of Material Return Notes.
    /// </summary>
    /// <param name="page">The current page number.</param>
    /// <param name="pageSize">The number of items per page.</param>
    /// <param name="searchQuery">Search query for filtering results.</param>
    /// <returns>Returns a paginated list of Material Return Notes.</returns>
    [HttpGet("material-return-note")]
    [AnyPermission("CanViewMaterialsReturnNote")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<MaterialReturnNoteDto>>))]
    public async Task<IResult> GetMaterialReturnNotes([FromQuery] int page = 1, [FromQuery] int pageSize = 10, [FromQuery] string searchQuery = "")
    {
        var result = await repository.GetMaterialReturnNotes(page, pageSize, searchQuery);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a specific Material Return Note by its ID.
    /// </summary>
    /// <param name="materialReturnNoteId">The ID of the Material Return Note.</param>
    /// <returns>Returns the Material Return Note.</returns>
    [HttpGet("material-return-note/{materialReturnNoteId}")]
    [AnyPermission("CanViewMaterialsReturnNote")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(MaterialReturnNoteDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetMaterialReturnNoteById(Guid materialReturnNoteId)
    {
        var result = await repository.GetMaterialReturnNoteById(materialReturnNoteId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a specific Material Return Note by its ID.
    /// </summary>
    /// <param name="materialReturnNoteId">The ID of the Material Return Note.</param>
    /// <returns>Returns the Material Return Note.</returns>
    [HttpPut("material-return-note/complete/{materialReturnNoteId}")]
    [Authorize(PermissionKeys.CanCompleteMaterialReturnNote)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> CompleteMaterialReturnNoteById(Guid materialReturnNoteId)
    {
        var result = await repository.CompleteMaterialReturn(materialReturnNoteId);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    #endregion

    #region Production Extra Packing

    /// <summary>
    /// Creates new Extra Packing entries for a given Production Schedule and Product.
    /// </summary>
    /// <param name="productionScheduleProductId">The production schedule product id</param>
    /// <param name="extraPackings">List of Extra Packing details to create.</param>
    /// <returns>Returns a success or failure result.</returns>
    [HttpPost("extra-packing/{productionScheduleProductId}")]
    [Authorize(PermissionKeys.CanRequestExtraPacking)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> CreateExtraPacking(Guid productionScheduleProductId, [FromBody] List<CreateProductionExtraPacking> extraPackings)
    {
        if (!Guid.TryParse(HttpContext.Items["Sub"] as string, out var actorId)) return TypedResults.Unauthorized();
        var result = await repository.CreateExtraPacking(productionScheduleProductId, extraPackings, actorId);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a paginated list of Extra Packing entries.
    /// </summary>
    /// <param name="page">The current page number.</param>
    /// <param name="pageSize">The number of items per page.</param>
    /// <param name="searchQuery">Search query for filtering results.</param>
    /// <param name="kind">The kind of material</param>
    /// <returns>Returns a paginated list of Extra Packing entries.</returns>
    [HttpGet("extra-packing")]
    [AnyPermission("CanIssuePackagingMaterialRequisitions", "CanIssueRawMaterialRequisitions")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, 
        Type = typeof(Paginateable<IEnumerable<ProductionExtraPackingWithBatchesDto>>))]
    public async Task<IResult> GetProductionExtraPackings([FromQuery] int page = 1, 
        [FromQuery] int pageSize = 10, 
        [FromQuery] string searchQuery = null,
        [FromQuery] MaterialKind? kind = null)
    {
        var result = await repository.GetProductionExtraPackings(page, pageSize, searchQuery, kind);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a specific Extra Packing entry by ID, including associated batches.
    /// </summary>
    /// <param name="productionExtraPackingId">The ID of the Extra Packing.</param>
    /// <returns>Returns the Extra Packing with batches.</returns>
    [HttpGet("extra-packing/{productionExtraPackingId}")]
    [AnyPermission("CanViewPayrollRuns", "CanViewPendingApprovals", "CanViewPerformanceReviews", "CanViewShipmentDiscrepancy", "CanViewStockDiscrepancy")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(ProductionExtraPackingWithBatchesDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetProductionExtraPackingById(Guid productionExtraPackingId)
    {
        var result = await repository.GetProductionExtraPackingById(productionExtraPackingId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a specific Extra Packing entry by ID, including associated batches.
    /// </summary>
    /// <param name="productionScheduleProductId">The production schedule product id</param>
    /// <returns>Returns the Extra Packing with batches.</returns>
    [HttpGet("extra-packing/by-product/{productionScheduleProductId}")]
    [AnyPermission("CanRecordFinalPacking", "CanRequestExtraPacking", "CanReturnProductionMaterials", "CanViewPlannedProducts")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<ProductionExtraPackingWithBatchesDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetProductionExtraPackingByProduct(Guid productionScheduleProductId)
    {
        var result = await repository.GetProductionExtraPackingByProduct(productionScheduleProductId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves batches that can be supplied for a specific Extra Packing Material.
    /// </summary>
    /// <param name="extraPackingMaterialId">The ID of the Extra Packing Material.</param>
    /// <returns>Returns a list of batches to supply.</returns>
    [HttpGet("extra-packing/batches-to-supply/{extraPackingMaterialId}")]
    [AnyPermission("CanIssueRawMaterialRequisitions", "CanIssuePackagingMaterialRequisitions")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<BatchToSupply>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> BatchesToSupplyForExtraPackingMaterial(Guid extraPackingMaterialId)
    {
        var result = await repository.BatchesToSupplyForExtraPackingMaterial(extraPackingMaterialId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Approves an Extra Packing entry with the specified batch transfers.
    /// </summary>
    /// <param name="productionExtraPackingId">The ID of the Extra Packing.</param>
    /// <param name="batches">The list of batches for approval.</param>
    /// <returns>Returns a success or failure result.</returns>
    [HttpPost("extra-packing/approve/{productionExtraPackingId}")]
    [MaterialKindPermission(PermissionKeys.CanIssueRawMaterialRequisitions, PermissionKeys.CanIssuePackagingMaterialRequisitions)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> ApproveProductionExtraPacking(Guid productionExtraPackingId, [FromBody] List<BatchTransferRequest> batches)
    {
        var userIdStr = HttpContext.Items["Sub"] as string;
        if (string.IsNullOrEmpty(userIdStr)) return TypedResults.Unauthorized();

        var result = await repository.ApproveProductionExtraPacking(productionExtraPackingId, batches, Guid.Parse(userIdStr));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a list of approved products
    /// </summary>
    [HttpGet("approved-products")]
    [Authorize(PermissionKeys.CanViewApprovedProducts)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(IEnumerable<ApprovedProductDto>))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> GetApprovedProducts()
    {
        var departmentId = (string)HttpContext.Items["Department"];
        if (string.IsNullOrEmpty(departmentId)) return TypedResults.Unauthorized();
        
        var roleIds = (List<Guid>)HttpContext.Items["Roles"];
        
        var result = await repository.GetApprovedProducts(roleIds[0], Guid.Parse(departmentId));
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a single approved product
    /// </summary>
    [HttpGet("approved-products/product/{productId}")]
    [Authorize(PermissionKeys.CanViewOrder)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(ApprovedProductDetailDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> GetApprovedProduct([FromRoute] Guid productId)
    {
        var result = await repository.GetApprovedProduct(productId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }


    /// <summary>
    /// Retrieves details of an approved product
    /// </summary>
    [HttpGet("approved-products/{productId}")]
    [Authorize(PermissionKeys.CanViewApprovedProducts)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(IEnumerable<FinishedGoodsTransferNoteDto>))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> GetApprovedProductDetails([FromRoute] Guid productId)
    {
        var result = await repository.GetApprovedProductDetails(productId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }


    #endregion

    #region Report

    /// <summary>
    /// Retrieves a summary report of Production Schedules.
    /// </summary>
    /// <param name="filter">The filter criteria for the report.</param>
    /// <returns>Returns a list of Production Schedule summary report DTOs.</returns>
    [HttpGet("summary-report")]
    [AnyPermission("CanViewProductSchedules", "CanViewWarehouseReport")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(IEnumerable<ProductionScheduleReportDto>))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> GetProductionScheduleSummaryReport([FromQuery] ProductionScheduleReportFilter filter)
    {
        var result = await repository.GetProductionScheduleSummaryReport(filter);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a detailed report of Production Schedules.
    /// </summary>
    /// <param name="filter">The filter criteria for the report.</param>
    /// <returns>Returns a list of Production Schedule summary report DTOs.</returns>
    [HttpGet("detailed-report")]
    [AnyPermission("CanViewProductSchedules", "CanViewWarehouseReport")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(IEnumerable<ProductionScheduleDetailedReportDto>))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> GetProductionScheduleDetailedReport([FromQuery] ProductionScheduleReportFilter filter)
    {
        var result = await repository.GetProductionScheduleDetailedReport(filter);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    #endregion

    #region Forecast

    /// <summary>
    /// Get forecast for production schedule
    /// </summary>
    /// <returns>Returns a list of Production Schedule summary report DTOs.</returns>
    [HttpGet("forecast")]
    [AnyPermission("CanAddProductsToProductSchedule", "CanCreateProductSchedule", "CanEditProductSchedule", "CanRemoveProductsFromProductSchedule", "CanViewPlannedProducts", "CanViewProductSchedules")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(IEnumerable<ForecastMaterialDto>))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> ForecastProductionScheduleProduct([FromQuery] Guid productId,
        [FromQuery] int numberOfBatches,
        [FromQuery] Guid productPackingId,
        [FromQuery] BatchSize batchSize)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null) return TypedResults.Unauthorized();
        
        var result = await repository.ForecastProductionScheduleProduct(productId, numberOfBatches, 
            productPackingId, batchSize, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    #endregion

}
