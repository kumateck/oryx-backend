using APP.Utils;
using DOMAIN.Entities.RndDeviations;
using DOMAIN.Entities.RndTestRequests;
using DOMAIN.Entities.RndTrialBatches;
using SHARED;

using DOMAIN.Entities.Notifications;
namespace APP.Services.Rnd;

/// <summary>Results and QC's signed decision, which is what lets the trial continue.</summary>
public sealed partial class RndTestRequestService
{
    public Task<Result<Guid>> RecordResult(Guid id, RecordRndTestResultRequest request, Guid userId) =>
        Change<Guid>(id, userId, PermissionKeys.CanRecordRndTestResult, (work, atr) => Task.FromResult(Record(work, atr, request, userId)));

    private Result<Guid> Record(RndTrialWork work, RndTestRequest atr, RecordRndTestResultRequest request, Guid userId)
    {
        if (atr.Status is not (RndTestRequestStatus.Received or RndTestRequestStatus.Testing))
            return RndTrialErrors.TestState("Results", atr.Status < RndTestRequestStatus.Received
                ? "QC must receive the sample before results are entered." : "Results can no longer be entered. QC can send the request back.");
        var test = atr.Tests.SingleOrDefault(item => item.Id == request.TestId);
        if (test is null) return RndTrialErrors.TestInvalid("Test", "This test is not on the request.");
        if (string.IsNullOrWhiteSpace(request.RawDataReference)) return RndTrialErrors.TestInvalid("RawData", "Say where the raw data is kept.");
        var analysed = request.AnalysedAt.ToUniversalTime();
        // A few minutes' grace: the clock on the analyst's computer may run ahead of the server's.
        if (analysed > work.Now.AddMinutes(5)) return RndTrialErrors.TestInvalid("AnalysedAt", "The analysis time is in the future.");
        if (analysed < atr.SampledAt?.AddMinutes(-5)) return RndTrialErrors.TestInvalid("AnalysedAt", "The analysis time is before the sample was taken.");

        var current = Current(test);
        if (current is not null)
        {
            if (request.CorrectsResultId != current.Id)
                return RndTrialErrors.TestState("ResultExists", $"{test.Name} already has a result. Correct that result and give a reason.");
            if (string.IsNullOrWhiteSpace(request.CorrectionReason)) return RndTrialErrors.TestInvalid("CorrectionReason", "Say why the result is being corrected.");
        }
        else if (request.CorrectsResultId.HasValue) return RndTrialErrors.TestInvalid("Correction", "There is no result to correct.");

        var judged = Judge(test, request);
        if (judged.IsFailure) return Result.Failure<Guid>(judged.Error);
        var result = new RndTestResult
        {
            Id = Guid.NewGuid(), RndTestRequestTestId = test.Id, EntryNumber = (current?.EntryNumber ?? 0) + 1, Value = request.Value,
            Observation = request.Observation?.Trim(), Passed = judged.Value.Passed, Instrument = request.Instrument?.Trim(),
            RawDataReference = request.RawDataReference.Trim(), AnalysedAt = analysed, CorrectsResultId = current?.Id,
            CorrectionReason = current is null ? null : request.CorrectionReason.Trim(), RecordedById = userId, RecordedByName = work.ActorName, RecordedAt = work.Now,
        };
        context.RndTestResults.Add(result);
        atr.Status = RndTestRequestStatus.Testing;
        var verdict = result.Passed switch { true => "meets the limit", false => "does not meet the limit", _ => "report only" };
        work.Log(current is null ? RndAction.ResultRecorded : RndAction.ResultCorrected,
            $"{(current is null ? "Recorded" : "Corrected")} {test.Name} on {atr.Code}, {verdict}: {Text(result)} {test.Unit}".TrimEnd().Clip(),
            result.CorrectionReason, Stage(work, atr), atr);
        return result.Id;
    }

    private sealed record Verdict(bool? Passed);

    /// <summary>Numeric limits are judged here, never by the person entering the result.</summary>
    private static Result<Verdict> Judge(RndTestRequestTest test, RecordRndTestResultRequest request)
    {
        var written = !string.IsNullOrWhiteSpace(request.Observation);
        switch (test.LimitType)
        {
            case RndTestLimitType.ReportOnly:
                return request.Value.HasValue || written ? new Verdict(null) : RndTrialErrors.TestInvalid("Value", $"Enter the result for {test.Name}.");
            case RndTestLimitType.Description:
                if (!written) return RndTrialErrors.TestInvalid("Observation", $"Describe what was seen for {test.Name}.");
                return request.MeetsRequirement.HasValue ? new Verdict(request.MeetsRequirement)
                    : RndTrialErrors.TestInvalid("Meets", $"Say whether {test.Name} meets the requirement.");
            default:
                if (request.Value is not { } value) return RndTrialErrors.TestInvalid("Value", $"Enter a number for {test.Name}.");
                return new Verdict((test.LowerLimit is null || value >= test.LowerLimit) && (test.UpperLimit is null || value <= test.UpperLimit));
        }
    }

    public Task<Result> SubmitResults(Guid id, Guid userId) =>
        Change(id, userId, PermissionKeys.CanRecordRndTestResult, async (work, atr) =>
        {
            if (atr.Status != RndTestRequestStatus.Testing) return RndTrialErrors.TestState("Submit", "There are no results waiting to be submitted.");
            var missing = atr.Tests.Where(item => item.Results.Count == 0).Select(item => item.Name).ToList();
            if (missing.Count > 0) return RndTrialErrors.TestState("Missing", $"Enter results for {string.Join(", ", missing)}.");
            (atr.Status, atr.SubmittedAt, atr.SubmittedById) = (RndTestRequestStatus.Submitted, work.Now, userId);
            work.Log(RndAction.ResultsSubmitted, $"Submitted the results of {atr.Code} for a decision.", stage: Stage(work, atr), request: atr);
            await RndAlerts.Ask(context, NotificationType.RndTestWaiting, PermissionKeys.CanDecideRndTestRequest, userId, $"The results of {atr.Code} wait for a QC decision.");
            return null;
        });

    public Task<Result> SendBack(Guid id, RndTrialReasonRequest request, Guid userId) =>
        Change(id, userId, PermissionKeys.CanDecideRndTestRequest, (work, atr) =>
        {
            if (NotIndependent(atr, userId) is { } refused) return refused;
            if (string.IsNullOrWhiteSpace(request.Reason)) return RndTrialErrors.TestInvalid("Reason", "Say what the analyst must correct.");
            (atr.Status, atr.SubmittedAt, atr.SubmittedById) = (RndTestRequestStatus.Testing, null, null);
            work.Log(RndAction.ResultsSentBack, $"Sent {atr.Code} back to the analyst.", request.Reason.Trim(), Stage(work, atr), atr);
            return null;
        });

    private static Error NotIndependent(RndTestRequest atr, Guid userId)
    {
        if (atr.Status != RndTestRequestStatus.Submitted)
            return RndTrialErrors.TestState("Decide", RndTrialWork.IsOpen(atr) ? "The results have not been submitted yet." : "This request has already been closed.");
        if (atr.RequestedById == userId) return RndTrialErrors.TestState("DecideOwn", "You raised this request, so someone else must decide it.");
        return atr.SubmittedById == userId || atr.Tests.SelectMany(item => item.Results).Any(item => item.RecordedById == userId)
            ? RndTrialErrors.TestState("DecideTested", "You entered or submitted results here, so someone else must decide it.")
            : null;
    }

    public async Task<Result> Decide(Guid id, DecideRndTestRequest request, Guid userId)
    {
        var proof = await signatures.VerifyAsync(userId, request.Password);
        if (proof.IsFailure) return proof;
        return await Change(id, userId, PermissionKeys.CanDecideRndTestRequest, async (work, atr) =>
        {
            if (NotIndependent(atr, userId) is { } refused) return refused;
            var note = request.Note?.Trim();
            var failed = atr.Tests.Where(item => Current(item).Passed == false).Select(item => item.Name).ToList();
            var corrected = atr.Tests.Any(item => item.Results.Count > 1);
            var stage = Stage(work, atr);
            var stability = atr.RndStabilityStudyId is not null;
            var missed = string.Join(", ", failed);

            switch (request.Decision)
            {
                case RndTestDecision.Release when failed.Count > 0:
                    return RndTrialErrors.TestState("Failed", $"These results are outside their limits: {missed}. Reject the sample, or release it for development use only.");
                case RndTestDecision.ReleaseForDevelopment when failed.Count == 0:
                    return RndTrialErrors.TestState("NotFailed", "Every result meets its limit. Release the sample.");
                case RndTestDecision.ReleaseForDevelopment when stability:
                    return RndTrialErrors.TestState("Stability", "A stability result that misses its limit must be rejected, so that it is investigated.");
                case RndTestDecision.ReleaseForDevelopment when work.Trial.ScaleType == RndTrialBatchScaleType.ExhibitScale || work.Trial.Purpose == RndTrialPurpose.Validation:
                    return RndTrialErrors.TestState("Exhibit", "A sample from an exhibit or validation batch that misses a limit must be rejected.");
                case RndTestDecision.ReleaseForDevelopment or RndTestDecision.Reject when string.IsNullOrEmpty(note):
                    return RndTrialErrors.TestInvalid("Note", "Give the reason for this decision.");
                case RndTestDecision.Release when corrected && string.IsNullOrEmpty(note):
                    return RndTrialErrors.TestInvalid("NoteCorrected", "A result was corrected. Say why the corrected result is accepted.");
                case RndTestDecision.Release or RndTestDecision.ReleaseForDevelopment or RndTestDecision.Reject: break;
                default: return RndTrialErrors.TestInvalid("Decision", "Choose a decision.");
            }

            var (status, meaning, action, words) = request.Decision switch
            {
                RndTestDecision.Release => (RndTestRequestStatus.Released, RndSignatureMeaning.TestReleased, RndAction.TestReleased, "released"),
                RndTestDecision.ReleaseForDevelopment => (RndTestRequestStatus.ReleasedForDevelopment, RndSignatureMeaning.TestReleasedForDevelopment,
                    RndAction.TestReleasedForDevelopment, "released for development use only"),
                _ => (RndTestRequestStatus.Rejected, RndSignatureMeaning.TestRejected, RndAction.TestRejected, "rejected"),
            };
            (atr.Status, atr.DecidedAt, atr.DecidedById, atr.DecisionNote) = (status, work.Now, userId, note);
            work.Log(action, $"QC {words} {atr.Code}.", note, stage, atr);
            RndAlerts.Tell(context, atr.RequestedById, userId, $"{work.Trial.BatchCode}: QC {words} {atr.Code}.");

            if (status == RndTestRequestStatus.ReleasedForDevelopment) work.LimitToDevelopment($"{atr.Code} missed its limit on {missed}.".Clip());
            if (status == RndTestRequestStatus.Rejected && stability)
                await RndDeviationService.Raise(context, work.Trial.RndProjectId, work.Actor, work.Now, RndDeviationSource.StabilityLimitMissed,
                    $"{atr.Code} was rejected. {(missed.Length > 0 ? $"Outside the limit: {missed}. " : "")}{note}", studyId: atr.RndStabilityStudyId);
            else if (status == RndTestRequestStatus.Rejected)
            {
                if (atr.HoldsTrial && stage.Status == RndTrialStageStatus.Running)
                {
                    (stage.Status, stage.FinishedAt, stage.FinishedById) = (RndTrialStageStatus.Rejected, work.Now, userId);
                    work.Log(RndAction.StageRejected, $"Stage {stage.Number}, {stage.Name}, is rejected. It must be repeated before work continues.", note, stage, atr);
                }
                // Nothing stopped work on this material, so the batch may contain it.
                else work.LimitToDevelopment($"{atr.Code} was rejected by QC and work was not held for it.");
            }
            work.Settle();
            work.Sign(meaning, new
            {
                Request = atr.Code, atr.ArNumber, Stage = stage?.Name, atr.SampleType, atr.HoldsTrial, atr.SampledAt, atr.ReceivedAt, Decision = status, Note = note,
                Tests = atr.Tests.OrderBy(item => item.Number).Select(item => new
                {
                    item.Name, item.Method, item.LimitType, item.LowerLimit, item.UpperLimit, item.Requirement, item.Unit,
                    Results = item.Results.OrderBy(entry => entry.EntryNumber).Select(entry => new
                        { entry.EntryNumber, entry.Value, entry.Observation, entry.Passed, entry.RecordedByName, entry.AnalysedAt, entry.RawDataReference, entry.CorrectionReason }),
                }),
            }, atr);
            return null;
        });
    }

    private static string Text(RndTestResult result) => result.Value?.ToString("0.############################") ?? result.Observation;
}
