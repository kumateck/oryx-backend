using DOMAIN.Entities.Base;

namespace DOMAIN.Entities.Payroll;

/// <summary>How someone who joins, leaves or changes salary during a month is paid.</summary>
public enum PartMonthRule
{
    CalendarDays,
    WorkingDays,
    FullMonth,
    /// <summary>A day is worth the monthly pay divided by <see cref="PayrollRules.PartMonthDays"/>, whatever the month.</summary>
    FixedDays
}

/// <summary>
/// How income tax is worked out for a person. GRA taxes a non-resident at a flat rate, and a casual worker, who is paid by
/// the day for six months or less, at a flat rate on everything.
/// </summary>
public enum PayTaxStatus
{
    Resident,
    NonResident,
    Casual
}

/// <summary>
/// The company's payroll choices and the special GRA rates that sit outside the tax bands. One record; the defaults are the
/// rates GRA published for 2026.
/// </summary>
public class PayrollRules : BaseEntity
{
    public PartMonthRule PartMonth { get; set; } = PartMonthRule.CalendarDays;
    /// <summary>The days a month's pay is divided by under <see cref="PartMonthRule.FixedDays"/>.</summary>
    public int PartMonthDays { get; set; } = 22;

    /// <summary>Tax on bonus up to <see cref="BonusLimitPercent"/> of a year's basic salary. The rest is ordinary income.</summary>
    public decimal BonusTaxRate { get; set; } = 5;
    public decimal BonusLimitPercent { get; set; } = 15;

    /// <summary>Tax on junior staff overtime up to <see cref="OvertimeLimitPercent"/> of the month's basic salary, then on the rest.</summary>
    public decimal OvertimeTaxRate { get; set; } = 5;
    public decimal OvertimeLimitPercent { get; set; } = 50;
    public decimal OvertimeExcessTaxRate { get; set; } = 10;
    /// <summary>The highest yearly pay for which junior staff overtime gets these rates.</summary>
    public decimal OvertimeIncomeLimit { get; set; } = 18_000;

    public decimal NonResidentTaxRate { get; set; } = 25;
    public decimal NonResidentBonusTaxRate { get; set; } = 20;
    public decimal CasualTaxRate { get; set; } = 5;
}

public class PayrollRulesDto
{
    public PartMonthRule PartMonth { get; set; }
    /// <summary>Left out by clients that do not know the setting, which keeps the saved number.</summary>
    public int? PartMonthDays { get; set; }
    public decimal BonusTaxRate { get; set; }
    public decimal BonusLimitPercent { get; set; }
    public decimal OvertimeTaxRate { get; set; }
    public decimal OvertimeLimitPercent { get; set; }
    public decimal OvertimeExcessTaxRate { get; set; }
    public decimal OvertimeIncomeLimit { get; set; }
    public decimal NonResidentTaxRate { get; set; }
    public decimal NonResidentBonusTaxRate { get; set; }
    public decimal CasualTaxRate { get; set; }
}

/// <summary>Something about a run that a person should look at before it is approved. It never stops the run by itself.</summary>
public class PayrollCheckDto
{
    public Guid EmployeeId { get; set; }
    public string EmployeeName { get; set; }
    public string StaffNumber { get; set; }
    public string Message { get; set; }
}
