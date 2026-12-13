using APP.Extensions;
using APP.IRepository;
using APP.Utils;
using DOMAIN.Entities.RndDocuments;
using DOMAIN.Entities.RndTechnologyTransfers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers;

/// <summary>Bills of materials and procedures handed over by R&amp;D, waiting for Production and then Quality.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/rnd/production-drafts")]
[Authorize]
public class RndProductionDraftController(IRndTransferService transfers) : ControllerBase
{
    /// <summary>Drafts, newest first.</summary>
    [HttpGet]
    [Authorize(PermissionKeys.CanViewRndProductionDrafts)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<RndProductionDraftSummaryDto>>))]
    public async Task<IResult> GetRndProductionDrafts([FromQuery] int page = 1, [FromQuery] int pageSize = 10, [FromQuery] string searchQuery = null, [FromQuery] RndProductionDraftStatus? status = null, [FromQuery] RndProductionDraftKind? kind = null)
    {
        var result = await transfers.GetDrafts(page, pageSize, searchQuery, status, kind);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>One draft with its content, and the bill of materials it would replace.</summary>
    [HttpGet("{id:guid}")]
    [Authorize(PermissionKeys.CanViewRndProductionDrafts)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(RndProductionDraftDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetRndProductionDraft(Guid id)
    {
        var result = await transfers.GetDraft(id);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Production's approval. Signed with the caller's password.</summary>
    [HttpPost("{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveRndProductionDraft)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveRndProductionDraft(Guid id, [FromBody] SignRndRequest request)
    {
        if (HttpContext.Items["Sub"] is not string userId) return TypedResults.Unauthorized();
        var result = await transfers.ApproveForProduction(id, request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Quality's release, which puts the draft into use. Signed with the caller's password.</summary>
    [HttpPost("{id:guid}/release")]
    [Authorize(PermissionKeys.CanReleaseRndProductionDraft)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ReleaseRndProductionDraft(Guid id, [FromBody] SignRndRequest request)
    {
        if (HttpContext.Items["Sub"] is not string userId) return TypedResults.Unauthorized();
        var result = await transfers.Release(id, request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Refuses a draft waiting for Production. Signed with the caller's password.</summary>
    [HttpPost("{id:guid}/reject")]
    [Authorize(PermissionKeys.CanApproveRndProductionDraft)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectRndProductionDraft(Guid id, [FromBody] RejectRndProductionDraftRequest request)
    {
        if (HttpContext.Items["Sub"] is not string userId) return TypedResults.Unauthorized();
        var result = await transfers.Reject(id, RndProductionDraftStatus.WaitingForProduction, request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Refuses a draft waiting for Quality. Signed with the caller's password.</summary>
    [HttpPost("{id:guid}/reject-release")]
    [Authorize(PermissionKeys.CanReleaseRndProductionDraft)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectRndProductionDraftRelease(Guid id, [FromBody] RejectRndProductionDraftRequest request)
    {
        if (HttpContext.Items["Sub"] is not string userId) return TypedResults.Unauthorized();
        var result = await transfers.Reject(id, RndProductionDraftStatus.WaitingForQuality, request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }
}
