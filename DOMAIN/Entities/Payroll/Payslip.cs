using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.OvertimeRequests;

namespace DOMAIN.Entities.Payroll;

public class Payslip : BaseEntity
{
    public Guid PayrollRunId { get; set; }
    public PayrollRun PayrollRun { get; set; }

    public Guid EmployeeId { get; set; }
    public Employee Employee { get; set; }

    public decimal BasicSalary { get; set; }
    public decimal TotalAllowances { get; set; }
    public decimal TotalAdditions { get; set; }
    public decimal GrossPay { get; set; }
    public decimal TotalReliefs { get; set; }
    public decimal TaxableIncome { get; set; }
    public decimal SsnitEmployeeContribution { get; set; }
    public decimal SsnitEmployerContribution { get; set; }
    public decimal Tier2Contribution { get; set; }
    /// <summary>All income tax, including the tax on bonus and overtime.</summary>
    public decimal PayeTax { get; set; }
    public decimal TotalDeductions { get; set; }
    public decimal NetPay { get; set; }

    /// <summary>The full month's basic salary, before part-month and unpaid leave.</summary>
    public decimal MonthlySalary { get; set; }
    /// <summary>The days the month is divided by, the days paid, and the unpaid leave days left out.</summary>
    public int PeriodDays { get; set; }
    public int PaidDays { get; set; }
    public int UnpaidLeaveDays { get; set; }

    public PayTaxStatus TaxStatus { get; set; }
    /// <summary>The basic salary SSNIT and Tier 2 are charged on.</summary>
    public decimal PensionablePay { get; set; }
    public decimal Tier3Contribution { get; set; }
    /// <summary>Allowances, additions and overtime taxed with the salary. Bonus is kept apart.</summary>
    public decimal OtherTaxablePay { get; set; }
    public decimal Bonus { get; set; }
    /// <summary>The part of the bonus taxed at the special rate, and that tax. The rest of the bonus is taxed with the salary.</summary>
    public decimal BonusAtSpecialRate { get; set; }
    public decimal BonusTax { get; set; }
    public decimal OvertimeAtSpecialRate { get; set; }
    public decimal OvertimeTax { get; set; }

    public List<PayslipLineItem> LineItems { get; set; } = [];
}

public class PayslipLineItem : BaseEntity
{
    public Guid PayslipId { get; set; }
    public Payslip Payslip { get; set; }

    [StringLength(500)] public string Description { get; set; }
    public PayslipLineItemType Type { get; set; }
    public decimal Amount { get; set; }

    /// <summary>The approved overtime this line pays, so no other run pays it again.</summary>
    public Guid? OvertimeRequestId { get; set; }
    public OvertimeRequest OvertimeRequest { get; set; }

    /// <summary>The one-off addition or deduction this line settles, so no other run counts it again.</summary>
    public Guid? PayrollAdditionId { get; set; }
    public Guid? PayrollDeductionId { get; set; }
}

public enum PayslipLineItemType
{
    Allowance,
    Addition,
    StatutoryDeduction,
    OtherDeduction,
    Tax,
    TaxRelief
}
