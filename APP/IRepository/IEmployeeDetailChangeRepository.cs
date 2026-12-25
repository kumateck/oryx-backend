using APP.Utils;
using DOMAIN.Entities.EmployeeDetailChanges;
using SHARED;

namespace APP.IRepository;

public interface IEmployeeDetailChangeRepository
{
    Task<Result<MyDetailsDto>> GetMine(Guid actorId);
    Task<Result<Guid>> Request(RequestDetailChangeRequest request, Guid actorId);
    Task<Result> Withdraw(Guid id, Guid actorId);
    Task<Result<Paginateable<IEnumerable<EmployeeDetailChangeDto>>>> GetChanges(DetailChangeStatus? status, int page, int pageSize, Guid actorId);
    Task<Result> Approve(Guid id, DecideDetailChangeRequest request, Guid actorId);
    Task<Result> Reject(Guid id, DecideDetailChangeRequest request, Guid actorId);
}
