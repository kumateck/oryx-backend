using APP.Utils;
using DOMAIN.Entities.StepSigning;
using SHARED;

namespace APP.IRepository;

public interface IStepSigningRepository
{
    Task<Result<StepSigningRulesDto>> GetRules();
    Task<Result> UpdateRules(StepSigningRulesDto request);
    Task<Result<Paginateable<IEnumerable<StepExceptionDto>>>> GetExceptions(int page, int pageSize, StepExceptionStatus? status);
    Task<Result<Guid>> RequestException(RequestStepExceptionRequest request);
    Task<Result> ApproveException(Guid id, string comment);
    Task<Result> RejectException(Guid id, string comment);
}
