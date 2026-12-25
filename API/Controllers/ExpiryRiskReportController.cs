using APP.Extensions;
using APP.Services.Inventory;
using APP.Utils;
using DOMAIN.Entities.Reports;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers;

[ApiController]
[Route("api/v{version:apiVersion}/report/expiry-risk")]
[Tags("Report")]
public class ExpiryRiskReportController(ExpiryRisk risk) : ControllerBase
{
    /// <summary>
    /// Stock that expired or expires within a year, its cost, and what will probably be left of it at the rate it is used. It covers the
    /// person's own department, or every department with CanViewExpiryAcrossDepartments.
    /// </summary>
    [HttpGet]
    [Authorize(PermissionKeys.CanViewExpiryRiskReport)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(ExpiryRiskReportDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IResult> GetExpiryRiskReport([FromQuery] ExpiryRiskFilter filter)
    {
        if (!Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor)) return TypedResults.Unauthorized();
        var result = await risk.Get(filter, actor);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }
}
