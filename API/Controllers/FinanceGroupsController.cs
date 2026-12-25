using APP.Extensions;
using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using SHARED;

namespace API.Controllers;

/// <summary>Groups of companies: their companies and shares, rates, accounts, own entries and combined statements. Combined figures never open the books of a company. Preview, not official books.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/finance-ledger")]
[Tags("FinanceLedger")]
[ServiceFilter(typeof(FinanceLedgerSwitchFilter))]
public class FinanceGroupsController(FinanceGroups groups, FinanceGroupAccounts accounts, FinanceDealings dealings, FinanceGroupReports reports) : ControllerBase
{
    private Guid Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : Guid.Empty;

    private static IResult Answer<T>(Result<T> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();

    /// <summary>The groups the person belongs to. A company the person may not open has no name here.</summary>
    [HttpGet("groups")]
    [Authorize(PermissionKeys.CanViewFinanceGroups)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FinanceGroupDto>))]
    public async Task<IResult> GetFinanceGroups() => TypedResults.Ok(await groups.List(Actor));

    /// <summary>Starts a group with its parent and the accounts of the parent.</summary>
    [HttpPost("groups")]
    [Authorize(PermissionKeys.CanCreateFinanceGroup)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinanceGroup([FromBody] CreateFinanceGroupRequest request) => Answer(await groups.Create(request, Actor));

    /// <summary>Changes the name of a group.</summary>
    [HttpPut("groups/{groupId:guid}")]
    [Authorize(PermissionKeys.CanEditFinanceGroupSettings)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> EditFinanceGroup(Guid groupId, [FromBody] EditFinanceGroupRequest request) => Answer(await groups.Edit(groupId, request, Actor));

    /// <summary>Removes a group of practice companies with everything the group keeps.</summary>
    [HttpDelete("groups/{groupId:guid}")]
    [Authorize(PermissionKeys.CanDeleteFinancePracticeGroup)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> DeleteFinancePracticeGroup(Guid groupId) => Answer(await groups.Delete(groupId, Actor));

    /// <summary>People who see the combined figures, and others who could.</summary>
    [HttpGet("groups/{groupId:guid}/people")]
    [Authorize(PermissionKeys.CanAssignFinanceGroupAccess)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FinanceMemberDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceGroupPeople(Guid groupId, [FromQuery] string searchQuery = null) => Answer(await groups.People(groupId, searchQuery, Actor));

    /// <summary>Says who sees the combined figures. It opens no company.</summary>
    [HttpPut("groups/{groupId:guid}/people")]
    [Authorize(PermissionKeys.CanAssignFinanceGroupAccess)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(int))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> SetFinanceGroupPeople(Guid groupId, [FromBody] SetFinanceMembersRequest request) => Answer(await groups.SetPeople(groupId, request, Actor));

    /// <summary>Adds a company to a group.</summary>
    [HttpPost("groups/{groupId:guid}/companies")]
    [Authorize(PermissionKeys.CanAddFinanceGroupCompany)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> AddFinanceGroupCompany(Guid groupId, [FromBody] AddFinanceGroupCompanyRequest request) => Answer(await groups.AddCompany(groupId, request, Actor));

    /// <summary>Enters a bought, changed or sold share in a company.</summary>
    [HttpPost("groups/{groupId:guid}/ownership")]
    [Authorize(PermissionKeys.CanCreateFinanceGroupOwnership)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinanceOwnershipChange(Guid groupId, [FromBody] CreateFinanceOwnershipChangeRequest request) => Answer(await groups.CreateChange(groupId, request, Actor));

    /// <summary>Approves a change in ownership another person entered.</summary>
    [HttpPost("groups/{groupId:guid}/ownership/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceGroupOwnership)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceOwnershipChange(Guid groupId, Guid id) => Answer(await groups.DecideChange(groupId, id, FinanceDecision.Approved, null, Actor));

    /// <summary>Rejects a change in ownership with a reason.</summary>
    [HttpPost("groups/{groupId:guid}/ownership/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinanceGroupOwnership)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinanceOwnershipChange(Guid groupId, Guid id, [FromBody] FinanceDecisionRequest request) => Answer(await groups.DecideChange(groupId, id, FinanceDecision.Rejected, request, Actor));

    /// <summary>The rates a group translates other books with.</summary>
    [HttpGet("groups/{groupId:guid}/rates")]
    [Authorize(PermissionKeys.CanViewFinanceGroupRates)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceGroupRateDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceGroupRates(Guid groupId, [FromQuery] FinanceDecision? status = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) => Answer(await groups.Rates(groupId, status, page, pageSize, Actor));

    /// <summary>Enters the rate of a day or the average of a month.</summary>
    [HttpPost("groups/{groupId:guid}/rates")]
    [Authorize(PermissionKeys.CanCreateFinanceGroupRate)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinanceGroupRate(Guid groupId, [FromBody] CreateFinanceGroupRateRequest request) => Answer(await groups.CreateRate(groupId, request, Actor));

    /// <summary>Approves a group rate another person entered.</summary>
    [HttpPost("groups/{groupId:guid}/rates/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceGroupRate)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceGroupRate(Guid groupId, Guid id) => Answer(await groups.DecideRate(groupId, id, FinanceDecision.Approved, null, Actor));

    /// <summary>Rejects a group rate with a reason.</summary>
    [HttpPost("groups/{groupId:guid}/rates/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinanceGroupRate)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinanceGroupRate(Guid groupId, Guid id, [FromBody] FinanceDecisionRequest request) => Answer(await groups.DecideRate(groupId, id, FinanceDecision.Rejected, request, Actor));

    /// <summary>Which currencies had very high inflation, by year.</summary>
    [HttpGet("groups/{groupId:guid}/inflation")]
    [Authorize(PermissionKeys.CanViewFinanceGroupRates)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FinanceGroupInflationDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceGroupInflation(Guid groupId) => Answer(await groups.Inflation(groupId, Actor));

    /// <summary>Records whether a currency had very high inflation in a year.</summary>
    [HttpPut("groups/{groupId:guid}/inflation")]
    [Authorize(PermissionKeys.CanDecideFinanceGroupInflation)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> SetFinanceGroupInflation(Guid groupId, [FromBody] SetFinanceGroupInflationRequest request) => Answer(await groups.SetInflation(groupId, request, Actor));

    /// <summary>The accounts of the combined statements.</summary>
    [HttpGet("groups/{groupId:guid}/accounts")]
    [Authorize(PermissionKeys.CanViewFinanceGroupAccounts)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FinanceGroupAccountDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceGroupAccounts(Guid groupId) => Answer(await accounts.List(groupId, Actor));

    /// <summary>Adds a group account.</summary>
    [HttpPost("groups/{groupId:guid}/accounts")]
    [Authorize(PermissionKeys.CanCreateFinanceGroupAccount)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinanceGroupAccount(Guid groupId, [FromBody] CreateFinanceGroupAccountRequest request) => Answer(await accounts.Create(groupId, request, Actor));

    /// <summary>Changes the name or the place of a group account.</summary>
    [HttpPut("groups/{groupId:guid}/accounts/{id:guid}")]
    [Authorize(PermissionKeys.CanEditFinanceGroupAccount)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> EditFinanceGroupAccount(Guid groupId, Guid id, [FromBody] EditFinanceGroupAccountRequest request) => Answer(await accounts.Edit(groupId, id, request, Actor));

    /// <summary>To which group account each account of a company belongs. Only for people of that company.</summary>
    [HttpGet("groups/{groupId:guid}/companies/{companyId:guid}/account-matches")]
    [Authorize(PermissionKeys.CanViewFinanceGroupAccounts)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FinanceGroupAccountMatchDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceGroupAccountMatches(Guid groupId, Guid companyId) => Answer(await accounts.Matches(groupId, companyId, Actor));

    /// <summary>Matches accounts of a company to group accounts.</summary>
    [HttpPut("groups/{groupId:guid}/companies/{companyId:guid}/account-matches")]
    [Authorize(PermissionKeys.CanEditFinanceGroupAccountMatches)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(int))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> SetFinanceGroupAccountMatches(Guid groupId, Guid companyId, [FromBody] SetFinanceGroupAccountMatchesRequest request) => Answer(await accounts.SetMatches(groupId, companyId, request, Actor));

    /// <summary>What the companies owe each other, from the books of each.</summary>
    [HttpGet("groups/{groupId:guid}/balances")]
    [Authorize(PermissionKeys.CanViewFinanceGroupBalances)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FinanceGroupBalanceDto>))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceGroupBalances(Guid groupId, [FromQuery, BindRequired] DateOnly asOf) => Answer(await dealings.Balances(groupId, asOf, Actor));

    /// <summary>The entries in the own book of the group.</summary>
    [HttpGet("groups/{groupId:guid}/entries")]
    [Authorize(PermissionKeys.CanViewFinanceGroupEntries)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceGroupEntryDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceGroupEntries(Guid groupId, [FromQuery] FinanceDecision? status = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) => Answer(await accounts.Entries(groupId, status, page, pageSize, Actor));

    /// <summary>Prepares a group entry.</summary>
    [HttpPost("groups/{groupId:guid}/entries")]
    [Authorize(PermissionKeys.CanCreateFinanceGroupEntry)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinanceGroupEntry(Guid groupId, [FromBody] CreateFinanceGroupEntryRequest request) => Answer(await accounts.CreateEntry(groupId, request, Actor));

    /// <summary>Approves a group entry another person prepared.</summary>
    [HttpPost("groups/{groupId:guid}/entries/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceGroupEntry)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceGroupEntry(Guid groupId, Guid id) => Answer(await accounts.DecideEntry(groupId, id, FinanceDecision.Approved, null, Actor));

    /// <summary>Rejects a group entry with a reason.</summary>
    [HttpPost("groups/{groupId:guid}/entries/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinanceGroupEntry)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinanceGroupEntry(Guid groupId, Guid id, [FromBody] FinanceDecisionRequest request) => Answer(await accounts.DecideEntry(groupId, id, FinanceDecision.Rejected, request, Actor));

    /// <summary>The combined statements, worked out now. Companies the person may not open are one sum.</summary>
    [HttpGet("groups/{groupId:guid}/statements")]
    [Authorize(PermissionKeys.CanViewFinanceGroupStatements)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceGroupReportDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceGroupStatements(Guid groupId, [FromQuery, BindRequired] DateOnly from, [FromQuery, BindRequired] DateOnly to) => Answer(await reports.Statements(groupId, from, to, Actor));

    /// <summary>The saved versions of the combined statements.</summary>
    [HttpGet("groups/{groupId:guid}/reports")]
    [Authorize(PermissionKeys.CanViewFinanceGroupStatements)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FinanceGroupReportSummaryDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceGroupReports(Guid groupId) => Answer(await reports.List(groupId, Actor));

    /// <summary>One saved version, as it was.</summary>
    [HttpGet("groups/{groupId:guid}/reports/{id:guid}")]
    [Authorize(PermissionKeys.CanViewFinanceGroupStatements)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceGroupReportDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceGroupReport(Guid groupId, Guid id) => Answer(await reports.Get(groupId, id, Actor));

    /// <summary>Saves the figures of now as a version to publish.</summary>
    [HttpPost("groups/{groupId:guid}/reports")]
    [Authorize(PermissionKeys.CanPrepareFinanceGroupReport)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> PrepareFinanceGroupReport(Guid groupId, [FromBody] PrepareFinanceGroupReportRequest request) => Answer(await reports.Prepare(groupId, request, Actor));

    /// <summary>Publishes a version another person prepared.</summary>
    [HttpPost("groups/{groupId:guid}/reports/{id:guid}/publish")]
    [Authorize(PermissionKeys.CanPublishFinanceGroupReport)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> PublishFinanceGroupReport(Guid groupId, Guid id) => Answer(await reports.Decide(groupId, id, FinanceDecision.Approved, null, Actor));

    /// <summary>Rejects a prepared version with a reason.</summary>
    [HttpPost("groups/{groupId:guid}/reports/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinanceGroupReport)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinanceGroupReport(Guid groupId, Guid id, [FromBody] FinanceDecisionRequest request) => Answer(await reports.Decide(groupId, id, FinanceDecision.Rejected, request, Actor));

    /// <summary>A copy of the combined statements or of a saved version, with the person and the notice.</summary>
    [HttpGet("groups/{groupId:guid}/statements/export")]
    [Authorize(PermissionKeys.CanExportFinanceGroupStatements)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceGroupExportDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> ExportFinanceGroupStatements(Guid groupId, [FromQuery, BindRequired] DateOnly from, [FromQuery, BindRequired] DateOnly to, [FromQuery] Guid? reportId = null) => Answer(await reports.Export(groupId, reportId, from, to, Actor));
}
