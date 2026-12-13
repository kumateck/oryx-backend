using APP.Extensions;
using APP.IRepository;
using APP.Services.QcWorksheets;
using APP.Utils;
using AutoMapper;
using DOMAIN.Entities.RndAnalyticalMethods;
using DOMAIN.Entities.RndDeviations;
using DOMAIN.Entities.RndDocuments;
using DOMAIN.Entities.RndProjects;
using DOMAIN.Entities.RndStabilityStudies;
using DOMAIN.Entities.RndTestRequests;
using DOMAIN.Entities.RndTrialBatches;
using DOMAIN.Entities.Notifications;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Rnd;

/// <inheritdoc />
public sealed partial class RndStabilityService(ApplicationDbContext context, IMapper mapper, IQcSignatureService signatures) : IRndStabilityService
{
    /// <summary>How far a chamber may sit from the planned condition: 2 degrees and 5% relative humidity (ICH Q1).</summary>
    private const decimal TemperatureTolerance = 2, HumidityTolerance = 5;

    public async Task<Result<Guid>> CreateChamber(CreateRndStabilityChamberRequest request, Guid userId)
    {
        if (await ChamberProblem(request, null) is { } wrong) return wrong;
        var chamber = new RndStabilityChamber { Id = Guid.NewGuid(), CreatedById = userId };
        Fill(chamber, request);
        context.RndStabilityChambers.Add(chamber);
        await context.SaveChangesAsync();
        return chamber.Id;
    }

    public async Task<Result> UpdateChamber(Guid id, CreateRndStabilityChamberRequest request, Guid userId)
    {
        var chamber = await context.RndStabilityChambers.SingleOrDefaultAsync(item => item.Id == id && item.DeletedAt == null);
        if (chamber is null) return RndErrors.NotFound;
        if (await ChamberProblem(request, id) is { } wrong) return wrong;
        if ((chamber.TargetTemperature, chamber.TargetHumidity) != (request.TargetTemperature, request.TargetHumidity)
            && await context.RndStabilityPullPoints.AnyAsync(item => item.RndStabilityChamberId == id && item.PulledAt == null && item.MissedReason == null && item.RndStabilityStudy.Status == RndStabilityStudyStatus.Active))
            return RndErrors.State("ChamberInUse", "Samples are stored here, so its temperature and humidity cannot change. Add another chamber.");
        Fill(chamber, request);
        chamber.LastUpdatedById = userId;
        await context.SaveChangesAsync();
        return Result.Success();
    }

    private async Task<Error> ChamberProblem(CreateRndStabilityChamberRequest request, Guid? id)
    {
        if (string.IsNullOrWhiteSpace(request.Code) || string.IsNullOrWhiteSpace(request.Name)) return RndErrors.Invalid("Chamber", "Give the chamber a code and a name.");
        if (request.TargetHumidity is < 0 or > 100) return RndErrors.Invalid("Humidity", "Humidity is a percentage from 0 to 100.");
        var code = request.Code.Trim();
        return await context.RndStabilityChambers.AnyAsync(item => item.Code == code && item.Id != id && item.DeletedAt == null) ? RndErrors.State("ChamberCode", $"Chamber {code} already exists.") : null;
    }

    private static void Fill(RndStabilityChamber chamber, CreateRndStabilityChamberRequest request)
    {
        (chamber.Code, chamber.Name, chamber.ConditionType) = (request.Code.Trim(), request.Name.Trim(), request.ConditionType?.Trim());
        (chamber.TargetTemperature, chamber.TargetHumidity) = (request.TargetTemperature, request.TargetHumidity);
        (chamber.CalibrationDueDate, chamber.LastCalibratedAt) = (Utc(request.CalibrationDueDate), Utc(request.LastCalibratedAt));
    }

    private static DateTime? Utc(DateTime? date) => date is { } value ? DateTime.SpecifyKind(value, DateTimeKind.Utc) : null;

    public async Task<Result<Paginateable<IEnumerable<RndStabilityChamberDto>>>> GetChambers(int page, int pageSize) =>
        await PaginationHelper.GetPaginatedResultAsync(context.RndStabilityChambers.AsNoTracking().Where(item => item.DeletedAt == null).OrderBy(item => item.Code), page, pageSize, mapper.Map<RndStabilityChamberDto>);

    public async Task<Result<Guid>> CreateStudy(CreateRndStabilityStudyRequest request, Guid userId)
    {
        var project = await context.RndTrialBatches.Where(item => item.Id == request.RndTrialBatchId).Select(item => (Guid?)item.RndProjectId).SingleOrDefaultAsync();
        return await RndWork.Run<Guid>(context, project, userId, PermissionKeys.CanCreateRndStabilityStudy, async work =>
        {
            if (work.Inactive() is { } inactive) return inactive;
            var trial = await context.RndTrialBatches.SingleAsync(item => item.Id == request.RndTrialBatchId);
            if (TrialProblem(trial) is { } unfit) return unfit;
            if (context.Database.IsRelational()) await context.Database.ExecuteSqlInterpolatedAsync($"""SELECT 1 FROM "RndDocuments" WHERE "Id" = {request.ProtocolId} FOR UPDATE""");
            var document = await context.RndDocuments.SingleOrDefaultAsync(item => item.Id == request.ProtocolId && item.RndProjectId == work.Project.Id && item.Kind == RndDocumentKind.StabilityProtocol);
            if (document?.Status != RndDocumentStatus.Approved) return RndErrors.State("Protocol", "Choose an approved stability protocol on this project.");
            if (await context.RndStabilityStudies.AnyAsync(item => item.RndTrialBatchId == trial.Id && item.ProtocolId == document.Id && item.Status == RndStabilityStudyStatus.Active))
                return RndErrors.State("StudyExists", "This batch is already being studied under this protocol.");
            var start = DateTime.SpecifyKind(request.StartDate.Date, DateTimeKind.Utc);
            if (start > work.Now.Date) return RndErrors.Invalid("StartDate", "The study starts when the samples go into the chamber, so the date cannot be in the future.");
            if (start < trial.StartedAt?.Date) return RndErrors.Invalid("StartDate", "The samples cannot have been stored before the batch was made.");

            var protocol = RndJson.Read<RndDocumentContent>(document.ContentJson).StabilityProtocol;
            if (protocol.Purpose != RndStabilityPurpose.Development && await UnvalidatedMethods(protocol) is { } methods) return methods;
            var chambers = await Chambers(protocol, request, work.Now);
            if (chambers.IsFailure) return chambers.Error;

            var study = new RndStabilityStudy
            {
                Id = Guid.NewGuid(), RndProjectId = work.Project.Id, RndTrialBatchId = trial.Id, ProtocolId = document.Id, StartDate = start,
                Code = await RndCodes.Next(context, "RST", context.RndStabilityStudies.IgnoreQueryFilters().Select(item => item.Code)),
            };
            // Month 0 is the same for every condition, so it is tested once.
            for (var index = 0; index < protocol.Conditions.Count; index++)
            {
                var condition = protocol.Conditions[index];
                foreach (var month in condition.Months.Where(item => item > 0 || index == 0).Order())
                    study.PullPoints.Add(new RndStabilityPullPoint
                    {
                        Id = Guid.NewGuid(), ConditionKey = condition.Key, RndStabilityChamberId = chambers.Value[condition.Key].Id, TimePointMonths = month,
                        DueDate = start.AddMonths(month), WindowDays = condition.WindowDays,
                    });
            }
            document.LockedAt ??= work.Now;
            context.RndStabilityStudies.Add(study);
            work.Log(RndAction.StudyStarted, RndSubject.Study, study.Id, $"Started {study.Code} on batch {trial.BatchCode} under {document.Code} version {document.Version}, with {study.PullPoints.Count} pulls.");
            return study.Id;
        });
    }

    private static Error TrialProblem(RndTrialBatch trial) =>
        trial.Status != RndTrialBatchStatus.Ended || trial.RecordReviewedAt is null ? RndErrors.State("TrialReview", "The trial must be ended and its record reviewed first.")
        : trial.DevelopmentUseOnly ? RndErrors.State("DevelopmentOnly", "This batch is for development use only, so it cannot go into a stability study.")
        : trial.ProductDisposition != RndProductDisposition.SentToStability ? RndErrors.State("Product", "The trial record does not say that its product went to stability.")
        : null;

    private async Task<Error> UnvalidatedMethods(RndStabilityProtocolContent protocol)
    {
        var ids = protocol.Tests.Select(item => item.Test.RndAnalyticalMethodId).OfType<Guid>().ToList();
        var names = await context.RndAnalyticalMethods.Where(item => ids.Contains(item.Id) && item.Status != RndAnalyticalMethodStatus.Validated && item.Status != RndAnalyticalMethodStatus.Transferred)
            .Select(item => item.MethodName).ToListAsync();
        return names.Count > 0 ? RndErrors.State("MethodNotValidated", $"A registration or commitment study needs validated methods. Not validated yet: {string.Join(", ", names)}.") : null;
    }

    private async Task<Result<Dictionary<string, RndStabilityChamber>>> Chambers(RndStabilityProtocolContent protocol, CreateRndStabilityStudyRequest request, DateTime now)
    {
        var ids = request.Chambers.Select(item => item.RndStabilityChamberId).ToList();
        var known = await context.RndStabilityChambers.Where(item => ids.Contains(item.Id) && item.DeletedAt == null).ToDictionaryAsync(item => item.Id);
        var chosen = new Dictionary<string, RndStabilityChamber>();
        foreach (var condition in protocol.Conditions)
        {
            var choice = request.Chambers.Where(item => item.ConditionKey == condition.Key).ToList();
            if (choice.Count != 1 || !known.TryGetValue(choice[0].RndStabilityChamberId, out var chamber)) return RndErrors.Invalid("Chamber", $"Choose one chamber for {condition.Key}.");
            if (Math.Abs(chamber.TargetTemperature - condition.Temperature) > TemperatureTolerance)
                return RndErrors.State("ChamberTemperature", $"{chamber.Name} runs at {RndStageRules.Number(chamber.TargetTemperature)} °C. {condition.Key} needs {RndStageRules.Number(condition.Temperature)} °C.");
            if (condition.Humidity is { } humidity && (chamber.TargetHumidity is not { } actual || Math.Abs(actual - humidity) > HumidityTolerance))
                return RndErrors.State("ChamberHumidity", $"{chamber.Name} does not hold the {RndStageRules.Number(humidity)}% humidity that {condition.Key} needs.");
            if (chamber.CalibrationDueDate is not { } due || due.Date < now.Date) return RndErrors.State("ChamberCalibration", $"{chamber.Name} is out of calibration.");
            chosen[condition.Key] = chamber;
        }
        return chosen;
    }

    private async Task<Result<T>> OnPull<T>(Guid pullPointId, Guid userId, Func<RndWork, RndStabilityPullPoint, Task<Result<T>>> change)
    {
        var project = await context.RndStabilityPullPoints.Where(item => item.Id == pullPointId).Select(item => (Guid?)item.RndStabilityStudy.RndProjectId).SingleOrDefaultAsync();
        return await RndWork.Run<T>(context, project, userId, PermissionKeys.CanPullRndStabilitySample, async work =>
        {
            var pull = await context.RndStabilityPullPoints.Include(item => item.RndStabilityStudy).ThenInclude(item => item.Protocol)
                .Include(item => item.RndStabilityStudy).ThenInclude(item => item.RndTrialBatch).SingleAsync(item => item.Id == pullPointId);
            // A study can outlive development: long-term and commitment batches are still pulled after the project is completed.
            if (pull.RndStabilityStudy.Status != RndStabilityStudyStatus.Active) return RndErrors.State("StudyClosed", "This study is closed.");
            if (pull.PulledAt is not null || pull.MissedReason is not null) return RndErrors.State("PullDone", "This pull has already been recorded.");
            return await change(work, pull);
        });
    }

    private static string Point(RndStabilityPullPoint pull) => pull.TimePointMonths == 0 ? "month 0" : $"{pull.ConditionKey}, month {pull.TimePointMonths}";

    public Task<Result<Guid>> Pull(Guid pullPointId, PullRndStabilitySampleRequest request, Guid userId) =>
        OnPull<Guid>(pullPointId, userId, async (work, pull) =>
        {
            if (request.Quantity <= 0 || request.Containers <= 0) return RndErrors.Invalid("Sample", "Enter how much was taken and from how many containers.");
            var unit = await context.UnitOfMeasures.SingleOrDefaultAsync(item => item.Id == request.UoMId);
            if (unit is null) return RndErrors.Invalid("Unit", "Choose the sample unit.");
            var study = pull.RndStabilityStudy;
            var days = (work.Now.Date - pull.DueDate.Date).Days;
            var outside = Math.Abs(days) > pull.WindowDays;
            if (outside && string.IsNullOrWhiteSpace(request.Note))
                return RndErrors.Invalid("Note", $"This pull is {Math.Abs(days)} days {(days > 0 ? "late" : "early")}. The window is {pull.WindowDays} days. Say why.");

            var protocol = RndJson.Read<RndDocumentContent>(study.Protocol.ContentJson).StabilityProtocol;
            var atr = new RndTestRequest
            {
                Id = Guid.NewGuid(), RndTrialBatchId = study.RndTrialBatchId, RndStabilityStudyId = study.Id, SampleType = RndSampleType.Stability, HoldsTrial = false,
                Purpose = $"Stability study {study.Code}, {Point(pull)}", RequestedById = userId, Status = RndTestRequestStatus.Sampled,
                SampleQuantity = request.Quantity, SampleUoMId = unit.Id, ContainersSampled = request.Containers, SamplingNote = request.Note?.Trim(), SampledAt = work.Now, SampledById = userId,
                Code = await RndCodes.Next(context, "RATR", context.RndTestRequests.Select(item => item.Code)),
            };
            if (await RndTestRequestService.AddTests(context, atr, work.Project.Id, protocol.Tests.Select(item => item.Test)) is { } wrong) return wrong;
            context.RndTestRequests.Add(atr);
            await RndAlerts.Ask(context, NotificationType.RndTestWaiting, PermissionKeys.CanReceiveRndTestSample, userId, $"The stability sample for {atr.Code} is ready for QC to receive.");
            (pull.PulledAt, pull.PulledById, pull.RndTestRequestId) = (work.Now, userId, atr.Id);
            work.Log(RndAction.SamplePulled, RndSubject.Study, study.Id, $"Took the sample for {Point(pull)} and raised {atr.Code}.", request.Note?.Trim());
            var requested = RndLedger.Event(work.Project.Id, work.Actor, work.Now, RndAction.TestRequested, $"Raised {atr.Code} for stability study {study.Code}, {Point(pull)}.", null);
            (requested.RndTrialBatchId, requested.RndTestRequestId) = (atr.RndTrialBatchId, atr.Id);
            context.RndEvents.Add(requested);
            if (outside)
                await RndDeviationService.Raise(context, work.Project.Id, work.Actor, work.Now, RndDeviationSource.PullWindowMissed,
                    $"{study.Code}: the sample for {Point(pull)} was taken {Math.Abs(days)} days {(days > 0 ? "late" : "early")}. {request.Note.Trim()}", studyId: study.Id);
            return atr.Id;
        });

    public async Task<Result> Miss(Guid pullPointId, RndTrialReasonRequest request, Guid userId)
    {
        var result = await OnPull<bool>(pullPointId, userId, async (work, pull) =>
        {
            if (string.IsNullOrWhiteSpace(request.Reason)) return RndErrors.Invalid("Reason", "Say why the sample was not taken.");
            if (work.Now.Date <= pull.DueDate.Date.AddDays(pull.WindowDays)) return RndErrors.State("NotMissed", "The sample can still be taken on time.");
            pull.MissedReason = request.Reason.Trim();
            work.Log(RndAction.PullMissed, RndSubject.Study, pull.RndStabilityStudyId, $"Recorded that the sample for {Point(pull)} was not taken.", pull.MissedReason);
            await RndDeviationService.Raise(context, work.Project.Id, work.Actor, work.Now, RndDeviationSource.PullWindowMissed,
                $"{pull.RndStabilityStudy.Code}: the sample for {Point(pull)} was not taken. {pull.MissedReason}", studyId: pull.RndStabilityStudyId);
            return true;
        });
        return result.IsFailure ? Result.Failure(result.Errors) : Result.Success();
    }

    public async Task<Result> Close(Guid id, CloseRndStabilityStudyRequest request, Guid userId)
    {
        var proof = await signatures.VerifyAsync(userId, request.Password);
        if (proof.IsFailure) return proof;
        var project = await context.RndStabilityStudies.Where(item => item.Id == id).Select(item => (Guid?)item.RndProjectId).SingleOrDefaultAsync();
        return await RndWork.Run(context, project, userId, PermissionKeys.CanCloseRndStabilityStudy, async work =>
        {
            var study = await Studies().AsTracking().SingleAsync(item => item.Id == id);
            if (study.Status != RndStabilityStudyStatus.Active) return RndErrors.State("StudyClosed", "This study is already closed.");
            if (string.IsNullOrWhiteSpace(request.Conclusion)) return RndErrors.Invalid("Conclusion", "Write the conclusion.");
            if (study.PullPoints.FirstOrDefault(item => item.RndTestRequest is { } atr && RndTrialWork.IsOpen(atr)) is { } testing)
                return RndErrors.State("Testing", $"QC has not decided {testing.RndTestRequest.Code}.");
            if (request.IsComplete && study.PullPoints.Where(item => item.PulledAt is null && item.MissedReason is null).MinBy(item => item.DueDate) is { } waiting)
                return RndErrors.State("PullsLeft", $"The schedule is not finished: {Point(waiting)} is due on {waiting.DueDate:d MMM yyyy}. End the study early instead, and say why in the conclusion.");
            var deviations = await context.RndDeviations.Where(item => item.RndStabilityStudyId == id && item.Status != RndDeviationStatus.Closed).Select(item => item.Code).ToListAsync();
            if (deviations.Count > 0) return RndErrors.State("DeviationOpen", $"Close these deviations first: {string.Join(", ", deviations)}.");
            var protocol = RndJson.Read<RndDocumentContent>(study.Protocol.ContentJson).StabilityProtocol;
            if (request.ShelfLifeMonths is { } life && ShelfLifeProblem(study, protocol, life) is { } tooLong) return tooLong;

            (study.Status, study.Conclusion, study.ConcludedShelfLifeMonths) = (request.IsComplete ? RndStabilityStudyStatus.Completed : RndStabilityStudyStatus.Terminated, request.Conclusion.Trim(), request.ShelfLifeMonths);
            (study.ClosedAt, study.ClosedById) = (work.Now, userId);
            work.Log(RndAction.StudyClosed, RndSubject.Study, id, $"{(request.IsComplete ? "Completed" : "Ended early")} {study.Code}.", study.Conclusion.Clip());
            work.Sign(RndSignatureMeaning.StudyClosed, RndSubject.Study, id, study.Code, new
            {
                Batch = study.RndTrialBatch.BatchCode, Protocol = $"{study.Protocol.Code} version {study.Protocol.Version}", study.Protocol.ContentHash, study.Status, study.Conclusion, study.ConcludedShelfLifeMonths,
                Series = RndStabilityMath.Series(protocol, study.PullPoints),
            });
            return null;
        });
    }

    /// <summary>A shelf life may go past the long-term data by up to 12 months, and never past twice what was tested (ICH Q1).</summary>
    private static Error ShelfLifeProblem(RndStabilityStudy study, RndStabilityProtocolContent protocol, decimal months)
    {
        if (months <= 0) return RndErrors.Invalid("ShelfLife", "The shelf life must be more than zero months.");
        var keys = protocol.Conditions.Where(item => item.Type == RndStabilityConditionType.LongTerm).Select(item => item.Key).ToHashSet();
        var tested = study.PullPoints.Where(item => keys.Contains(item.ConditionKey) && item.RndTestRequest?.Status == RndTestRequestStatus.Released).Select(item => item.TimePointMonths).DefaultIfEmpty().Max();
        var most = Math.Min(tested * 2, tested + 12);
        return months > most ? RndErrors.State("ShelfLife", $"The long-term data covers {tested} months, so it supports at most {most} months.") : null;
    }
}
