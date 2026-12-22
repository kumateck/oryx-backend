using APP.Extensions;
using APP.Services.Costing;
using APP.Utils;
using DOMAIN.Entities.Costing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SHARED;

namespace API.Controllers;

[ApiController]
[Route("api/v{version:apiVersion}/costing")]
[Tags("Costing")]
/// <summary>Credit notes for goods customers returned: prepared by Costing, approved and signed by the manager.</summary>
public class CreditNoteController(CreditNoteService notes) : ControllerBase
{
    private Guid? Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : null;

    [HttpGet("credit-notes")]
    [Authorize(PermissionKeys.CanViewCreditNotes)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<CreditNoteSummaryDto>>))]
    public async Task<IResult> GetCreditNotes([FromQuery] CreditNoteStatus? status = null, [FromQuery] Guid? customerId = null,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20, [FromQuery] string searchQuery = null) =>
        TypedResults.Ok(await notes.List(status, customerId, page, pageSize, searchQuery));

    [HttpGet("credit-notes/{id:guid}")]
    [Authorize(PermissionKeys.CanViewCreditNotes)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(CreditNoteDetailDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetCreditNote(Guid id)
    {
        var result = await notes.Get(id);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>The batches a customer was sent that can still be credited, with the invoice price of each.</summary>
    [HttpGet("credit-notes/sold-batches")]
    [Authorize(PermissionKeys.CanCreateCreditNote)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<SoldBatchDto>>))]
    public async Task<IResult> GetSoldBatches([FromQuery] Guid customerId, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, [FromQuery] string searchQuery = null) =>
        TypedResults.Ok(await notes.SoldBatches(customerId, page, pageSize, searchQuery));

    [HttpPost("credit-notes")]
    [Authorize(PermissionKeys.CanCreateCreditNote)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateCreditNote([FromBody] CreateCreditNoteRequest request)
    {
        if (Actor is not { } actor) return TypedResults.Unauthorized();
        var result = await notes.Create(request, actor);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    [HttpPost("credit-notes/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveCreditNote)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveCreditNote(Guid id, [FromBody] DecideCreditNoteRequest request) =>
        Actor is { } actor ? Done(await notes.Approve(id, request, actor)) : TypedResults.Unauthorized();

    [HttpPost("credit-notes/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectCreditNote)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectCreditNote(Guid id, [FromBody] DecideCreditNoteRequest request) =>
        Actor is { } actor ? Done(await notes.Reject(id, request, actor)) : TypedResults.Unauthorized();

    [HttpPost("credit-notes/{id:guid}/cancel")]
    [Authorize(PermissionKeys.CanCancelCreditNote)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CancelCreditNote(Guid id, [FromBody] CancelCreditNoteRequest request) =>
        Actor is { } actor ? Done(await notes.Cancel(id, request, actor)) : TypedResults.Unauthorized();

    private static IResult Done(Result result) => result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
}
