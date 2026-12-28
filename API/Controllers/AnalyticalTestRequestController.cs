using API.Authorization;
using APP.Extensions;
using APP.IRepository;
using APP.Utils;
using DOMAIN.Entities.AnalyticalTestRequests;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers;

[ApiController]
[Route("api/v{version:apiVersion}/qa/analytical-tests")]
[Authorize]
public class AnalyticalTestRequestController(IAnalyticalTestRequestRepository repository)
    : ControllerBase
{
    /// <summary>
    /// Creates an analytical test request
    /// </summary>
    [HttpPost]
    [Authorize(PermissionKeys.CanUpdateProductionStep)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> CreateAnalyticalTestRequest(
        [FromBody] CreateAnalyticalTestRequest request
    )
    {
        var result = await repository.CreateAnalyticalTestRequest(request);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a list of paginated analytical test requests
    /// </summary>
    [HttpGet]
    [AnyPermission("CanAssignProductTest", "CanCheckProductTest", "CanReassignProductTest", "CanStartProductTest", "CanViewAnalyticalTestRequests", "CanViewAnalyticalTestRequestsForSampling", "CanViewProductAnalyticalTestRequests", "CanViewProductAnalyticalTestRequestsForAnalysing")]
    [ProducesResponseType(
        StatusCodes.Status200OK,
        Type = typeof(Paginateable<IEnumerable<AnalyticalTestRequestDto>>)
    )]
    public async Task<IResult> GetAnalyticalTestRequests(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] string searchQuery = null,
        [FromQuery] AnalyticalTestStatus? status = null,
        [FromQuery] Guid? batchManufacturingRecordId = null
    )
    {
        var result = await repository.GetAnalyticalTestRequests(
            page,
            pageSize,
            searchQuery,
            status,
            batchManufacturingRecordId
        );
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves the details of an analytical test request by its ID.
    /// </summary>
    [HttpGet("{id:guid}")]
    [AnyPermission("CanAssignProductTest", "CanCheckProductTest", "CanReassignProductTest", "CanStartProductTest", "CanViewAnalyticalTestRequests", "CanViewAnalyticalTestRequestsForSampling", "CanViewProductAnalyticalTestRequests", "CanViewProductAnalyticalTestRequestsForAnalysing")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(AnalyticalTestRequestDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetAnalyticalTestRequest([FromRoute] Guid id)
    {
        var result = await repository.GetAnalyticalTestRequest(id);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Updates the details of an analytical test request by its ID.
    /// </summary>
    [HttpPut("{id:guid}")]
    [Authorize(PermissionKeys.CanEditAnalyticalTestRequest)]
    [ProducesResponseType(StatusCodes.Status204NoContent, Type = typeof(AnalyticalTestRequestDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> UpdateAnalyticalTestRequest(
        [FromRoute] Guid id,
        [FromBody] CreateAnalyticalTestRequest request
    )
    {
        var result = await repository.UpdateAnalyticalTestRequest(id, request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    [HttpPost("sample/{id:guid}")]
    [Authorize(PermissionKeys.CanTakeSamples)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> RecordSample([FromRoute] Guid id, [FromBody] UpdateAnalyticalTestRequest request)
    {
        if (!Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor)) return TypedResults.Unauthorized();
        if (request.SampleMeasurement is null || request.Status != AnalyticalTestStatus.Sampled)
            return TypedResults.BadRequest();
        var result = await repository.UpdateAnalyticalTestRequest(id, request, actor);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Updates the status of an analytical test request by its ID.
    /// </summary>
    [HttpPut("status/{id:guid}")]
    [Authorize(PermissionKeys.CanChangeAnalyticalTestRequestStatus)]
    [ProducesResponseType(StatusCodes.Status204NoContent, Type = typeof(AnalyticalTestRequestDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> UpdateAnalyticalTestRequest(
        [FromRoute] Guid id,
        [FromBody] UpdateAnalyticalTestRequest request
    )
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.UpdateAnalyticalTestRequest(id, request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Assigns users to an analytical test request.
    /// </summary>
    [HttpPut("assign/{id:guid}")]
    [Authorize(PermissionKeys.CanAssignProductTest)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> AssignAnalyticalTestRequest(
        [FromRoute] Guid id,
        [FromBody] AssignAnalyticalTestRequest request
    )
    {
        var result = await repository.AssignAnalyticalTestRequest(id, request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Reassigns users to an analytical test request.
    /// </summary>
    [HttpPut("reassign/{id:guid}")]
    [Authorize(PermissionKeys.CanReassignProductTest)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> ReassignAnalyticalTestRequest(
        [FromRoute] Guid id,
        [FromBody] AssignAnalyticalTestRequest request
    )
    {
        var result = await repository.ReassignAnalyticalTestRequest(id, request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Requests a retest for an analytical test request.
    /// </summary>
    [HttpPost("request-retest/{id:guid}")]
    [Authorize(PermissionKeys.CanRequestRetestProductTest)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> RequestRetest([FromRoute] Guid id)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.RequestRetest(id, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Completes a retest by extending the expiry date.
    /// </summary>
    [HttpPost("complete-retest/{id:guid}")]
    [Authorize(PermissionKeys.CanCompleteRetestProductTest)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> CompleteRetest([FromRoute] Guid id, [FromQuery] DateTime extendedExpiryDate)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.CompleteRetest(id, extendedExpiryDate, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Deletes an analytical test request.
    /// </summary>
    [HttpDelete("{id:guid}")]
    [Authorize(PermissionKeys.CanDeleteAnalyticalTestRequest)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> DeleteAnalyticalTestRequest([FromRoute] Guid id)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.DeleteAnalyticalTestRequest(id, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves the details of an analytical test request by its activity step ID
    /// </summary>
    [HttpGet("activity-step/{activityStepId:guid}")]
    [AnyPermission("CanRecordFinalPacking", "CanRequestExtraPacking", "CanReturnProductionMaterials", "CanViewPayrollRuns", "CanViewPendingApprovals", "CanViewPerformanceReviews", "CanViewPlannedProducts", "CanViewShipmentDiscrepancy", "CanViewStockDiscrepancy")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(AnalyticalTestRequestDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetAnalyticalTestRequestByActivityStep(
        [FromRoute] Guid activityStepId
    )
    {
        var result = await repository.GetAnalyticalTestRequestByActivityStep(activityStepId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }
}
