using APP.Extensions;
using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using SHARED;

namespace API.Controllers;

/// <summary>Bank accounts of the company and where suppliers are paid. Every address here has a part that starts with "bank-", so the logs keep no body. Preview, not official books.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/finance-ledger")]
[Tags("FinanceLedger")]
[ServiceFilter(typeof(FinanceLedgerSwitchFilter))]
public class FinanceBankAccountsController(FinanceBankAccounts accounts, FinancePartyBankDetails details) : ControllerBase
{
    private Guid Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : Guid.Empty;

    private static IResult Answer<T>(Result<T> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();

    /// <summary>The bank accounts, with only the end of each number.</summary>
    [HttpGet("companies/{companyId:guid}/bank-accounts")]
    [Authorize(PermissionKeys.CanViewFinanceBankAccounts)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FinanceBankAccountDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceBankAccounts(Guid companyId) =>
        Answer(await accounts.List(companyId, Actor));

    [HttpGet("companies/{companyId:guid}/bank-accounts/{id:guid}/number")]
    [Authorize(PermissionKeys.CanViewFinanceBankNumbers)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceBankNumberDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceBankAccountNumber(Guid companyId, Guid id) =>
        Answer(await accounts.Number(companyId, id, Actor));

    [HttpPost("companies/{companyId:guid}/bank-accounts")]
    [Authorize(PermissionKeys.CanCreateFinanceBankAccount)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinanceBankAccount(Guid companyId, [FromBody] CreateFinanceBankAccountRequest request) =>
        Answer(await accounts.Create(companyId, request, Actor));

    /// <summary>Approves a new bank account, or new limits of one in use.</summary>
    [HttpPost("companies/{companyId:guid}/bank-accounts/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceBankAccount)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceBankAccount(Guid companyId, Guid id) =>
        Answer(await accounts.Decide(companyId, id, FinanceDecision.Approved, null, Actor));

    [HttpPost("companies/{companyId:guid}/bank-accounts/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinanceBankAccount)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinanceBankAccount(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) =>
        Answer(await accounts.Decide(companyId, id, FinanceDecision.Rejected, request, Actor));

    /// <summary>Asks for other limits. The old ones count until another person approves.</summary>
    [HttpPut("companies/{companyId:guid}/bank-accounts/{id:guid}/limits")]
    [Authorize(PermissionKeys.CanEditFinanceBankAccountLimits)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ChangeFinanceBankLimits(Guid companyId, Guid id, [FromBody] ChangeFinanceBankLimitsRequest request) =>
        Answer(await accounts.AskLimits(companyId, id, request, Actor));

    [HttpPost("companies/{companyId:guid}/bank-accounts/{id:guid}/close")]
    [Authorize(PermissionKeys.CanCloseFinanceBankAccount)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CloseFinanceBankAccount(Guid companyId, Guid id, [FromBody] FinanceVersionRequest request) =>
        Answer(await accounts.Close(companyId, id, request, Actor));

    /// <summary>Where suppliers are paid, with only the end of each number.</summary>
    [HttpGet("companies/{companyId:guid}/bank-details")]
    [Authorize(PermissionKeys.CanViewFinancePartyBankDetails)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinancePartyBankDetailDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinancePartyBankDetails(Guid companyId, [FromQuery] Guid? partyId = null, [FromQuery] FinanceDecision? status = null, [FromQuery] bool endedToo = false, [FromQuery] string searchQuery = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        Answer(await details.List(companyId, partyId, status, endedToo, searchQuery, page, pageSize, Actor));

    [HttpGet("companies/{companyId:guid}/bank-details/{id:guid}/number")]
    [Authorize(PermissionKeys.CanViewFinanceBankNumbers)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceBankNumberDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinancePartyBankNumber(Guid companyId, Guid id) =>
        Answer(await details.Number(companyId, id, Actor));

    [HttpPost("companies/{companyId:guid}/bank-details")]
    [Authorize(PermissionKeys.CanCreateFinancePartyBankDetail)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinancePartyBankDetail(Guid companyId, [FromBody] CreateFinancePartyBankDetailRequest request) =>
        Answer(await details.Create(companyId, request, Actor));

    /// <summary>Approves bank details after a call to the supplier.</summary>
    [HttpPost("companies/{companyId:guid}/bank-details/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinancePartyBankDetail)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinancePartyBankDetail(Guid companyId, Guid id, [FromBody] ApproveFinancePartyBankDetailRequest request) =>
        Answer(await details.Approve(companyId, id, request, Actor));

    [HttpPost("companies/{companyId:guid}/bank-details/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinancePartyBankDetail)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinancePartyBankDetail(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) =>
        Answer(await details.Reject(companyId, id, request, Actor));

    /// <summary>Stops the use of bank details at once.</summary>
    [HttpPost("companies/{companyId:guid}/bank-details/{id:guid}/end")]
    [Authorize(PermissionKeys.CanEndFinancePartyBankDetail)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> EndFinancePartyBankDetail(Guid companyId, Guid id, [FromBody] FinanceReasonRequest request) =>
        Answer(await details.End(companyId, id, request, Actor));
}
