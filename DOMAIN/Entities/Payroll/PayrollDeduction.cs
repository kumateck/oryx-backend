using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.StaffLoans;

namespace DOMAIN.Entities.Payroll;

public class PayrollDeduction : BaseEntity
{
    public Guid EmployeeId { get; set; }
    public Employee Employee { get; set; }

    public PayrollDeductionType Type { get; set; }
    [StringLength(500)] public string Description { get; set; }
    public decimal Amount { get; set; }
    public bool IsRecurring { get; set; }
    public DateTime EffectiveFrom { get; set; }
    public DateTime? EffectiveTo { get; set; }

    /// <summary>The staff loan this month repays. It is changed only through the loan.</summary>
    public Guid? StaffLoanId { get; set; }
    public StaffLoan StaffLoan { get; set; }
}

public enum PayrollDeductionType
{
    LoanRepayment,
    SalaryAdvance,
    UnionDues,
    Other
}
