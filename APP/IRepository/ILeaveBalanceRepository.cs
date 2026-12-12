using APP.Utils;
using DOMAIN.Entities.LeaveBalances;
using SHARED;

namespace APP.IRepository;

public interface ILeaveBalanceRepository
{
    Task<Result<Paginateable<IEnumerable<LeaveBalanceDto>>>> GetBalances(int page, int pageSize, string searchQuery, Guid? departmentId, int? year, bool unconfirmedOnly);
    Task<Result<LeaveStatementDto>> GetStatement(Guid employeeId, int? year);
    Task<Result<MyLeaveDto>> GetMyLeave(int? year);
    Task<Result> Adjust(Guid employeeId, AdjustLeaveBalanceRequest request);
    Task<Result<int>> SetOpeningBalances(SetOpeningBalancesRequest request);
    Task<Result<LeaveRulesDto>> GetRules();
    Task<Result> UpdateRules(LeaveRulesDto request);
}
