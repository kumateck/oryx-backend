using API.Authorization;
using APP.Extensions;
using APP.IRepository;
using APP.Utils;
using DOMAIN.Entities.Invoices;
using DOMAIN.Entities.ProductionOrders;
using DOMAIN.Entities.ProformaInvoices;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers;

[ApiController]
[Route("api/v{Version:apiVersion}/production-orders")]
[Authorize]
public class ProductionOrderController(IProductionOrderRepository repository) : ControllerBase
{
    // ----------------------------
    // Production Order Endpoints
    // ----------------------------

    /// <summary>
    /// Creates a production order
    /// </summary>
    [HttpPost]
    [Authorize(PermissionKeys.CanCreateOrders)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> CreateProductionOrder(
        [FromBody] CreateProductionOrderRequest request
    )
    {
        var result = await repository.CreateProductionOrder(request);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a paginated list of customer orders, with every product.
    /// </summary>
    [HttpGet]
    [AnyPermission("CanViewOrder")]
    [ProducesResponseType(
        StatusCodes.Status200OK,
        Type = typeof(Paginateable<IEnumerable<ProductionOrderDto>>)
    )]
    public async Task<IResult> GetProductionOrders(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] string searchQuery = null,
        [FromQuery] ProductionOrderStatus? status = null
    )
    {
        var result = await repository.GetProductionOrders(page, pageSize, searchQuery, status);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a production order by its ID.
    /// </summary>
    [HttpGet("{id:guid}")]
    [AnyPermission("CanViewOrder", "CanViewPayrollRuns", "CanViewPendingApprovals", "CanViewPerformanceReviews", "CanViewShipmentDiscrepancy", "CanViewStockDiscrepancy")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(ProductionOrderDetailDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetProductionOrder([FromRoute] Guid id)
    {
        var result = await repository.GetProductionOrder(id);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Updates a production order by its ID.
    /// </summary>
    [HttpPut("{id:guid}")]
    [Authorize(PermissionKeys.CanEditOrder)]
    [ProducesResponseType(StatusCodes.Status204NoContent, Type = typeof(ProductionOrderDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> UpdateProductionOrder(
        [FromRoute] Guid id,
        [FromBody] CreateProductionOrderRequest request
    )
    {
        var result = await repository.UpdateProductionOrder(id, request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Deletes a production order by its ID.
    /// </summary>
    [HttpDelete("{id:guid}")]
    [Authorize(PermissionKeys.CanDeleteOrder)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> DeleteProductionOrder([FromRoute] Guid id)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.DeleteProductionOrder(id, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    // ----------------------------
    // Proforma Invoice Endpoints
    // ----------------------------

    /// <summary>
    /// Creates a proforma invoice.
    /// </summary>
    [HttpPost("proforma-invoice")]
    [Authorize(PermissionKeys.CanGenerateProformaInvoice)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> CreateProformaInvoice([FromBody] CreateProformaInvoice request)
    {
        var result = await repository.CreateProformaInvoice(request);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Sends the proforma invoice to the customer
    /// </summary>
    [HttpPost("proforma-invoice/{proformaInvoiceId:guid}/customer")]
    [Authorize(PermissionKeys.CanSendProformaInvoice)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> SendProformaInvoiceToCustomer([FromRoute] Guid proformaInvoiceId)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.SendProformaInvoiceToCustomer(
            proformaInvoiceId,
            Guid.Parse(userId)
        );
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a paginated list of proforma invoices.
    /// </summary>
    [HttpGet("proforma-invoice")]
    [AnyPermission("CanViewInvoice", "CanViewPackingList", "CanViewProformaInvoice")]
    [ProducesResponseType(
        StatusCodes.Status200OK,
        Type = typeof(Paginateable<IEnumerable<ProformaInvoiceDto>>)
    )]
    public async Task<IResult> GetProformaInvoices(
        [FromQuery] ProformaInvoiceStatus? proformaInvoiceStatus,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] string searchQuery = null,
        [FromQuery] bool? approved = null
    )
    {
        var result = await repository.GetProformaInvoices(
            page,
            pageSize,
            searchQuery,
            proformaInvoiceStatus,
            approved
        );
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a proforma invoice by its ID.
    /// </summary>
    [HttpGet("proforma-invoice/{proformaInvoiceId:guid}")]
    [AnyPermission("CanViewInvoice", "CanViewPackingList", "CanViewPayrollRuns", "CanViewPendingApprovals", "CanViewPerformanceReviews", "CanViewProformaInvoice", "CanViewShipmentDiscrepancy", "CanViewStockDiscrepancy")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(ProformaInvoiceDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetProformaInvoice([FromRoute] Guid proformaInvoiceId)
    {
        var result = await repository.GetProformaInvoice(proformaInvoiceId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Updates a proforma invoice by its ID.
    /// </summary>
    [HttpPut("proforma-invoice/{id:guid}")]
    [Authorize(PermissionKeys.CanGenerateProformaInvoice)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> UpdateProformaInvoice(
        [FromRoute] Guid id,
        [FromBody] CreateProformaInvoice request
    )
    {
        var result = await repository.UpdateProformaInvoice(id, request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Deletes a proforma invoice by its ID.
    /// </summary>
    [HttpDelete("proforma-invoice/{id:guid}")]
    [Authorize(PermissionKeys.CanDeleteProformaInvoice)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> DeleteProformaInvoice([FromRoute] Guid id)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.DeleteProformaInvoice(id, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    // ----------------------------
    // Invoice Endpoints
    // ----------------------------

    /// <summary>
    /// Creates an invoice.
    /// </summary>
    [HttpPost("invoice")]
    [Authorize(PermissionKeys.CanCreateInvoice)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> CreateInvoice([FromBody] CreateInvoice request)
    {
        var result = await repository.CreateInvoice(request);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Gets a paginated list of invoices.
    /// </summary>
    [HttpGet("invoice")]
    [Authorize(PermissionKeys.CanViewInvoice)]
    [ProducesResponseType(
        StatusCodes.Status200OK,
        Type = typeof(Paginateable<IEnumerable<InvoiceDto>>)
    )]
    public async Task<IResult> GetInvoices(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] string searchQuery = null
    )
    {
        var result = await repository.GetInvoices(page, pageSize, searchQuery);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Gets an invoice by ID.
    /// </summary>
    [HttpGet("invoice/{id:guid}")]
    [Authorize(PermissionKeys.CanViewInvoice)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(InvoiceDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetInvoice([FromRoute] Guid id)
    {
        var result = await repository.GetInvoice(id);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Updates an invoice.
    /// </summary>
    [HttpPut("invoice/{id:guid}")]
    [Authorize(PermissionKeys.CanCreateInvoice)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> UpdateInvoice([FromRoute] Guid id, [FromBody] CreateInvoice request)
    {
        var result = await repository.UpdateInvoice(id, request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Deletes an invoice.
    /// </summary>
    [HttpDelete("invoice/{id:guid}")]
    [Authorize(PermissionKeys.CanDeleteInvoice)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> DeleteInvoice([FromRoute] Guid id)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.DeleteInvoice(id, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    // ----------------------------
    // Allocation & Delivery Endpoints
    // ----------------------------

    /// <summary>
    /// Allocates stock to a production order
    /// </summary>
    [HttpPost("allocate")]
    [Authorize(PermissionKeys.CanGeneratePackingList)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> AllocateProductionOrder(
        [FromBody] AllocateProductionOrderRequest request
    )
    {
        var result = await repository.CreateProductOrderAllocation(request);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Builds packing lists from a received transfer note for the customer it was made for, filling that
    /// customer's open orders for the product, earliest first. Returns the packing lists made.
    /// </summary>
    [HttpPost("allocate/from-transfer-note/{transferNoteId:guid}")]
    [Authorize(PermissionKeys.CanGeneratePackingList)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<Guid>))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GeneratePackingListsFromTransferNote(
        [FromRoute] Guid transferNoteId,
        [FromBody] GeneratePackingListFromTransferNoteRequest request
    )
    {
        var result = await repository.GeneratePackingListsFromTransferNote(transferNoteId, request ?? new());
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Changes a packing list until it is in a commercial transaction; changing a submitted list starts its approval again
    /// </summary>
    [HttpPut("allocate/{allocateProductionOrderId:guid}")]
    [Authorize(PermissionKeys.CanEditPackingList)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> UpdateProductionOrderAllocation(
        [FromRoute] Guid allocateProductionOrderId,
        [FromBody] AllocateProductionOrderRequest request
    )
    {
        var result = await repository.UpdateProductOrderAllocation(allocateProductionOrderId, request, Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : null);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// The customer's open requests (CPOs) for one department, for the New Customer Packing List dialog: each
    /// requested product with the packs still requested, what the store can pack, and its batches earliest expiry first
    /// </summary>
    [HttpGet("allocate/requests")]
    [Authorize(PermissionKeys.CanGeneratePackingList)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<APP.Services.FinishedGoods.PackingListRequestDto>))]
    public async Task<IResult> GetPackingListRequests(
        [FromServices] APP.Services.FinishedGoods.PackingListRequests requests,
        [FromQuery] Guid customerId,
        [FromQuery] Guid departmentId,
        [FromQuery] Guid? packingListId = null
    ) => TypedResults.Ok(await requests.For(customerId, departmentId, packingListId));

    /// <summary>
    /// Get product allocations
    /// </summary>
    [HttpGet("allocate")]
    [AnyPermission("CanViewInvoice", "CanViewPackingList", "CanViewProformaInvoice")]
    [ProducesResponseType(
        StatusCodes.Status200OK,
        Type = typeof(Paginateable<List<AllocateProductionOrderDto>>)
    )]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> GetProductAllocations(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] string searchQuery = null,
        [FromQuery] Guid? productionOrderId = null,
        [FromQuery] bool? approved = null,
        [FromQuery] Guid? customerId = null,
        [FromQuery] Guid? departmentId = null
    )
    {
        var result = await repository.GetProductAllocations(
            approved,
            page,
            pageSize,
            searchQuery,
            productionOrderId,
            customerId,
            departmentId
        );
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Get product allocation by id
    /// </summary>
    [HttpGet("allocate/{allocateProductionOrderId}")]
    [AnyPermission("CanViewInvoice", "CanViewPackingList", "CanViewPayrollRuns", "CanViewPendingApprovals", "CanViewPerformanceReviews", "CanViewProformaInvoice", "CanViewShipmentDiscrepancy", "CanViewStockDiscrepancy")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(AllocateProductionOrderDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> GetAllocatedProduct([FromRoute] Guid allocateProductionOrderId)
    {
        var result = await repository.GetProductAllocation(allocateProductionOrderId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Mark a production order as delivered
    /// </summary>
    [HttpPut("deliver/{allocateProductionOrderId:guid}")]
    [Authorize(PermissionKeys.CanDeliverFinishedGoods)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> MarkProductAllocationAsDelivered(
        [FromRoute] Guid allocateProductionOrderId
    )
    {
        var result = await repository.MarkAllocationProductionOrderAsDelivered(
            allocateProductionOrderId
        );
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    // ----------------------------
    // New Waybill & Loading Endpoints
    // ----------------------------

    /// <summary>
    /// Marks a production order allocation as loaded.
    /// </summary>
    [HttpPut("load/{allocateProductionOrderId:guid}")]
    [Authorize(PermissionKeys.CanLoadFinishedGoods)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> MarkAllocationProductionOrderAsLoaded(
        [FromRoute] Guid allocateProductionOrderId
    )
    {
        var result = await repository.MarkAllocationProductionOrderAsLoaded(
            allocateProductionOrderId
        );
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Creates a waybill from a production order.
    /// </summary>
    [HttpPost("{allocateProductionOrderId:guid}/waybill")]
    [Authorize(PermissionKeys.CanCreateWaybillForFgw)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> CreateWaybillFromProductionOrder(
        [FromBody] CreateProductionOrderWaybill request,
        [FromRoute] Guid allocateProductionOrderId
    )
    {
        var result = await repository.CreateWaybillFromProductionOrder(
            request,
            allocateProductionOrderId
        );
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a paginated list of production order waybills.
    /// </summary>
    [HttpGet("waybill")]
    [AnyPermission("CanViewWaybillForFgw")]
    [ProducesResponseType(
        StatusCodes.Status200OK,
        Type = typeof(Paginateable<IEnumerable<ProductionOrderWaybillDto>>)
    )]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> GetProductionOrderWaybills(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] string searchQuery = null,
        [FromQuery] Guid? allocateProductionOrderId = null
    )
    {
        var result = await repository.GetProductionOrderWaybills(
            page,
            pageSize,
            searchQuery,
            allocateProductionOrderId
        );
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a production order waybill by its ID.
    /// </summary>
    [HttpGet("waybill/{productionOrderWaybillId:guid}")]
    [AnyPermission("CanViewWaybillForFgw")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(ProductionOrderWaybillDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetProductionOrderWaybill([FromRoute] Guid productionOrderWaybillId)
    {
        var result = await repository.GetProductionOrderWaybill(productionOrderWaybillId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Sends a waybill to the customer.
    /// </summary>
    [HttpPost("waybill/{allocateProductionOrderId:guid}/customer")]
    [Authorize(PermissionKeys.CanSendWaybillToCustomer)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> SendWaybillToCustomer([FromRoute] Guid allocateProductionOrderId)
    {
        var result = await repository.SendWaybillToCustomer(allocateProductionOrderId);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }
}
