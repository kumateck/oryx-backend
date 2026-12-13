using APP.Utils;
using DOMAIN.Entities.RndStabilityStudies;
using DOMAIN.Entities.RndTrialBatches;
using SHARED;

namespace APP.IRepository;

/// <summary>Stability chambers, studies that follow an approved protocol, and the samples pulled for QC.</summary>
public interface IRndStabilityService
{
    Task<Result<Guid>> CreateChamber(CreateRndStabilityChamberRequest request, Guid userId);
    Task<Result> UpdateChamber(Guid id, CreateRndStabilityChamberRequest request, Guid userId);
    Task<Result<Paginateable<IEnumerable<RndStabilityChamberDto>>>> GetChambers(int page, int pageSize);
    Task<Result<Guid>> CreateStudy(CreateRndStabilityStudyRequest request, Guid userId);
    Task<Result<Paginateable<IEnumerable<RndStabilityStudySummaryDto>>>> GetStudies(int page, int pageSize, string searchQuery, Guid? projectId, RndStabilityStudyStatus? status);
    Task<Result<RndStabilityStudyDto>> GetStudy(Guid id);
    /// <summary>Samples not yet taken that are overdue or fall due within the given number of days.</summary>
    Task<Result<Paginateable<IEnumerable<RndStabilityPullPointDto>>>> GetDuePulls(int page, int pageSize, int withinDays);
    Task<Result<Guid>> Pull(Guid pullPointId, PullRndStabilitySampleRequest request, Guid userId);
    Task<Result> Miss(Guid pullPointId, RndTrialReasonRequest request, Guid userId);
    Task<Result> Close(Guid id, CloseRndStabilityStudyRequest request, Guid userId);
}
