using APP.IRepository;
using APP.Services.QcWorksheets;
using APP.Utils;
using DOMAIN.Entities.RndTestRequests;
using DOMAIN.Entities.RndTrialBatches;
using DOMAIN.Entities.Notifications;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Rnd;

/// <inheritdoc />
public sealed partial class RndTestRequestService(ApplicationDbContext context, IQcSignatureService signatures) : IRndTestRequestService
{
    private async Task<Result<T>> Change<T>(
        Guid id, Guid userId, string permission, Func<RndTrialWork, RndTestRequest, Task<Result<T>>> change)
    {
        var trialId = await context.RndTestRequests.Where(item => item.Id == id).Select(item => (Guid?)item.RndTrialBatchId).SingleOrDefaultAsync();
        if (trialId is null) return RndTrialErrors.TestRequestNotFound;
        return await RndTrialWork.Run<T>(context, trialId.Value, userId, permission, async work =>
        {
            var request = work.Requests.SingleOrDefault(item => item.Id == id) ?? await context.RndTestRequests.SingleAsync(item => item.Id == id);
            // A stability sample is tested long after its trial has closed.
            if (request.RndStabilityStudyId is null && work.Closed() is { } closed) return closed;
            await context.Entry(request).Collection(item => item.Tests).Query().Include(item => item.Results).LoadAsync();
            return await change(work, request);
        });
    }

    private async Task<Result> Change(Guid id, Guid userId, string permission, Func<RndTrialWork, RndTestRequest, Task<Error>> change)
    {
        var result = await Change<bool>(id, userId, permission, async (work, request) =>
            await change(work, request) is { } refused ? Result.Failure<bool>(refused) : Result.Success(true));
        return result.IsFailure ? Result.Failure(result.Errors) : Result.Success();
    }

    private Task<Result> Change(Guid id, Guid userId, string permission, Func<RndTrialWork, RndTestRequest, Error> change) =>
        Change(id, userId, permission, (work, request) => Task.FromResult(change(work, request)));

    public Task<Result<Guid>> Create(Guid trialId, CreateRndTestRequest request, Guid userId) =>
        RndTrialWork.Run<Guid>(context, trialId, userId, PermissionKeys.CanRequestRndTest, async work =>
        {
            if (work.Trial.Status != RndTrialBatchStatus.WaitingForQc && work.NotInProgress() is { } refused) return refused;
            var stage = work.Stages.SingleOrDefault(item => item.Id == request.RndTrialStageId);
            if (stage is null) return RndTrialErrors.StageNotFound;
            if (stage.Status != RndTrialStageStatus.Running) return RndTrialErrors.TestState("Stage", "Samples can only be sent from the stage being worked on.");
            if (string.IsNullOrWhiteSpace(request.Purpose)) return RndTrialErrors.TestInvalid("Purpose", "Say what the sample is for.");
            if (request.Tests.Count == 0) return RndTrialErrors.TestInvalid("Tests", "Add at least one test.");
            if (request.HoldsTrial && work.Trial.ScaleType != RndTrialBatchScaleType.LabScale
                && request.Tests.All(item => item.LimitType == RndTestLimitType.ReportOnly))
                return RndTrialErrors.TestInvalid("Limits", "On a pilot or exhibit trial, a sample that holds the trial needs at least one test with a limit.");

            var atr = new RndTestRequest
            {
                Id = Guid.NewGuid(), RndTrialBatchId = trialId, RndTrialStageId = stage.Id, SampleType = request.SampleType,
                HoldsTrial = request.HoldsTrial, Purpose = request.Purpose.Trim(), RequestedById = userId,
                Code = await RndCodes.Next(context, "RATR", context.RndTestRequests.Select(item => item.Code)),
            };
            if (await AddTests(context, atr, work.Trial.RndProjectId, request.Tests) is { } wrong) return wrong;
            context.RndTestRequests.Add(atr);
            if (!work.Requests.Contains(atr)) work.Requests.Add(atr);
            work.Settle();
            work.Log(RndAction.TestRequested, $"Raised {atr.Code} at stage {stage.Number}, {stage.Name}{(atr.HoldsTrial ? ". The trial waits for QC" : ", for information")}.",
                atr.Purpose, stage, atr);
            return atr.Id;
        });

    /// <summary>Copies the tests and their limits onto a request. They cannot change after this.</summary>
    internal static async Task<Error> AddTests(ApplicationDbContext context, RndTestRequest atr, Guid projectId, IEnumerable<CreateRndTestRequestTest> tests)
    {
        var methods = await context.RndAnalyticalMethods
            .Where(item => item.RndProjectId == projectId && item.DeletedAt == null)
            .ToDictionaryAsync(item => item.Id, item => item.MethodName);
        foreach (var item in tests)
        {
            if (Limits(item) is { } wrong) return wrong;
            string method = item.Method?.Trim();
            if (item.RndAnalyticalMethodId is { } methodId && !methods.TryGetValue(methodId, out method))
                return RndTrialErrors.TestInvalid("Method", $"The method chosen for {item.Name} does not belong to this project.");
            if (string.IsNullOrWhiteSpace(method)) return RndTrialErrors.TestInvalid("Method", $"Give the method for {item.Name}.");
            atr.Tests.Add(new RndTestRequestTest
            {
                Id = Guid.NewGuid(), Number = atr.Tests.Count + 1, Name = item.Name.Trim(), RndAnalyticalMethodId = item.RndAnalyticalMethodId,
                Method = method, LimitType = item.LimitType, Unit = item.Unit?.Trim(),
                LowerLimit = item.LimitType is RndTestLimitType.Minimum or RndTestLimitType.Range ? item.LowerLimit : null,
                UpperLimit = item.LimitType is RndTestLimitType.Maximum or RndTestLimitType.Range ? item.UpperLimit : null,
                Requirement = item.LimitType == RndTestLimitType.Description ? item.Requirement.Trim() : null,
            });
        }
        return null;
    }

    internal static Error Limits(CreateRndTestRequestTest test)
    {
        if (string.IsNullOrWhiteSpace(test.Name)) return RndTrialErrors.TestInvalid("Name", "Every test needs a name.");
        return test.LimitType switch
        {
            RndTestLimitType.ReportOnly => null,
            RndTestLimitType.Minimum when test.LowerLimit.HasValue => null,
            RndTestLimitType.Maximum when test.UpperLimit.HasValue => null,
            RndTestLimitType.Range when test.LowerLimit <= test.UpperLimit => null,
            RndTestLimitType.Range when test.LowerLimit > test.UpperLimit =>
                RndTrialErrors.TestInvalid("Range", $"The lower limit for {test.Name} is above the upper limit."),
            RndTestLimitType.Description when !string.IsNullOrWhiteSpace(test.Requirement) => null,
            RndTestLimitType.Description => RndTrialErrors.TestInvalid("Requirement", $"Write the requirement for {test.Name}."),
            _ => RndTrialErrors.TestInvalid("Limit", $"Enter the limit for {test.Name}."),
        };
    }

    public Task<Result> Cancel(Guid id, RndTrialReasonRequest request, Guid userId) =>
        Change(id, userId, PermissionKeys.CanCancelRndTest, (work, atr) =>
        {
            if (atr.RndStabilityStudyId is not null) return RndTrialErrors.TestState("CancelStability", "A stability sample has already been taken out of storage, so QC must test and decide it.");
            if (atr.Status >= RndTestRequestStatus.Testing)
                return RndTrialErrors.TestState("Cancel", "Testing has begun, so this request needs a QC decision.");
            if (string.IsNullOrWhiteSpace(request.Reason)) return RndTrialErrors.TestInvalid("Reason", "Say why the request is being cancelled.");
            (atr.Status, atr.DecisionNote) = (RndTestRequestStatus.Cancelled, request.Reason.Trim());
            (atr.DecidedAt, atr.DecidedById) = (work.Now, userId);
            work.Settle();
            work.Log(RndAction.TestCancelled, $"Cancelled {atr.Code}.", atr.DecisionNote, Stage(work, atr), atr);
            return null;
        });

    public Task<Result> CollectSample(Guid id, CollectRndTestSampleRequest request, Guid userId) =>
        Change(id, userId, PermissionKeys.CanCollectRndTestSample, async (work, atr) =>
        {
            if (atr.Status != RndTestRequestStatus.Requested) return RndTrialErrors.TestState("Sampled", "The sample has already been taken.");
            if (request.SampleQuantity <= 0) return RndTrialErrors.TestInvalid("Quantity", "Enter how much was sampled.");
            if (request.ContainersSampled <= 0) return RndTrialErrors.TestInvalid("Containers", "Enter how many containers were sampled.");
            var unit = await context.UnitOfMeasures.SingleOrDefaultAsync(item => item.Id == request.SampleUoMId);
            if (unit is null) return RndTrialErrors.TestInvalid("Unit", "Choose the sample unit.");
            (atr.SampleQuantity, atr.SampleUoMId, atr.ContainersSampled) = (request.SampleQuantity, unit.Id, request.ContainersSampled);
            (atr.SamplingNote, atr.SampledAt, atr.SampledById) = (request.SamplingNote?.Trim(), work.Now, userId);
            atr.Status = RndTestRequestStatus.Sampled;
            work.Log(RndAction.SampleCollected, $"Took the sample for {atr.Code}: {request.SampleQuantity:0.####} {unit.Symbol} from {request.ContainersSampled} container(s).",
                atr.SamplingNote, Stage(work, atr), atr);
            await RndAlerts.Ask(context, NotificationType.RndTestWaiting, PermissionKeys.CanReceiveRndTestSample, userId, $"The R&D sample for {atr.Code} is ready for QC to receive.");
            return null;
        });

    public Task<Result> ReceiveSample(Guid id, ReceiveRndTestSampleRequest request, Guid userId) =>
        Change(id, userId, PermissionKeys.CanReceiveRndTestSample, async (work, atr) =>
        {
            if (atr.Status != RndTestRequestStatus.Sampled)
                return RndTrialErrors.TestState("Receive", atr.Status == RndTestRequestStatus.Requested ? "The sample has not been taken yet." : "The sample has already been received.");
            var number = request.ArNumber?.Trim();
            if (string.IsNullOrEmpty(number)) return RndTrialErrors.TestInvalid("ArNumber", "Enter the AR number.");
            if (await context.RndTestRequests.AnyAsync(item => item.ArNumber == number))
                return RndTrialErrors.TestState("ArNumberUsed", $"AR number {number} is already in use.");
            (atr.ArNumber, atr.ReceivedAt, atr.ReceivedById, atr.Status) = (number, work.Now, userId, RndTestRequestStatus.Received);
            work.Log(RndAction.SampleReceived, $"QC received the sample for {atr.Code} as {number}.", stage: Stage(work, atr), request: atr);
            return null;
        });

    internal static RndTestResult Current(RndTestRequestTest test) => test.Results.MaxBy(item => item.EntryNumber);

    private static RndTrialStage Stage(RndTrialWork work, RndTestRequest atr) => work.Stages.SingleOrDefault(item => item.Id == atr.RndTrialStageId);
}
