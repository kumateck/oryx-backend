using APP.Extensions;
using APP.Services.FinishedGoods;
using APP.Utils;
using DOMAIN.Entities.FinishedGoods;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SHARED;

namespace API.Controllers;

/// <summary>Packs one customer passed to another and told us about.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/customer-stock-transfers")]
[Tags("FinishedGoods")]
public class CustomerStockTransferController(CustomerStockTransfers transfers) : ControllerBase
{
    [HttpGet]
    [Authorize(PermissionKeys.CanViewCustomerStockTransfers)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<CustomerStockTransferDto>>))]
    public async Task<IResult> GetCustomerStockTransfers([FromQuery] Guid? customerId = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, [FromQuery] string searchQuery = null) =>
        TypedResults.Ok(await transfers.List(customerId, page, pageSize, searchQuery));

    /// <summary>The customers who have packs of a batch now, by batch number.</summary>
    [HttpGet("holdings")]
    [Authorize(PermissionKeys.CanLogCustomerStockTransfer)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<CustomerHoldingDto>))]
    public async Task<IResult> GetCustomerHoldings([FromQuery] string searchQuery = null) => TypedResults.Ok(await transfers.Holdings(searchQuery));

    /// <summary>Customers the packs can go to, searched by name.</summary>
    [HttpGet("customers")]
    [Authorize(PermissionKeys.CanLogCustomerStockTransfer)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<TransferCustomerDto>))]
    public async Task<IResult> GetTransferCustomers([FromQuery] string searchQuery = null) => TypedResults.Ok(await transfers.Customers(searchQuery));

    [HttpPost]
    [Authorize(PermissionKeys.CanLogCustomerStockTransfer)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> LogCustomerStockTransfer([FromBody] LogCustomerStockTransferRequest request)
    {
        var result = await transfers.Log(request);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }
}
