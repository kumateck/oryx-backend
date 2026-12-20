using APP.Extensions;
using APP.Services.CommercialTransactions;
using APP.Utils;
using DOMAIN.Entities.CommercialTransactions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers;

/// <summary>Costing: Pending Packing Lists and the Commercial Transactions consolidated from them.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/commercial-transactions")]
[Tags("Costing")]
public class CommercialTransactionController(CommercialTransactionService transactions) : ControllerBase
{
    /// <summary>Customers with packing lists waiting for Costing.</summary>
    [HttpGet("pending-customers")]
    [Authorize(PermissionKeys.CanViewCommercialTransactions)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<PendingCustomerDto>))]
    public async Task<IResult> GetPendingCustomers() => TypedResults.Ok(await transactions.PendingCustomers());

    /// <summary>Packing lists waiting for Costing, with each line's batches and the price it would take today.</summary>
    [HttpGet("pending-packing-lists")]
    [Authorize(PermissionKeys.CanViewCommercialTransactions)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<PendingPackingListDto>>))]
    public async Task<IResult> GetPendingPackingLists([FromQuery] Guid? customerId = null, [FromQuery] Guid? departmentId = null,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20, [FromQuery] string searchQuery = null) =>
        TypedResults.Ok(await transactions.PendingPackingLists(customerId, departmentId, page, pageSize, searchQuery));

    /// <summary>The priced summary of the chosen packing lists ("Cost list"). Saves nothing.</summary>
    [HttpPost("preview")]
    [Authorize(PermissionKeys.CanViewCommercialTransactions)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(CommercialTransactionPreviewDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> PreviewCommercialTransaction([FromBody] CreateCommercialTransactionRequest request)
    {
        var result = await transactions.Preview(request?.PackingListIds ?? []);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Consolidates and prices the chosen packing lists of one customer into a new commercial transaction.</summary>
    [HttpPost]
    [Authorize(PermissionKeys.CanCreateCommercialTransaction)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(CommercialTransactionCreatedDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateCommercialTransaction([FromBody] CreateCommercialTransactionRequest request)
    {
        var result = await transactions.Create(request);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    [HttpGet]
    [Authorize(PermissionKeys.CanViewCommercialTransactions)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<CommercialTransactionSummaryDto>>))]
    public async Task<IResult> GetCommercialTransactions([FromQuery] CommercialTransactionStatus? status = null, [FromQuery] Guid? customerId = null,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20, [FromQuery] string searchQuery = null) =>
        TypedResults.Ok(await transactions.List(status, customerId, page, pageSize, searchQuery));

    [HttpGet("{id:guid}")]
    [Authorize(PermissionKeys.CanViewCommercialTransactions)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(CommercialTransactionDetailDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetCommercialTransaction(Guid id)
    {
        var result = await transactions.Get(id);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Cancels a priced transaction; its packing lists return to Pending Packing Lists.</summary>
    [HttpPost("{id:guid}/cancel")]
    [Authorize(PermissionKeys.CanCancelCommercialTransaction)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CancelCommercialTransaction(Guid id, [FromBody] CancelCommercialTransactionRequest request)
    {
        var result = await transactions.Cancel(id, request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }
}
