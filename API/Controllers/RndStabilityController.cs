using APP.Extensions;
using APP.IRepository;
using APP.Utils;
using DOMAIN.Entities.RndStabilityStudies;
using DOMAIN.Entities.RndTrialBatches;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers;

/// <summary>Stability chambers, studies and the samples pulled for QC.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/rnd/stability")]
[Authorize]
public class RndStabilityController(IRndStabilityService stability) : ControllerBase
{
    /// <summary>Stability chambers.</summary>
    [HttpGet("chambers")]
    [Authorize(PermissionKeys.CanViewRndStabilityStudies)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<RndStabilityChamberDto>>))]
    public async Task<IResult> GetRndStabilityChambers([FromQuery] int page = 1, [FromQuery] int pageSize = 10)
    {
        var result = await stability.GetChambers(page, pageSize);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Adds a chamber.</summary>
    [HttpPost("chambers")]
    [Authorize(PermissionKeys.CanManageRndStabilityChambers)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateRndStabilityChamber([FromBody] CreateRndStabilityChamberRequest request)
    {
        if (HttpContext.Items["Sub"] is not string userId) return TypedResults.Unauthorized();
        var result = await stability.CreateChamber(request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Changes a chamber, for example after calibration.</summary>
    [HttpPut("chambers/{id:guid}")]
    [Authorize(PermissionKeys.CanManageRndStabilityChambers)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> UpdateRndStabilityChamber(Guid id, [FromBody] CreateRndStabilityChamberRequest request)
    {
        if (HttpContext.Items["Sub"] is not string userId) return TypedResults.Unauthorized();
        var result = await stability.UpdateChamber(id, request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Studies, newest first.</summary>
    [HttpGet("studies")]
    [Authorize(PermissionKeys.CanViewRndStabilityStudies)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<RndStabilityStudySummaryDto>>))]
    public async Task<IResult> GetRndStabilityStudies([FromQuery] int page = 1, [FromQuery] int pageSize = 10, [FromQuery] string searchQuery = null, [FromQuery] Guid? projectId = null, [FromQuery] RndStabilityStudyStatus? status = null)
    {
        var result = await stability.GetStudies(page, pageSize, searchQuery, projectId, status);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>One study with its pulls, results and trends.</summary>
    [HttpGet("studies/{id:guid}")]
    [Authorize(PermissionKeys.CanViewRndStabilityStudies)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(RndStabilityStudyDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetRndStabilityStudy(Guid id)
    {
        var result = await stability.GetStudy(id);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Starts a study on a reviewed batch under an approved protocol.</summary>
    [HttpPost("studies")]
    [Authorize(PermissionKeys.CanCreateRndStabilityStudy)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateRndStabilityStudy([FromBody] CreateRndStabilityStudyRequest request)
    {
        if (HttpContext.Items["Sub"] is not string userId) return TypedResults.Unauthorized();
        var result = await stability.CreateStudy(request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Closes a study with its conclusion. Signed with the caller's password.</summary>
    [HttpPost("studies/{id:guid}/close")]
    [Authorize(PermissionKeys.CanCloseRndStabilityStudy)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CloseRndStabilityStudy(Guid id, [FromBody] CloseRndStabilityStudyRequest request)
    {
        if (HttpContext.Items["Sub"] is not string userId) return TypedResults.Unauthorized();
        var result = await stability.Close(id, request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Samples that are overdue or due soon.</summary>
    [HttpGet("pulls")]
    [Authorize(PermissionKeys.CanViewRndStabilityStudies)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<RndStabilityPullPointDto>>))]
    public async Task<IResult> GetDueRndStabilityPulls([FromQuery] int page = 1, [FromQuery] int pageSize = 10, [FromQuery] int withinDays = 14)
    {
        var result = await stability.GetDuePulls(page, pageSize, withinDays);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Records that a sample was taken and sends it to QC.</summary>
    [HttpPost("pulls/{id:guid}/pull")]
    [Authorize(PermissionKeys.CanPullRndStabilitySample)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> PullRndStabilitySample(Guid id, [FromBody] PullRndStabilitySampleRequest request)
    {
        if (HttpContext.Items["Sub"] is not string userId) return TypedResults.Unauthorized();
        var result = await stability.Pull(id, request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Records that a sample was not taken, with the reason.</summary>
    [HttpPost("pulls/{id:guid}/miss")]
    [Authorize(PermissionKeys.CanPullRndStabilitySample)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> MissRndStabilityPull(Guid id, [FromBody] RndTrialReasonRequest request)
    {
        if (HttpContext.Items["Sub"] is not string userId) return TypedResults.Unauthorized();
        var result = await stability.Miss(id, request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }
}
