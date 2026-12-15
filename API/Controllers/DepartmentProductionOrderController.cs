using APP.Extensions;
using APP.IRepository;
using APP.Utils;
using DOMAIN.Entities.ProductionOrders;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers;

/// <summary>
/// Department production orders: one per production department, gathering every customer's demand for its
/// products. Made from approved quotations by whoever converts quotations into orders.
/// </summary>
[ApiController]
[Route("api/v{Version:apiVersion}/department-production-orders")]
[Authorize]
public class DepartmentProductionOrderController(IProductionOrderRepository repository) : ControllerBase
{
    /// <summary>Approved quotations not yet ordered, and customer orders with products not yet on a department order.</summary>
    [HttpGet("sources")]
    [Authorize(PermissionKeys.CanConvertCustomerQuotation)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(DepartmentProductionOrderSourcesDto))]
    public async Task<IResult> GetDepartmentOrderSources()
    {
        var result = await repository.GetDepartmentOrderSources();
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>The department orders the chosen quotations and customer orders would make. Nothing is saved.</summary>
    [HttpPost("preview")]
    [Authorize(PermissionKeys.CanConvertCustomerQuotation)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<DepartmentProductionOrderDto>))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> PreviewDepartmentOrders([FromBody] GenerateDepartmentProductionOrdersRequest request)
    {
        var result = await repository.PreviewDepartmentOrders(request);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Makes the customer orders for the chosen quotations and one department order per department.</summary>
    [HttpPost]
    [Authorize(PermissionKeys.CanConvertCustomerQuotation)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(DepartmentProductionOrderGenerationDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> GenerateDepartmentOrders([FromBody] GenerateDepartmentProductionOrdersRequest request)
    {
        var userId = HttpContext.Items["Sub"] is string value && Guid.TryParse(value, out var id) ? id : (Guid?)null;
        if (!userId.HasValue) return TypedResults.Unauthorized();
        var result = await repository.GenerateDepartmentOrders(request, userId.Value);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Department orders, newest first. A production department user gets only their own department's, whatever
    /// department is asked for; others may choose a department.
    /// </summary>
    [HttpGet]
    [Authorize(PermissionKeys.CanViewOrder)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<DepartmentProductionOrderListDto>>))]
    public async Task<IResult> GetDepartmentOrders([FromQuery] int page = 1, [FromQuery] int pageSize = 20, [FromQuery] string searchQuery = null,
        [FromQuery] Guid? departmentId = null, [FromQuery] bool? fulfilled = null)
    {
        var result = await repository.GetDepartmentOrders(page, pageSize, searchQuery, departmentId, fulfilled);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>One department order, product first, each customer's demand underneath.</summary>
    [HttpGet("{id:guid}")]
    [Authorize(PermissionKeys.CanViewOrder)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(DepartmentProductionOrderDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetDepartmentOrder([FromRoute] Guid id)
    {
        var result = await repository.GetDepartmentOrder(id);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }
}
