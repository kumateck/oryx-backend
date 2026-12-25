using API.Authorization;
using APP.Extensions;
using APP.IRepository;
using APP.Utils;
using DOMAIN.Entities.StepSigning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers;

[ApiController]
[Route("api/v{version:apiVersion}/step-signing")]
[Authorize]
public class StepSigningController(IStepSigningRepository repository) : ControllerBase
{
    /// <summary>Returns what happens when someone off shift or untrained signs a batch step.</summary>
    [HttpGet("rules")]
    [Authorize(PermissionKeys.CanViewStepSigningRules)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(StepSigningRulesDto))]
    public async Task<IResult> GetStepSigningRules()
    {
        var result = await repository.GetRules();
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Changes the check for every production department.</summary>
    [HttpPut("rules")]
    [Authorize(PermissionKeys.CanManageStepSigningRules)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> UpdateStepSigningRules([FromBody] StepSigningRulesDto request)
    {
        var result = await repository.UpdateRules(request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Lists steps signed with a reason and requests for an exception, those waiting first.</summary>
    [HttpGet("exceptions")]
    [Authorize(PermissionKeys.CanViewStepExceptions)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<StepExceptionDto>>))]
    public async Task<IResult> GetStepExceptions([FromQuery] int page = 1, [FromQuery] int pageSize = 10, [FromQuery] StepExceptionStatus? status = null)
    {
        var result = await repository.GetExceptions(page, pageSize, status);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Asks for an exception for the signed-in person. Anyone who may sign steps may ask.</summary>
    [HttpPost("exceptions")]
    [AnyPermission(PermissionKeys.CanUpdateProductionStep, PermissionKeys.CanRecordFinalPacking, PermissionKeys.CanCreateFgtn,
        PermissionKeys.CanRecordRawMaterialReconciliation, PermissionKeys.CanConfirmRawMaterialReconciliation)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RequestStepException([FromBody] RequestStepExceptionRequest request)
    {
        var result = await repository.RequestException(request);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Lets the person sign the step once within a day. Never the person who asked.</summary>
    [HttpPut("exceptions/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveStepException)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveStepException([FromRoute] Guid id, [FromBody] StepExceptionDecisionRequest request)
    {
        var result = await repository.ApproveException(id, request?.Comment);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Refuses an exception with a reason.</summary>
    [HttpPut("exceptions/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanApproveStepException)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectStepException([FromRoute] Guid id, [FromBody] StepExceptionDecisionRequest request)
    {
        var result = await repository.RejectException(id, request?.Comment);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }
}
