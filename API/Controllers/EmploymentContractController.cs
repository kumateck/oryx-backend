using APP.Extensions;
using APP.IRepository;
using APP.Utils;
using DOMAIN.Entities.EmploymentContracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers;

[ApiController]
[Route("api/v{version:apiVersion}/employment-contract")]
[Authorize]
public class EmploymentContractController(IEmploymentContractRepository repository) : ControllerBase
{
    /// <summary>Lists people who work here with their current contract and what needs doing about it.</summary>
    [HttpGet]
    [Authorize(PermissionKeys.CanViewEmploymentContracts)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<EmploymentContractListDto>>))]
    public async Task<IResult> GetEmploymentContracts([FromQuery] int page = 1, [FromQuery] int pageSize = 10, [FromQuery] string searchQuery = null, [FromQuery] Guid? departmentId = null, [FromQuery] bool attentionOnly = false, [FromQuery] bool? hasContract = null)
    {
        var result = await repository.GetContracts(page, pageSize, searchQuery, departmentId, attentionOnly, hasContract);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Returns one person's contracts and what changed about their job.</summary>
    [HttpGet("employee/{id:guid}")]
    [Authorize(PermissionKeys.CanViewEmploymentContracts)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(EmploymentFileDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetEmploymentFile([FromRoute] Guid id)
    {
        var result = await repository.GetFile(id);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Records a new contract. It closes the one before it.</summary>
    [HttpPost]
    [Authorize(PermissionKeys.CanCreateEmploymentContract)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateEmploymentContract([FromBody] SaveEmploymentContractRequest request)
    {
        var result = await repository.Create(request);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Corrects the current contract.</summary>
    [HttpPut("{id:guid}")]
    [Authorize(PermissionKeys.CanEditEmploymentContract)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> UpdateEmploymentContract([FromRoute] Guid id, [FromBody] SaveEmploymentContractRequest request)
    {
        var result = await repository.Update(id, request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Confirms somebody at the end of their probation.</summary>
    [HttpPut("{id:guid}/confirm")]
    [Authorize(PermissionKeys.CanConfirmProbation)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ConfirmProbation([FromRoute] Guid id, [FromBody] ConfirmEmploymentRequest request)
    {
        var result = await repository.Confirm(id, request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Gives somebody a longer probation, with a reason.</summary>
    [HttpPut("{id:guid}/extend-probation")]
    [Authorize(PermissionKeys.CanConfirmProbation)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ExtendProbation([FromRoute] Guid id, [FromBody] ExtendProbationRequest request)
    {
        var result = await repository.ExtendProbation(id, request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Returns the usual lengths of contracts, probation and notice.</summary>
    [HttpGet("rules")]
    [Authorize(PermissionKeys.CanViewEmploymentRules)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(EmploymentRulesDto))]
    public async Task<IResult> GetEmploymentRules()
    {
        var result = await repository.GetRules();
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Changes the usual lengths. Contracts already recorded stay as they are.</summary>
    [HttpPut("rules")]
    [Authorize(PermissionKeys.CanManageEmploymentRules)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> UpdateEmploymentRules([FromBody] EmploymentRulesDto request)
    {
        var result = await repository.UpdateRules(request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }
}
