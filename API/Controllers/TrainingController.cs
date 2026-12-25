using API.Authorization;
using APP.Extensions;
using APP.IRepository;
using APP.Services.Ehs;
using APP.Utils;
using DOMAIN.Entities.Ehs;
using DOMAIN.Entities.StaffTraining;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers;

[ApiController]
[Route("api/v{version:apiVersion}/training")]
[Authorize]
public class TrainingController(ITrainingRepository repository, EhsFiles files) : ControllerBase
{
    /// <summary>Lists every skill with the production steps that need it.</summary>
    [HttpGet("skills")]
    [Authorize(PermissionKeys.CanViewSkills)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<SkillDto>))]
    public async Task<IResult> GetSkills()
    {
        var result = await repository.GetSkills();
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Lists skills by name, for recording training and for staffing needs.</summary>
    [HttpGet("skills/options")]
    [AnyPermission(PermissionKeys.CanViewTrainingRecords, PermissionKeys.CanCreateTrainingRecord, PermissionKeys.CanCreateStaffingNeed, PermissionKeys.CanEditStaffingNeed)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<SkillOptionDto>))]
    public async Task<IResult> GetSkillOptions()
    {
        var result = await repository.GetSkillOptions();
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Lists the production steps a skill can be needed for.</summary>
    [HttpGet("operations")]
    [AnyPermission(PermissionKeys.CanCreateSkill, PermissionKeys.CanEditSkill)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<NamedItemDto>))]
    public async Task<IResult> GetOperations()
    {
        var result = await repository.GetOperations();
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Creates a skill.</summary>
    [HttpPost("skills")]
    [Authorize(PermissionKeys.CanCreateSkill)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> CreateSkill([FromBody] SaveSkillRequest request)
    {
        var result = await repository.CreateSkill(request);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Changes a skill. Training already recorded keeps its last valid day.</summary>
    [HttpPut("skills/{id:guid}")]
    [Authorize(PermissionKeys.CanEditSkill)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> UpdateSkill([FromRoute] Guid id, [FromBody] SaveSkillRequest request)
    {
        var result = await repository.UpdateSkill(id, request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Deletes a skill nobody was trained in and no staffing need asks for.</summary>
    [HttpDelete("skills/{id:guid}")]
    [Authorize(PermissionKeys.CanDeleteSkill)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> DeleteSkill([FromRoute] Guid id)
    {
        if (!Guid.TryParse(HttpContext.Items["Sub"] as string, out var userId)) return TypedResults.Unauthorized();

        var result = await repository.DeleteSkill(id, userId);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Lists training records, newest first.</summary>
    [HttpGet("records")]
    [Authorize(PermissionKeys.CanViewTrainingRecords)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<TrainingRecordDto>>))]
    public async Task<IResult> GetTrainingRecords([FromQuery] int page = 1, [FromQuery] int pageSize = 10, [FromQuery] string searchQuery = null,
        [FromQuery] Guid? skillId = null, [FromQuery] Guid? departmentId = null, [FromQuery] TrainingState? state = null)
    {
        var result = await repository.GetRecords(page, pageSize, searchQuery, skillId, departmentId, state);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Lists the active people of a department by name, for recording who was trained.</summary>
    [HttpGet("trainees")]
    [Authorize(PermissionKeys.CanCreateTrainingRecord)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<TraineeDto>))]
    public async Task<IResult> GetTrainees([FromQuery] Guid departmentId)
    {
        var result = await repository.GetTrainees(departmentId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Records one training for everyone who took it, and returns the new records. Files are added to them afterwards.</summary>
    [HttpPost("records")]
    [Authorize(PermissionKeys.CanCreateTrainingRecord)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<Guid>))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateTrainingRecords([FromBody] CreateTrainingRecordsRequest request)
    {
        var result = await repository.CreateRecords(request);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Adds the certificate or another document to a training record that is not withdrawn. It is private and stays with the record.</summary>
    [HttpPost("records/{id:guid}/files")]
    [Authorize(PermissionKeys.CanCreateTrainingRecord)]
    [RequestSizeLimit(EhsFiles.Largest + 65536)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(EhsFileDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> AddTrainingRecordFile([FromRoute] Guid id, IFormFile file)
    {
        if (!Guid.TryParse(HttpContext.Items["Sub"] as string, out var userId)) return TypedResults.Unauthorized();

        var result = await files.Add(EhsFileOwner.TrainingRecord, id, file, false, userId, key: PermissionKeys.CanCreateTrainingRecord);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Opens a document of a training record.</summary>
    [HttpGet("files/{id:guid}")]
    [Authorize(PermissionKeys.CanViewTrainingRecords)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(IFormFile))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetTrainingRecordFile([FromRoute] Guid id)
    {
        if (!Guid.TryParse(HttpContext.Items["Sub"] as string, out var userId)) return TypedResults.Unauthorized();

        var file = await files.Open(id, userId, PermissionKeys.CanViewTrainingRecords);
        if (file.IsFailure) return file.ToProblemDetails();
        // The browser must not guess another type from the content, and shared caches must not keep it.
        Response.Headers.XContentTypeOptions = "nosniff";
        Response.Headers.CacheControl = "private, no-store";
        return TypedResults.File(file.Value.File, file.Value.ContentType, file.Value.Name);
    }

    /// <summary>Withdraws a training record with a reason. It stays in the list and no longer counts.</summary>
    [HttpPut("records/{id:guid}/withdraw")]
    [Authorize(PermissionKeys.CanWithdrawTrainingRecord)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> WithdrawTrainingRecord([FromRoute] Guid id, [FromBody] WithdrawTrainingRecordRequest request)
    {
        var result = await repository.WithdrawRecord(id, request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }
}
