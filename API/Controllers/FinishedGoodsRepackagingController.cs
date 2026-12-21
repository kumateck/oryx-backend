using APP.Extensions;
using APP.Services.FinishedGoods;
using APP.Utils;
using DOMAIN.Entities.FinishedGoods;
using DOMAIN.Entities.Products;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SHARED;

namespace API.Controllers;

/// <summary>Damaged and unlabelled finished goods sent back to the department that made them.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/finished-goods-repackaging")]
[Tags("ProductionSchedule")]
public class FinishedGoodsRepackagingController(FinishedGoodsRepackagings repackagings) : ControllerBase
{
    /// <summary>The records, newest first. `open` keeps those still to send again (true) or finished (false).</summary>
    [HttpGet]
    [Authorize(PermissionKeys.CanViewFinishedGoodsRepackaging)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<FinishedGoodsRepackagingDto>>))]
    public async Task<IResult> GetFinishedGoodsRepackagings([FromQuery] bool? open = null, [FromQuery] Guid? departmentId = null, [FromQuery] Division? division = null,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20, [FromQuery] string searchQuery = null) =>
        TypedResults.Ok(await repackagings.List(open, departmentId, division, page, pageSize, searchQuery));

    [HttpGet("{id:guid}")]
    [Authorize(PermissionKeys.CanViewFinishedGoodsRepackaging)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinishedGoodsRepackagingDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinishedGoodsRepackaging(Guid id)
    {
        var result = await repackagings.Get(id);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }
}
