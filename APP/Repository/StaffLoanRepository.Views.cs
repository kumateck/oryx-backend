using APP.Services.Employees;
using APP.Services.StaffLoans;
using APP.Utils;
using DOMAIN.Entities.Payroll;
using DOMAIN.Entities.StaffLoans;
using DOMAIN.Entities.Users;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

public partial class StaffLoanRepository
{
    private const int OwnShown = 50;

    public async Task<Result<MyStaffLoansDto>> GetMine(Guid actorId)
    {
        var me = await context.Employees.AsNoTracking().FirstOrDefaultAsync(item => item.UserId == actorId);
        if (me is null) return new MyStaffLoansDto();
        var limits = await StaffLoanLimits.For(context, me);
        var loans = await Full().Where(item => item.EmployeeId == me.Id).OrderByDescending(item => item.CreatedAt).Take(OwnShown).ToListAsync();
        var positions = await StaffLoanBook.Positions(context, loans);
        return new MyStaffLoansDto
        {
            IsEmployee = true, Blocked = limits.Blocked(), LargestLoan = limits.LargestLoan, LargestAdvance = limits.LargestAdvance, LargestMonth = limits.LargestMonth,
            LongestMonths = limits.Rules.LongestMonths, Loans = loans.Select(loan => AsDto(loan, positions[loan.Id], actorId)).ToList(),
        };
    }

    public async Task<Result<Paginateable<IEnumerable<StaffLoanListDto>>>> GetLoans(StaffLoanStage? stage, string searchQuery, int page, int pageSize)
    {
        var query = context.StaffLoans.AsNoTracking().Select(loan => new
        {
            Loan = loan,
            Repaid = loan.Repayments.Where(item => item.DeletedAt == null).Sum(item => item.Amount) + context.PayslipLineItems.Where(line =>
                    (line.Payslip.PayrollRun.Status == PayrollRunStatus.Approved || line.Payslip.PayrollRun.Status == PayrollRunStatus.Processed)
                    && context.PayrollDeductions.Any(item => item.Id == line.PayrollDeductionId && item.StaffLoanId == loan.Id)).Sum(line => line.Amount),
        });
        query = stage switch
        {
            StaffLoanStage.Waiting => query.Where(item => item.Loan.Status == StaffLoanStatus.Waiting),
            StaffLoanStage.ToPay => query.Where(item => item.Loan.Status == StaffLoanStatus.Approved),
            StaffLoanStage.Repaying => query.Where(item => item.Loan.Status == StaffLoanStatus.PaidOut && item.Repaid < item.Loan.Amount),
            StaffLoanStage.Closed => query.Where(item => item.Loan.Status == StaffLoanStatus.Rejected || item.Loan.Status == StaffLoanStatus.Cancelled || item.Loan.Status == StaffLoanStatus.WrittenOff
                || (item.Loan.Status == StaffLoanStatus.PaidOut && item.Repaid >= item.Loan.Amount)),
            _ => query,
        };
        if (!string.IsNullOrWhiteSpace(searchQuery))
        {
            var text = searchQuery.Trim().ToLower();
            query = query.Where(item => (item.Loan.Employee.FirstName + " " + item.Loan.Employee.LastName).ToLower().Contains(text) || item.Loan.Employee.StaffNumber.ToLower().Contains(text));
        }
        // Those waiting longest come first; the rest are read newest first.
        var ordered = stage is StaffLoanStage.Waiting or StaffLoanStage.ToPay ? query.OrderBy(item => item.Loan.CreatedAt) : query.OrderByDescending(item => item.Loan.CreatedAt);
        return await PaginationHelper.GetPaginatedResultAsync(ordered.ThenBy(item => item.Loan.Id).Select(item => new StaffLoanListDto
        {
            Id = item.Loan.Id, EmployeeName = item.Loan.Employee.FirstName + " " + item.Loan.Employee.LastName, StaffNumber = item.Loan.Employee.StaffNumber,
            Department = item.Loan.Employee.Department == null ? null : item.Loan.Employee.Department.Name, Kind = item.Loan.Kind, Status = item.Loan.Status,
            Amount = item.Loan.Amount, Months = item.Loan.Months, Repaid = item.Repaid, RequestedAt = item.Loan.CreatedAt,
            Balance = item.Loan.Status == StaffLoanStatus.PaidOut ? item.Loan.Amount - item.Repaid : 0,
        }), Math.Max(page, 1), Math.Clamp(pageSize, 1, 100), item => item);
    }

    public async Task<Result<StaffLoanDto>> GetLoan(Guid id, Guid actorId)
    {
        var loan = await Full().FirstOrDefaultAsync(item => item.Id == id);
        return loan is null ? NotFound : AsDto(loan, await Position(loan), actorId);
    }

    public async Task<Result<StaffLoanOptionsDto>> GetOptions(Guid actorId) => new StaffLoanOptionsDto
    {
        People = await PersonChoices.Others(context, actorId), Rules = AsDto(await StaffLoanBook.Rules(context)),
    };

    private IQueryable<StaffLoan> Full() => context.StaffLoans.AsNoTracking().AsSplitQuery().Include(item => item.Employee).ThenInclude(person => person.Department)
        .Include(item => item.CreatedBy).Include(item => item.DecidedBy).Include(item => item.PaidOutBy).Include(item => item.ClosedBy)
        .Include(item => item.Repayments).ThenInclude(item => item.CreatedBy);

    private static StaffLoanDto AsDto(StaffLoan loan, StaffLoanPosition position, Guid actorId) => new()
    {
        Id = loan.Id, EmployeeId = loan.EmployeeId, EmployeeName = $"{loan.Employee.FirstName} {loan.Employee.LastName}".Trim(), StaffNumber = loan.Employee.StaffNumber,
        Department = loan.Employee.Department?.Name, Kind = loan.Kind, Status = loan.Status, Amount = loan.Amount, Months = loan.Months, Reason = loan.Reason, RequestedAt = loan.CreatedAt,
        IsMine = loan.Employee.UserId == actorId, IsMyEntry = loan.CreatedById == actorId, IsMyApproval = loan.DecidedById == actorId, RequestedBy = Name(loan.CreatedBy),
        DecidedAt = loan.DecidedAt, DecidedBy = Name(loan.DecidedBy), DecisionNote = loan.DecisionNote,
        PaidOutOn = loan.PaidOutOn, PaidOutBy = Name(loan.PaidOutBy), PaymentReference = loan.PaymentReference, PlanReason = loan.PlanReason,
        WrittenOff = loan.WrittenOff, ClosedAt = loan.ClosedAt, ClosedBy = Name(loan.ClosedBy), CloseReason = loan.CloseReason,
        Repaid = position.Repaid, InPayroll = position.InPayroll, Balance = loan.Status == StaffLoanStatus.PaidOut ? position.Balance : 0,
        Plan = position.Plan.Select(item => new StaffLoanMonthDto { Month = item.Month, Amount = item.Amount, State = item.State }).ToList(),
        Repayments = loan.Repayments.OrderBy(item => item.PaidOn).Select(item => new StaffLoanRepaymentDto
        {
            Id = item.Id, Amount = item.Amount, PaidOn = item.PaidOn, Reference = item.Reference, RecordedBy = Name(item.CreatedBy),
        }).ToList(),
    };

    private static StaffLoanRulesDto AsDto(StaffLoanRules rules) => new()
    {
        LoanMonthsOfSalary = rules.LoanMonthsOfSalary, LongestMonths = rules.LongestMonths, AdvancePercent = rules.AdvancePercent, MonthlyPercent = rules.MonthlyPercent, ServiceMonths = rules.ServiceMonths,
    };

    private static string Name(User user) => user is null ? null : $"{user.FirstName} {user.LastName}".Trim();
}
