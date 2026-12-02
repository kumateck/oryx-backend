using APP.Extensions;
using APP.Repository;
using APP.Utils;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Materials.Batch;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers;

[ApiController, Route("api/v{version:apiVersion}/material-disposals"), Tags("Warehouse")]
public sealed class MaterialDisposalController(MaterialDisposalRepository repository) : ControllerBase
{

    [HttpGet("raw", Name = "ListRawMaterialDisposals")]
    [Authorize(PermissionKeys.CanViewRawMaterialDisposal)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(MaterialDisposalPage))]
    public Task<IResult> ListRaw(MaterialDisposalStatus status = MaterialDisposalStatus.Pending, int page = 1) =>
        List(MaterialKind.Raw, status, page);

    [HttpPost("raw", Name = "RequestRawMaterialDisposal")]
    [Authorize(PermissionKeys.CanRequestRawMaterialDisposal)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    public Task<IResult> RequestRaw([FromBody] RequestMaterialDisposal request) => Request(MaterialKind.Raw, request);

    [HttpPost("raw/{id:guid}/approve", Name = "ApproveRawMaterialDisposal")]
    [Authorize(PermissionKeys.CanApproveRawMaterialDisposal)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public Task<IResult> ApproveRaw(Guid id, [FromBody] MaterialDisposalEvidence evidence) =>
        Decide(MaterialKind.Raw, id, MaterialDisposalStatus.Approved, evidence);

    [HttpPost("raw/{id:guid}/reject", Name = "RejectRawMaterialDisposal")]
    [Authorize(PermissionKeys.CanRejectRawMaterialDisposal)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public Task<IResult> RejectRaw(Guid id, [FromBody] MaterialDisposalEvidence evidence) =>
        Decide(MaterialKind.Raw, id, MaterialDisposalStatus.Rejected, evidence);

    [HttpPost("raw/{id:guid}/complete", Name = "CompleteRawMaterialDisposal")]
    [Authorize(PermissionKeys.CanCompleteRawMaterialDisposal)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public Task<IResult> CompleteRaw(Guid id, [FromBody] MaterialDisposalEvidence evidence) =>
        Decide(MaterialKind.Raw, id, MaterialDisposalStatus.Disposed, evidence);

    [HttpGet("packaging", Name = "ListPackagingMaterialDisposals")]
    [Authorize(PermissionKeys.CanViewPackagingMaterialDisposal)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(MaterialDisposalPage))]
    public Task<IResult> ListPackaging(MaterialDisposalStatus status = MaterialDisposalStatus.Pending, int page = 1) =>
        List(MaterialKind.Package, status, page);

    [HttpPost("packaging", Name = "RequestPackagingMaterialDisposal")]
    [Authorize(PermissionKeys.CanRequestPackagingMaterialDisposal)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    public Task<IResult> RequestPackaging([FromBody] RequestMaterialDisposal request) => Request(MaterialKind.Package, request);

    [HttpPost("packaging/{id:guid}/approve", Name = "ApprovePackagingMaterialDisposal")]
    [Authorize(PermissionKeys.CanApprovePackagingMaterialDisposal)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public Task<IResult> ApprovePackaging(Guid id, [FromBody] MaterialDisposalEvidence evidence) =>
        Decide(MaterialKind.Package, id, MaterialDisposalStatus.Approved, evidence);

    [HttpPost("packaging/{id:guid}/reject", Name = "RejectPackagingMaterialDisposal")]
    [Authorize(PermissionKeys.CanRejectPackagingMaterialDisposal)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public Task<IResult> RejectPackaging(Guid id, [FromBody] MaterialDisposalEvidence evidence) =>
        Decide(MaterialKind.Package, id, MaterialDisposalStatus.Rejected, evidence);

    [HttpPost("packaging/{id:guid}/complete", Name = "CompletePackagingMaterialDisposal")]
    [Authorize(PermissionKeys.CanCompletePackagingMaterialDisposal)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public Task<IResult> CompletePackaging(Guid id, [FromBody] MaterialDisposalEvidence evidence) =>
        Decide(MaterialKind.Package, id, MaterialDisposalStatus.Disposed, evidence);

    private Guid? Actor() => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : null;

    private async Task<IResult> List(MaterialKind kind, MaterialDisposalStatus status, int page)
    {
        if (Actor() is not { } actor) return TypedResults.Unauthorized();
        var result = await repository.List(actor, kind, status, page);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    private async Task<IResult> Request(MaterialKind kind, RequestMaterialDisposal request)
    {
        if (Actor() is not { } actor) return TypedResults.Unauthorized();
        var result = await repository.Request(actor, kind, request);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    private async Task<IResult> Decide(MaterialKind kind, Guid id, MaterialDisposalStatus status, MaterialDisposalEvidence evidence)
    {
        if (Actor() is not { } actor) return TypedResults.Unauthorized();
        var result = await repository.Decide(actor, kind, id, status, evidence.Reason);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }
}
