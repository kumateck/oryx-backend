using APP.Extensions;
using API.Authorization;
using DOMAIN.Entities.Materials;
using APP.IRepository;
using APP.Utils;
using DOMAIN.Entities.Materials.StockMigrations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SHARED.Services.Identity;

namespace API.Controllers;

/// <summary>
/// Opening-stock migration: upload a department's stock count, check and correct it row by row, then
/// approve it to replace the department's storage stock.
/// </summary>
[ApiController]
[Route("api/v{version:apiVersion}/stock-migrations")]
[Authorize(PermissionKeys.CanViewOpeningBalances)]
// A shared approval can open one pending draft for review. Corrections remain within the original department scope.
public class StockMigrationController(IStockMigrationRepository repository, ICurrentUserService user) : ControllerBase
{
    /// <summary>Preview missing links and storage defaults for one material kind in a draft.</summary>
    [HttpGet("{id:guid}/material-links/{kind}", Name = "PreviewStockMigrationMaterialLinks")]
    [Authorize(PermissionKeys.CanCorrectOpeningBalances)]
    [MaterialKindPermission(PermissionKeys.CanLinkRawMaterials, PermissionKeys.CanLinkPackagingMaterials)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<StockMigrationMaterialLinkDto>))]
    public async Task<IResult> PreviewMaterialLinks(Guid id, MaterialKind kind)
    {
        if (Actor() is not { } actor) return TypedResults.Unauthorized();
        if (await Refusal(id) is { } refused) return refused;
        var result = await repository.PreviewMaterialLinks(id, kind, actor);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Create only still-missing draft links, preserving existing links, then recheck rows. No stock is posted.</summary>
    [HttpPost("{id:guid}/material-links/{kind}", Name = "CreateStockMigrationMaterialLinks")]
    [Authorize(PermissionKeys.CanCorrectOpeningBalances)]
    [MaterialKindPermission(PermissionKeys.CanLinkRawMaterials, PermissionKeys.CanLinkPackagingMaterials)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(StockMigrationMaterialLinksResult))]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateMaterialLinks(Guid id, MaterialKind kind, [FromBody] CreateStockMigrationMaterialLinksRequest request)
    {
        if (Actor() is not { } actor) return TypedResults.Unauthorized();
        if (await Refusal(id) is { } refused) return refused;
        var result = await repository.CreateMaterialLinks(id, kind, request, actor);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Save an additive migration top-up from the existing stock workbook format. No stock is posted.</summary>
    [HttpPost("top-ups/upload")]
    [Authorize(PermissionKeys.CanUploadOpeningBalances)]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> UploadTopUp(IFormFile file, [FromQuery] Guid departmentId,
        [FromQuery, System.ComponentModel.DataAnnotations.Required, System.ComponentModel.DataAnnotations.StringLength(2000)] string reason,
        [FromQuery] string massUnit = "mg", [FromQuery] string volumeUnit = "ml")
    {
        if (Actor() is not { } actor) return TypedResults.Unauthorized();
        if (!MayActFor(departmentId)) return TypedResults.Forbid();
        var result = await repository.UploadTopUp(file, departmentId, massUnit, volumeUnit, reason, actor);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Save a list of manually entered migration top-up rows as one draft.</summary>
    [HttpPost("top-ups")]
    [Authorize(PermissionKeys.CanUploadOpeningBalances)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> CreateTopUp([FromBody] CreateStockTopUpRequest request)
    {
        if (Actor() is not { } actor) return TypedResults.Unauthorized();
        if (!MayActFor(request.DepartmentId)) return TypedResults.Forbid();
        var result = await repository.CreateTopUp(request, actor);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Reads a stock-count workbook into a draft migration. Every tab with a material code and quantity
    /// column is read. Nothing changes in the stock until the migration is approved.
    /// </summary>
    /// <param name="file">The workbook.</param>
    /// <param name="departmentId">The department whose stores the stock belongs to.</param>
    /// <param name="massUnit">The unit the sheet's weights are written in: kg, g or mg.</param>
    /// <param name="volumeUnit">The unit the sheet's liquids are written in: L or ml.</param>
    [HttpPost]
    [Authorize(PermissionKeys.CanUploadOpeningBalances)]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> Upload(IFormFile file, [FromQuery] Guid departmentId, [FromQuery] string massUnit = "kg", [FromQuery] string volumeUnit = "L")
    {
        if (Actor() is not { } actor)
            return TypedResults.Unauthorized();
        if (!MayActFor(departmentId))
            return TypedResults.Forbid();
        var result = await repository.Upload(file, departmentId, massUnit, volumeUnit, actor);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Lists stock migrations, newest first.</summary>
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<StockMigrationDto>))]
    public async Task<IResult> List([FromQuery] Guid? departmentId)
    {
        if (user.DepartmentId is { } own)
        {
            if (departmentId.HasValue && departmentId != own)
                return TypedResults.Forbid();
            departmentId = own;
        }
        var result = await repository.List(departmentId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>A migration with its row counts and the department's stores and shelves.</summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(StockMigrationDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [Authorize(PermissionKeys.CanViewOpeningBalances)]
    public async Task<IResult> Get(Guid id)
    {
        if (await Refusal(id, approval: true) is { } refused)
            return refused;
        var result = await repository.Get(id);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>The migration's rows, filtered by status, tab or search text.</summary>
    [HttpGet("{id:guid}/lines")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<StockMigrationLineDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [Authorize(PermissionKeys.CanViewOpeningBalances)]
    public async Task<IResult> GetLines(Guid id, [FromQuery] StockMigrationLineFilter filter)
    {
        if (await Refusal(id, approval: true) is { } refused)
            return refused;
        var result = await repository.GetLines(id, filter);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Corrects one row; every row is checked again.</summary>
    [HttpPut("{id:guid}/lines/{lineId:guid}")]
    [Authorize(PermissionKeys.CanCorrectOpeningBalances)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> UpdateLine(Guid id, Guid lineId, [FromBody] UpdateStockMigrationLineRequest request)
    {
        if (await Refusal(id) is { } refused)
            return refused;
        var result = await repository.UpdateLine(id, lineId, request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Sets the shelf of, or leaves out, many rows at once.</summary>
    [HttpPut("{id:guid}/lines")]
    [Authorize(PermissionKeys.CanCorrectOpeningBalances)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> BulkUpdate(Guid id, [FromBody] BulkUpdateStockMigrationLinesRequest request)
    {
        if (await Refusal(id) is { } refused)
            return refused;
        var result = await repository.BulkUpdate(id, request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Changes the units the sheet's quantities are read in.</summary>
    [HttpPut("{id:guid}/units")]
    [Authorize(PermissionKeys.CanCorrectOpeningBalances)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> UpdateUnits(Guid id, [FromBody] UpdateStockMigrationUnitsRequest request)
    {
        if (await Refusal(id) is { } refused)
            return refused;
        var result = await repository.UpdateUnits(id, request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Checks every row again, for example after adding a missing shelf or material.</summary>
    [HttpPost("{id:guid}/recheck")]
    [Authorize(PermissionKeys.CanCorrectOpeningBalances)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IResult> Recheck(Guid id)
    {
        if (await Refusal(id) is { } refused)
            return refused;
        var result = await repository.Recheck(id);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Each material's storage stock now against what the migration leaves.</summary>
    [HttpGet("{id:guid}/comparison")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<StockMigrationComparisonDto>))]
    [Authorize(PermissionKeys.CanViewOpeningBalances)]
    public async Task<IResult> Comparison(Guid id)
    {
        if (await Refusal(id, approval: true) is { } refused)
            return refused;
        var result = await repository.Comparison(id);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Writes off the department's current storage stock of the kinds in the sheet and loads the checked
    /// rows in its place. Refused while any row is blocked.
    /// </summary>
    [HttpPost("{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveOpeningBalances)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> Approve(Guid id)
    {
        if (Actor() is not { } actor)
            return TypedResults.Unauthorized();
        if (await Refusal(id, approval: true) is { } refused)
            return refused;
        var result = await repository.Approve(id, actor);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Discards a migration that has not been approved.</summary>
    [HttpDelete("{id:guid}")]
    [Authorize(PermissionKeys.CanCorrectOpeningBalances)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> Discard(Guid id)
    {
        if (await Refusal(id) is { } refused)
            return refused;
        var result = await repository.Discard(id);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    private bool MayActFor(Guid departmentId) => user.DepartmentId is not { } own || own == departmentId;

    /// <summary>Not found, or forbidden when the migration belongs to another department; null when the user may go on.</summary>
    private async Task<IResult> Refusal(Guid id, bool approval = false) =>
        await repository.DepartmentOf(id) is not { } department ? TypedResults.NotFound()
        : MayActFor(department) || approval && Actor() is { } actor && await repository.AssignedForApproval(id, actor) ? null
        : TypedResults.Forbid();

    private Guid? Actor() => Guid.TryParse(HttpContext.Items["Sub"] as string, out var id) ? id : null;
}
