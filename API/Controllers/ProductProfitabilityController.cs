using APP.Extensions;
using APP.Services.Kpis;
using APP.Utils;
using DOMAIN.Entities.Reports.Kpis;
using DOMAIN.Entities.Reports.Profitability;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers;

/// <summary>What each product of a finance company earned.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/report/product-profitability")]
[Tags("Report")]
public class ProductProfitabilityController(ProductProfitability profitability) : ControllerBase
{
    private Guid Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : Guid.Empty;

    /// <summary>The finance companies this person can choose: those they are a member of.</summary>
    [HttpGet("companies")]
    [Authorize(PermissionKeys.CanViewProductProfitabilityReport)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<ProductProfitCompanyDto>))]
    public async Task<IResult> GetProductProfitabilityCompanies() => TypedResults.Ok(await profitability.Companies(Actor));

    /// <summary>Sales, actual cost and profit of each product for whole months, beside an earlier period.</summary>
    [HttpGet("{companyId:guid}")]
    [Authorize(PermissionKeys.CanViewProductProfitabilityReport)]
    [ServiceFilter(typeof(FinanceLedgerSwitchFilter))]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(ProductProfitabilityDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetProductProfitability(Guid companyId, [FromQuery] KpiQuery query)
    {
        var result = await profitability.Get(companyId, query, Actor);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }
}
