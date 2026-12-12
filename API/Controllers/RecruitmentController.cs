using APP.Extensions;
using APP.IRepository;
using APP.Utils;
using DOMAIN.Entities.Recruitment;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers;

[ApiController]
[Route("api/v{version:apiVersion}/recruitment")]
[Authorize]
public class RecruitmentController(IRecruitmentRepository repository) : ControllerBase
{
    /// <summary>Lists vacancies, open ones first.</summary>
    [HttpGet("vacancies")]
    [Authorize(PermissionKeys.CanViewVacancies)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<VacancyDto>>))]
    public async Task<IResult> GetVacancies([FromQuery] int page = 1, [FromQuery] int pageSize = 10, [FromQuery] string searchQuery = null, [FromQuery] VacancyStatus? status = null)
    {
        var result = await repository.GetVacancies(page, pageSize, searchQuery, status);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Returns one vacancy.</summary>
    [HttpGet("vacancies/{id:guid}")]
    [Authorize(PermissionKeys.CanViewVacancies)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(VacancyDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetVacancy([FromRoute] Guid id)
    {
        var result = await repository.GetVacancy(id);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Lists approved staff requisitions that have no vacancy yet.</summary>
    [HttpGet("vacancies/choices")]
    [Authorize(PermissionKeys.CanCreateVacancy)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<VacancyChoiceDto>))]
    public async Task<IResult> GetVacancyChoices()
    {
        var result = await repository.GetChoices();
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Opens a vacancy from an approved staff requisition.</summary>
    [HttpPost("vacancies")]
    [Authorize(PermissionKeys.CanCreateVacancy)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateVacancy([FromBody] CreateVacancyRequest request)
    {
        var result = await repository.CreateVacancy(request);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Changes the description or closing date.</summary>
    [HttpPut("vacancies/{id:guid}")]
    [Authorize(PermissionKeys.CanEditVacancy)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> UpdateVacancy([FromRoute] Guid id, [FromBody] UpdateVacancyRequest request)
    {
        var result = await repository.UpdateVacancy(id, request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Closes a vacancy that will not be filled, with a reason.</summary>
    [HttpPut("vacancies/{id:guid}/close")]
    [Authorize(PermissionKeys.CanEditVacancy)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CloseVacancy([FromRoute] Guid id, [FromBody] RecruitmentReasonRequest request)
    {
        var result = await repository.CloseVacancy(id, request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Lists who applied for a vacancy.</summary>
    [HttpGet("vacancies/{id:guid}/candidates")]
    [Authorize(PermissionKeys.CanViewCandidates)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<CandidateListDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetCandidates([FromRoute] Guid id)
    {
        var result = await repository.GetCandidates(id);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Records somebody who applied.</summary>
    [HttpPost("vacancies/{id:guid}/candidates")]
    [Authorize(PermissionKeys.CanCreateCandidate)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateCandidate([FromRoute] Guid id, [FromBody] SaveCandidateRequest request)
    {
        var result = await repository.CreateCandidate(id, request);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Returns one candidate. The offer comes only to people who make offers or hire.</summary>
    [HttpGet("candidates/{id:guid}")]
    [Authorize(PermissionKeys.CanViewCandidates)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(CandidateDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetCandidate([FromRoute] Guid id)
    {
        var result = await repository.GetCandidate(id);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Changes a candidate's details.</summary>
    [HttpPut("candidates/{id:guid}")]
    [Authorize(PermissionKeys.CanEditCandidate)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> UpdateCandidate([FromRoute] Guid id, [FromBody] SaveCandidateRequest request)
    {
        var result = await repository.UpdateCandidate(id, request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Moves a candidate to the shortlist.</summary>
    [HttpPut("candidates/{id:guid}/shortlist")]
    [Authorize(PermissionKeys.CanEditCandidate)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ShortlistCandidate([FromRoute] Guid id)
    {
        var result = await repository.Shortlist(id);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Sets or moves the interview.</summary>
    [HttpPut("candidates/{id:guid}/interview")]
    [Authorize(PermissionKeys.CanEditCandidate)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> PlanInterview([FromRoute] Guid id, [FromBody] PlanInterviewRequest request)
    {
        var result = await repository.PlanInterview(id, request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Records a score and notes from an interview.</summary>
    [HttpPost("candidates/{id:guid}/interview-notes")]
    [Authorize(PermissionKeys.CanRecordInterview)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> AddInterviewNote([FromRoute] Guid id, [FromBody] InterviewNoteRequest request)
    {
        var result = await repository.AddInterviewNote(id, request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Turns a candidate down, or records that they withdrew.</summary>
    [HttpPut("candidates/{id:guid}/close")]
    [Authorize(PermissionKeys.CanEditCandidate)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CloseCandidate([FromRoute] Guid id, [FromBody] CloseCandidateRequest request)
    {
        var result = await repository.Close(id, request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Records the offer made, or a changed one.</summary>
    [HttpPut("candidates/{id:guid}/offer")]
    [Authorize(PermissionKeys.CanMakeJobOffer)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> MakeJobOffer([FromRoute] Guid id, [FromBody] JobOfferRequest request)
    {
        var result = await repository.Offer(id, request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Records that the candidate accepted.</summary>
    [HttpPut("candidates/{id:guid}/accept-offer")]
    [Authorize(PermissionKeys.CanMakeJobOffer)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> AcceptJobOffer([FromRoute] Guid id)
    {
        var result = await repository.AcceptOffer(id);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Emails the candidate the form to join as an employee, or sends it again.</summary>
    [HttpPut("candidates/{id:guid}/hire")]
    [Authorize(PermissionKeys.CanHireCandidate)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> HireCandidate([FromRoute] Guid id)
    {
        var result = await repository.Hire(id);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Removes a closed candidate's details for good.</summary>
    [HttpDelete("candidates/{id:guid}")]
    [Authorize(PermissionKeys.CanDeleteCandidate)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> EraseCandidate([FromRoute] Guid id)
    {
        var result = await repository.Erase(id);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }
}
