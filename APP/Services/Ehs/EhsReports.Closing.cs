using APP.Services.Approvals;
using APP.Utils;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Ehs;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Ehs;

/// <summary>
/// The end of a report: somebody asks to close it, somebody else closes or returns it, and a closed one can be opened again.
/// The approval engine decides whose turn it is. A report is never closed by the system, also when Settings names nobody.
/// </summary>
public sealed partial class EhsReports
{
    internal const string ReturnedChange = "Closing returned", ReopenedChange = "Opened again", CancelledChange = "Cancelled";
    internal static readonly Error NotWaiting = Error.Conflict("Ehs.NotWaiting", "This record is not waiting to be closed.");
    private static readonly Error NeedsReason = Error.Validation("Ehs.Reason", "Give a reason of 1000 characters or fewer.");

    internal static readonly Error Waiting = Error.Conflict("Ehs.Waiting", "Somebody is deciding whether to close this record. It must be returned before it can be cancelled.");
    internal static readonly Error NotClosed = Error.Conflict("Ehs.NotClosed", "Only a closed record can be opened again.");

    internal static string RequestKey(EhsReportKind kind) => kind == EhsReportKind.Incident ? PermissionKeys.CanRequestIncidentClosure : PermissionKeys.CanRequestObservationClosure;
    internal static string CloseKey(EhsReportKind kind) => kind == EhsReportKind.Incident ? PermissionKeys.CanCloseIncident : PermissionKeys.CanCloseObservation;
    internal static string ReopenKey(EhsReportKind kind) => kind == EhsReportKind.Incident ? PermissionKeys.CanReopenIncident : PermissionKeys.CanReopenObservation;
    internal static string CancelKey(EhsReportKind kind) => kind == EhsReportKind.Incident ? PermissionKeys.CanCancelIncident : PermissionKeys.CanCancelObservation;

    /// <summary>Asks for the closing. From now on nothing in the report changes until somebody decides.</summary>
    public Task<Result<Guid>> RequestClosure(EhsReportKind kind, Guid id, int version, Guid actor) => Change(kind, id, RequestKey(kind), version, actor, async (report, _) =>
    {
        if (Closed(report) is { } closed) return closed;
        if (await NotReady(report) is { } missing) return missing;
        report.Status = EhsReportStatus.AwaitingClosure;
        report.ClosureRequestedAt = DateTime.UtcNow;
        report.ClosureRequestedById = actor;
        Note(report, "Closing requested", null, null);
        await DirectApprovals.Automatic(db, DirectApprovalTypes.EhsClosureType(kind), id, actor);
        return null;
    });

    /// <summary>Closes it, or signs one of several stages. What had to be ready is checked again, because the rules may have changed.</summary>
    public Task<Result<Guid>> Close(EhsReportKind kind, Guid id, int version, Guid actor) => Change(kind, id, CloseKey(kind), version, actor, async (report, _) =>
    {
        if (report.Status != EhsReportStatus.AwaitingClosure) return NotWaiting;
        var decided = await DirectApprovals.Decide(db, DirectApprovalTypes.EhsClosureType(kind), id, actor, ApprovalStatus.Approved);
        if (decided.IsFailure) return decided.Error;
        if (await NotReady(report) is { } missing) return missing;
        if (!decided.Value)
        {
            Note(report, "Closing approved, waits for the next person", null, null);
            return null;
        }
        report.Status = EhsReportStatus.Closed;
        report.ClosedAt = DateTime.UtcNow;
        report.ClosedById = actor;
        Note(report, "Closed", null, null);
        return null;
    });

    /// <summary>Sends it back to the EHS team instead of closing it.</summary>
    public Task<Result<Guid>> ReturnClosure(EhsReportKind kind, Guid id, EhsReasonRequest request, Guid actor) => Change(kind, id, CloseKey(kind), request.Version, actor, async (report, _) =>
    {
        if (report.Status != EhsReportStatus.AwaitingClosure) return NotWaiting;
        if (ReasonOf(request) is not { } reason) return NeedsReason;
        // The reason stays in the EHS history: the approval log is read outside EHS.
        var decided = await DirectApprovals.Decide(db, DirectApprovalTypes.EhsClosureType(kind), id, actor, ApprovalStatus.Rejected);
        if (decided.IsFailure) return decided.Error;
        if (report.ClosureRequestedById is { } asked && asked != actor) await EhsAlerts.ClosureReturned(db, report, asked);
        Unlock(report);
        Note(report, ReturnedChange, null, null, reason: reason);
        return null;
    });

    /// <summary>Opens a closed report again. Its closed actions stay closed; new ones can be given.</summary>
    public Task<Result<Guid>> Reopen(EhsReportKind kind, Guid id, EhsReasonRequest request, Guid actor) => Change(kind, id, ReopenKey(kind), request.Version, actor, (report, _) =>
    {
        if (report.Status != EhsReportStatus.Closed) return Fails(NotClosed);
        if (ReasonOf(request) is not { } reason) return Fails(NeedsReason);
        Unlock(report);
        report.ClosedAt = null;
        report.ClosedById = null;
        Note(report, ReopenedChange, null, null, reason: reason);
        return Fine;
    });

    /// <summary>A duplicate or not genuine. It stays visible with the reason, and nobody has to finish its actions any more.</summary>
    public Task<Result<Guid>> Cancel(EhsReportKind kind, Guid id, EhsReasonRequest request, Guid actor) => Change(kind, id, CancelKey(kind), request.Version, actor, async (report, _) =>
    {
        if (report.Status == EhsReportStatus.AwaitingClosure) return Waiting;
        if (report.Status is not (EhsReportStatus.Reported or EhsReportStatus.InProgress)) return NotOpen;
        if (ReasonOf(request) is not { } reason) return NeedsReason;
        report.Status = EhsReportStatus.Cancelled;
        Note(report, CancelledChange, null, null, reason: reason);
        foreach (var action in await Unfinished(db, id).ToListAsync())
        {
            action.Status = EhsActionStatus.Cancelled;
            action.Version++;
            Note(report, "Action cancelled", null, null, action.Id, reason: "The record it belongs to was cancelled.");
        }
        return null;
    });

    /// <summary>What still stands in the way of closing, for the person who reads it. Nothing when it is ready.</summary>
    internal static async Task<List<string>> Missing(ApplicationDbContext db, EhsReport report)
    {
        var missing = new List<string>();
        if (report.Types.Count == 0) missing.Add("Choose at least one type.");
        if (report.Kind == EhsReportKind.Incident)
        {
            if (report.SeverityId is null) missing.Add("Choose the severity.");
            if (report.WorkRelated == EhsWorkRelated.NotYetKnown) missing.Add("Say whether it is work related.");
            if (string.IsNullOrWhiteSpace(report.RootCause) && (await EhsSetup.Rules(db)).RootCauseNeeded) missing.Add("Enter the root cause.");
        }
        foreach (var number in await Unfinished(db, report.Id).OrderBy(item => item.Number).Select(item => item.Number).ToListAsync()) missing.Add($"Close or cancel action {number}.");
        return missing;
    }

    /// <summary>The reason of the last step, when that step brought the report to where it is now.</summary>
    internal static async Task<string> StatusReason(ApplicationDbContext db, EhsReport report)
    {
        if (report.Status is not (EhsReportStatus.InProgress or EhsReportStatus.Cancelled)) return null;
        string[] steps = report.Status == EhsReportStatus.Cancelled ? [CancelledChange] : [ReturnedChange, ReopenedChange];
        return await db.EhsHistory.AsNoTracking().Where(item => item.ReportId == report.Id && item.PartId == null && steps.Contains(item.Change))
            .OrderByDescending(item => item.CreatedAt).Select(item => item.Reason).FirstOrDefaultAsync();
    }

    private static IQueryable<EhsAction> Unfinished(ApplicationDbContext db, Guid report) =>
        db.EhsActions.Where(item => item.ReportId == report && item.Status != EhsActionStatus.Closed && item.Status != EhsActionStatus.Cancelled);

    private async Task<Error> NotReady(EhsReport report) => await Missing(db, report) is { Count: > 0 } missing
        ? Error.Validation("Ehs.NotReady", "This record cannot be closed yet. " + string.Join(" ", missing)) : null;

    private static void Unlock(EhsReport report)
    {
        report.Status = EhsReportStatus.InProgress;
        report.ClosureRequestedAt = null;
        report.ClosureRequestedById = null;
    }

    private static string ReasonOf(EhsReasonRequest request) => TooLong(request.Reason, 1000) ? null : Clean(request.Reason);
}
