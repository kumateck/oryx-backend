using APP.Extensions;
using APP.Utils;
using DOMAIN.Entities.Customers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers;

public partial class CustomerController
{
    [HttpGet("{id:guid}/quotations")]
    [Authorize(PermissionKeys.CanViewCustomerQuotations)]
    public async Task<IResult> GetActiveQuotations(
        [FromRoute] Guid id, [FromQuery] int page = 1, [FromQuery] int pageSize = 10, [FromQuery] DateTime? asOf = null)
    {
        var result = await repository.GetActiveQuotations(id, page, pageSize, asOf);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    [HttpGet("{id:guid}/quotations/convertible")]
    [Authorize(PermissionKeys.CanViewCustomerQuotations)]
    public async Task<IResult> GetConvertibleQuotations([FromRoute] Guid id)
    {
        var result = await repository.GetConvertibleQuotations(id);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    [HttpGet("quotations/{quotationId:guid}")]
    [Authorize(PermissionKeys.CanViewCustomerQuotations)]
    public async Task<IResult> GetQuotation([FromRoute] Guid quotationId)
    {
        var result = await repository.GetQuotation(quotationId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    [HttpPost("{id:guid}/quotations")]
    [Authorize(PermissionKeys.CanCreateCustomerQuotation)]
    public async Task<IResult> CreateQuotation([FromRoute] Guid id, [FromBody] CreateCustomerQuotationRequest request)
    {
        var userId = CurrentUserId();
        if (!userId.HasValue) return TypedResults.Unauthorized();
        var result = await repository.CreateQuotation(id, request, userId.Value);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Previews the unit price a draft quotation item would resolve to if its price is left
    /// unset - the active pricing agreement for this customer/product/packing, else the
    /// product's list price. Read-only; never writes an agreement or quotation.
    /// </summary>
    [HttpGet("{id:guid}/quotations/resolve-price")]
    [Authorize(PermissionKeys.CanCreateCustomerQuotation)]
    public async Task<IResult> ResolveQuotationUnitPrice(
        [FromRoute] Guid id, [FromQuery] Guid productId, [FromQuery] Guid productPackingId)
    {
        var result = await repository.ResolveQuotationUnitPrice(id, productId, productPackingId, DateTime.UtcNow);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    [HttpPost("quotations/{quotationId:guid}/send")]
    [Authorize(PermissionKeys.CanCreateCustomerQuotation)]
    public async Task<IResult> SendQuotation([FromRoute] Guid quotationId)
    {
        var userId = CurrentUserId();
        if (!userId.HasValue) return TypedResults.Unauthorized();
        var result = await repository.SendQuotation(quotationId, userId.Value);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Records the customer's change to a quotation already made into their customer order, as its next revision,
    /// and sends it for approval. Approval changes the customer order and flags its packing lists still on site.
    /// </summary>
    [HttpPost("quotations/{quotationId:guid}/amendments")]
    [Authorize(PermissionKeys.CanAmendCustomerQuotation)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    public async Task<IResult> AmendQuotation([FromRoute] Guid quotationId, [FromBody] AmendCustomerQuotationRequest request)
    {
        var userId = CurrentUserId();
        if (!userId.HasValue) return TypedResults.Unauthorized();
        var result = await repository.AmendQuotation(quotationId, request, userId.Value);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    [HttpPost("quotations/{quotationId:guid}/convert")]
    [Authorize(PermissionKeys.CanConvertCustomerQuotation)]
    public async Task<IResult> ConvertQuotation([FromRoute] Guid quotationId)
    {
        var userId = CurrentUserId();
        if (!userId.HasValue) return TypedResults.Unauthorized();
        var result = await repository.ConvertQuotationToProductionOrder(quotationId, userId.Value);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }
}
