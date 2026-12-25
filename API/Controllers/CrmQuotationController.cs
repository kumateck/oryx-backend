using APP.Extensions;
using APP.Services.Crm;
using APP.Utils;
using API.Authorization;
using DOMAIN.Entities.Customers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SHARED;

namespace API.Controllers;

/// <summary>CRM: Customer Quotations & Orders, Create Quotation and Production Orders, as the process document lays them out.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/crm")]
[Tags("CRM")]
public class CrmQuotationController(CrmQuotationService quotations, CrmProductionOrders productionOrders) : ControllerBase
{
    /// <summary>Customer Quotations & Orders, newest first; pass a customer for that customer's quotations.</summary>
    [HttpGet("quotations")]
    [Authorize(PermissionKeys.CanViewCustomerQuotations)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<CrmQuotationRowDto>>))]
    public async Task<IResult> GetCrmQuotations([FromQuery] Guid? customerId = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20,
        [FromQuery] string searchQuery = null) => TypedResults.Ok(await quotations.List(customerId, page, pageSize, searchQuery));

    /// <summary>One quotation with its lines, its production orders and its holds.</summary>
    [HttpGet("quotations/{id:guid}")]
    [Authorize(PermissionKeys.CanViewCustomerQuotations)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(CrmQuotationDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetCrmQuotation([FromRoute] Guid id) => Answer(await quotations.Get(id));

    /// <summary>Create Quotation: "Save as Draft", or "Submit & generate production orders" (which also needs ConvertCustomerQuotation).</summary>
    [HttpPost("quotations")]
    [Authorize(PermissionKeys.CanCreateCustomerQuotation)]
    [ProducesResponseType(StatusCodes.Status201Created, Type = typeof(CrmQuotationRowDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> CreateCrmQuotation([FromBody] SaveCrmQuotationRequest request) => Created(await quotations.Create(request));

    /// <summary>
    /// Edit Quotation. A draft needs CreateCustomerQuotation (and ConvertCustomerQuotation to submit it); a submitted quotation
    /// needs CanAmendCustomerQuotation and changes its customer order and production orders. The service checks the key the case needs.
    /// </summary>
    [HttpPut("quotations/{id:guid}")]
    [AnyPermission(PermissionKeys.CanCreateCustomerQuotation, PermissionKeys.CanAmendCustomerQuotation)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(CrmQuotationRowDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> UpdateCrmQuotation([FromRoute] Guid id, [FromBody] SaveCrmQuotationRequest request) => Answer(await quotations.Update(id, request));

    /// <summary>Copy / Duplicate to draft.</summary>
    [HttpPost("quotations/{id:guid}/copy")]
    [Authorize(PermissionKeys.CanCreateCustomerQuotation)]
    [ProducesResponseType(StatusCodes.Status201Created, Type = typeof(CrmQuotationRowDto))]
    public async Task<IResult> CopyCrmQuotation([FromRoute] Guid id) => Created(await quotations.Copy(id));

    /// <summary>Delete a draft quotation.</summary>
    [HttpDelete("quotations/{id:guid}")]
    [Authorize(PermissionKeys.CanDeleteCustomerQuotation)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> DeleteCrmQuotation([FromRoute] Guid id) => NoContent(await quotations.Delete(id));

    /// <summary>Hold a quotation, with a note.</summary>
    [HttpPost("quotations/{id:guid}/hold")]
    [Authorize(PermissionKeys.CanHoldCustomerQuotation)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IResult> HoldCrmQuotation([FromRoute] Guid id, [FromBody] CrmQuotationNoteRequest request) => NoContent(await quotations.Hold(id, request));

    /// <summary>Release a held quotation, with a note.</summary>
    [HttpPost("quotations/{id:guid}/release")]
    [Authorize(PermissionKeys.CanHoldCustomerQuotation)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IResult> ReleaseCrmQuotation([FromRoute] Guid id, [FromBody] CrmQuotationNoteRequest request) => NoContent(await quotations.Release(id, request));

    /// <summary>
    /// CRM Production Orders, company-wide: one row per product with each customer's request, the standard yield and the
    /// suggested batches. One department, or all departments when none is given.
    /// </summary>
    [HttpGet("production-orders")]
    [Authorize(PermissionKeys.CanViewOrder)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<CrmProductionProductDto>))]
    public async Task<IResult> GetCrmProductionOrders([FromQuery] Guid? departmentId = null) => TypedResults.Ok(await productionOrders.ForCompany(departmentId));

    /// <summary>Production Planning's Production Orders: the same rows, for the signed-in user's production department only.</summary>
    [HttpGet("production-orders/my-department")]
    [Authorize(PermissionKeys.CanViewOrder)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<CrmProductionProductDto>))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> GetMyDepartmentProductionOrders() => Answer(await productionOrders.ForOwnDepartment());

    private static IResult Answer<T>(Result<T> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    private static IResult Created<T>(Result<T> result) => result.IsSuccess ? TypedResults.Created((string)null, result.Value) : result.ToProblemDetails();
    private static IResult NoContent(Result result) => result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
}
