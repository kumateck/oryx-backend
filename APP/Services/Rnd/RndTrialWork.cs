using APP.Services.Authorization;
using DOMAIN.Entities.RndDeviations;
using DOMAIN.Entities.RndTestRequests;
using DOMAIN.Entities.RndTrialBatches;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Rnd;

/// <summary>
/// One change to one trial. The trial row is locked first, so two people acting on the same trial are taken in turn and
/// each sees the other's result. The change, its event and any signature are saved together or not at all.
/// </summary>
internal sealed class RndTrialWork
{
    private readonly ApplicationDbContext context;

    private RndTrialWork(ApplicationDbContext context, RndTrialBatch trial, User actor, List<RndTestRequest> requests)
    {
        this.context = context;
        (Trial, Actor, Requests) = (trial, actor, requests);
    }

    internal RndTrialBatch Trial { get; }
    internal User Actor { get; }
    internal List<RndTestRequest> Requests { get; }
    internal DateTime Now { get; } = DateTime.UtcNow;
    internal string ActorName => RndPeople.Name(Actor);

    internal static async Task<Result<T>> Run<T>(
        ApplicationDbContext context, Guid trialId, Guid userId, string permission, Func<RndTrialWork, Task<Result<T>>> change)
    {
        // Moving stock opens the transaction first, because it also has to lock the stock tables.
        await using var transaction = context.Database.IsRelational() && context.Database.CurrentTransaction is null ? await context.Database.BeginTransactionAsync() : null;
        var locked = !context.Database.IsRelational()
            ? context.RndTrialBatches.AsQueryable()
            : context.RndTrialBatches.FromSqlInterpolated($"""SELECT * FROM "RndTrialBatches" WHERE "Id" = {trialId} FOR UPDATE""");
        var trial = await locked.SingleOrDefaultAsync(item => item.Id == trialId);

        // After the lock: a permission taken away while this call waited must not be used.
        if (!(await CurrentPermissionSet.Load(context, userId)).Contains(permission)) return RndTrialErrors.NotAllowed;
        if (trial is null) return RndTrialErrors.TrialNotFound;

        await context.Entry(trial).Reference(item => item.RndProject).LoadAsync();
        await context.Entry(trial).Collection(item => item.Stages).Query().Include(item => item.Entries).Where(item => item.DeletedAt == null).LoadAsync();
        var work = new RndTrialWork(context, trial,
            await context.Users.SingleAsync(item => item.Id == userId),
            await context.RndTestRequests.Where(item => item.RndTrialBatchId == trialId && item.RndStabilityStudyId == null).ToListAsync());

        var result = await change(work);
        if (result.IsFailure)
        {
            // Nothing half-done may be saved by a later call on the same context.
            context.ChangeTracker.Clear();
            return result;
        }

        await context.SaveChangesAsync();
        if (transaction is not null) await transaction.CommitAsync();
        return result;
    }

    internal List<RndTrialStage> Stages => Trial.Stages.Where(item => item.DeletedAt == null).OrderBy(item => item.Number).ToList();

    internal RndTrialStage RunningStage => Stages.SingleOrDefault(item => item.Status == RndTrialStageStatus.Running);

    internal static bool IsOpen(RndTestRequest request) => request.Status < RndTestRequestStatus.Released;

    internal IEnumerable<RndTestRequest> OpenRequests => Requests.Where(IsOpen);

    /// <summary>Rejected stages that nobody has yet repeated to completion. Rejected material goes no further.</summary>
    internal List<RndTrialStage> UnresolvedRejections()
    {
        var stages = Stages;
        bool Resolved(RndTrialStage stage) => stages.Any(repeat => repeat.RepeatsStageId == stage.Id
            && (repeat.Status == RndTrialStageStatus.Completed || repeat.Status == RndTrialStageStatus.Rejected && Resolved(repeat)));
        return stages.Where(item => item.Status == RndTrialStageStatus.Rejected && !Resolved(item)).ToList();
    }

    /// <summary>Refuses unless work can be recorded now, and says what the trial is waiting for.</summary>
    internal Error NotInProgress() => Trial.Status switch
    {
        RndTrialBatchStatus.InProgress => null,
        RndTrialBatchStatus.WaitingForQc => RndTrialErrors.State("WaitingForQc",
            $"The trial is waiting for QC to decide {string.Join(", ", OpenRequests.Where(item => item.HoldsTrial).Select(item => item.Code))}."),
        RndTrialBatchStatus.OnHold => RndTrialErrors.State("OnHold", "The trial is on hold. Resume it first."),
        RndTrialBatchStatus.Planned => RndTrialErrors.State("NotStarted", "The trial has not been started."),
        _ => Closed(),
    };

    internal Error Closed() => Trial.Status is RndTrialBatchStatus.Ended or RndTrialBatchStatus.Aborted
        ? RndTrialErrors.State("Closed", $"The trial has been {(Trial.Status == RndTrialBatchStatus.Ended ? "ended" : "aborted")}. Its record can no longer change.")
        : null;

    /// <summary>Sets a running trial to waiting or in progress from its open requests. A hold stays until R&amp;D resumes.</summary>
    internal void Settle()
    {
        if (Trial.Status is RndTrialBatchStatus.InProgress or RndTrialBatchStatus.WaitingForQc)
            Trial.Status = OpenRequests.Any(item => item.HoldsTrial) ? RndTrialBatchStatus.WaitingForQc : RndTrialBatchStatus.InProgress;
    }

    internal void LimitToDevelopment(string reason)
    {
        if (Trial.DevelopmentUseOnly) return;
        Trial.DevelopmentUseOnly = true;
        Trial.DevelopmentUseReason = reason;
    }

    internal void Log(RndAction action, string detail, string reason = null, RndTrialStage stage = null, RndTestRequest request = null)
    {
        var row = RndLedger.Event(Trial.RndProjectId, Actor, Now, action, detail, reason);
        (row.RndTrialBatchId, row.RndTrialStageId, row.RndTestRequestId) = (Trial.Id, stage?.Id, request?.Id);
        context.RndEvents.Add(row);
    }

    /// <summary>The caller has already proved the password.</summary>
    internal void Sign(RndSignatureMeaning meaning, object content, RndTestRequest request = null)
    {
        var row = RndLedger.Signature(Trial.RndProjectId, Actor, Now, Trial.BatchCode, meaning, content);
        (row.RndTrialBatchId, row.RndTestRequestId) = (Trial.Id, request?.Id);
        context.RndSignatures.Add(row);
    }

    /// <summary>Raises a deviation for something the system itself noticed.</summary>
    internal Task<RndDeviation> Deviate(RndDeviationSource source, string description, RndTrialStage stage = null) =>
        RndDeviationService.Raise(context, Trial.RndProjectId, Actor, Now, source, description, trialId: Trial.Id, stageId: stage?.Id);
}

internal static class RndPeople
{
    internal static string Name(User user) =>
        $"{user.FirstName} {user.LastName}".Trim() is { Length: > 0 } name ? name : user.UserName ?? user.Email ?? user.Id.ToString();

    internal static RndPersonDto Person(User user) => user is null ? null : new RndPersonDto(user.Id, Name(user));
}
