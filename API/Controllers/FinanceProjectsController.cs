using APP.Extensions;
using APP.Services.FinanceLedger;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SHARED;

namespace API.Controllers;

/// <summary>What projects cost, and whether that is an expense or an asset. Preview, not official books.</summary>
[ApiController]
[Route("api/v{version:apiVersion}/finance-ledger")]
[Tags("FinanceLedger")]
[ServiceFilter(typeof(FinanceLedgerSwitchFilter))]
public class FinanceProjectsController(FinanceProjects projects, FinanceExpenses documents, FinanceExpenseViews views) : ControllerBase
{
    private static readonly FinanceExpenseKind[] Decisions = [FinanceExpenseKind.ProjectCapitalise, FinanceExpenseKind.ProjectFinish];

    private Guid Actor => Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor) ? actor : Guid.Empty;
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    private static IResult Answer<T>(Result<T> result) => result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();

    [HttpGet("companies/{companyId:guid}/projects")]
    [Authorize(PermissionKeys.CanViewFinanceProjects)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceProjectDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceProjects(Guid companyId, [FromQuery] bool? closed = null, [FromQuery] string searchQuery = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) => Answer(await projects.List(companyId, closed, searchQuery, page, pageSize, Actor));

    [HttpGet("companies/{companyId:guid}/projects/{id:guid}")]
    [Authorize(PermissionKeys.CanViewFinanceProjects)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceProjectDetailDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceProject(Guid companyId, Guid id) => Answer(await projects.Project(companyId, id, Actor));

    [HttpGet("companies/{companyId:guid}/projects/{id:guid}/history")]
    [Authorize(PermissionKeys.CanViewFinanceProjects)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceExpenseMoveDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceProjectHistory(Guid companyId, Guid id, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) => Answer(await views.History(companyId, FinanceExpenseRegister.Project, id, page, pageSize, Actor));

    /// <summary>Research projects that no finance project follows yet.</summary>
    [HttpGet("companies/{companyId:guid}/project-research-options")]
    [Authorize(PermissionKeys.CanViewFinanceProjects)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<FinanceOptionDto>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceProjectResearchOptions(Guid companyId) => Answer(await projects.Research(companyId, Actor));

    [HttpPost("companies/{companyId:guid}/projects")]
    [Authorize(PermissionKeys.CanCreateFinanceProject)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinanceProject(Guid companyId, [FromBody] SaveFinanceProjectRequest request) => Answer(await projects.Save(companyId, null, request, Actor));

    [HttpPut("companies/{companyId:guid}/projects/{id:guid}")]
    [Authorize(PermissionKeys.CanEditFinanceProject)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> EditFinanceProject(Guid companyId, Guid id, [FromBody] SaveFinanceProjectRequest request) => Answer(await projects.Save(companyId, id, request, Actor));

    [HttpGet("companies/{companyId:guid}/project-decisions")]
    [Authorize(PermissionKeys.CanViewFinanceProjects)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<List<FinanceExpenseDocumentDto>>))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceProjectDecisions(Guid companyId, [FromQuery] FinanceExpenseStatus? status = null, [FromQuery] Guid? projectId = null, [FromQuery] string searchQuery = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 20) => Answer(await views.List(companyId, Decisions, null, status, projectId, searchQuery, page, pageSize, Actor));

    [HttpGet("companies/{companyId:guid}/project-decisions/{id:guid}")]
    [Authorize(PermissionKeys.CanViewFinanceProjects)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(FinanceExpenseDetailDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetFinanceProjectDecision(Guid companyId, Guid id) => Answer(await views.Document(companyId, id, Decisions, null, Today, Actor));

    /// <summary>Asks to record the costs of a project as an asset from a day.</summary>
    [HttpPost("companies/{companyId:guid}/project-capitalisations")]
    [Authorize(PermissionKeys.CanCreateFinanceProjectTreatment)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinanceProjectCapitalisation(Guid companyId, [FromBody] SaveFinanceExpenseRequest request) => Answer(await documents.Create(companyId, FinanceExpenseKind.ProjectCapitalise, request, Today, Actor));

    /// <summary>Asks to finish a project and move its asset to its final account.</summary>
    [HttpPost("companies/{companyId:guid}/project-endings")]
    [Authorize(PermissionKeys.CanCreateFinanceProjectTreatment)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateFinanceProjectEnding(Guid companyId, [FromBody] SaveFinanceExpenseRequest request) => Answer(await documents.Create(companyId, FinanceExpenseKind.ProjectFinish, request, Today, Actor));

    [HttpPost("companies/{companyId:guid}/project-decisions/{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveFinanceProjectTreatment)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveFinanceProjectDecision(Guid companyId, Guid id, [FromBody] ApproveFinanceExpenseRequest request) => Answer(await documents.Approve(companyId, id, Decisions, request, Today, Actor));

    [HttpPost("companies/{companyId:guid}/project-decisions/{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectFinanceProjectTreatment)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectFinanceProjectDecision(Guid companyId, Guid id, [FromBody] FinanceDecisionRequest request) => Answer(await documents.Reject(companyId, id, Decisions, request, Actor));
}
