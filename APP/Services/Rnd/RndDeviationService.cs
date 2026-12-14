using APP.Extensions;
using APP.IRepository;
using APP.Services.QcWorksheets;
using APP.Utils;
using DOMAIN.Entities.RndDeviations;
using DOMAIN.Entities.RndTrialBatches;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Rnd;

/// <inheritdoc />
public sealed class RndDeviationService(ApplicationDbContext context, IQcSignatureService signatures) : IRndDeviationService
{
    /// <summary>Adds a deviation and its event inside the caller's transaction.</summary>
    internal static async Task<RndDeviation> Raise(ApplicationDbContext context, Guid projectId, User actor, DateTime now, RndDeviationSource source, string description,
        Guid? trialId = null, Guid? stageId = null, Guid? studyId = null, Guid? transferId = null)
    {
        var row = new RndDeviation
        {
            Id = Guid.NewGuid(), RndProjectId = projectId, RndTrialBatchId = trialId, RndTrialStageId = stageId, RndStabilityStudyId = studyId, RndTechnologyTransferId = transferId,
            Code = await RndCodes.Next(context, "RDV", context.RndDeviations.IgnoreQueryFilters().Select(item => item.Code), context.RndDeviations.Local.Select(item => item.Code).ToList()),
            Source = source, Description = description.Clip(), RaisedById = actor.Id, RaisedAt = now,
        };
        context.RndDeviations.Add(row);
        var note = RndLedger.Event(projectId, actor, now, RndAction.DeviationRaised, $"{(source == RndDeviationSource.Manual ? "Raised" : "The system raised")} {row.Code}: {description}", null);
        (note.Subject, note.SubjectId, note.RndTrialBatchId, note.RndTrialStageId) = (RndSubject.Deviation, row.Id, trialId, stageId);
        context.RndEvents.Add(note);
        return row;
    }

    public Task<Result<Guid>> RaiseDeviation(RaiseRndDeviationRequest request, Guid userId) =>
        RndWork.Run<Guid>(context, request.RndProjectId, userId, PermissionKeys.CanRaiseRndDeviation, async work =>
        {
            if (string.IsNullOrWhiteSpace(request.Description)) return RndErrors.Invalid("Description", "Say what happened.");
            var project = work.Project.Id;
            if (request.RndTrialBatchId is { } trialId)
            {
                var trial = await context.RndTrialBatches.SingleOrDefaultAsync(item => item.Id == trialId && item.RndProjectId == project);
                if (trial is null) return RndErrors.Invalid("Trial", "Choose a trial on this project.");
                if (trial.RecordReviewedAt is not null) return RndErrors.State("Reviewed", "The trial record has been reviewed and can no longer change.");
                if (request.RndTrialStageId is { } stageId && !await context.RndTrialStages.AnyAsync(item => item.Id == stageId && item.RndTrialBatchId == trialId))
                    return RndErrors.Invalid("Stage", "Choose a stage on this trial.");
            }
            else if (request.RndTrialStageId is not null) return RndErrors.Invalid("Stage", "Choose the trial as well as the stage.");
            if (request.RndStabilityStudyId is { } study && !await context.RndStabilityStudies.AnyAsync(item => item.Id == study && item.RndProjectId == project))
                return RndErrors.Invalid("Study", "Choose a stability study on this project.");
            if (request.RndTechnologyTransferId is { } transfer && !await context.RndTechnologyTransfers.AnyAsync(item => item.Id == transfer && item.RndProjectId == project))
                return RndErrors.Invalid("Transfer", "Choose a transfer on this project.");
            var row = await Raise(context, project, work.Actor, work.Now, RndDeviationSource.Manual, request.Description.Trim(),
                request.RndTrialBatchId, request.RndTrialStageId, request.RndStabilityStudyId, request.RndTechnologyTransferId);
            return row.Id;
        });

    private async Task<Result> Change(Guid id, Guid userId, string permission, Func<RndWork, RndDeviation, Task<Error>> change)
    {
        var project = await context.RndDeviations.Where(item => item.Id == id).Select(item => (Guid?)item.RndProjectId).SingleOrDefaultAsync();
        return await RndWork.Run(context, project, userId, permission, async work => await change(work, await context.RndDeviations.SingleAsync(item => item.Id == id)));
    }

    public Task<Result> Assess(Guid id, AssessRndDeviationRequest request, Guid userId) =>
        Change(id, userId, PermissionKeys.CanAssessRndDeviation, (work, row) =>
        {
            Error refused =
                row.Status == RndDeviationStatus.Closed ? RndErrors.State("Closed", "This deviation is closed.")
                : request.Severity is null ? RndErrors.Invalid("Severity", "Choose how serious it is.")
                : string.IsNullOrWhiteSpace(request.RootCause) ? RndErrors.Invalid("RootCause", "Write the cause, or say what was checked and why it is not known.")
                : string.IsNullOrWhiteSpace(request.Impact) ? RndErrors.Invalid("Impact", "Say what it means for the product and the conclusions.")
                : string.IsNullOrWhiteSpace(request.CorrectiveAction) ? RndErrors.Invalid("Action", "Say what was done, or why nothing is needed.")
                : null;
            if (refused is not null) return Task.FromResult(refused);
            (row.Status, row.Severity, row.LimitsToDevelopment) = (RndDeviationStatus.Assessed, request.Severity, request.LimitsToDevelopment);
            (row.RootCause, row.Impact, row.CorrectiveAction) = (request.RootCause.Trim(), request.Impact.Trim(), request.CorrectiveAction.Trim());
            (row.AssessedAt, row.AssessedById) = (work.Now, userId);
            // The earlier wording stays readable in the event log when an assessment is written again.
            work.Log(RndAction.DeviationAssessed, RndSubject.Deviation, id,
                $"Assessed {row.Code} as {row.Severity.ToString().ToLowerInvariant()}. Cause: {row.RootCause} Impact: {row.Impact} Action: {row.CorrectiveAction}", trialId: row.RndTrialBatchId);
            return Task.FromResult<Error>(null);
        });

    public async Task<Result> Close(Guid id, CloseRndDeviationRequest request, Guid userId)
    {
        var proof = await signatures.VerifyAsync(userId, request.Password);
        if (proof.IsFailure) return proof;
        return await Change(id, userId, PermissionKeys.CanCloseRndDeviation, async (work, row) =>
        {
            if (row.Status == RndDeviationStatus.Open) return RndErrors.State("NotAssessed", "Assess the deviation before closing it.");
            if (row.Status == RndDeviationStatus.Closed) return RndErrors.State("Closed", "This deviation is already closed.");
            if (row.AssessedById == userId || row.RaisedById == userId) return RndErrors.State("CloseOwn", "You raised or assessed this deviation, so someone else must close it.");
            if (string.IsNullOrWhiteSpace(request.ClosureNote)) return RndErrors.Invalid("ClosureNote", "Say why it can be closed.");
            (row.Status, row.ClosedAt, row.ClosedById, row.ClosureNote) = (RndDeviationStatus.Closed, work.Now, userId, request.ClosureNote.Trim());
            if (row.LimitsToDevelopment && row.RndTrialBatchId is { } trialId)
            {
                // Project first, then trial: the same order everywhere, so two changes can never wait for each other.
                if (context.Database.IsRelational()) await context.Database.ExecuteSqlInterpolatedAsync($"""SELECT 1 FROM "RndTrialBatches" WHERE "Id" = {trialId} FOR UPDATE""");
                var trial = await context.RndTrialBatches.SingleAsync(item => item.Id == trialId);
                if (!trial.DevelopmentUseOnly) (trial.DevelopmentUseOnly, trial.DevelopmentUseReason) = (true, $"{row.Code}: {row.Impact}".Clip());
            }
            work.Log(RndAction.DeviationClosed, RndSubject.Deviation, id, $"Closed {row.Code}.", row.ClosureNote, row.RndTrialBatchId);
            work.Sign(RndSignatureMeaning.DeviationClosed, RndSubject.Deviation, id, row.Code,
                new { row.Description, row.Severity, row.RootCause, row.Impact, row.CorrectiveAction, row.LimitsToDevelopment, row.ClosureNote }, row.RndTrialBatchId);
            return null;
        });
    }

    internal static IQueryable<RndDeviation> Rows(ApplicationDbContext context) => context.RndDeviations.AsNoTracking().IgnoreQueryFilters().Include(item => item.RndProject)
        .Include(item => item.RndTrialBatch).Include(item => item.RndTrialStage).Include(item => item.RaisedBy).Include(item => item.AssessedBy).Include(item => item.ClosedBy);

    internal static RndDeviationDto Read(RndDeviation item) => new()
    {
        Id = item.Id, RndProjectId = item.RndProjectId, ProjectCode = item.RndProject?.Code, RndTrialBatchId = item.RndTrialBatchId, BatchCode = item.RndTrialBatch?.BatchCode,
        RndTrialStageId = item.RndTrialStageId, StageName = item.RndTrialStage?.Name, RndStabilityStudyId = item.RndStabilityStudyId, RndTechnologyTransferId = item.RndTechnologyTransferId,
        Code = item.Code, Source = item.Source, Description = item.Description, Status = item.Status, Severity = item.Severity, RaisedBy = RndPeople.Person(item.RaisedBy),
        RaisedAt = item.RaisedAt, RootCause = item.RootCause, Impact = item.Impact, CorrectiveAction = item.CorrectiveAction, LimitsToDevelopment = item.LimitsToDevelopment,
        AssessedAt = item.AssessedAt, AssessedBy = RndPeople.Person(item.AssessedBy), ClosedAt = item.ClosedAt, ClosedBy = RndPeople.Person(item.ClosedBy), ClosureNote = item.ClosureNote,
    };

    public async Task<Result<Paginateable<IEnumerable<RndDeviationDto>>>> GetDeviations(int page, int pageSize, string searchQuery, RndDeviationStatus? status, Guid? projectId)
    {
        var query = Rows(context);
        if (status is { } state) query = query.Where(item => item.Status == state);
        if (projectId is { } project) query = query.Where(item => item.RndProjectId == project);
        if (!string.IsNullOrWhiteSpace(searchQuery)) query = query.WhereSearch(searchQuery, item => item.Code, item => item.Description);
        return await PaginationHelper.GetPaginatedResultAsync(query.OrderByDescending(item => item.RaisedAt), page, pageSize, Read);
    }

    public async Task<Result<RndDeviationDto>> GetDeviation(Guid id) =>
        await Rows(context).SingleOrDefaultAsync(item => item.Id == id) is { } row ? Read(row) : RndErrors.NotFound;
}
