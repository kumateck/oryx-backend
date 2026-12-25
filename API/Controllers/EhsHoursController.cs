using APP.Extensions;
using APP.Services.Ehs;
using APP.Utils;
using DOMAIN.Entities.Ehs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SHARED;

namespace API.Controllers;

/// <summary>The hours worked that injury rates divide by.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/ehs/hours")]
[Tags("Ehs")]
public class EhsHoursController(EhsHoursBook book) : ControllerBase
{
    private Guid Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : Guid.Empty;

    private static IResult Answer<T>(Result<T> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();

    /// <summary>The hours of one year, by month, site and group of workers.</summary>
    [HttpGet("{year:int}")]
    [Authorize(PermissionKeys.CanViewEhsHours)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(EhsHoursYearDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> GetEhsHours(int year) => Answer(await book.Year(year));

    /// <summary>What employees clocked in a month, over all sites, to help fill in the hours.</summary>
    [HttpGet("{year:int}/{month:int}/clocked")]
    [Authorize(PermissionKeys.CanRecordEhsHours)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(EhsClockedHoursDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> GetEhsClockedHours(int year, int month) => Answer(await book.Clocked(year, month));

    /// <summary>Records the hours of a site, month and group of workers, or corrects them. Answers with the new version.</summary>
    [HttpPut]
    [Authorize(PermissionKeys.CanRecordEhsHours)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(int))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> SaveEhsHours([FromBody] SaveEhsHoursRequest request) => Answer(await book.Save(request, Actor));
}
