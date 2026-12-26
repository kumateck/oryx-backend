using API.Authorization;
using APP.Extensions;
using APP.Services.Authorization;
using APP.Services.SpecificationLimits;
using DOMAIN.Entities.Forms;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SHARED;

namespace API.Controllers;

/// <summary>The acceptance limits a product or material specification sets for itself, instead of its template's.</summary>
[ApiController]
[Authorize]
[Route("api/v{version:apiVersion}")]
public sealed class SpecificationAcceptanceLimitsController(SpecificationLimitService service) : ControllerBase
{
    private Guid? Actor => Guid.TryParse(HttpContext.Items["Sub"]?.ToString(), out var actor) ? actor : null;

    [HttpGet("material-specifications/{id:guid}/acceptance-limits", Name = "GetMaterialSpecificationAcceptanceLimits")]
    [Tags("MaterialSpecification")]
    [QcDocumentPermission(QcDocument.MaterialSpecification, QcTask.ViewAcceptanceLimits)]
    [ProducesResponseType(typeof(SpecificationLimitsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetMaterial(Guid id) => Answer(await service.Get(SpecificationLimitService.Subject.Material, id));

    [HttpPut("material-specifications/{id:guid}/acceptance-limits", Name = "SaveMaterialSpecificationAcceptanceLimits")]
    [Tags("MaterialSpecification")]
    [QcDocumentPermission(QcDocument.MaterialSpecification, QcTask.EditAcceptanceLimits)]
    [ProducesResponseType(typeof(SpecificationLimitsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public Task<IResult> SaveMaterial(Guid id, SaveSpecificationLimitsRequest request) => Save(SpecificationLimitService.Subject.Material, id, request);

    [HttpGet("product-specifications/{id:guid}/acceptance-limits", Name = "GetProductSpecificationAcceptanceLimits")]
    [Tags("ProductSpecification")]
    [QcDocumentPermission(QcDocument.ProductSpecification, QcTask.ViewAcceptanceLimits)]
    [ProducesResponseType(typeof(SpecificationLimitsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetProduct(Guid id) => Answer(await service.Get(SpecificationLimitService.Subject.Product, id));

    [HttpPut("product-specifications/{id:guid}/acceptance-limits", Name = "SaveProductSpecificationAcceptanceLimits")]
    [Tags("ProductSpecification")]
    [QcDocumentPermission(QcDocument.ProductSpecification, QcTask.EditAcceptanceLimits)]
    [ProducesResponseType(typeof(SpecificationLimitsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public Task<IResult> SaveProduct(Guid id, SaveSpecificationLimitsRequest request) => Save(SpecificationLimitService.Subject.Product, id, request);

    private async Task<IResult> Save(SpecificationLimitService.Subject subject, Guid id, SaveSpecificationLimitsRequest request)
    {
        if (Actor is not { } actor) return TypedResults.Unauthorized();
        try { return Answer(await service.Save(subject, id, request, actor)); }
        catch (PostgresException error) when (error.SqlState is "40001" or "40P01") { return Changed(); }
        catch (DbUpdateException error) when (error.InnerException is PostgresException { SqlState: "40001" or "40P01" or "23505" }) { return Changed(); }
        catch (InvalidOperationException error) when (error.InnerException is DbUpdateException { InnerException: PostgresException { SqlState: "40001" or "40P01" } }) { return Changed(); }
    }

    private static IResult Answer(Result<SpecificationLimitsDto> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();

    private static IResult Changed() => Result.Failure(Error.Conflict("SpecificationLimit.Changed", "The limits changed while saving. Reload and review the current limits.")).ToProblemDetails();
}
