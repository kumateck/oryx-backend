using APP.Extensions;
using APP.IRepository;
using APP.Utils;
using DOMAIN.Entities.RndDocuments;
using DOMAIN.Entities.RndMaterials;
using DOMAIN.Entities.RndTestRequests;
using DOMAIN.Entities.RndTrialBatches;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers;

/// <summary>Running an R&amp;D trial: stages, samples to QC, and the signed end.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/rnd/trials")]
[Authorize]
public class RndTrialController(IRndTrialService trials, IRndTestRequestService tests, IRndMaterialService materials) : ControllerBase
{
    /// <summary>The whole record of a trial: plan, formula, stages, tests, signatures and events.</summary>
    [HttpGet("{trialId:guid}")]
    [Authorize(PermissionKeys.CanViewRndTrialBatches)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(RndTrialRecordDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetRndTrial(Guid trialId)
    {
        var result = await trials.GetRecord(trialId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Changes the department whose store supplies the trial.</summary>
    [HttpPut("{trialId:guid}/department")]
    [Authorize(PermissionKeys.CanEditRndTrialBatch)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ChangeRndTrialDepartment(Guid trialId, [FromBody] ChangeRndTrialDepartmentRequest request)
    {
        if (HttpContext.Items["Sub"] is not string userId) return TypedResults.Unauthorized();
        var result = await trials.ChangeDepartment(trialId, request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Replaces the stage plan of a trial that has not started.</summary>
    [HttpPut("{trialId:guid}/plan")]
    [Authorize(PermissionKeys.CanEditRndTrialBatch)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> PlanRndTrial(Guid trialId, [FromBody] PlanRndTrialRequest request)
    {
        if (HttpContext.Items["Sub"] is not string userId) return TypedResults.Unauthorized();
        var result = await trials.Plan(trialId, request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Starts a planned trial and fixes a copy of its formula.</summary>
    [HttpPost("{trialId:guid}/start")]
    [Authorize(PermissionKeys.CanStartRndTrial)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> StartRndTrial(Guid trialId)
    {
        if (HttpContext.Items["Sub"] is not string userId) return TypedResults.Unauthorized();
        var result = await trials.Start(trialId, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Adds a stage to a running trial, or a repeat of a rejected one.</summary>
    [HttpPost("{trialId:guid}/stages")]
    [Authorize(PermissionKeys.CanRecordRndTrialStage)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> AddRndTrialStage(Guid trialId, [FromBody] AddRndTrialStageRequest request)
    {
        if (HttpContext.Items["Sub"] is not string userId) return TypedResults.Unauthorized();
        var result = await trials.AddStage(trialId, request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Starts the next stage.</summary>
    [HttpPost("{trialId:guid}/stages/{stageId:guid}/start")]
    [Authorize(PermissionKeys.CanRecordRndTrialStage)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> StartRndTrialStage(Guid trialId, Guid stageId)
    {
        if (HttpContext.Items["Sub"] is not string userId) return TypedResults.Unauthorized();
        var result = await trials.StartStage(trialId, stageId, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Completes the running stage. A stage that needs a release must have one.</summary>
    [HttpPost("{trialId:guid}/stages/{stageId:guid}/complete")]
    [Authorize(PermissionKeys.CanRecordRndTrialStage)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CompleteRndTrialStage(Guid trialId, Guid stageId, [FromBody] CompleteRndTrialStageRequest request)
    {
        if (HttpContext.Items["Sub"] is not string userId) return TypedResults.Unauthorized();
        var result = await trials.CompleteStage(trialId, stageId, request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Skips a planned stage with a reason.</summary>
    [HttpPost("{trialId:guid}/stages/{stageId:guid}/skip")]
    [Authorize(PermissionKeys.CanRecordRndTrialStage)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> SkipRndTrialStage(Guid trialId, Guid stageId, [FromBody] RndTrialReasonRequest request)
    {
        if (HttpContext.Items["Sub"] is not string userId) return TypedResults.Unauthorized();
        var result = await trials.SkipStage(trialId, stageId, request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Puts a running trial on hold.</summary>
    [HttpPost("{trialId:guid}/hold")]
    [Authorize(PermissionKeys.CanHoldRndTrial)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> HoldRndTrial(Guid trialId, [FromBody] RndTrialReasonRequest request)
    {
        if (HttpContext.Items["Sub"] is not string userId) return TypedResults.Unauthorized();
        var result = await trials.Hold(trialId, request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Resumes a trial on hold.</summary>
    [HttpPost("{trialId:guid}/resume")]
    [Authorize(PermissionKeys.CanHoldRndTrial)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ResumeRndTrial(Guid trialId)
    {
        if (HttpContext.Items["Sub"] is not string userId) return TypedResults.Unauthorized();
        var result = await trials.Resume(trialId, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Ends the trial. Signed with the caller's password.</summary>
    [HttpPost("{trialId:guid}/end")]
    [Authorize(PermissionKeys.CanEndRndTrial)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> EndRndTrial(Guid trialId, [FromBody] EndRndTrialRequest request)
    {
        if (HttpContext.Items["Sub"] is not string userId) return TypedResults.Unauthorized();
        var result = await trials.End(trialId, request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Stops the trial early. Signed with the caller's password.</summary>
    [HttpPost("{trialId:guid}/abort")]
    [Authorize(PermissionKeys.CanAbortRndTrial)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> AbortRndTrial(Guid trialId, [FromBody] AbortRndTrialRequest request)
    {
        if (HttpContext.Items["Sub"] is not string userId) return TypedResults.Unauthorized();
        var result = await trials.Abort(trialId, request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Second-person review of a closed trial record. Signed with the caller's password.</summary>
    [HttpPost("{trialId:guid}/review")]
    [Authorize(PermissionKeys.CanReviewRndTrialRecord)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ReviewRndTrialRecord(Guid trialId, [FromBody] ReviewRndTrialRecordRequest request)
    {
        if (HttpContext.Items["Sub"] is not string userId) return TypedResults.Unauthorized();
        var result = await trials.ReviewRecord(trialId, request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Sends a sample from the running stage to QC.</summary>
    [HttpPost("{trialId:guid}/test-requests")]
    [Authorize(PermissionKeys.CanRequestRndTest)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateRndTestRequest(Guid trialId, [FromBody] CreateRndTestRequest request)
    {
        if (HttpContext.Items["Sub"] is not string userId) return TypedResults.Unauthorized();
        var result = await tests.Create(trialId, request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Chooses the procedure a planned trial follows.</summary>
    [HttpPut("{trialId:guid}/procedure")]
    [Authorize(PermissionKeys.CanEditRndTrialBatch)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ChooseRndTrialProcedure(Guid trialId, [FromBody] ChooseRndTrialProcedureRequest request)
    {
        if (HttpContext.Items["Sub"] is not string userId) return TypedResults.Unauthorized();
        var result = await trials.ChooseProcedure(trialId, request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Records one instruction, parameter or result on the running stage. Corrections are added, never overwritten.</summary>
    [HttpPost("{trialId:guid}/stages/{stageId:guid}/entries")]
    [Authorize(PermissionKeys.CanRecordRndTrialStage)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RecordRndStageEntry(Guid trialId, Guid stageId, [FromBody] RecordRndStageEntryRequest request)
    {
        if (HttpContext.Items["Sub"] is not string userId) return TypedResults.Unauthorized();
        var result = await trials.RecordEntry(trialId, stageId, request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Second-person check of a stage. Signed with the caller's password.</summary>
    [HttpPost("{trialId:guid}/stages/{stageId:guid}/check")]
    [Authorize(PermissionKeys.CanCheckRndTrialStage)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CheckRndTrialStage(Guid trialId, Guid stageId, [FromBody] SignRndRequest request)
    {
        if (HttpContext.Items["Sub"] is not string userId) return TypedResults.Unauthorized();
        var result = await trials.CheckStage(trialId, stageId, request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>What the trial needs of each material, what it has asked for, and what its department's store has free.</summary>
    [HttpGet("{trialId:guid}/stock")]
    [Authorize(PermissionKeys.CanRequestRndMaterial)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<RndTrialStockDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> GetRndTrialStock(Guid trialId)
    {
        var result = await materials.GetStock(trialId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Raises stock requisitions to the trial's department, one for raw and one for packaging material.</summary>
    [HttpPost("{trialId:guid}/requisitions")]
    [Authorize(PermissionKeys.CanRequestRndMaterial)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RequestRndTrialMaterials(Guid trialId, [FromBody] RequestRndMaterialsRequest request)
    {
        if (HttpContext.Items["Sub"] is not string userId) return TypedResults.Unauthorized();
        var result = await materials.Request(trialId, request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Withdraws a requisition the store has not issued. Its stock becomes free again.</summary>
    [HttpPost("{trialId:guid}/requisitions/{requisitionId:guid}/cancel")]
    [Authorize(PermissionKeys.CanRequestRndMaterial)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CancelRndTrialRequisition(Guid trialId, Guid requisitionId, [FromBody] RndTrialReasonRequest request)
    {
        if (HttpContext.Items["Sub"] is not string userId) return TypedResults.Unauthorized();
        var result = await materials.Cancel(trialId, requisitionId, request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }
}
