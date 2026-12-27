namespace DOMAIN.Entities.Payroll;

public class CreatePayrollRunRequest
{
    public DateTime PeriodStart { get; set; }
    public DateTime PeriodEnd { get; set; }
}

public class PayrollRunDto
{
    public Guid Id { get; set; }
    public DateTime PeriodStart { get; set; }
    public DateTime PeriodEnd { get; set; }
    public PayrollRunStatus Status { get; set; }
    public bool Approved { get; set; }
    public int EmployeeCount { get; set; }
    public decimal TotalGrossPay { get; set; }
    public decimal TotalNetPay { get; set; }
    public decimal TotalPayeTax { get; set; }
    public decimal TotalSsnitEmployeeContribution { get; set; }
    public decimal TotalSsnitEmployerContribution { get; set; }
    public DateTime CreatedAt { get; set; }
}

/// <summary>A change to somebody's pay that a payroll run is the first to use.</summary>
public class PayrollPayChangeDto
{
    public Guid EmployeeId { get; set; }
    public string EmployeeName { get; set; }
    public string StaffNumber { get; set; }
    public PayChangeKind Kind { get; set; }
    public string Description { get; set; }
    /// <summary>For a salary, basic pay and allowances together. For a tax relief, the yearly amount.</summary>
    public decimal Amount { get; set; }
    /// <summary>The salary and allowances it replaced. Empty for a first salary and for the other kinds.</summary>
    public decimal? PreviousAmount { get; set; }
    /// <summary>True when an addition, deduction or relief was taken away.</summary>
    public bool Removed { get; set; }
    public DateTime EffectiveFrom { get; set; }
    public Guid? ChangedById { get; set; }
    public string ChangedBy { get; set; }
    public DateTime ChangedAt { get; set; }
}

public enum PayChangeKind
{
    Salary,
    Addition,
    Deduction,
    TaxRelief,
    /// <summary>The account the salary is paid to, changed at the employee's own request. It has no amount.</summary>
    BankAccount
}

public enum PayrollRunSortBy
{
    CreatedAt = 0,
    PeriodStart = 1
}
