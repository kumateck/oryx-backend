namespace DOMAIN.Entities.Payroll;

public class PayslipDto
{
    public Guid Id { get; set; }
    public Guid PayrollRunId { get; set; }
    public DateTime PeriodStart { get; set; }
    public DateTime PeriodEnd { get; set; }
    public Guid EmployeeId { get; set; }
    public string EmployeeName { get; set; }
    public string StaffNumber { get; set; }
    public string Department { get; set; }
    public string Designation { get; set; }
    public decimal BasicSalary { get; set; }
    public decimal TotalAllowances { get; set; }
    public decimal TotalAdditions { get; set; }
    public decimal GrossPay { get; set; }
    public decimal TotalReliefs { get; set; }
    public decimal TaxableIncome { get; set; }
    public decimal SsnitEmployeeContribution { get; set; }
    public decimal SsnitEmployerContribution { get; set; }
    public decimal Tier2Contribution { get; set; }
    public decimal PayeTax { get; set; }
    public decimal TotalDeductions { get; set; }
    public decimal NetPay { get; set; }

    public decimal MonthlySalary { get; set; }
    public int PeriodDays { get; set; }
    public int PaidDays { get; set; }
    public int UnpaidLeaveDays { get; set; }

    public PayTaxStatus TaxStatus { get; set; }
    public decimal PensionablePay { get; set; }
    public decimal Tier3Contribution { get; set; }
    public decimal OtherTaxablePay { get; set; }
    public decimal Bonus { get; set; }
    public decimal BonusAtSpecialRate { get; set; }
    public decimal BonusTax { get; set; }
    public decimal OvertimeAtSpecialRate { get; set; }
    public decimal OvertimeTax { get; set; }
    /// <summary>When the person left. Set on final pay.</summary>
    public DateTime? LeftOn { get; set; }
    public List<PayslipLineItemDto> LineItems { get; set; } = [];
}

public class PayslipLineItemDto
{
    public string Description { get; set; }
    public PayslipLineItemType Type { get; set; }
    public decimal Amount { get; set; }
}
