using APP.Extensions;
using APP.IRepository;
using APP.Utils;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.StaffCases;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers;

[ApiController]
[Route("api/v{version:apiVersion}/staff-case")]
[Authorize]
public class StaffCaseController(IStaffCaseRepository repository) : ControllerBase
{
    /// <summary>Lists discipline and grievance cases, never one that names the signed-in person.</summary>
    [HttpGet]
    [Authorize(PermissionKeys.CanViewStaffCases)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<StaffCaseListDto>>))]
    public async Task<IResult> GetStaffCases([FromQuery] int page = 1, [FromQuery] int pageSize = 10, [FromQuery] string searchQuery = null, [FromQuery] StaffCaseKind? kind = null, [FromQuery] StaffCaseStatus? status = null)
    {
        var result = await repository.GetCases(page, pageSize, searchQuery, kind, status);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Returns one case with its notes, decision and appeal.</summary>
    [HttpGet("{id:guid}")]
    [Authorize(PermissionKeys.CanViewStaffCases)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(StaffCaseDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetStaffCase([FromRoute] Guid id)
    {
        var result = await repository.GetCase(id);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Lists people who work here now, to choose from.</summary>
    [HttpGet("people")]
    [Authorize(PermissionKeys.CanCreateStaffCase)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<PersonChoiceDto>))]
    public async Task<IResult> GetStaffCasePeople()
    {
        var result = await repository.GetPeople();
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Opens a case.</summary>
    [HttpPost]
    [Authorize(PermissionKeys.CanCreateStaffCase)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateStaffCase([FromBody] SaveStaffCaseRequest request)
    {
        var result = await repository.Create(request);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Corrects a case that is not decided yet.</summary>
    [HttpPut("{id:guid}")]
    [Authorize(PermissionKeys.CanEditStaffCase)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> UpdateStaffCase([FromRoute] Guid id, [FromBody] SaveStaffCaseRequest request)
    {
        var result = await repository.Update(id, request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Adds a dated note. Notes are never changed.</summary>
    [HttpPost("{id:guid}/notes")]
    [Authorize(PermissionKeys.CanEditStaffCase)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> AddStaffCaseNote([FromRoute] Guid id, [FromBody] StaffCaseNoteRequest request)
    {
        var result = await repository.AddNote(id, request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Sets or moves the hearing.</summary>
    [HttpPut("{id:guid}/hearing")]
    [Authorize(PermissionKeys.CanEditStaffCase)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> PlanStaffCaseHearing([FromRoute] Guid id, [FromBody] PlanHearingRequest request)
    {
        var result = await repository.PlanHearing(id, request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Records the decision. A warning or suspension shows on the employee record until its last day.</summary>
    [HttpPut("{id:guid}/decide")]
    [Authorize(PermissionKeys.CanDecideStaffCase)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> DecideStaffCase([FromRoute] Guid id, [FromBody] DecideStaffCaseRequest request)
    {
        var result = await repository.Decide(id, request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Records that the person appeals.</summary>
    [HttpPut("{id:guid}/appeal")]
    [Authorize(PermissionKeys.CanEditStaffCase)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> AppealStaffCase([FromRoute] Guid id, [FromBody] AppealStaffCaseRequest request)
    {
        var result = await repository.Appeal(id, request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Answers the appeal. Never the person who made the decision.</summary>
    [HttpPut("{id:guid}/decide-appeal")]
    [Authorize(PermissionKeys.CanDecideStaffCase)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> DecideStaffCaseAppeal([FromRoute] Guid id, [FromBody] DecideAppealRequest request)
    {
        var result = await repository.DecideAppeal(id, request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Closes a decided case.</summary>
    [HttpPut("{id:guid}/close")]
    [Authorize(PermissionKeys.CanEditStaffCase)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CloseStaffCase([FromRoute] Guid id)
    {
        var result = await repository.Close(id);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }
}
