using APP.Extensions;
using APP.IRepository;
using APP.Utils;
using DOMAIN.Entities.RndDeviations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers;

/// <summary>Departures from the plan on R&amp;D trials, stability studies and transfers.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/rnd/deviations")]
[Authorize]
public class RndDeviationController(IRndDeviationService deviations) : ControllerBase
{
    /// <summary>Deviations, newest first.</summary>
    [HttpGet]
    [Authorize(PermissionKeys.CanViewRndDeviations)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<RndDeviationDto>>))]
    public async Task<IResult> GetRndDeviations([FromQuery] int page = 1, [FromQuery] int pageSize = 10, [FromQuery] string searchQuery = null, [FromQuery] RndDeviationStatus? status = null, [FromQuery] Guid? projectId = null)
    {
        var result = await deviations.GetDeviations(page, pageSize, searchQuery, status, projectId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>One deviation.</summary>
    [HttpGet("{id:guid}")]
    [Authorize(PermissionKeys.CanViewRndDeviations)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(RndDeviationDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetRndDeviation(Guid id)
    {
        var result = await deviations.GetDeviation(id);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Raises a deviation.</summary>
    [HttpPost]
    [Authorize(PermissionKeys.CanRaiseRndDeviation)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RaiseRndDeviation([FromBody] RaiseRndDeviationRequest request)
    {
        if (HttpContext.Items["Sub"] is not string userId) return TypedResults.Unauthorized();
        var result = await deviations.RaiseDeviation(request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Records the cause, the effect and the action.</summary>
    [HttpPost("{id:guid}/assess")]
    [Authorize(PermissionKeys.CanAssessRndDeviation)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> AssessRndDeviation(Guid id, [FromBody] AssessRndDeviationRequest request)
    {
        if (HttpContext.Items["Sub"] is not string userId) return TypedResults.Unauthorized();
        var result = await deviations.Assess(id, request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Closes an assessed deviation. Signed with the caller's password.</summary>
    [HttpPost("{id:guid}/close")]
    [Authorize(PermissionKeys.CanCloseRndDeviation)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CloseRndDeviation(Guid id, [FromBody] CloseRndDeviationRequest request)
    {
        if (HttpContext.Items["Sub"] is not string userId) return TypedResults.Unauthorized();
        var result = await deviations.Close(id, request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }
}
