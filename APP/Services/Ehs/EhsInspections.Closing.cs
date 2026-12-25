using APP.Services.Approvals;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Ehs;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Ehs;

/// <summary>
/// The end of an inspection or audit, decided by the same approval engine and rules as the closing of a report: somebody asks, somebody else
/// closes or returns it, and a closed one can be opened again. Returning the closing and opening again lead to "Submitted", so the answers stay locked.
/// </summary>
public sealed partial class EhsInspections
{
    /// <summary>Asks for the closing. From now on nothing that belongs to the inspection changes until somebody decides.</summary>
    public Task<Result<Guid>> RequestClosure(Guid id, int version, Guid actor, EhsInspectionKind kind = EhsInspectionKind.Inspection) => ByTeam(id, kind, EhsInspectionKeys.Of(kind).AskToClose, version, actor, async inspection =>
    {
        if (Over(inspection)) return EhsRecord.Locked;
        if (Working(inspection)) return EhsRecord.NotSubmitted(kind);
        if (await NotReady(id) is { } missing) return missing;
        inspection.Status = EhsInspectionStatus.AwaitingClosure;
        inspection.ClosureRequestedAt = DateTime.UtcNow;
        inspection.ClosureRequestedById = actor;
        Note(inspection, "Closing requested", null, null);
        await DirectApprovals.Automatic(db, DirectApprovalTypes.EhsClosureType(kind), id, actor);
        return null;
    });

    /// <summary>Closes it, or signs one of several stages.</summary>
    public Task<Result<Guid>> Close(Guid id, int version, Guid actor, EhsInspectionKind kind = EhsInspectionKind.Inspection) => ByTeam(id, kind, EhsInspectionKeys.Of(kind).Close, version, actor, async inspection =>
    {
        if (inspection.Status != EhsInspectionStatus.AwaitingClosure) return EhsReports.NotWaiting;
        var decided = await DirectApprovals.Decide(db, DirectApprovalTypes.EhsClosureType(kind), id, actor, ApprovalStatus.Approved);
        if (decided.IsFailure) return decided.Error;
        if (await NotReady(id) is { } missing) return missing;
        if (!decided.Value)
        {
            Note(inspection, "Closing approved, waits for the next person", null, null);
            return null;
        }
        inspection.Status = EhsInspectionStatus.Closed;
        inspection.ClosedAt = DateTime.UtcNow;
        inspection.ClosedById = actor;
        Note(inspection, "Closed", null, null);
        return null;
    });

    /// <summary>Sends it back to the EHS team instead of closing it.</summary>
    public Task<Result<Guid>> ReturnClosure(Guid id, EhsReasonRequest request, Guid actor, EhsInspectionKind kind = EhsInspectionKind.Inspection) => ByTeam(id, kind, EhsInspectionKeys.Of(kind).Close, request.Version, actor, async inspection =>
    {
        if (inspection.Status != EhsInspectionStatus.AwaitingClosure) return EhsReports.NotWaiting;
        if (Reason(request.Reason) is not { } reason) return NeedsReason;
        // The reason stays in the EHS history: the approval log is read outside EHS.
        var decided = await DirectApprovals.Decide(db, DirectApprovalTypes.EhsClosureType(kind), id, actor, ApprovalStatus.Rejected);
        if (decided.IsFailure) return decided.Error;
        if (inspection.ClosureRequestedById is { } asked && asked != actor) await EhsAlerts.ClosureReturned(db, inspection, asked);
        Unlock(inspection);
        Note(inspection, EhsReports.ReturnedChange, null, null, reason);
        return null;
    });

    /// <summary>Opens a closed inspection again. Its closed actions stay closed; new findings and actions can be added.</summary>
    public Task<Result<Guid>> Reopen(Guid id, EhsReasonRequest request, Guid actor, EhsInspectionKind kind = EhsInspectionKind.Inspection) => ByTeam(id, kind, EhsInspectionKeys.Of(kind).Reopen, request.Version, actor, inspection =>
    {
        if (inspection.Status != EhsInspectionStatus.Closed) return Task.FromResult(EhsReports.NotClosed);
        if (Reason(request.Reason) is not { } reason) return Task.FromResult(NeedsReason);
        Unlock(inspection);
        inspection.ClosedAt = null;
        inspection.ClosedById = null;
        Note(inspection, EhsReports.ReopenedChange, null, null, reason);
        return Task.FromResult<Error>(null);
    });

    /// <summary>What still stands in the way of closing. Nothing when it is ready.</summary>
    internal static async Task<List<string>> MissingToClose(ApplicationDbContext db, Guid id) =>
        (await Unfinished(db, id).OrderBy(item => item.Number).Select(item => item.Number).ToListAsync()).Select(number => $"Close or cancel action {number}.").ToList();

    /// <summary>The reason of the last step, when that step brought the inspection to where it is now.</summary>
    internal static async Task<string> StatusReason(ApplicationDbContext db, EhsInspection inspection)
    {
        if (inspection.Status is not (EhsInspectionStatus.Submitted or EhsInspectionStatus.Cancelled)) return null;
        string[] steps = inspection.Status == EhsInspectionStatus.Cancelled ? [EhsReports.CancelledChange] : [EhsReports.ReturnedChange, EhsReports.ReopenedChange];
        // Once the inspector has submitted it anew, an older reason no longer applies.
        var since = inspection.Status == EhsInspectionStatus.Submitted ? inspection.SubmittedAt : null;
        return await db.EhsHistory.AsNoTracking().Where(item => item.InspectionId == inspection.Id && item.PartId == null && steps.Contains(item.Change) && (since == null || item.CreatedAt >= since))
            .OrderByDescending(item => item.CreatedAt).Select(item => item.Reason).FirstOrDefaultAsync();
    }

    private static IQueryable<EhsAction> Unfinished(ApplicationDbContext db, Guid inspection) =>
        db.EhsActions.Where(item => item.InspectionId == inspection && item.Status != EhsActionStatus.Closed && item.Status != EhsActionStatus.Cancelled);

    private async Task<Error> NotReady(Guid id) => await MissingToClose(db, id) is { Count: > 0 } missing ? Error.Validation("Ehs.NotReady", "This record cannot be closed yet. " + string.Join(" ", missing)) : null;

    private static void Unlock(EhsInspection inspection)
    {
        inspection.Status = EhsInspectionStatus.Submitted;
        inspection.ClosureRequestedAt = null;
        inspection.ClosureRequestedById = null;
    }
}
