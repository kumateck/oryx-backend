using APP.Extensions;
using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using SHARED;

namespace API.Controllers;

/// <summary>Dealings of a company with other companies of its group. Both sides are posted together, when the other company accepts. Preview, not official books.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/finance-ledger")]
[Tags("FinanceLedger")]
[ServiceFilter(typeof(FinanceLedgerSwitchFilter))]
public class FinanceDealingsController(FinanceDealings dealings) : ControllerBase
{
    private Guid Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : Guid.Empty;

    private static IResult Answer<T>(Result<T> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();

    /// <summary>The dealings of a company with others of its group.</summary>
    [HttpGet("companies/{companyId:guid}/group-dealings")]
    [Authorize(PermissionKeys.CanViewFinanceGroupDealings)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceDealingSummaryDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceDealings(Guid companyId, [FromQuery] FinanceDealingStatus? status = null, [FromQuery] FinanceDealingKind? kind = null, [FromQuery] string searchQuery = null, [FromQuery] bool open = false, [FromQuery] Guid? otherCompanyId = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) => Answer(await dealings.List(companyId, status, kind, searchQuery, page, pageSize, Actor, open, otherCompanyId));

    /// <summary>One dealing with its batches, what settled it, and the entries of this company.</summary>
    [HttpGet("companies/{companyId:guid}/group-dealings/{id:guid}")]
    [Authorize(PermissionKeys.CanViewFinanceGroupDealings)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceDealingDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceDealing(Guid companyId, Guid id) => Answer(await dealings.Get(companyId, id, Actor));

    /// <summary>The names of the other companies of the group.</summary>
    [HttpGet("companies/{companyId:guid}/group-dealings/partners")]
    [Authorize(PermissionKeys.CanViewFinanceGroupDealings)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FinanceDealingPartnerDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceDealingPartners(Guid companyId) => Answer(await dealings.Partners(companyId, Actor));

    /// <summary>The batches of this company that can be sold.</summary>
    [HttpGet("companies/{companyId:guid}/group-dealings/stock")]
    [Authorize(PermissionKeys.CanCreateFinanceGroupDealing)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceDealingStockDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceDealingStock(Guid companyId, [FromQuery] string searchQuery = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) => Answer(await dealings.Stock(companyId, searchQuery, page, pageSize, Actor));

    /// <summary>Prepares a dealing with another company of the group.</summary>
    [HttpPost("companies/{companyId:guid}/group-dealings")]
    [Authorize(PermissionKeys.CanCreateFinanceGroupDealing)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinanceDealing(Guid companyId, [FromBody] CreateFinanceDealingRequest request) => Answer(await dealings.Create(companyId, request, Actor));

    /// <summary>Approves a dealing another person prepared and sends it to the other company.</summary>
    [HttpPost("companies/{companyId:guid}/group-dealings/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceGroupDealing)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceDealing(Guid companyId, Guid id, [FromBody] FinanceDealingStepRequest request) => Answer(await dealings.Approve(companyId, id, request, Actor));

    /// <summary>Accepts a dealing from the other company, which posts it in both books.</summary>
    [HttpPost("companies/{companyId:guid}/group-dealings/{id:guid}/accept")]
    [Authorize(PermissionKeys.CanAcceptFinanceGroupDealing)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> AcceptFinanceDealing(Guid companyId, Guid id, [FromBody] AcceptFinanceDealingRequest request) => Answer(await dealings.Accept(companyId, id, request, Actor));

    /// <summary>Sends a dealing back with a reason.</summary>
    [HttpPost("companies/{companyId:guid}/group-dealings/{id:guid}/dispute")]
    [Authorize(PermissionKeys.CanDisputeFinanceGroupDealing)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> DisputeFinanceDealing(Guid companyId, Guid id, [FromBody] FinanceDealingStepRequest request) => Answer(await dealings.Dispute(companyId, id, request, Actor));

    /// <summary>Explains a disputed dealing and sends it again.</summary>
    [HttpPost("companies/{companyId:guid}/group-dealings/{id:guid}/answer")]
    [Authorize(PermissionKeys.CanCreateFinanceGroupDealing)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> AnswerFinanceDealing(Guid companyId, Guid id, [FromBody] FinanceDealingStepRequest request) => Answer(await dealings.Answer(companyId, id, request, Actor));

    /// <summary>Withdraws a dealing the other company has not accepted.</summary>
    [HttpPost("companies/{companyId:guid}/group-dealings/{id:guid}/withdraw")]
    [Authorize(PermissionKeys.CanWithdrawFinanceGroupDealing)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> WithdrawFinanceDealing(Guid companyId, Guid id, [FromBody] FinanceDealingStepRequest request) => Answer(await dealings.Withdraw(companyId, id, request, Actor));

    /// <summary>Asks the other company to cancel an accepted dealing.</summary>
    [HttpPost("companies/{companyId:guid}/group-dealings/{id:guid}/cancellation")]
    [Authorize(PermissionKeys.CanRequestFinanceGroupDealingCancellation)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RequestFinanceDealingCancellation(Guid companyId, Guid id, [FromBody] CancelFinanceDealingRequest request) => Answer(await dealings.AskCancellation(companyId, id, request, Actor));

    /// <summary>Agrees to a cancellation, which takes both sides back, or refuses it.</summary>
    [HttpPost("companies/{companyId:guid}/group-dealings/{id:guid}/cancellation/answer")]
    [Authorize(PermissionKeys.CanAcceptFinanceGroupDealingCancellation)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> AnswerFinanceDealingCancellation(Guid companyId, Guid id, [FromBody] AnswerFinanceDealingCancellationRequest request) => Answer(await dealings.AnswerCancellation(companyId, id, request, Actor));
}
