using API.Authorization;
using APP.Extensions;
using APP.IRepository;
using APP.Services.Approvals;
using APP.Utils;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.QcWorksheets;
using DOMAIN.Entities.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers;

[Route("api/v{version:apiVersion}/approval")]
[ApiController]
public class ApprovalController(IApprovalRepository repository, IApprovalDelegationService delegations,
    IAuthorizationService authorization) : ControllerBase
{
    /// <summary>
    /// Gets all users that have a pending approval.
    /// </summary>
    [HttpGet("users-with-pending")]
    [AnyPermission("CanTransferApprovalRights", "CanViewPendingApprovals")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<UserDto>))]
    public async Task<IResult> GetUsersWithPendingApprovals()
    {
        var result = await repository.GetUsersWithPendingApprovals();
        return TypedResults.Ok(result);
    }

    /// <summary>
    /// Everyone named on an approval document (workflow stages and request history), for IT to hand over their approvals.
    /// </summary>
    [HttpGet("users-on-record")]
    [Authorize(PermissionKeys.CanTransferAnyApprovalRights)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<UserDto>))]
    public async Task<IResult> GetUsersOnApprovalRecord() => TypedResults.Ok(await repository.GetUsersOnApprovalRecord());

    /// <summary>
    /// Creates a new approval.
    /// </summary>
    [HttpPost]
    [Authorize(PermissionKeys.CanCreateNewApproval)]
    [ProducesResponseType(StatusCodes.Status201Created, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> CreateApproval([FromBody] CreateApprovalRequest request)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.CreateApproval(request, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Hands the caller's approvals to another user for a period (at most 90 days, one delegation at a time).
    /// While it is active the delegate sees and may decide the caller's pending approvals; the caller keeps
    /// that right too. QC documents that are signed electronically are not delegated.
    /// </summary>
    [HttpPost("delegate")]
    [PermissionCheckedInAction("Delegates the caller own approvals; the delegate must hold CanViewPendingApprovals.")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> DelegateApproval([FromBody] DelegateApproval approval)
    {
        if (!Guid.TryParse(HttpContext.Items["Sub"] as string, out var userId))
            return TypedResults.Unauthorized();
        var result = await delegations.Delegate(userId, approval, DateTime.UtcNow);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>The caller's delegations: those they gave and those given to them, including ones ended in the last 30 days.</summary>
    [HttpGet("delegations/mine")]
    [AnyPermission("CanViewPayrollRuns", "CanViewPendingApprovals", "CanViewPerformanceReviews", "CanViewShipmentDiscrepancy", "CanViewStockDiscrepancy")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(MyApprovalDelegationsDto))]
    public async Task<IResult> GetMyDelegations()
    {
        if (!Guid.TryParse(HttpContext.Items["Sub"] as string, out var userId))
            return TypedResults.Unauthorized();
        return TypedResults.Ok(await delegations.GetMine(userId, DateTime.UtcNow));
    }

    /// <summary>Ends a delegation at once. Either the delegator or the delegate may end it.</summary>
    [HttpDelete("delegations/{delegationId:guid}")]
    [PermissionCheckedInAction("Only the delegator or the delegate may end a delegation.")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> RevokeDelegation(Guid delegationId)
    {
        if (!Guid.TryParse(HttpContext.Items["Sub"] as string, out var userId))
            return TypedResults.Unauthorized();
        var result = await delegations.Revoke(delegationId, userId, DateTime.UtcNow);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Transfers approval rights from one user to another.
    /// </summary>
    [HttpPost("transfer-rights")]
    // Two tasks share this endpoint: handing over one's own approvals (QA) and anyone's (IT). The repository checks which applies.
    [AnyPermission("CanTransferAnyApprovalRights", "CanTransferApprovalRights")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> TransferApprovalRights([FromBody] TransferApprovalRequest request)
    {
        if (!Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor)) return TypedResults.Unauthorized();
        var result = await repository.TransferApprovalRights(request, actor);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a specific approval by its ID.
    /// </summary>
    [HttpGet("{approvalId:guid}")]
    [AnyPermission("CanCreateNewApproval", "CanEditApprovalWorkflow", "CanViewApprovals")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(ApprovalDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetApproval(Guid approvalId)
    {
        var result = await repository.GetApproval(approvalId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    [HttpGet("{modelType}/{modelId:guid}")]
    [SignedInUser("The approval history panel shown on the page of every record that goes through approval.")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(ApprovalEntity))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetApprovalByModelId(string modelType, Guid modelId)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();
        if (modelType == "ShipmentDiscrepancy" &&
            !(await authorization.AuthorizeAsync(User, PermissionKeys.CanViewShipmentDiscrepancy)).Succeeded)
            return TypedResults.Forbid();
        if (modelType == "StockDiscrepancy" &&
            !(await authorization.AuthorizeAsync(User, PermissionKeys.CanViewStockDiscrepancy)).Succeeded)
            return TypedResults.Forbid();

        var result = await repository.GetEntityRequiringApproval(modelType, modelId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Who is currently assigned to a request raised or prepared by the caller.</summary>
    [HttpGet("requests/{modelType}/{modelId:guid}/routing", Name = "GetOwnApprovalRouting")]
    [Authorize(PermissionKeys.CanViewOwnApprovalRouting)]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(ApprovalRoutingDto))]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetOwnApprovalRouting(string modelType, Guid modelId, [FromServices] ApprovalRoutingQuery routing)
    {
        if (!Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor)) return TypedResults.Unauthorized();
        var result = await routing.Read(modelType, modelId, actor);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>The document types a person always approves, and whether Settings has an approval document for each.</summary>
    [HttpGet("required-documents")]
    [SignedInUser("The notice on the pages of these documents, and in Settings, when nobody is set up to approve them. It names no person.")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<RequiredApprovalDto>))]
    public async Task<IResult> GetRequiredDocuments() => TypedResults.Ok(await repository.GetRequiredDocuments());

    /// <summary>Who rejected a document and why, and whether the caller may send it for approval again. Empty when it is not rejected.</summary>
    [HttpGet("rejection/{modelType}/{modelId:guid}")]
    [SignedInUser("The rejection notice shown on the page of every record that goes through approval, beside its approval history.")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(ApprovalRejectionDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetRejection(string modelType, Guid modelId)
    {
        if (!Guid.TryParse(HttpContext.Items["Sub"] as string, out var userId)) return TypedResults.Unauthorized();
        var result = await repository.GetRejection(modelType, modelId, userId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Sends a rejected document for approval again, through its review when it has one.</summary>
    [HttpPost("resubmit/{modelType}/{modelId:guid}")]
    [PermissionCheckedInAction("Needs the key for correcting that document, which depends on its type and its stored kind.")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> Resubmit(string modelType, Guid modelId, [FromBody] ResubmitForApprovalRequest request)
    {
        if (!Guid.TryParse(HttpContext.Items["Sub"] as string, out var userId)) return TypedResults.Unauthorized();
        var result = await repository.Resubmit(modelType, modelId, userId, request?.Comments);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Details of a document in the caller's active pending queue.</summary>
    [HttpGet("my-pending/{modelType}/{modelId:guid}")]
    [AnyPermission("CanViewActiveEmployee", "CanViewEmployeeDetails", "CanViewOwnGoals", "CanViewPayrollRuns", "CanViewPayslip", "CanViewPendingApprovals", "CanViewPerformanceCycles", "CanViewPerformanceReviews", "CanViewShipmentDiscrepancy", "CanViewStockDiscrepancy", "CanViewTeamGoals")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(ApprovalEntity))]
    public async Task<IResult> GetMyPendingApprovalDetail(string modelType, Guid modelId)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();
        if (modelType == "ShipmentDiscrepancy" &&
            !(await authorization.AuthorizeAsync(User, PermissionKeys.CanViewShipmentDiscrepancy)).Succeeded)
            return TypedResults.Forbid();
        if (modelType == "StockDiscrepancy" &&
            !(await authorization.AuthorizeAsync(User, PermissionKeys.CanViewStockDiscrepancy)).Succeeded)
            return TypedResults.Forbid();

        var roleIds = (List<Guid>)HttpContext.Items["Roles"];
        var assigned = (await delegations.Pending(repository, Guid.Parse(userId), roleIds, modelType, DateTime.UtcNow))
            .FirstOrDefault(item => item.Entity.Id == modelId);
        if (assigned is null)
            return TypedResults.Forbid();

        var result = await repository.GetEntityRequiringApproval(modelType, modelId);
        if (result.IsSuccess) result.Value.OnBehalfOf = assigned.Entity.OnBehalfOf;
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a paginated list of approvals.
    /// </summary>
    [HttpGet]
    [AnyPermission("CanCreateNewApproval", "CanEditApprovalWorkflow", "CanViewApprovals")]
    [Authorize]
    [ProducesResponseType(
        StatusCodes.Status200OK,
        Type = typeof(Paginateable<IEnumerable<ApprovalDto>>)
    )]
    public async Task<IResult> GetApprovals(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] string searchQuery = null
    )
    {
        var result = await repository.GetApprovals(page, pageSize, searchQuery);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Updates a specific approval by its ID.
    /// </summary>
    [HttpPut("{approvalId}")]
    [Authorize(PermissionKeys.CanEditApprovalWorkflow)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> UpdateApproval(
        [FromBody] CreateApprovalRequest request,
        Guid approvalId
    )
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.UpdateApproval(request, approvalId, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Deletes a specific approval by its ID.
    /// </summary>
    [HttpDelete("{approvalId}")]
    [Authorize(PermissionKeys.CanDeleteApprovals)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> DeleteApproval(Guid approvalId)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null)
            return TypedResults.Unauthorized();

        var result = await repository.DeleteApproval(approvalId, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Approves an item (Requisition, PurchaseOrder, BillingSheet) by model type and ID.
    /// </summary>
    [HttpPost("approve/{modelType}/{modelId}")]
    [PermissionCheckedInAction("Decided by the approval stage the caller belongs to (as user, role or delegate), plus the document type key.")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IResult> ApproveItem(
        string modelType,
        Guid modelId,
        [FromBody] ApprovalRequestBody body
    )
    {
        var userId = (string)HttpContext.Items["Sub"];
        var roleIds = (List<Guid>)HttpContext.Items["Roles"];

        if (userId == null)
            return TypedResults.Unauthorized();
        if (modelType == "ShipmentDiscrepancy" &&
            !(await authorization.AuthorizeAsync(User, PermissionKeys.CanApproveShipmentDiscrepancy)).Succeeded)
            return TypedResults.Forbid();
        if (modelType == "StockDiscrepancy" &&
            !(await authorization.AuthorizeAsync(User, PermissionKeys.CanApproveStockDiscrepancy)).Succeeded)
            return TypedResults.Forbid();
        if (modelType == nameof(DOMAIN.Entities.Forms.Response) &&
            !(await authorization.AuthorizeAsync(User, PermissionKeys.CanApproveResponse)).Succeeded)
            return TypedResults.Forbid();
        if (DecisionKey(modelType, approve: true) is { } approveKey && !(await authorization.AuthorizeAsync(User, approveKey)).Succeeded)
            return TypedResults.Forbid();

        var actorId = Guid.Parse(userId);
        var comments = body.Comments;
        if (!QcWorksheetModelTypes.IsQcWorksheetModelType(modelType))
        {
            var assigned = (await delegations.Pending(repository, actorId, roleIds, modelType, DateTime.UtcNow))
                .FirstOrDefault(item => item.Entity.Id == modelId);
            if (assigned is null)
                return TypedResults.Forbid();
            // Waiting only for someone who delegated to the caller: decided with that person's user and
            // roles, so the document's own rules apply, and the comment records who decided.
            if (assigned.OnBehalfOf is not null)
            {
                comments = ApprovalDelegationService.OnBehalfComment(await delegations.NameOf(actorId), assigned.OnBehalfOf, comments);
                actorId = assigned.OnBehalfOf.UserId;
                roleIds = assigned.OnBehalfOf.RoleIds;
            }
        }

        var result = await repository.ApproveItem(
            modelType,
            modelId,
            actorId,
            roleIds,
            comments,
            body.ContentRevision
        );
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Rejects an item (Requisition, PurchaseOrder, BillingSheet) by model type and ID.
    /// </summary>
    [HttpPost("reject/{modelType}/{modelId}")]
    [PermissionCheckedInAction("Decided by the approval stage the caller belongs to (as user, role or delegate), plus the document type key.")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IResult> RejectItem(
        string modelType,
        Guid modelId,
        [FromBody] ApprovalRequestBody body
    )
    {
        var userId = (string)HttpContext.Items["Sub"];
        var roleIds = (List<Guid>)HttpContext.Items["Roles"];

        if (userId == null)
            return TypedResults.Unauthorized();
        if (modelType == "ShipmentDiscrepancy" &&
            !(await authorization.AuthorizeAsync(User, PermissionKeys.CanRejectShipmentDiscrepancy)).Succeeded)
            return TypedResults.Forbid();
        if (modelType == "StockDiscrepancy" &&
            !(await authorization.AuthorizeAsync(User, PermissionKeys.CanRejectStockDiscrepancy)).Succeeded)
            return TypedResults.Forbid();
        if (modelType == nameof(DOMAIN.Entities.Forms.Response) &&
            !(await authorization.AuthorizeAsync(User, PermissionKeys.CanRejectResponse)).Succeeded)
            return TypedResults.Forbid();
        if (DecisionKey(modelType, approve: false) is { } rejectKey && !(await authorization.AuthorizeAsync(User, rejectKey)).Succeeded)
            return TypedResults.Forbid();

        var actorId = Guid.Parse(userId);
        var comments = body.Comments;
        if (!QcWorksheetModelTypes.IsQcWorksheetModelType(modelType))
        {
            var assigned = (await delegations.Pending(repository, actorId, roleIds, modelType, DateTime.UtcNow))
                .FirstOrDefault(item => item.Entity.Id == modelId);
            if (assigned is null)
                return TypedResults.Forbid();
            // Waiting only for someone who delegated to the caller: decided with that person's user and
            // roles, so the document's own rules apply, and the comment records who decided.
            if (assigned.OnBehalfOf is not null)
            {
                comments = ApprovalDelegationService.OnBehalfComment(await delegations.NameOf(actorId), assigned.OnBehalfOf, comments);
                actorId = assigned.OnBehalfOf.UserId;
                roleIds = assigned.OnBehalfOf.RoleIds;
            }
        }

        var result = await repository.RejectItem(
            modelType,
            modelId,
            actorId,
            roleIds,
            comments,
            body.ResponseRejectionOutcome,
            body.ContentRevision
        );
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Gets all items requiring approval by the current user.
    /// </summary>
    [HttpGet("my-pending")]
    [AnyPermission("CanViewCashflowReports", "CanViewPayments", "CanViewPayrollRuns", "CanViewPendingApprovals", "CanViewPerformanceReviews", "CanViewShipmentDiscrepancy", "CanViewStockDiscrepancy")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<ApprovalEntity>))]
    public async Task<IResult> GetPendingApprovals(
        [FromQuery] string modelType,
        [FromQuery] Guid? userId
    )
    {
        var currentUserId = (string)HttpContext.Items["Sub"];
        var roleIds = (List<Guid>)HttpContext.Items["Roles"];

        if (currentUserId == null)
            return TypedResults.Unauthorized();

        // The queue is always scoped to the authenticated approver. A supplied
        // userId must never expose another user's assigned documents.
        if (userId.HasValue && userId.Value != Guid.Parse(currentUserId))
            return TypedResults.Forbid();

        var result = await delegations.Pending(repository, Guid.Parse(currentUserId), roleIds, modelType, DateTime.UtcNow);
        return TypedResults.Ok(result.Select(item => item.Entity).ToList());
    }

    /// <summary>
    /// Gets all items requiring approval by the current user.
    /// </summary>
    [HttpGet("my-pending/stats")]
    [AnyPermission("CanViewPayrollRuns", "CanViewPendingApprovals", "CanViewPerformanceReviews", "CanViewShipmentDiscrepancy", "CanViewStockDiscrepancy")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Dictionary<string, int>))]
    public async Task<IResult> GetPendingApprovalStatistics()
    {
        var userId = (string)HttpContext.Items["Sub"];
        var roleIds = (List<Guid>)HttpContext.Items["Roles"];

        if (userId == null)
            return TypedResults.Unauthorized();

        return TypedResults.Ok(await delegations.Statistics(repository, Guid.Parse(userId), roleIds, DateTime.UtcNow));
    }

    /// <summary>
    /// The permission an approval decision needs besides being the stage's configured approver (decision D7):
    /// discrepancies and form responses are checked above with their own keys, QC worksheets by their e-signature flow,
    /// payroll runs by the payroll keys, and every other document by the pending-approval keys the desktop uses.
    /// </summary>
    public static string DecisionKey(string modelType, bool approve) => modelType switch
    {
        "ShipmentDiscrepancy" or "StockDiscrepancy" or nameof(DOMAIN.Entities.Forms.Response) => null,
        _ when QcWorksheetModelTypes.IsQcWorksheetModelType(modelType) => null,
        "PayrollRun" => approve ? PermissionKeys.CanApprovePayrollRun : PermissionKeys.CanCancelPayrollRun,
        "CostingPriceList" => approve ? PermissionKeys.CanApproveCostingPriceList : PermissionKeys.CanRejectCostingPriceList,
        "ApprovedVendorList" => approve ? PermissionKeys.CanApproveApprovedVendorList : PermissionKeys.CanRejectApprovedVendorList,
        // The key depends on the revision's stored kind (raw, packaging, product); StpRevisionApprovalHandler checks it.
        "StpRevision" => null,
        _ => approve ? PermissionKeys.CanApprovePendingApproval : PermissionKeys.CanRejectPendingApproval,
    };
}
