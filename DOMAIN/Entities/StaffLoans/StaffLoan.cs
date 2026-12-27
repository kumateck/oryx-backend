using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.Users;

namespace DOMAIN.Entities.StaffLoans;

/// <summary>
/// Money lent to an employee and taken back from their pay, without interest. Each month to take is a one-off payroll
/// deduction that carries this loan's id, so what is repaid is always read from the payslips and never kept twice.
/// </summary>
public class StaffLoan : BaseEntity
{
    public const int LongestNote = 500;

    public Guid EmployeeId { get; set; }
    public Employee Employee { get; set; }
    public StaffLoanKind Kind { get; set; }
    public StaffLoanStatus Status { get; set; }
    public decimal Amount { get; set; }
    /// <summary>How many months it is taken back over, as agreed. The plan can change later.</summary>
    public int Months { get; set; }
    [StringLength(LongestNote)] public string Reason { get; set; }

    public DateTime? DecidedAt { get; set; }
    public Guid? DecidedById { get; set; }
    public User DecidedBy { get; set; }
    [StringLength(LongestNote)] public string DecisionNote { get; set; }

    public DateTime? PaidOutOn { get; set; }
    public Guid? PaidOutById { get; set; }
    public User PaidOutBy { get; set; }
    /// <summary>The bank transfer, cheque or voucher number, so Finance can find the payment.</summary>
    [StringLength(100)] public string PaymentReference { get; set; }

    /// <summary>Why the months still to be taken were last changed.</summary>
    [StringLength(LongestNote)] public string PlanReason { get; set; }

    /// <summary>What the company gave up, when the rest will not be paid back.</summary>
    public decimal? WrittenOff { get; set; }
    public DateTime? ClosedAt { get; set; }
    public Guid? ClosedById { get; set; }
    public User ClosedBy { get; set; }
    [StringLength(LongestNote)] public string CloseReason { get; set; }

    public List<StaffLoanRepayment> Repayments { get; set; } = [];
}

/// <summary>Money paid back outside payroll, for example in cash or by transfer.</summary>
public class StaffLoanRepayment : BaseEntity
{
    public Guid StaffLoanId { get; set; }
    public StaffLoan StaffLoan { get; set; }
    public decimal Amount { get; set; }
    public DateTime PaidOn { get; set; }
    [StringLength(100)] public string Reference { get; set; }
}

/// <summary>
/// The company's limits. The defaults keep a loan within three months of basic salary and twelve months. A payroll adviser
/// should confirm how a longer or larger interest-free loan is taxed before these are raised.
/// </summary>
public class StaffLoanRules : BaseEntity
{
    /// <summary>The largest loan, in months of basic salary.</summary>
    public decimal LoanMonthsOfSalary { get; set; } = 3;
    /// <summary>The longest time to repay a loan. An advance is always taken back in one month.</summary>
    public int LongestMonths { get; set; } = 12;
    /// <summary>The largest advance, as a percentage of a month's basic salary.</summary>
    public decimal AdvancePercent { get; set; } = 30;
    /// <summary>The most that may be taken in one month for everything a person owes, as a percentage of basic salary.</summary>
    public decimal MonthlyPercent { get; set; } = 33;
    /// <summary>How long somebody must have worked here first.</summary>
    public int ServiceMonths { get; set; } = 6;
}

public enum StaffLoanKind
{
    Loan,
    Advance
}

/// <summary>A paid out loan is repaid when nothing is left to take. That is worked out, so it is not a status of its own.</summary>
public enum StaffLoanStatus
{
    Waiting,
    Approved,
    PaidOut,
    Rejected,
    Cancelled,
    WrittenOff
}
