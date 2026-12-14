using APP.Utils;
using DOMAIN.Entities.RndDeviations;
using SHARED;

namespace APP.IRepository;

/// <summary>Departures from the plan on trials, stability studies and transfers: raised, assessed, then closed by someone else.</summary>
public interface IRndDeviationService
{
    Task<Result<Paginateable<IEnumerable<RndDeviationDto>>>> GetDeviations(
        int page, int pageSize, string searchQuery, RndDeviationStatus? status, Guid? projectId);
    Task<Result<RndDeviationDto>> GetDeviation(Guid id);
    Task<Result<Guid>> RaiseDeviation(RaiseRndDeviationRequest request, Guid userId);
    Task<Result> Assess(Guid id, AssessRndDeviationRequest request, Guid userId);
    Task<Result> Close(Guid id, CloseRndDeviationRequest request, Guid userId);
}
