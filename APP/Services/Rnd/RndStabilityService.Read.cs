using APP.Extensions;
using APP.Utils;
using DOMAIN.Entities.RndDeviations;
using DOMAIN.Entities.RndDocuments;
using DOMAIN.Entities.RndStabilityStudies;
using DOMAIN.Entities.RndTestRequests;
using DOMAIN.Entities.RndTrialBatches;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Rnd;

public sealed partial class RndStabilityService
{
    private IQueryable<RndStabilityStudy> Studies() => Studies(context);

    internal static IQueryable<RndStabilityStudy> Studies(INFRASTRUCTURE.Context.ApplicationDbContext context) => context.RndStabilityStudies.AsNoTracking().IgnoreQueryFilters().AsSplitQuery()
        .Include(item => item.RndTrialBatch).Include(item => item.Protocol).Include(item => item.ClosedBy)
        .Include(item => item.PullPoints).ThenInclude(item => item.RndStabilityChamber).Include(item => item.PullPoints).ThenInclude(item => item.PulledBy)
        .Include(item => item.PullPoints).ThenInclude(item => item.RndTestRequest).ThenInclude(item => item.Tests).ThenInclude(item => item.Results);

    private static bool IsWaiting(RndStabilityPullPoint pull) => pull.PulledAt is null && pull.MissedReason is null;

    internal static T Fill<T>(T dto, RndStabilityStudy item, RndStabilityProtocolContent protocol) where T : RndStabilityStudySummaryDto
    {
        (dto.Id, dto.RndProjectId, dto.RndTrialBatchId, dto.BatchCode, dto.Code) = (item.Id, item.RndProjectId, item.RndTrialBatchId, item.RndTrialBatch?.BatchCode, item.Code);
        (dto.ProtocolId, dto.ProtocolTitle, dto.ProtocolVersion, dto.Purpose) = (item.ProtocolId, item.Protocol?.Title, item.Protocol?.Version ?? 0, protocol?.Purpose ?? default);
        (dto.StartDate, dto.Status, dto.PullsPlanned, dto.PullsTaken) = (item.StartDate, item.Status, item.PullPoints.Count, item.PullPoints.Count(pull => pull.PulledAt.HasValue));
        dto.NextPullDue = item.Status == RndStabilityStudyStatus.Active ? item.PullPoints.Where(IsWaiting).Select(pull => (DateTime?)pull.DueDate).Min() : null;
        return dto;
    }

    internal static RndStabilityProtocolContent Protocol(RndStabilityStudy study) => RndJson.Read<RndDocumentContent>(study.Protocol?.ContentJson)?.StabilityProtocol;

    private static RndStabilityPullPointDto Read(RndStabilityPullPoint pull, RndStabilityStudy study) => new()
    {
        Id = pull.Id, RndStabilityStudyId = pull.RndStabilityStudyId, StudyCode = study?.Code, BatchCode = study?.RndTrialBatch?.BatchCode, ConditionKey = pull.ConditionKey,
        ChamberId = pull.RndStabilityChamberId, ChamberName = pull.RndStabilityChamber?.Name, TimePointMonths = pull.TimePointMonths, DueDate = pull.DueDate, WindowDays = pull.WindowDays,
        PulledAt = pull.PulledAt, PulledBy = RndPeople.Person(pull.PulledBy), RndTestRequestId = pull.RndTestRequestId, TestRequestCode = pull.RndTestRequest?.Code,
        TestRequestStatus = pull.RndTestRequest?.Status, MissedReason = pull.MissedReason,
    };

    public async Task<Result<Paginateable<IEnumerable<RndStabilityStudySummaryDto>>>> GetStudies(int page, int pageSize, string searchQuery, Guid? projectId, RndStabilityStudyStatus? status)
    {
        var query = context.RndStabilityStudies.AsNoTracking().IgnoreQueryFilters().AsSplitQuery().Include(item => item.RndTrialBatch).Include(item => item.Protocol).Include(item => item.PullPoints).AsQueryable();
        if (projectId is { } project) query = query.Where(item => item.RndProjectId == project);
        if (status is { } state) query = query.Where(item => item.Status == state);
        if (!string.IsNullOrWhiteSpace(searchQuery)) query = query.WhereSearch(searchQuery, item => item.Code, item => item.RndTrialBatch.BatchCode);
        return await PaginationHelper.GetPaginatedResultAsync(query.OrderByDescending(item => item.CreatedAt), page, pageSize, item => Fill(new RndStabilityStudySummaryDto(), item, Protocol(item)));
    }

    public async Task<Result<Paginateable<IEnumerable<RndStabilityPullPointDto>>>> GetDuePulls(int page, int pageSize, int withinDays)
    {
        var until = DateTime.UtcNow.Date.AddDays(Math.Clamp(withinDays, 0, 366) + 1);
        var query = context.RndStabilityPullPoints.AsNoTracking().IgnoreQueryFilters().Include(item => item.RndStabilityChamber).Include(item => item.RndStabilityStudy).ThenInclude(item => item.RndTrialBatch)
            .Where(item => item.PulledAt == null && item.MissedReason == null && item.RndStabilityStudy.Status == RndStabilityStudyStatus.Active && item.DueDate < until);
        return await PaginationHelper.GetPaginatedResultAsync(query.OrderBy(item => item.DueDate), page, pageSize, item => Read(item, item.RndStabilityStudy));
    }

    public async Task<Result<RndStabilityStudyDto>> GetStudy(Guid id)
    {
        var study = await Studies().SingleOrDefaultAsync(item => item.Id == id);
        if (study is null) return RndErrors.NotFound;
        var protocol = Protocol(study);
        var dto = Fill(new RndStabilityStudyDto(), study, protocol);
        (dto.Protocol, dto.Conclusion, dto.ConcludedShelfLifeMonths) = (protocol, study.Conclusion, study.ConcludedShelfLifeMonths);
        (dto.ClosedAt, dto.ClosedBy) = (study.ClosedAt, RndPeople.Person(study.ClosedBy));
        dto.PullPoints = study.PullPoints.OrderBy(item => item.DueDate).ThenBy(item => item.ConditionKey).Select(item => Read(item, study)).ToList();
        dto.Series = RndStabilityMath.Series(protocol, study.PullPoints);
        dto.Warnings = await Warnings(study, protocol);
        (dto.Signatures, dto.Events) = await RndLedger.For(context, RndSubject.Study, id);
        return dto;
    }

    /// <summary>What an assessor would question. None of these stops the study.</summary>
    private async Task<List<string>> Warnings(RndStabilityStudy study, RndStabilityProtocolContent protocol)
    {
        var warnings = new List<string>();
        var now = DateTime.UtcNow;
        if (protocol.Purpose != RndStabilityPurpose.Development)
        {
            if (study.RndTrialBatch.ScaleType == RndTrialBatchScaleType.LabScale) warnings.Add("This is a lab-scale batch. Primary batches should be pilot scale or larger.");
            if (protocol.ProductionBatchSize is { } production && study.RndTrialBatch.BatchSize < production / 10 && study.RndTrialBatch.BatchSize < 100_000)
                warnings.Add("The batch is smaller than one tenth of the production batch and smaller than 100,000 units.");
            var batches = await context.RndStabilityStudies.Where(item => item.ProtocolId == study.ProtocolId && item.Status != RndStabilityStudyStatus.Terminated).Select(item => item.RndTrialBatchId).Distinct().CountAsync();
            if (batches < 3) warnings.Add($"{batches} of the usual 3 primary batches {(batches == 1 ? "is" : "are")} on this protocol.");
        }
        if (study.Status == RndStabilityStudyStatus.Active)
        {
            foreach (var chamber in study.PullPoints.Where(IsWaiting).Select(item => item.RndStabilityChamber).DistinctBy(item => item.Id).Where(item => item.CalibrationDueDate is not { } due || due.Date < now.Date))
                warnings.Add($"{chamber.Name} is out of calibration.");
            var late = study.PullPoints.Count(item => IsWaiting(item) && item.DueDate.AddDays(item.WindowDays).Date < now.Date);
            if (late > 0) warnings.Add($"{late} {(late == 1 ? "pull is" : "pulls are")} past the window.");
        }
        var open = await context.RndDeviations.CountAsync(item => item.RndStabilityStudyId == study.Id && item.Status != RndDeviationStatus.Closed);
        if (open > 0) warnings.Add($"{open} {(open == 1 ? "deviation is" : "deviations are")} still open.");
        return warnings;
    }
}
