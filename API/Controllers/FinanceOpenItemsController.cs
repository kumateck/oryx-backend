using APP.Extensions;
using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using SHARED;

namespace API.Controllers;

/// <summary>What customers owe and suppliers are owed, the matching of payments with documents, and the names behind them. Preview, not official books.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/finance-ledger")]
[Tags("FinanceLedger")]
[ServiceFilter(typeof(FinanceLedgerSwitchFilter))]
public class FinanceOpenItemsController(FinanceOpenItems items, FinanceParties parties) : ControllerBase
{
    private Guid Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : Guid.Empty;

    private static IResult Answer<T>(Result<T> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();

    /// <summary>What suppliers and other creditors are owed on a day, or what suppliers owe back on claims, by how late it is.</summary>
    [HttpGet("companies/{companyId:guid}/payables/ageing")]
    [Authorize(PermissionKeys.CanViewFinancePayableItems)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceAgeingDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinancePayablesAgeing(Guid companyId, [FromQuery, BindRequired] DateOnly asOf, [FromQuery] bool claims = false) =>
        Answer(await items.Ageing(companyId, claims ? FinanceItemArea.Claims : FinanceItemArea.Suppliers, asOf, Actor));

    [HttpGet("companies/{companyId:guid}/payables")]
    [Authorize(PermissionKeys.CanViewFinancePayableItems)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceOpenItemDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinancePayables(Guid companyId, [FromQuery, BindRequired] DateOnly asOf, [FromQuery] Guid? partyId = null, [FromQuery] bool unnamed = false,
        [FromQuery] bool settledToo = false, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, [FromQuery] bool claims = false, [FromQuery] Guid? matchWith = null) =>
        Answer(await items.Items(companyId, claims ? FinanceItemArea.Claims : FinanceItemArea.Suppliers, asOf, partyId, unnamed, settledToo, page, pageSize, Actor, matchWith));

    [HttpGet("companies/{companyId:guid}/payables/{id:guid}/matches")]
    [Authorize(PermissionKeys.CanViewFinancePayableItems)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FinanceItemMatchDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinancePayableMatches(Guid companyId, Guid id) =>
        Answer(await items.Matches(companyId, id, false, Actor));

    /// <summary>What customers owe on a day, by how late it is.</summary>
    [HttpGet("companies/{companyId:guid}/receivables/ageing")]
    [Authorize(PermissionKeys.CanViewFinanceReceivableItems)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceAgeingDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceReceivablesAgeing(Guid companyId, [FromQuery, BindRequired] DateOnly asOf) =>
        Answer(await items.Ageing(companyId, FinanceItemArea.Customers, asOf, Actor));

    [HttpGet("companies/{companyId:guid}/receivables")]
    [Authorize(PermissionKeys.CanViewFinanceReceivableItems)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceOpenItemDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceReceivables(Guid companyId, [FromQuery, BindRequired] DateOnly asOf, [FromQuery] Guid? partyId = null, [FromQuery] bool unnamed = false,
        [FromQuery] bool settledToo = false, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, [FromQuery] Guid? matchWith = null) =>
        Answer(await items.Items(companyId, FinanceItemArea.Customers, asOf, partyId, unnamed, settledToo, page, pageSize, Actor, matchWith));

    [HttpGet("companies/{companyId:guid}/receivables/{id:guid}/matches")]
    [Authorize(PermissionKeys.CanViewFinanceReceivableItems)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FinanceItemMatchDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceReceivableMatches(Guid companyId, Guid id) =>
        Answer(await items.Matches(companyId, id, true, Actor));

    /// <summary>What a match would do. Nothing is saved.</summary>
    [HttpPost("companies/{companyId:guid}/matches/preview")]
    [Authorize(PermissionKeys.CanAllocateFinancePayment)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceMatchPreviewDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> PreviewFinanceMatch(Guid companyId, [FromBody] MatchFinanceItemsRequest request) =>
        Answer(await items.Preview(companyId, request, Actor));

    /// <summary>Sets payments and credits against bills, invoices or claims of one name.</summary>
    [HttpPost("companies/{companyId:guid}/matches")]
    [Authorize(PermissionKeys.CanAllocateFinancePayment)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> MatchFinanceItems(Guid companyId, [FromBody] MatchFinanceItemsRequest request) =>
        Answer(await items.Match(companyId, request, Actor));

    [HttpPost("companies/{companyId:guid}/matches/{id:guid}/undo")]
    [Authorize(PermissionKeys.CanReverseFinanceAllocation)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> UndoFinanceMatch(Guid companyId, Guid id, [FromBody] UndoFinanceMatchRequest request) =>
        Answer(await items.Undo(companyId, id, request, Actor));

    [HttpGet("companies/{companyId:guid}/parties")]
    [Authorize(PermissionKeys.CanViewFinanceParties)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinancePartyDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceParties(Guid companyId, [FromQuery] string searchQuery = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) =>
        Answer(await parties.List(companyId, searchQuery, page, pageSize, Actor));

    [HttpPost("companies/{companyId:guid}/parties")]
    [Authorize(PermissionKeys.CanCreateFinanceParty)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinanceParty(Guid companyId, [FromBody] CreateFinancePartyRequest request) =>
        Answer(await parties.Create(companyId, request, Actor));

    [HttpPut("companies/{companyId:guid}/parties/{id:guid}")]
    [Authorize(PermissionKeys.CanEditFinanceParty)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> EditFinanceParty(Guid companyId, Guid id, [FromBody] EditFinancePartyRequest request) =>
        Answer(await parties.Edit(companyId, id, request, Actor));
}
