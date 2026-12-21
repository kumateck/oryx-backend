using APP.Extensions;
using APP.Services.CommercialTransactions;
using APP.Utils;
using DOMAIN.Entities.CommercialTransactions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SHARED;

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

    /// <summary>"Generate PFI" from a priced transaction.</summary>
    [HttpPost("{id:guid}/pfi")]
    [Authorize(PermissionKeys.CanGenerateProformaInvoice)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(CommercialTransactionCreatedDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> GenerateCommercialTransactionPfi(Guid id, [FromBody] CommercialTransactionStepRequest request) =>
        Created(await transactions.GeneratePfi(id, request));

    /// <summary>"Generate Invoice" from the transaction's PFI.</summary>
    [HttpPost("{id:guid}/invoice")]
    [Authorize(PermissionKeys.CanCreateInvoice)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(CommercialTransactionCreatedDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> GenerateCommercialTransactionInvoice(Guid id, [FromBody] CommercialTransactionStepRequest request) =>
        Created(await transactions.GenerateInvoice(id, request));

    /// <summary>"Cost again" after a packing list was edited or the documents were rejected.</summary>
    [HttpPost("{id:guid}/recost")]
    [Authorize(PermissionKeys.CanCreateCommercialTransaction)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(CommercialTransactionCreatedDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RecostCommercialTransaction(Guid id, [FromBody] CommercialTransactionStepRequest request) =>
        Created(await transactions.Recost(id, request));

    /// <summary>Sends the approved PFI and packing lists to the customer, by email or another way. Never the invoice.</summary>
    [HttpPost("{id:guid}/send-pfi")]
    [Authorize(PermissionKeys.CanSendProformaInvoice)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(CommercialTransactionCreatedDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> SendCommercialTransactionPfi(Guid id, [FromBody] SendCommercialTransactionPfiRequest request) =>
        Created(await transactions.SendPfi(id, request));

    /// <summary>"Record PO" → "Reconcile Customer PO": the PO must match the PFI line by line.</summary>
    [HttpPost("{id:guid}/customer-po")]
    [Authorize(PermissionKeys.CanVerifyFinishedGoodsCustomerPo)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(CommercialTransactionCreatedDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> RecordCommercialTransactionCustomerPo(Guid id, [FromBody] RecordCustomerPoRequest request) =>
        Created(await transactions.RecordCustomerPo(id, request));

    /// <summary>Approves the PFI, invoice and packing lists together, before they go to the customer.</summary>
    [HttpPost("{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveCommercialTransaction)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> ApproveCommercialTransaction(Guid id, [FromBody] DecideCommercialTransactionRequest request)
    {
        var result = await transactions.Approve(id, request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Rejects the documents with a reason; Costing costs the transaction again or cancels it.</summary>
    [HttpPost("{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectCommercialTransaction)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> RejectCommercialTransaction(Guid id, [FromBody] DecideCommercialTransactionRequest request)
    {
        var result = await transactions.Reject(id, request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Customer Purchase Order tabs: "Yet to Send PFI" (approved = false) or "Approved to Customer Orders".</summary>
    [HttpGet("customer-orders")]
    [Authorize(PermissionKeys.CanViewProformaInvoice)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<CommercialTransactionSummaryDto>>))]
    public async Task<IResult> GetCustomerOrders([FromQuery] bool approved = false, [FromQuery] Guid? customerId = null,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20, [FromQuery] string searchQuery = null) =>
        TypedResults.Ok(await transactions.CustomerOrders(approved, customerId, page, pageSize, searchQuery));

    private static IResult Created(Result<CommercialTransactionCreatedDto> result) =>
        result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
}
