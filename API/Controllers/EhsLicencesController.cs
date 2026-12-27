using API.Authorization;
using APP.Extensions;
using APP.Services.Ehs;
using APP.Utils;
using DOMAIN.Entities.Ehs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SHARED;

namespace API.Controllers;

/// <summary>The licences and permits the company holds, with their terms. They are not permits to work.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/ehs/licences")]
[Tags("Ehs")]
public class EhsLicencesController(EhsLicences licences, EhsComplianceViews views) : ControllerBase
{
    private Guid Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : Guid.Empty;

    private static IResult Answer<T>(Result<T> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    private static IResult Done<T>(Result<T> result) => result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();

    /// <summary>The licences with their status, which is worked out now. What ends first comes first.</summary>
    [HttpGet]
    [Authorize(PermissionKeys.CanViewEhsLicences)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<EhsLicenceLineDto>>))]
    public async Task<IResult> GetEhsLicences([FromQuery] EhsLicenceQuery query) => Answer(await views.Licences(query, Actor));

    /// <summary>The sites, regulations in force, governing bodies and people to choose from.</summary>
    [HttpGet("options")]
    [AnyPermission(PermissionKeys.CanViewEhsLicences, PermissionKeys.CanCreateEhsLicence, PermissionKeys.CanEditEhsLicence)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(EhsLicenceOptionsDto))]
    public async Task<IResult> GetEhsLicenceOptions() => Answer(await views.LicenceOptions());

    /// <summary>One licence with all its terms and their files.</summary>
    [HttpGet("{id:guid}")]
    [Authorize(PermissionKeys.CanViewEhsLicences)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(EhsLicenceDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetEhsLicence(Guid id) => Answer(await views.Licence(id, Actor));

    /// <summary>Who changed what, the newest first.</summary>
    [HttpGet("{id:guid}/history")]
    [Authorize(PermissionKeys.CanViewEhsLicences)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<EhsHistoryDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetEhsLicenceHistory(Guid id) => Answer(await views.LicenceHistory(id, Actor));

    /// <summary>Adds a licence. Its terms are recorded afterwards.</summary>
    [HttpPost]
    [Authorize(PermissionKeys.CanCreateEhsLicence)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateEhsLicence([FromBody] SaveEhsLicenceRequest request) => Answer(await licences.Add(request, Actor));

    /// <summary>Changes a licence that is still needed.</summary>
    [HttpPut("{id:guid}")]
    [Authorize(PermissionKeys.CanEditEhsLicence)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> UpdateEhsLicence(Guid id, [FromBody] UpdateEhsLicenceRequest request) => Done(await licences.Save(id, request, Actor));

    /// <summary>Ends a licence the company no longer needs, with a reason, and cancels its unfinished actions.</summary>
    [HttpPut("{id:guid}/end")]
    [Authorize(PermissionKeys.CanEditEhsLicence)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> EndEhsLicence(Guid id, [FromBody] EhsReasonRequest request) => Done(await licences.End(id, request, Actor));

    /// <summary>Marks an ended licence as needed again, with a reason.</summary>
    [HttpPut("{id:guid}/resume")]
    [Authorize(PermissionKeys.CanEditEhsLicence)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ResumeEhsLicence(Guid id, [FromBody] EhsReasonRequest request) => Done(await licences.Resume(id, request, Actor));

    /// <summary>Records a grant or renewal. Files are added to it with its ID.</summary>
    [HttpPost("{id:guid}/terms")]
    [Authorize(PermissionKeys.CanRenewEhsLicence)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> AddEhsLicenceTerm(Guid id, [FromBody] CreateEhsLicenceTermRequest request) => Answer(await licences.AddTerm(id, request, Actor));

    /// <summary>Notes that the renewal was applied for, or takes that back without a day.</summary>
    [HttpPut("{id:guid}/renewal-applied")]
    [Authorize(PermissionKeys.CanRenewEhsLicence)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> SetEhsLicenceRenewalApplied(Guid id, [FromBody] EhsRenewalAppliedRequest request) => Done(await licences.RenewalApplied(id, request, Actor));

    /// <summary>Withdraws a wrong term, with a reason. It stays visible.</summary>
    [HttpPut("{id:guid}/terms/{termId:guid}/withdraw")]
    [Authorize(PermissionKeys.CanWithdrawEhsLicenceTerm)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> WithdrawEhsLicenceTerm(Guid id, Guid termId, [FromBody] EhsReasonRequest request) => Done(await licences.Withdraw(id, termId, request, Actor));

    /// <summary>Deletes a licence without terms and actions.</summary>
    [HttpDelete("{id:guid}")]
    [Authorize(PermissionKeys.CanDeleteEhsLicence)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> DeleteEhsLicence(Guid id, [FromQuery] int version) => Done(await licences.Remove(id, version, Actor));
}
