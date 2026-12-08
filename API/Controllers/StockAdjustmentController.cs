using API.Authorization;
using APP.Extensions;
using APP.IRepository;
using APP.Utils;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.StockAdjustments;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SHARED;

namespace API.Controllers;

[Route("api/v{version:apiVersion}/stock-adjustment")]
[ApiController]
[Authorize]
public class StockAdjustmentController(IStockAdjustmentRepository repository) : ControllerBase
{
    /// <summary>Finds materials linked to the signed-in user's department for a new stock adjustment.</summary>
    [HttpGet("material-options")]
    [Authorize(PermissionKeys.CanCreateMaterialStockAdjustment)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<CollectionItemDto>>))]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IResult> GetStockAdjustmentMaterialOptions(
        [FromQuery] MaterialKind kind, [FromQuery] int page = 1, [FromQuery] int pageSize = 30,
        [FromQuery] string searchQuery = null)
    {
        if (!Guid.TryParse(HttpContext.Items["Sub"] as string, out var userId))
            return TypedResults.Unauthorized();
        var result = await repository.GetMaterialOptions(userId, kind, page, pageSize, searchQuery);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Creates a new stock adjustment for items or material batches.
    /// </summary>
    /// <remarks>
    /// This endpoint allows for bulk adjustment of stock levels based on physical counts.
    ///
    /// **Request Parameters:**
    /// - **AdjustmentNumber**: A unique reference string for this adjustment transaction.
    /// - **WarehouseId**: The GUID of the warehouse where the stock is physically located.
    /// - **AdjustmentDate**: The UTC timestamp when the physical count was performed.
    /// - **TargetType**:
    ///     - `0` (Item): Adjusts general store items (e.g., spare parts, office supplies).
    ///     - `1` (Material): Adjusts specific material batches on shelves (e.g., raw materials, reagents).
    ///     - `2` (Product): Adjusts finished goods transfer notes (e.g., products in warehouse).
    /// - **Lines**: A collection of adjustment details:
    ///     - **ModelId**:
    ///         - If TargetType is `Item`, use the **ItemId**.
    ///         - If TargetType is `Material`, use the **ShelfMaterialBatchId**.
    ///         - If TargetType is `Product`, use the **FinishedGoodsTransferNoteId**.
    ///     - **PhysicalCount**: The total quantity actually found on hand. The system will calculate the variance automatically.
    ///     - **ReasonCode**: The reason for adjustment (0: PhysicalCount, 1: Damage, 2: Theft, 3: Expiry, 4: DataEntryError, 5: ReturnedGoods, 6: Other).
    ///     - **Notes**: Optional textual context for the specific adjustment line.
    /// </remarks>
    /// <param name="request">The stock adjustment request payload.</param>
    /// <returns>Returns a summary of the processed stock adjustment including the variance total.</returns>
    [HttpPost]
    [Authorize(PermissionKeys.CanCreateMaterialStockAdjustment)]
    [ProducesResponseType(StatusCodes.Status201Created, Type = typeof(StockAdjustmentSummaryDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateStockAdjustment(
        [FromBody] CreateStockAdjustmentRequest request
    )
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.CreateStockAdjustment(request, Guid.Parse(userId));

        if (result.IsSuccess)
        {
            return TypedResults.Created(
                $"/api/v1/stock-adjustment/{result.Value.Id}",
                result.Value
            );
        }

        return result.ToProblemDetails();
    }

    /// <summary>
    /// Fetches the stock adjustments made
    /// </summary>
    /// <param name="page">Page number starting from 1 (default: 1)</param>
    /// <param name="pageSize">Number of items per page (default: 10, recommended max: 100)</param>
    /// <param name="searchQuery">Optional search query to filter by adjustment number.</param>
    /// <param name="approved">Pass if you want the approved stock adjustments or unapproved</param>
    /// <param name="targetType">The target type: 0 for item, 1 for material, 2 for product</param>
    /// <returns>A paginated list of stock adjustment summaries.</returns>
    [HttpGet]
    [AnyPermission("CanCreateMaterialStockAdjustment", "CanViewMaterialStockAdjustment")]
    [ProducesResponseType(
        StatusCodes.Status200OK,
        Type = typeof(Paginateable<IEnumerable<StockAdjustmentSummaryDto>>)
    )]
    public async Task<IResult> GetStockAdjustments(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] string searchQuery = null,
        [FromQuery] bool? approved = null,
        [FromQuery] StockAdjustmentTarget? targetType = null
    )
    {
        var result = await repository.GetStockAdjustments(
            page,
            pageSize,
            searchQuery,
            approved,
            targetType
        );
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Fetches a detailed stock adjustment by its unique ID.
    /// </summary>
    /// <param name="id">The GUID of the stock adjustment.</param>
    /// <returns>A detailed view of the stock adjustment including its lines.</returns>
    [HttpGet("{id:guid}")]
    [AnyPermission(PermissionKeys.CanViewMaterialStockAdjustment, "CanViewPayrollRuns", "CanViewPendingApprovals", "CanViewPerformanceReviews", "CanViewShipmentDiscrepancy", "CanViewStockDiscrepancy")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(StockAdjustmentDetailDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetStockAdjustmentById([FromRoute] Guid id)
    {
        var result = await repository.GetStockAdjustment(id);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }
}
