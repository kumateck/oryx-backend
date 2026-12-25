using APP.Extensions;
using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SHARED;

namespace API.Controllers;

/// <summary>The parts of a company that costs and income are counted for.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/finance-ledger")]
[Tags("FinanceLedger")]
[ServiceFilter(typeof(FinanceLedgerSwitchFilter))]
public class FinanceCostCentresController(FinanceCostCentres centres) : ControllerBase
{
    private Guid Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : Guid.Empty;

    private static IResult Answer<T>(Result<T> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();

    [HttpGet("companies/{companyId:guid}/cost-centres")]
    [Authorize(PermissionKeys.CanViewFinanceCostCentres)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FinanceCostCentreDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceCostCentres(Guid companyId) => Answer(await centres.List(companyId, Actor));

    /// <summary>The departments and people a cost centre can be given to.</summary>
    [HttpGet("companies/{companyId:guid}/cost-centres/choices")]
    [Authorize(PermissionKeys.CanViewFinanceCostCentres)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceCostCentreChoicesDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceCostCentreChoices(Guid companyId) => Answer(await centres.Choices(companyId, Actor));

    [HttpPost("companies/{companyId:guid}/cost-centres")]
    [Authorize(PermissionKeys.CanCreateFinanceCostCentre)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinanceCostCentre(Guid companyId, [FromBody] CreateFinanceCostCentreRequest request) => Answer(await centres.Create(companyId, request, Actor));

    [HttpPut("companies/{companyId:guid}/cost-centres/{id:guid}")]
    [Authorize(PermissionKeys.CanEditFinanceCostCentre)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> EditFinanceCostCentre(Guid companyId, Guid id, [FromBody] EditFinanceCostCentreRequest request) => Answer(await centres.Edit(companyId, id, request, Actor));
}
