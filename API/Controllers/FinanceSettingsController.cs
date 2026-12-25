using APP.Extensions;
using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SHARED;

namespace API.Controllers;

/// <summary>What a company sets for itself: who needs a second person, how the month close checks, and its own close tasks.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/finance-ledger")]
[Tags("FinanceLedger")]
[ServiceFilter(typeof(FinanceLedgerSwitchFilter))]
public class FinanceSettingsController(FinanceSettings settings) : ControllerBase
{
    private Guid Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : Guid.Empty;

    private static IResult Answer<T>(Result<T> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();

    /// <summary>Every setting with its value, the company's own close tasks and the history of changes.</summary>
    [HttpGet("companies/{companyId:guid}/settings")]
    [Authorize(PermissionKeys.CanViewFinanceSettings)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceSettingsDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceSettings(Guid companyId) => Answer(await settings.Read(companyId, Actor));

    /// <summary>Asks for another value. It counts once another person approves it.</summary>
    [HttpPost("companies/{companyId:guid}/settings/changes")]
    [Authorize(PermissionKeys.CanChangeFinanceSettings)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ChangeFinanceSetting(Guid companyId, [FromBody] ChangeFinanceSettingRequest request) => Answer(await settings.Ask(companyId, request, Actor));

    /// <summary>Asks to add, change or stop a close task of the company.</summary>
    [HttpPost("companies/{companyId:guid}/settings/close-tasks")]
    [Authorize(PermissionKeys.CanChangeFinanceSettings)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ChangeFinanceCloseTask(Guid companyId, [FromBody] ChangeFinanceCloseTaskRequest request) => Answer(await settings.AskCloseTask(companyId, request, Actor));

    [HttpPost("companies/{companyId:guid}/settings/changes/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceSettings)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceSettingChange(Guid companyId, Guid id) => Answer(await settings.Decide(companyId, id, FinanceDecision.Approved, null, Actor));

    [HttpPost("companies/{companyId:guid}/settings/changes/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinanceSettings)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinanceSettingChange(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) => Answer(await settings.Decide(companyId, id, FinanceDecision.Rejected, request, Actor));
}
