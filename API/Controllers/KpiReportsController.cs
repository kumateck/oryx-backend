using API.Authorization;
using APP.Extensions;
using APP.Services.Kpis;
using APP.Utils;
using DOMAIN.Entities.Reports.Kpis;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SHARED;

namespace API.Controllers;

/// <summary>The financial, EHS and global KPI reports.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/report/kpi-reports")]
[Tags("Report")]
public class KpiReportsController(FinancialKpis finance, EhsKpis ehs, GlobalKpis global) : ControllerBase
{
    private Guid Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : Guid.Empty;

    private static IResult Answer<T>(Result<T> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();

    /// <summary>The finance companies and sites this person can choose. It serves all three reports, so any one of their keys opens it.</summary>
    [HttpGet("choices")]
    [AnyPermission(PermissionKeys.CanViewFinancialKpiReport, PermissionKeys.CanViewEhsKpiReport, PermissionKeys.CanViewGlobalKpiReport)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(KpiChoicesDto))]
    public async Task<IResult> GetKpiReportChoices() => Answer(await global.Choices(Actor));

    /// <summary>Profitability, liquidity, working capital and debt of one finance company this person is a member of.</summary>
    [HttpGet("financial/{companyId:guid}")]
    [Authorize(PermissionKeys.CanViewFinancialKpiReport)]
    [ServiceFilter(typeof(FinanceLedgerSwitchFilter))]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(KpiReportDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinancialKpiReport(Guid companyId, [FromQuery] KpiQuery query) => Answer(await finance.Get(companyId, query, Actor));

    /// <summary>Injury rates, prevention and compliance, for one site or all. Totals only, never names.</summary>
    [HttpGet("ehs")]
    [Authorize(PermissionKeys.CanViewEhsKpiReport)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(KpiReportDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetEhsKpiReport([FromQuery] EhsKpiQuery query) => Answer(await ehs.Get(query));

    /// <summary>The whole company: finance, safety, quality, production, supply and people. The first two also need their own keys.</summary>
    [HttpGet("global")]
    [Authorize(PermissionKeys.CanViewGlobalKpiReport)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(KpiReportDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> GetGlobalKpiReport([FromQuery] GlobalKpiQuery query) => Answer(await global.Get(query, Actor));
}
