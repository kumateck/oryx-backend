using DOMAIN.Entities.Employees;

namespace DOMAIN.Entities.StaffLoans;

public class AskStaffLoanRequest
{
    public StaffLoanKind Kind { get; set; }
    public decimal Amount { get; set; }
    public int Months { get; set; }
    public string Reason { get; set; }
}

public class CreateStaffLoanRequest : AskStaffLoanRequest
{
    public Guid EmployeeId { get; set; }
}

public class DecideStaffLoanRequest
{
    public string Note { get; set; }
}

public class PayOutStaffLoanRequest
{
    public DateTime PaidOn { get; set; }
    /// <summary>Any day in the first month it is taken from pay.</summary>
    public DateTime FirstMonth { get; set; }
    public string Reference { get; set; }
}

public class ChangeStaffLoanPlanRequest
{
    public DateTime FirstMonth { get; set; }
    public int Months { get; set; }
    public string Reason { get; set; }
}

public class RecordStaffLoanRepaymentRequest
{
    public decimal Amount { get; set; }
    public DateTime PaidOn { get; set; }
    public string Reference { get; set; }
}

public class StaffLoanRulesDto
{
    public decimal LoanMonthsOfSalary { get; set; }
    public int LongestMonths { get; set; }
    public decimal AdvancePercent { get; set; }
    public decimal MonthlyPercent { get; set; }
    public int ServiceMonths { get; set; }
}

/// <summary>The groups the list is read by.</summary>
public enum StaffLoanStage
{
    Waiting,
    ToPay,
    Repaying,
    Closed
}

public class StaffLoanListDto
{
    public Guid Id { get; set; }
    public string EmployeeName { get; set; }
    public string StaffNumber { get; set; }
    public string Department { get; set; }
    public StaffLoanKind Kind { get; set; }
    public StaffLoanStatus Status { get; set; }
    public decimal Amount { get; set; }
    public int Months { get; set; }
    /// <summary>Paid back so far, from payrolls that are approved and by hand.</summary>
    public decimal Repaid { get; set; }
    /// <summary>What is still owed. Zero until it is paid out.</summary>
    public decimal Balance { get; set; }
    public DateTime RequestedAt { get; set; }
}

public class StaffLoanDto : StaffLoanListDto
{
    public Guid EmployeeId { get; set; }
    public bool IsMine { get; set; }
    /// <summary>The reader entered it for somebody else, so another person approves it.</summary>
    public bool IsMyEntry { get; set; }
    /// <summary>The reader approved it, so another person pays it out.</summary>
    public bool IsMyApproval { get; set; }
    public string RequestedBy { get; set; }
    public string Reason { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string DecidedBy { get; set; }
    public string DecisionNote { get; set; }
    public DateTime? PaidOutOn { get; set; }
    public string PaidOutBy { get; set; }
    public string PaymentReference { get; set; }
    public string PlanReason { get; set; }
    public decimal? WrittenOff { get; set; }
    public DateTime? ClosedAt { get; set; }
    public string ClosedBy { get; set; }
    public string CloseReason { get; set; }
    /// <summary>In a payroll that is waiting for approval, so it cannot be changed or paid by hand.</summary>
    public decimal InPayroll { get; set; }
    public List<StaffLoanMonthDto> Plan { get; set; } = [];
    public List<StaffLoanRepaymentDto> Repayments { get; set; } = [];
}

public enum StaffLoanMonthState
{
    Planned,
    InPayroll,
    Taken
}

public class StaffLoanMonthDto
{
    public DateTime Month { get; set; }
    public decimal Amount { get; set; }
    public StaffLoanMonthState State { get; set; }
}

public class StaffLoanRepaymentDto
{
    public Guid Id { get; set; }
    public decimal Amount { get; set; }
    public DateTime PaidOn { get; set; }
    public string Reference { get; set; }
    public string RecordedBy { get; set; }
}

public class MyStaffLoansDto
{
    public bool IsEmployee { get; set; }
    /// <summary>Why nothing can be asked for now, or null.</summary>
    public string Blocked { get; set; }
    public decimal LargestLoan { get; set; }
    public decimal LargestAdvance { get; set; }
    public decimal LargestMonth { get; set; }
    public int LongestMonths { get; set; }
    public List<StaffLoanDto> Loans { get; set; } = [];
}

public class StaffLoanOptionsDto
{
    public List<PersonChoiceDto> People { get; set; } = [];
    public StaffLoanRulesDto Rules { get; set; }
}
