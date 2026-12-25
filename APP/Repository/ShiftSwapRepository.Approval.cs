using DOMAIN.Entities.Approvals;
using APP.Services.Approvals;
using APP.Services.Shifts;
using APP.Utils;
using DOMAIN.Entities.ShiftRosters;
using DOMAIN.Entities.ShiftSwaps;
using DOMAIN.Entities.ShiftAssignments;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SHARED;

namespace APP.Repository;

/// <summary>The supervisor's side of swap requests.</summary>
public partial class ShiftSwapRepository
{
    public async Task<Result<Paginateable<IEnumerable<ShiftSwapDto>>>> GetSwaps(int page, int pageSize, ShiftSwapStatus? status)
    {
        var planner = await ShiftPlanner.Load(context, currentUser.UserId);
        var query = context.ShiftSwapRequests.AsNoTracking();
        if (!planner.AllDepartments) query = query.Where(item => planner.Departments.Contains(item.ShiftSchedule.DepartmentId));
        if (status is { } wanted) query = query.Where(item => item.Status == wanted);
        return await PaginationHelper.GetPaginatedResultAsync(
            query.OrderByDescending(item => item.Status == ShiftSwapStatus.AwaitingApproval).ThenByDescending(item => item.CreatedAt).Select(AsSwap), page, pageSize, item => item);
    }

    public async Task<Result> ApproveSwap(Guid id, string comment)
    {
        if (TooLong(comment) is { } tooLong) return tooLong;
        if (await StaffMayNotSwap() is { } closed) return closed;
        await using var transaction = await context.Database.BeginTransactionAsync();
        var opened = await ToDecide(id);
        if (opened.IsFailure) return opened.Error;
        var swap = opened.Value;
        if (swap.Status != ShiftSwapStatus.AwaitingApproval) return Undecidable(swap);
        var shifts = await Shifts(swap);
        if (shifts.IsFailure) return shifts.Error;
        var (shift, back) = shifts.Value;
        if (await Problem(shift, back, swap.ColleagueId, forStaff: false) is { } problem) return problem;
        var decided = await DirectApprovals.Decide(context, DirectApprovalTypes.ShiftSwap, id, currentUser.UserId.GetValueOrDefault(), ApprovalStatus.Approved, comment);
        if (decided.IsFailure) return decided.Error;
        if (!decided.Value)
        {
            await context.SaveChangesAsync();
            await transaction.CommitAsync();
            return Result.Success();
        }

        Decide(swap, ShiftSwapStatus.Approved, comment);
        await Exchange(transaction, swap, shift, back);
        return Result.Success();
    }

    private async Task Exchange(IDbContextTransaction transaction, ShiftSwapRequest swap, ShiftAssignment shift, ShiftAssignment back)
    {
        shift.EmployeeId = swap.ColleagueId;
        if (back is not null) back.EmployeeId = swap.RequesterId;
        RosterHistory.Record(context, swap.ShiftSchedule, RosterEventKind.Swapped, $"Swap agreed by both: {swap.Reason}");
        await context.SaveChangesAsync();
        await transaction.CommitAsync();
        Tell(swap, await UsersOf(swap.RequesterId, swap.ColleagueId), $"The swap between {NameOf(swap.Requester)} and {NameOf(swap.Colleague)} on {ShiftRules.Day(swap.ScheduleDate)} was approved.");
    }

    public async Task<Result> RejectSwap(Guid id, string comment)
    {
        if (string.IsNullOrWhiteSpace(comment)) return Error.Validation("ShiftSwap.Comment", "Say why the swap is refused.");
        if (TooLong(comment) is { } tooLong) return tooLong;
        await using var transaction = await context.Database.BeginTransactionAsync();
        var opened = await ToDecide(id);
        if (opened.IsFailure) return opened.Error;
        var swap = opened.Value;
        if (swap.Status != ShiftSwapStatus.AwaitingApproval) return Undecidable(swap);
        var decided = await DirectApprovals.Decide(context, DirectApprovalTypes.ShiftSwap, id, currentUser.UserId.GetValueOrDefault(), ApprovalStatus.Rejected, comment);
        if (decided.IsFailure) return decided.Error;
        Decide(swap, ShiftSwapStatus.Rejected, comment);
        await context.SaveChangesAsync();
        await transaction.CommitAsync();
        Tell(swap, await UsersOf(swap.RequesterId, swap.ColleagueId), $"The swap on {ShiftRules.Day(swap.ScheduleDate)} was not approved: {comment.Trim()}");
        return Result.Success();
    }

    private async Task<Result<ShiftSwapRequest>> ToDecide(Guid id)
    {
        var swap = await LockSwap(id);
        if (swap is null) return SwapNotFound;
        var planner = await ShiftPlanner.Load(context, currentUser.UserId);
        if (planner.Outside(swap.ShiftSchedule.DepartmentId) is not null
            && !(planner.UserId is { } actor && await DirectApprovals.SharedStage(context, DirectApprovalTypes.ShiftSwap, id, actor)))
            return Error.Forbidden("ShiftSwap.OtherDepartment", "You can decide swaps only for your own department.");
        if (planner.UserId is not { } person || (person == swap.Requester.UserId || person == swap.Colleague.UserId)
            && !await DirectApprovals.Named(context, DirectApprovalTypes.ShiftSwap, id, person))
            return Error.Forbidden("ShiftSwap.Own", "You are part of this swap, so someone else must decide it.");
        return swap;
    }

    private static Error Undecidable(ShiftSwapRequest swap) => swap.Status == ShiftSwapStatus.AwaitingColleague
        ? Error.Conflict("ShiftSwap.AwaitingColleague", "The colleague has not agreed to this swap yet.") : AlreadyDecided;

    private void Decide(ShiftSwapRequest swap, ShiftSwapStatus status, string comment)
    {
        swap.Status = status;
        swap.DecidedById = currentUser.UserId;
        swap.DecidedAt = DateTime.UtcNow;
        swap.DecisionComment = string.IsNullOrWhiteSpace(comment) ? null : comment.Trim();
    }
}
