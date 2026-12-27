using APP.Utils;
using DOMAIN.Entities.StaffLoans;
using SHARED;

namespace APP.IRepository;

public interface IStaffLoanRepository
{
    Task<Result<MyStaffLoansDto>> GetMine(Guid actorId);
    Task<Result<Guid>> Ask(AskStaffLoanRequest request, Guid actorId);
    Task<Result> Withdraw(Guid id, Guid actorId);
    Task<Result<Paginateable<IEnumerable<StaffLoanListDto>>>> GetLoans(StaffLoanStage? stage, string searchQuery, int page, int pageSize);
    Task<Result<StaffLoanDto>> GetLoan(Guid id, Guid actorId);
    Task<Result<StaffLoanOptionsDto>> GetOptions(Guid actorId);
    Task<Result<Guid>> Create(CreateStaffLoanRequest request, Guid actorId);
    Task<Result> Approve(Guid id, DecideStaffLoanRequest request, Guid actorId);
    Task<Result> Reject(Guid id, DecideStaffLoanRequest request, Guid actorId);
    Task<Result> Cancel(Guid id, DecideStaffLoanRequest request, Guid actorId);
    Task<Result> PayOut(Guid id, PayOutStaffLoanRequest request, Guid actorId);
    Task<Result> ChangePlan(Guid id, ChangeStaffLoanPlanRequest request, Guid actorId);
    Task<Result<Guid>> RecordRepayment(Guid id, RecordStaffLoanRepaymentRequest request, Guid actorId);
    Task<Result> RemoveRepayment(Guid id, Guid repaymentId, Guid actorId);
    Task<Result> WriteOff(Guid id, DecideStaffLoanRequest request, Guid actorId);
    Task<Result<StaffLoanRulesDto>> GetRules();
    Task<Result> SaveRules(StaffLoanRulesDto request, Guid actorId);
}
