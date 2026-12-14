using APP.Extensions;
using APP.IRepository;
using APP.Utils;
using DOMAIN.Entities.RndDocuments;
using DOMAIN.Entities.RndTechnologyTransfers;
using DOMAIN.Entities.RndTrialBatches;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers;

/// <summary>Technology transfer from R&amp;D to Production.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/rnd/transfers")]
[Authorize]
public class RndTransferController(IRndTransferService transfers) : ControllerBase
{
    /// <summary>Transfers, newest first.</summary>
    [HttpGet]
    [Authorize(PermissionKeys.CanViewRndTechnologyTransfers)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<RndTechnologyTransferSummaryDto>>))]
    public async Task<IResult> GetRndTransfers([FromQuery] int page = 1, [FromQuery] int pageSize = 10, [FromQuery] Guid? projectId = null, [FromQuery] RndTechnologyTransferStatus? status = null)
    {
        var result = await transfers.GetTransfers(page, pageSize, projectId, status);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>One transfer with its documents, batches, drafts and what is still outstanding.</summary>
    [HttpGet("{id:guid}")]
    [Authorize(PermissionKeys.CanViewRndTechnologyTransfers)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(RndTechnologyTransferDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetRndTransfer(Guid id)
    {
        var result = await transfers.GetTransfer(id);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Opens a transfer for an approved formula and procedure.</summary>
    [HttpPost]
    [Authorize(PermissionKeys.CanCreateRndTechnologyTransfer)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateRndTransfer([FromBody] CreateRndTechnologyTransferRequest request)
    {
        if (HttpContext.Items["Sub"] is not string userId) return TypedResults.Unauthorized();
        var result = await transfers.Create(request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Starts the transfer once its protocol is approved.</summary>
    [HttpPost("{id:guid}/start")]
    [Authorize(PermissionKeys.CanStartRndTechnologyTransfer)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> StartRndTransfer(Guid id)
    {
        if (HttpContext.Items["Sub"] is not string userId) return TypedResults.Unauthorized();
        var result = await transfers.Start(id, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Completes the transfer and sends its drafts to Production. Signed with the caller's password.</summary>
    [HttpPost("{id:guid}/complete")]
    [Authorize(PermissionKeys.CanCompleteRndTechnologyTransfer)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CompleteRndTransfer(Guid id, [FromBody] SignRndRequest request)
    {
        if (HttpContext.Items["Sub"] is not string userId) return TypedResults.Unauthorized();
        var result = await transfers.Complete(id, request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Cancels a transfer with a reason.</summary>
    [HttpPost("{id:guid}/cancel")]
    [Authorize(PermissionKeys.CanCancelRndTechnologyTransfer)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CancelRndTransfer(Guid id, [FromBody] RndTrialReasonRequest request)
    {
        if (HttpContext.Items["Sub"] is not string userId) return TypedResults.Unauthorized();
        var result = await transfers.Cancel(id, request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }
}
