using APP.Extensions;
using APP.IRepository;
using APP.Utils;
using DOMAIN.Entities.RndDocuments;
using DOMAIN.Entities.RndMaterials;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers;

/// <summary>Weighing and accounting for the stock issued to R&amp;D trials. The store issues it as an ordinary stock requisition.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/rnd/material-lots")]
[Authorize]
public class RndMaterialController(IRndMaterialService materials) : ControllerBase
{
    /// <summary>Records a weighing from an issued lot.</summary>
    [HttpPost("{lotId:guid}/weighings")]
    [Authorize(PermissionKeys.CanWeighRndMaterial)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> WeighRndMaterial(Guid lotId, [FromBody] WeighRndMaterialRequest request)
    {
        if (HttpContext.Items["Sub"] is not string userId) return TypedResults.Unauthorized();
        var result = await materials.Weigh(lotId, request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Second-person check of a weighing. Signed with the caller's password.</summary>
    [HttpPost("{lotId:guid}/weighings/{weighingId:guid}/check")]
    [Authorize(PermissionKeys.CanCheckRndWeighing)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CheckRndWeighing(Guid lotId, Guid weighingId, [FromBody] SignRndRequest request)
    {
        if (HttpContext.Items["Sub"] is not string userId) return TypedResults.Unauthorized();
        var result = await materials.CheckWeighing(lotId, weighingId, request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Accounts for what was used, returned, destroyed and lost.</summary>
    [HttpPost("{lotId:guid}/reconcile")]
    [Authorize(PermissionKeys.CanReconcileRndMaterial)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ReconcileRndMaterial(Guid lotId, [FromBody] ReconcileRndMaterialRequest request)
    {
        if (HttpContext.Items["Sub"] is not string userId) return TypedResults.Unauthorized();
        var result = await materials.Reconcile(lotId, request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }
}
