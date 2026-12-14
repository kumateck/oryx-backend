using APP.Utils;
using DOMAIN.Entities.RndDocuments;
using DOMAIN.Entities.RndTestRequests;
using DOMAIN.Entities.RndTrialBatches;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Rnd;

public sealed partial class RndTrialService
{
    public async Task<Result<RndTrialRecordDto>> GetRecord(Guid trialId)
    {
        var trial = await context.RndTrialBatches.AsNoTracking().IgnoreQueryFilters().AsSplitQuery()
            .Include(item => item.RndProject).Include(item => item.RndFormulation).Include(item => item.BatchSizeUoM).Include(item => item.Department)
            .Include(item => item.StartedBy).Include(item => item.EndedBy).Include(item => item.RecordReviewedBy)
            .Include(item => item.FormulaLines).Include(item => item.Procedure).Include(item => item.RndTechnologyTransfer)
            .Include(item => item.Stages).ThenInclude(item => item.Entries)
            .Include(item => item.Stages).ThenInclude(item => item.StartedBy)
            .Include(item => item.Stages).ThenInclude(item => item.FinishedBy)
            .SingleOrDefaultAsync(item => item.Id == trialId);
        if (trial is null) return RndTrialErrors.TrialNotFound;
        var requests = await RndTestRequestService.Requests(context).Where(item => item.RndTrialBatchId == trialId && item.RndStabilityStudyId == null).OrderBy(item => item.Code).ToListAsync();
        var lots = await RndMaterialService.Lots(context).Where(item => item.RndTrialBatchId == trialId).OrderBy(item => item.RequestedAt).ToListAsync();
        var deviations = await RndDeviationService.Rows(context).Where(item => item.RndTrialBatchId == trialId).OrderBy(item => item.RaisedAt).ToListAsync();

        return new RndTrialRecordDto
        {
            Id = trial.Id, RndProjectId = trial.RndProjectId, ProjectCode = trial.RndProject?.Code, ProjectTitle = trial.RndProject?.Title,
            BatchCode = trial.BatchCode, ScaleType = trial.ScaleType, Status = trial.Status, BatchSize = trial.BatchSize,
            BatchSizeUoM = trial.BatchSizeUoM is { } unit ? new CollectionItemDto { Id = unit.Id, Name = unit.Name, Symbol = unit.Symbol } : null,
            Department = trial.Department is { } department ? new CollectionItemDto { Id = department.Id, Name = department.Name, Code = department.Code } : null,
            ManufacturingDate = trial.ManufacturingDate, RndFormulationId = trial.RndFormulationId,
            FormulaVersion = trial.FormulaVersion ?? trial.RndFormulation?.Version ?? 0, FormulaStatus = trial.RndFormulation?.Status ?? default,
            Observations = trial.Observations, StartedAt = trial.StartedAt, StartedBy = RndPeople.Person(trial.StartedBy), HoldReason = trial.HoldReason,
            DevelopmentUseOnly = trial.DevelopmentUseOnly, DevelopmentUseReason = trial.DevelopmentUseReason, Outcome = trial.Outcome,
            Conclusion = trial.Conclusion, ActualYield = trial.ActualYield,
            YieldPercent = trial.ActualYield.HasValue && trial.BatchSize > 0 ? trial.ActualYield / trial.BatchSize * 100 : null,
            ProductDisposition = trial.ProductDisposition, ProductDispositionNote = trial.ProductDispositionNote, EndedAt = trial.EndedAt,
            EndedBy = RndPeople.Person(trial.EndedBy), AbortReason = trial.AbortReason, RecordReviewedAt = trial.RecordReviewedAt,
            RecordReviewedBy = RndPeople.Person(trial.RecordReviewedBy), RecordReviewComment = trial.RecordReviewComment,
            Purpose = trial.Purpose, IsStrict = trial.IsStrict, ProcedureId = trial.ProcedureId, ProcedureCode = trial.Procedure?.Code, ProcedureTitle = trial.Procedure?.Title,
            ProcedureVersion = trial.Procedure?.Version, RndTechnologyTransferId = trial.RndTechnologyTransferId, TransferCode = trial.RndTechnologyTransfer?.Code,
            Materials = lots.Select(RndMaterialService.Read).ToList(), Deviations = deviations.Select(RndDeviationService.Read).ToList(),
            Formula = trial.FormulaLines.OrderBy(item => item.Order).Select(item => new RndTrialFormulaLineDto
            {
                Id = item.Id, Order = item.Order, MaterialId = item.MaterialId, MaterialCode = item.MaterialCode, MaterialName = item.MaterialName,
                MaterialType = item.MaterialType, Grade = item.Grade, BaseQuantity = item.BaseQuantity, PrescribedQuantity = item.PrescribedQuantity, PrescribedUnit = item.PrescribedUnit,
                Unit = item.Unit, Percentage = item.Percentage, Function = item.Function, OveragePercent = item.OveragePercent, OverageReason = item.OverageReason,
            }).ToList(),
            Stages = trial.Stages.Where(item => item.DeletedAt == null).OrderBy(item => item.Number).Select(item => (item, RndStageRules.Definition(item))).Select(row => Stage(row.Item1, row.Item2)).ToList(),
            TestRequests = requests.Select(item => RndTestRequestService.Fill(new RndTestRequestSummaryDto(), item)).ToList(),
            Signatures = await Signatures(context.RndSignatures.Where(item => item.RndTrialBatchId == trialId && item.Subject == RndSubject.Trial)),
            Events = await Events(context.RndEvents.Where(item => item.RndTrialBatchId == trialId)),
        };
    }

    private static RndTrialStageDto Stage(RndTrialStage item, RndProcedureStage definition)
    {
        var current = RndStageRules.Current(item.Entries).Select(entry => entry.Id).ToHashSet();
        return new RndTrialStageDto
        {
            Id = item.Id, Number = item.Number, Name = item.Name, Instructions = item.Instructions, NeedsRelease = item.NeedsRelease, Status = item.Status,
            AddedReason = item.AddedReason, RepeatsStageId = item.RepeatsStageId, StartedAt = item.StartedAt, StartedBy = RndPeople.Person(item.StartedBy),
            FinishedAt = item.FinishedAt, FinishedBy = RndPeople.Person(item.FinishedBy), Notes = item.Notes, SkipReason = item.SkipReason, Definition = definition,
            Outstanding = item.Status == RndTrialStageStatus.Running ? RndStageRules.Outstanding(item, definition) : [],
            Entries = item.Entries.OrderBy(entry => entry.Number).Select(entry => new RndStageEntryDto
            {
                Id = entry.Id, Number = entry.Number, Kind = entry.Kind, Key = entry.Key, Name = entry.Name, Value = entry.Value, Unit = entry.Unit, Text = entry.Text,
                ValidUntil = entry.ValidUntil, WithinLimits = entry.WithinLimits, CorrectsId = entry.CorrectsId, IsCorrected = !current.Contains(entry.Id),
                CorrectionReason = entry.CorrectionReason, RecordedByName = entry.RecordedByName, RecordedAt = entry.RecordedAt,
            }).ToList(),
        };
    }

    internal static Task<List<RndSignatureDto>> Signatures(IQueryable<RndSignature> query) =>
        query.AsNoTracking().OrderBy(item => item.SignedAt).Select(item => new RndSignatureDto
            { Id = item.Id, RndTestRequestId = item.RndTestRequestId, Meaning = item.Meaning, SignerName = item.SignerName, SignedAt = item.SignedAt }).ToListAsync();

    internal static Task<List<RndEventDto>> Events(IQueryable<RndEvent> query) =>
        query.AsNoTracking().OrderBy(item => item.OccurredAt).ThenBy(item => item.Action).Select(item => new RndEventDto
        {
            Id = item.Id, RndTrialStageId = item.RndTrialStageId, RndTestRequestId = item.RndTestRequestId, Action = item.Action,
            Detail = item.Detail, Reason = item.Reason, ActorName = item.ActorName, OccurredAt = item.OccurredAt,
        }).ToListAsync();
}

public sealed partial class RndTestRequestService
{
    internal static IQueryable<RndTestRequest> Requests(ApplicationDbContext context) =>
        context.RndTestRequests.AsNoTracking().IgnoreQueryFilters().AsSplitQuery()
            .Include(item => item.RndTrialBatch).ThenInclude(item => item.RndProject)
            .Include(item => item.RndTrialStage).Include(item => item.RndStabilityStudy).Include(item => item.RequestedBy).Include(item => item.Tests);

    internal static T Fill<T>(T dto, RndTestRequest item) where T : RndTestRequestSummaryDto
    {
        (dto.Id, dto.Code, dto.ArNumber, dto.RndTrialBatchId, dto.RndTrialStageId) = (item.Id, item.Code, item.ArNumber, item.RndTrialBatchId, item.RndTrialStageId);
        (dto.RndStabilityStudyId, dto.StudyCode) = (item.RndStabilityStudyId, item.RndStabilityStudy?.Code);
        (dto.RndProjectId, dto.ProjectTitle) = (item.RndTrialBatch.RndProjectId, item.RndTrialBatch.RndProject?.Title);
        (dto.BatchCode, dto.ScaleType, dto.StageName) = (item.RndTrialBatch.BatchCode, item.RndTrialBatch.ScaleType, item.RndTrialStage?.Name);
        (dto.SampleType, dto.HoldsTrial, dto.Status, dto.TestCount) = (item.SampleType, item.HoldsTrial, item.Status, item.Tests.Count);
        (dto.RequestedAt, dto.RequestedBy, dto.DecidedAt) = (item.CreatedAt, RndPeople.Person(item.RequestedBy), item.DecidedAt);
        return dto;
    }

    public async Task<Result<Paginateable<IEnumerable<RndTestRequestSummaryDto>>>> GetTestRequests(
        int page, int pageSize, string searchQuery, RndTestRequestStatus? status, bool openOnly, Guid? projectId = null)
    {
        var query = Requests(context);
        if (status.HasValue) query = query.Where(item => item.Status == status);
        if (openOnly) query = query.Where(item => item.Status < RndTestRequestStatus.Released);
        if (projectId.HasValue) query = query.Where(item => item.RndTrialBatch.RndProjectId == projectId);
        if (searchQuery?.Trim().ToLower() is { Length: > 0 } text)
            query = query.Where(item => item.Code.ToLower().Contains(text) || item.ArNumber != null && item.ArNumber.ToLower().Contains(text)
                || item.RndTrialBatch.BatchCode.ToLower().Contains(text) || item.RndTrialBatch.RndProject.Title.ToLower().Contains(text));
        return await PaginationHelper.GetPaginatedResultAsync(query.OrderByDescending(item => item.CreatedAt).ThenByDescending(item => item.Code),
            Math.Max(page, 1), Math.Clamp(pageSize, 1, 100), item => Fill(new RndTestRequestSummaryDto(), item));
    }

    public async Task<Result<RndTestRequestDto>> GetTestRequest(Guid id)
    {
        var item = await Requests(context).Include(row => row.Tests).ThenInclude(row => row.Results).Include(row => row.SampleUoM)
            .Include(row => row.SampledBy).Include(row => row.ReceivedBy).Include(row => row.SubmittedBy).Include(row => row.DecidedBy)
            .SingleOrDefaultAsync(row => row.Id == id);
        if (item is null) return RndTrialErrors.TestRequestNotFound;
        var dto = Fill(new RndTestRequestDto(), item);
        (dto.Purpose, dto.SampleQuantity, dto.SampleUnit, dto.ContainersSampled) = (item.Purpose, item.SampleQuantity, item.SampleUoM?.Symbol, item.ContainersSampled);
        (dto.SamplingNote, dto.SampledAt, dto.SampledBy) = (item.SamplingNote, item.SampledAt, RndPeople.Person(item.SampledBy));
        (dto.ReceivedAt, dto.ReceivedBy) = (item.ReceivedAt, RndPeople.Person(item.ReceivedBy));
        (dto.SubmittedAt, dto.SubmittedBy) = (item.SubmittedAt, RndPeople.Person(item.SubmittedBy));
        (dto.DecidedBy, dto.DecisionNote) = (RndPeople.Person(item.DecidedBy), item.DecisionNote);
        dto.Tests = item.Tests.OrderBy(test => test.Number).Select(test => new RndTestRequestTestDto
        {
            Id = test.Id, Number = test.Number, Name = test.Name, RndAnalyticalMethodId = test.RndAnalyticalMethodId, Method = test.Method,
            LimitType = test.LimitType, LowerLimit = test.LowerLimit, UpperLimit = test.UpperLimit, Requirement = test.Requirement, Unit = test.Unit,
            Results = test.Results.OrderBy(entry => entry.EntryNumber).Select(entry => new RndTestResultDto
            {
                Id = entry.Id, EntryNumber = entry.EntryNumber, Value = entry.Value, Observation = entry.Observation, Passed = entry.Passed,
                Instrument = entry.Instrument, RawDataReference = entry.RawDataReference, AnalysedAt = entry.AnalysedAt,
                CorrectsResultId = entry.CorrectsResultId, CorrectionReason = entry.CorrectionReason, RecordedByName = entry.RecordedByName, RecordedAt = entry.RecordedAt,
            }).ToList(),
        }).ToList();
        dto.Signatures = await RndTrialService.Signatures(context.RndSignatures.Where(row => row.RndTestRequestId == id));
        dto.Events = await RndTrialService.Events(context.RndEvents.Where(row => row.RndTestRequestId == id));
        return dto;
    }
}
