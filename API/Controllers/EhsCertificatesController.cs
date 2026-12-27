using API.Authorization;
using APP.Extensions;
using APP.Services.Ehs;
using APP.Utils;
using DOMAIN.Entities.Ehs;
using DOMAIN.Entities.StaffTraining;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SHARED;

namespace API.Controllers;

/// <summary>Safety certificates of employees: HR's training records of the skills marked as such, and never any other.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/ehs")]
[Tags("Ehs")]
public class EhsCertificatesController(EhsCertificates certificates, EhsReportViews people) : ControllerBase
{
    private Guid Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : Guid.Empty;

    private static IResult Answer<T>(Result<T> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();

    /// <summary>Everybody's safety certificates, what ends soon first.</summary>
    [HttpGet("certificates")]
    [Authorize(PermissionKeys.CanViewSafetyCertificates)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<EhsCertificateDto>>))]
    public async Task<IResult> GetSafetyCertificates([FromQuery] EhsCertificateQuery query) => Answer(await certificates.List(query, Actor));

    /// <summary>The kinds of safety certificate and the departments, for filters and forms.</summary>
    [HttpGet("certificates/options")]
    [AnyPermission(PermissionKeys.CanViewSafetyCertificates, PermissionKeys.CanRecordSafetyCertificate)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(EhsCertificateOptionsDto))]
    public async Task<IResult> GetSafetyCertificateOptions() => Answer(await certificates.Options());

    /// <summary>Everybody a certificate can be recorded for, by name and department only.</summary>
    [HttpGet("certificates/people")]
    [Authorize(PermissionKeys.CanRecordSafetyCertificate)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<EhsPersonChoiceDto>))]
    public async Task<IResult> GetSafetyCertificatePeople() => Answer(await people.People());

    /// <summary>Records one safety certificate for everybody who got it, and returns the new records. Files are added to them afterwards.</summary>
    [HttpPost("certificates")]
    [Authorize(PermissionKeys.CanRecordSafetyCertificate)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<Guid>))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RecordSafetyCertificate([FromBody] CreateTrainingRecordsRequest request) => Answer(await certificates.Record(request, Actor));

    /// <summary>Withdraws a safety certificate with a reason. It stays in the list and no longer counts.</summary>
    [HttpPut("certificates/{id:guid}/withdraw")]
    [Authorize(PermissionKeys.CanWithdrawSafetyCertificate)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> WithdrawSafetyCertificate(Guid id, [FromBody] WithdrawTrainingRecordRequest request)
    {
        var result = await certificates.Withdraw(id, request, Actor);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>The safety certificates of the person who asks.</summary>
    [HttpGet("my-work/certificates")]
    [Authorize(PermissionKeys.CanViewOwnEhsWork)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<EhsOwnCertificateDto>))]
    public async Task<IResult> GetOwnSafetyCertificates() => Answer(await certificates.Own(Actor));
}
