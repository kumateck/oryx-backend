using APP.Utils;
using DOMAIN.Entities.RndDocuments;
using DOMAIN.Entities.RndTestRequests;
using DOMAIN.Entities.RndTrialBatches;
using SHARED;

namespace APP.IRepository;

/// <summary>
/// The R&amp;D trial loop: plan, start, work through stages, send samples to QC, continue when QC releases them, and end the
/// trial. Every change checks the caller's permission again, locks the trial and writes an event.
/// </summary>
public interface IRndTrialService
{
    Task<Result<RndTrialRecordDto>> GetRecord(Guid trialId);
    Task<Result> ChangeDepartment(Guid trialId, ChangeRndTrialDepartmentRequest request, Guid userId);
    Task<Result> Plan(Guid trialId, PlanRndTrialRequest request, Guid userId);
    Task<Result> ChooseProcedure(Guid trialId, ChooseRndTrialProcedureRequest request, Guid userId);
    Task<Result> Start(Guid trialId, Guid userId);
    Task<Result<Guid>> AddStage(Guid trialId, AddRndTrialStageRequest request, Guid userId);
    Task<Result> StartStage(Guid trialId, Guid stageId, Guid userId);
    Task<Result> CompleteStage(Guid trialId, Guid stageId, CompleteRndTrialStageRequest request, Guid userId);
    Task<Result<Guid>> RecordEntry(Guid trialId, Guid stageId, RecordRndStageEntryRequest request, Guid userId);
    Task<Result> CheckStage(Guid trialId, Guid stageId, SignRndRequest request, Guid userId);
    Task<Result> SkipStage(Guid trialId, Guid stageId, RndTrialReasonRequest request, Guid userId);
    Task<Result> Hold(Guid trialId, RndTrialReasonRequest request, Guid userId);
    Task<Result> Resume(Guid trialId, Guid userId);
    Task<Result> End(Guid trialId, EndRndTrialRequest request, Guid userId);
    Task<Result> Abort(Guid trialId, AbortRndTrialRequest request, Guid userId);
    Task<Result> ReviewRecord(Guid trialId, ReviewRndTrialRecordRequest request, Guid userId);
}

/// <summary>Samples R&amp;D sends to QC during a trial, from the request to QC's signed decision.</summary>
public interface IRndTestRequestService
{
    Task<Result<Paginateable<IEnumerable<RndTestRequestSummaryDto>>>> GetTestRequests(
        int page, int pageSize, string searchQuery, RndTestRequestStatus? status, bool openOnly, Guid? projectId = null);
    Task<Result<RndTestRequestDto>> GetTestRequest(Guid id);
    Task<Result<Guid>> Create(Guid trialId, CreateRndTestRequest request, Guid userId);
    Task<Result> Cancel(Guid id, RndTrialReasonRequest request, Guid userId);
    Task<Result> CollectSample(Guid id, CollectRndTestSampleRequest request, Guid userId);
    Task<Result> ReceiveSample(Guid id, ReceiveRndTestSampleRequest request, Guid userId);
    Task<Result<Guid>> RecordResult(Guid id, RecordRndTestResultRequest request, Guid userId);
    Task<Result> SubmitResults(Guid id, Guid userId);
    Task<Result> SendBack(Guid id, RndTrialReasonRequest request, Guid userId);
    Task<Result> Decide(Guid id, DecideRndTestRequest request, Guid userId);
}
