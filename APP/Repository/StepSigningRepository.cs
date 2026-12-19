using APP.Services.Approvals;
using DOMAIN.Entities.Approvals;
using APP.IRepository;
using APP.Services.Authorization;
using APP.Services.Background;
using APP.Services.NotificationService;
using APP.Services.Production;
using APP.Services.Shifts;
using APP.Utils;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Notifications;
using DOMAIN.Entities.StepSigning;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;
using SHARED.Services.Identity;

namespace APP.Repository;

/// <summary>The rules on who may sign batch steps, and the exceptions people ask for and others decide.</summary>
public class StepSigningRepository(ApplicationDbContext context, IBackgroundWorkerService backgroundWorkerService, ICurrentUserService currentUser)
    : IStepSigningRepository
{
    private const int LongestGrace = 240;

    public async Task<Result<StepSigningRulesDto>> GetRules()
    {
        var rules = await StepSigningCheck.Rules(context);
        return new StepSigningRulesDto
        {
            Mode = rules.Mode, StopFrom = rules.StopFrom, CheckShift = rules.CheckShift, CheckTraining = rules.CheckTraining, GraceMinutes = rules.GraceMinutes,
        };
    }

    public async Task<Result> UpdateRules(StepSigningRulesDto request)
    {
        if (!Enum.IsDefined(request.Mode)) return Error.Validation("StepSigning.Mode", "Choose what happens.");
        if (request.Mode != StepSigningMode.NotChecked && !request.CheckShift && !request.CheckTraining)
            return Error.Validation("StepSigning.Checks", "Choose at least one check: the shift, the training or both.");
        if (request.GraceMinutes is < 0 or > LongestGrace) return Error.Validation("StepSigning.Grace", $"The time around a shift can be 0 to {LongestGrace} minutes.");

        var rules = await StepSigningCheck.Rules(context);
        if (rules.Id == Guid.Empty)
        {
            rules.Id = Guid.NewGuid();
            context.StepSigningRules.Add(rules);
        }
        rules.Mode = request.Mode;
        rules.StopFrom = request.Mode == StepSigningMode.Warn && request.StopFrom is { } day ? ShiftRoster.Utc(day) : null;
        rules.CheckShift = request.CheckShift;
        rules.CheckTraining = request.CheckTraining;
        rules.GraceMinutes = request.GraceMinutes;
        await context.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<Result<Paginateable<IEnumerable<StepExceptionDto>>>> GetExceptions(int page, int pageSize, StepExceptionStatus? status)
    {
        var me = currentUser.UserId;
        var query = context.StepExceptions.AsNoTracking();
        if (status is { } wanted) query = query.Where(item => item.Status == wanted);
        // Their own request offers no decision, unless the workflow's open stage is theirs.
        var mine = me is null ? [] : await context.StepExceptions.Where(item => item.UserId == me && item.Status == StepExceptionStatus.Waiting)
            .Select(item => item.Id).ToListAsync();
        var named = me is { } person ? await DirectApprovals.Named(context, DirectApprovalTypes.StepExceptions, mine, person) : [];
        return await PaginationHelper.GetPaginatedResultAsync(
            query.OrderByDescending(item => item.Status == StepExceptionStatus.Waiting).ThenByDescending(item => item.CreatedAt).Select(item => new StepExceptionDto
            {
                Id = item.Id, ProductionActivityId = item.ProductionActivityStep.ProductionActivityId,
                BatchNumber = item.ProductionActivityStep.ProductionActivity.ProductionScheduleProduct.BatchNumber,
                ProductName = item.ProductionActivityStep.ProductionActivity.ProductionScheduleProduct.Product.Name,
                StepName = item.ProductionActivityStep.Operation.Name, Action = item.Action, Person = item.User.FirstName + " " + item.User.LastName,
                Problems = item.Problems, Reason = item.Reason, Status = item.Status, CreatedAt = item.CreatedAt, DecidedAt = item.DecidedAt, Comment = item.Comment,
                DecidedBy = item.DecidedBy == null ? null : item.DecidedBy.FirstName + " " + item.DecidedBy.LastName, IsOwn = item.UserId == me && !named.Contains(item.Id),
            }), page, pageSize, item => item);
    }

    public async Task<Result<Guid>> RequestException(RequestStepExceptionRequest request)
    {
        if (currentUser.UserId is not { } userId) return Error.Forbidden("StepException.Person", "Sign in again to ask for an exception.");
        if (!Enum.IsDefined(request.Action)) return Error.Validation("StepException.Action", "Choose what you want to sign.");
        if (string.IsNullOrWhiteSpace(request.Reason)) return Error.Validation("ProductionStep.Reason", "Say why you should sign this step.");
        if (StepSigningCheck.TooLong(request.Reason) is { } tooLong) return tooLong;
        var step = await context.ProductionActivitySteps.AsNoTracking().Include(item => item.Operation)
            .Include(item => item.ProductionActivity).ThenInclude(item => item.ProductionScheduleProduct).ThenInclude(item => item.Product)
            .FirstOrDefaultAsync(item => item.Id == request.ProductionActivityStepId);
        if (step is null) return Error.NotFound("ProductActivity.NotFound", "Activity step was not found");
        // A transfer in parts signs the same step again after it is completed.
        if (step.Status == ProductionStatus.Completed && request.Action != StepSigningAction.TransferNote)
            return Error.Conflict("StepException.Completed", "This step is already completed.");

        var now = DateTime.UtcNow;
        var rules = await StepSigningCheck.Rules(context);
        if (rules.ModeOn(now) != StepSigningMode.Stop) return NotNeeded;
        var problems = await StepSigningCheck.Problems(context, rules, step.OperationId, userId, now);
        if (problems.None) return NotNeeded;
        var waiting = await context.StepExceptions.Where(item => item.ProductionActivityStepId == step.Id && item.UserId == userId
            && item.Action == request.Action && item.Status == StepExceptionStatus.Waiting).ToListAsync();
        if (waiting.Any(item => StepSigningCheck.Covers(item, problems)))
            return Error.Conflict("ProductionStep.ExceptionWaiting", "Your request for an exception is already waiting for approval.");

        var asked = StepSigningCheck.New(step.Id, request.Action, userId, problems, request.Reason, StepExceptionStatus.Waiting);
        context.StepExceptions.Add(asked);
        if (await DirectApprovals.Automatic(context, DirectApprovalTypes.StepExceptions, asked.Id, userId))
        {
            (asked.Status, asked.DecidedAt, asked.Comment) = (StepExceptionStatus.Approved, now, DirectApprovals.SystemReason);
            await context.SaveChangesAsync();
            return asked.Id;
        }
        await context.SaveChangesAsync();

        var batch = step.ProductionActivity.ProductionScheduleProduct;
        var mayTell = await new AlertDepartments(context).MayTell();
        var approvers = await PermissionHolders.Query(context, [PermissionKeys.CanApproveStepException]).Where(user => user.Id != userId).ToListAsync();
        Tell(asked, approvers.Where(user => mayTell(user, batch.Product.DepartmentId)).ToList(),
            $"Someone needs an exception to sign {step.Operation?.Name} on batch {batch.BatchNumber}. It is waiting for your decision.");
        return asked.Id;
    }

    public Task<Result> ApproveException(Guid id, string comment) => Decide(id, StepExceptionStatus.Approved, comment);

    public async Task<Result> RejectException(Guid id, string comment) =>
        string.IsNullOrWhiteSpace(comment) ? Error.Validation("ProductionStep.Reason", "Say why it is refused.") : await Decide(id, StepExceptionStatus.Rejected, comment);

    private async Task<Result> Decide(Guid id, StepExceptionStatus decision, string comment)
    {
        if (StepSigningCheck.TooLong(comment) is { } tooLong) return tooLong;
        var asked = await context.StepExceptions.Include(item => item.User).Include(item => item.ProductionActivityStep).ThenInclude(item => item.Operation)
            .FirstOrDefaultAsync(item => item.Id == id);
        if (asked is null) return Error.NotFound("StepException.NotFound", "The request was not found.");
        if (asked.UserId == currentUser.UserId && !await DirectApprovals.Named(context, DirectApprovalTypes.StepExceptions, id, asked.UserId)) return Error.Forbidden("StepException.Own", "You asked for this exception, so someone else must decide.");
        if (asked.Status != StepExceptionStatus.Waiting) return Error.Conflict("StepException.Decided", "This request was already decided.");
        var approval = await DirectApprovals.Decide(context, DirectApprovalTypes.StepExceptions, id, currentUser.UserId.GetValueOrDefault(),
            decision == StepExceptionStatus.Approved ? ApprovalStatus.Approved : ApprovalStatus.Rejected, comment);
        if (approval.IsFailure) return approval.Error;
        if (!approval.Value) return await DirectApprovals.Save(context);

        asked.Status = decision;
        asked.DecidedById = currentUser.UserId;
        asked.DecidedAt = DateTime.UtcNow;
        asked.Comment = string.IsNullOrWhiteSpace(comment) ? null : comment.Trim();
        try { await context.SaveChangesAsync(); }
        catch (Exception error) when (ApprovalDecision.IsConflict(error)) { return Error.Conflict("StepException.Decided", "This request was already decided."); }
        var step = asked.ProductionActivityStep.Operation?.Name;
        Tell(asked, [asked.User], decision == StepExceptionStatus.Approved
            ? $"Your exception for {step} was approved. You can sign it once within the next 24 hours."
            : $"Your exception for {step} was refused: {asked.Comment}");
        return Result.Success();
    }

    private static readonly Error NotNeeded = Error.Conflict("StepException.NotNeeded", "You do not need an exception for this step now. Try signing it again.");

    private void Tell(StepException asked, List<User> people, string message)
    {
        if (people.Count == 0) return;
        backgroundWorkerService.EnqueueNotification(message, NotificationType.StepException, users: people,
            relatedEntityType: nameof(StepException), relatedEntityId: asked.Id, relatedEntityStatus: asked.Status.ToString());
    }
}
