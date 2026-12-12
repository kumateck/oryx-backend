using DOMAIN.Entities.Base;

namespace DOMAIN.Entities.Payroll;

/// <summary>
/// How approved overtime is paid from a date until the next rate starts. Times-rates are relative to the hourly basic
/// salary: 1.5 is time and a half, and 0 records overtime without paying it.
/// </summary>
public class OvertimeRate : BaseEntity
{
    public DateTime EffectiveFrom { get; set; }
    /// <summary>Normal hours in a month. Basic salary divided by this is the hourly pay.</summary>
    public decimal MonthlyHours { get; set; }
    public decimal WorkingDayRate { get; set; }
    public decimal RestDayRate { get; set; }
    public decimal HolidayRate { get; set; }
    public bool JuniorStaff { get; set; }
    public bool SeniorStaff { get; set; }
    public bool SeniorManagement { get; set; }
}

public class CreateOvertimeRateRequest
{
    public DateTime EffectiveFrom { get; set; }
    public decimal MonthlyHours { get; set; }
    public decimal WorkingDayRate { get; set; }
    public decimal RestDayRate { get; set; }
    public decimal HolidayRate { get; set; }
    public bool JuniorStaff { get; set; }
    public bool SeniorStaff { get; set; }
    public bool SeniorManagement { get; set; }
}

public class OvertimeRateDto : CreateOvertimeRateRequest
{
    public Guid Id { get; set; }
}
