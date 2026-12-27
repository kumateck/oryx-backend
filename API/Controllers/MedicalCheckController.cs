using APP.Extensions;
using APP.IRepository;
using APP.Utils;
using Asp.Versioning;
using DOMAIN.Entities.MedicalChecks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SHARED.Services.Identity;

namespace API.Controllers;

[ApiController]
[ApiVersion(1)]
[Route("api/v{version:apiVersion}/medical-checks")]
[Authorize]
public class MedicalCheckController(IMedicalCheckRepository repository, ICurrentUserService currentUser) : ControllerBase
{
    /// <summary>Lists the people who need a medical check now or soon.</summary>
    [HttpGet("due")]
    [Authorize(PermissionKeys.CanViewMedicalChecks)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<MedicalDueDto>>))]
    public async Task<IResult> GetMedicalChecksDue([FromQuery] MedicalDueState? state = null, [FromQuery] string searchQuery = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 10)
    {
        if (currentUser.UserId is not { } me) return TypedResults.Unauthorized();
        var result = await repository.GetDue(state, searchQuery, page, pageSize, me);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Lists recorded medical checks.</summary>
    [HttpGet]
    [Authorize(PermissionKeys.CanViewMedicalChecks)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<MedicalCheckDto>>))]
    public async Task<IResult> GetMedicalChecks([FromQuery] string searchQuery = null, [FromQuery] Guid? employeeId = null, [FromQuery] MedicalResult? result = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 10)
    {
        if (currentUser.UserId is not { } me) return TypedResults.Unauthorized();
        var checks = await repository.GetChecks(searchQuery, employeeId, result, page, pageSize, me);
        return checks.IsSuccess ? TypedResults.Ok(checks.Value) : checks.ToProblemDetails();
    }

    /// <summary>Returns the people and the kinds of check for the form.</summary>
    [HttpGet("options")]
    [Authorize(PermissionKeys.CanRecordMedicalCheck)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(MedicalCheckOptionsDto))]
    public async Task<IResult> GetMedicalCheckOptions()
    {
        if (currentUser.UserId is not { } me) return TypedResults.Unauthorized();
        var result = await repository.GetOptions(me);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Records the result of a check.</summary>
    [HttpPost]
    [Authorize(PermissionKeys.CanRecordMedicalCheck)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RecordMedicalCheck([FromBody] CreateMedicalCheckRequest request)
    {
        if (currentUser.UserId is not { } me) return TypedResults.Unauthorized();
        var result = await repository.Record(request, me);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Corrects a recorded check.</summary>
    [HttpPut("{id:guid}")]
    [Authorize(PermissionKeys.CanEditMedicalCheck)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> UpdateMedicalCheck([FromRoute] Guid id, [FromBody] SaveMedicalCheckRequest request)
    {
        if (currentUser.UserId is not { } me) return TypedResults.Unauthorized();
        var result = await repository.Update(id, request, me);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Deletes a check recorded by mistake.</summary>
    [HttpDelete("{id:guid}")]
    [Authorize(PermissionKeys.CanDeleteMedicalCheck)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> DeleteMedicalCheck([FromRoute] Guid id)
    {
        if (currentUser.UserId is not { } me) return TypedResults.Unauthorized();
        var result = await repository.Delete(id, me);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }
}

[ApiController]
[ApiVersion(1)]
[Route("api/v{version:apiVersion}/medical-check-types")]
[Authorize]
public class MedicalCheckTypeController(IMedicalCheckRepository repository, ICurrentUserService currentUser) : ControllerBase
{
    /// <summary>Lists the kinds of medical check and who needs them.</summary>
    [HttpGet]
    [Authorize(PermissionKeys.CanViewMedicalCheckTypes)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(MedicalCheckTypesDto))]
    public async Task<IResult> GetMedicalCheckTypes()
    {
        var result = await repository.GetTypes();
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Adds a kind of medical check.</summary>
    [HttpPost]
    [Authorize(PermissionKeys.CanCreateMedicalCheckType)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateMedicalCheckType([FromBody] SaveMedicalCheckTypeRequest request)
    {
        if (currentUser.UserId is not { } me) return TypedResults.Unauthorized();
        var result = await repository.CreateType(request, me);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Changes a kind of medical check.</summary>
    [HttpPut("{id:guid}")]
    [Authorize(PermissionKeys.CanEditMedicalCheckType)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> UpdateMedicalCheckType([FromRoute] Guid id, [FromBody] SaveMedicalCheckTypeRequest request)
    {
        if (currentUser.UserId is not { } me) return TypedResults.Unauthorized();
        var result = await repository.UpdateType(id, request, me);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Deletes a kind of medical check that was never used.</summary>
    [HttpDelete("{id:guid}")]
    [Authorize(PermissionKeys.CanDeleteMedicalCheckType)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> DeleteMedicalCheckType([FromRoute] Guid id)
    {
        if (currentUser.UserId is not { } me) return TypedResults.Unauthorized();
        var result = await repository.DeleteType(id, me);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }
}
