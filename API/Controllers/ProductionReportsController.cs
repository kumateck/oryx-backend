using APP.Extensions;
using APP.Services.Production.Reports;
using APP.Utils;
using DOMAIN.Entities.Reports.Production;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SHARED;

namespace API.Controllers;

/// <summary>Reports about production batches. Production users get their own department; others any production department, or all.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/report/production")]
[Tags("Report")]
[ProducesResponseType(StatusCodes.Status400BadRequest)]
[ProducesResponseType(StatusCodes.Status403Forbidden)]
public class ProductionReportsController(BatchYieldReport yields, PlannedOutputReport planned, PackagingUseReport packaging, BatchTimeReport times) : ControllerBase
{
    /// <summary>What packed batches gave against their expected yield, and where the difference arose.</summary>
    [HttpGet("batch-yield")]
    [Authorize(PermissionKeys.CanViewBatchYieldReport)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(BatchYieldReportDto))]
    public Task<IResult> GetBatchYieldReport([FromQuery] BatchYieldFilter filter) => Answer(actor => yields.Get(filter, actor));

    /// <summary>Batches planned to end in the period, what they were to give and what was packed.</summary>
    [HttpGet("planned-output")]
    [Authorize(PermissionKeys.CanViewPlannedOutputReport)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(PlannedOutputReportDto))]
    public Task<IResult> GetPlannedOutputReport([FromQuery] ProductionReportFilter filter) => Answer(actor => planned.Get(filter, actor));

    /// <summary>Packaging material received for packed batches, what became of it, and the store's own records beside it.</summary>
    [HttpGet("packaging-use")]
    [Authorize(PermissionKeys.CanViewPackagingUseReport)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(PackagingUseReportDto))]
    public Task<IResult> GetPackagingUseReport([FromQuery] PackagingUseFilter filter) => Answer(actor => packaging.Get(filter, actor));

    /// <summary>How long finished batches took, step by step, and which batches stand still now.</summary>
    [HttpGet("batch-time")]
    [Authorize(PermissionKeys.CanViewBatchTimeReport)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(BatchTimeReportDto))]
    public Task<IResult> GetBatchTimeReport([FromQuery] ProductionReportFilter filter) => Answer(actor => times.Get(filter, actor));

    private async Task<IResult> Answer<T>(Func<Guid, Task<Result<T>>> read)
    {
        if (!Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor)) return TypedResults.Unauthorized();
        var result = await read(actor);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }
}
