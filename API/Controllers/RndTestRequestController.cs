using APP.Extensions;
using APP.IRepository;
using APP.Utils;
using DOMAIN.Entities.RndTestRequests;
using DOMAIN.Entities.RndTrialBatches;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers;

/// <summary>QC testing of samples sent from R&amp;D trials.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/rnd/test-requests")]
[Authorize]
public class RndTestRequestController(IRndTestRequestService tests) : ControllerBase
{
    /// <summary>Samples sent to QC from R&amp;D trials, newest first.</summary>
    [HttpGet]
    [Authorize(PermissionKeys.CanViewRndTestRequests)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<RndTestRequestSummaryDto>>))]
    public async Task<IResult> GetRndTestRequests([FromQuery] int page = 1, [FromQuery] int pageSize = 10, [FromQuery] string searchQuery = null,
        [FromQuery] RndTestRequestStatus? status = null, [FromQuery] bool openOnly = false, [FromQuery] Guid? projectId = null)
    {
        var result = await tests.GetTestRequests(page, pageSize, searchQuery, status, openOnly, projectId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>One request with its tests, every result entered, signatures and events.</summary>
    [HttpGet("{id:guid}")]
    [Authorize(PermissionKeys.CanViewRndTestRequests)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(RndTestRequestDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetRndTestRequest(Guid id)
    {
        var result = await tests.GetTestRequest(id);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Cancels a request before testing begins.</summary>
    [HttpPost("{id:guid}/cancel")]
    [Authorize(PermissionKeys.CanCancelRndTest)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CancelRndTestRequest(Guid id, [FromBody] RndTrialReasonRequest request)
    {
        if (HttpContext.Items["Sub"] is not string userId) return TypedResults.Unauthorized();
        var result = await tests.Cancel(id, request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Records that the sample was taken.</summary>
    [HttpPost("{id:guid}/sample")]
    [Authorize(PermissionKeys.CanCollectRndTestSample)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CollectRndTestSample(Guid id, [FromBody] CollectRndTestSampleRequest request)
    {
        if (HttpContext.Items["Sub"] is not string userId) return TypedResults.Unauthorized();
        var result = await tests.CollectSample(id, request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Receives the sample into QC under an AR number.</summary>
    [HttpPost("{id:guid}/receive")]
    [Authorize(PermissionKeys.CanReceiveRndTestSample)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ReceiveRndTestSample(Guid id, [FromBody] ReceiveRndTestSampleRequest request)
    {
        if (HttpContext.Items["Sub"] is not string userId) return TypedResults.Unauthorized();
        var result = await tests.ReceiveSample(id, request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Enters a result, or corrects one with a reason. The first entry is kept.</summary>
    [HttpPost("{id:guid}/results")]
    [Authorize(PermissionKeys.CanRecordRndTestResult)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RecordRndTestResult(Guid id, [FromBody] RecordRndTestResultRequest request)
    {
        if (HttpContext.Items["Sub"] is not string userId) return TypedResults.Unauthorized();
        var result = await tests.RecordResult(id, request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Submits the results for a decision.</summary>
    [HttpPost("{id:guid}/submit")]
    [Authorize(PermissionKeys.CanRecordRndTestResult)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> SubmitRndTestResults(Guid id)
    {
        if (HttpContext.Items["Sub"] is not string userId) return TypedResults.Unauthorized();
        var result = await tests.SubmitResults(id, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Sends the results back to the analyst with a reason.</summary>
    [HttpPost("{id:guid}/send-back")]
    [Authorize(PermissionKeys.CanDecideRndTestRequest)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> SendBackRndTestResults(Guid id, [FromBody] RndTrialReasonRequest request)
    {
        if (HttpContext.Items["Sub"] is not string userId) return TypedResults.Unauthorized();
        var result = await tests.SendBack(id, request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Releases or rejects the sample. Signed with the caller's password.</summary>
    [HttpPost("{id:guid}/decide")]
    [Authorize(PermissionKeys.CanDecideRndTestRequest)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> DecideRndTestRequest(Guid id, [FromBody] DecideRndTestRequest request)
    {
        if (HttpContext.Items["Sub"] is not string userId) return TypedResults.Unauthorized();
        var result = await tests.Decide(id, request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }
}
