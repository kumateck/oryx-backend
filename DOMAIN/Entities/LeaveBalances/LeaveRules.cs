using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Employees;

namespace DOMAIN.Entities.LeaveBalances;

public enum LeaveGrantMethod
{
    /// <summary>The whole year's days on the first day of the leave year.</summary>
    FullYear,
    /// <summary>A twelfth of the year's days at the start of each month.</summary>
    MonthlyShare
}

/// <summary>
/// How staff earn annual leave. One row for the company. Until it is saved nobody is given days, so the starting figures are
/// always a decision of the company.
/// </summary>
public class LeaveRules : BaseEntity
{
    /// <summary>The fewest working days a year the Labour Act allows.</summary>
    public const int LegalMinimum = 15;

    public LeaveGrantMethod Grant { get; set; } = LeaveGrantMethod.FullYear;
    /// <summary>The month the leave year starts in, 1 to 12.</summary>
    public int YearStartMonth { get; set; } = 1;
    /// <summary>The fewest days anybody is given in a full year, whatever their designation says.</summary>
    public int MinimumDays { get; set; } = LegalMinimum;
    /// <summary>The most unused days that move to the next year. Empty moves them all.</summary>
    public int? CarryOverDays { get; set; }
    /// <summary>How many months into the new year the moved days can be used. Empty means they do not expire.</summary>
    public int? CarryOverMonths { get; set; }
    public List<LeaveGradeRule> Grades { get; set; } = [];
}

/// <summary>What one staff grade gets instead of the company rule.</summary>
public class LeaveGradeRule
{
    public Guid Id { get; set; }
    public Guid LeaveRulesId { get; set; }
    public EmployeeLevel Level { get; set; }
    /// <summary>Empty uses the days of the person's designation.</summary>
    public int? DaysPerYear { get; set; }
    public int? CarryOverDays { get; set; }
    public int? CarryOverMonths { get; set; }
}

public class LeaveRulesDto
{
    /// <summary>False until the rules are saved for the first time. No days are given before that.</summary>
    public bool Saved { get; set; }
    [Required] public LeaveGrantMethod Grant { get; set; }
    [Required] public int YearStartMonth { get; set; }
    [Required] public int MinimumDays { get; set; }
    public int? CarryOverDays { get; set; }
    public int? CarryOverMonths { get; set; }
    /// <summary>True once days have been given, after which the start of the leave year is fixed.</summary>
    public bool YearStartFixed { get; set; }
    public List<LeaveGradeRuleDto> Grades { get; set; } = [];
}

public class LeaveGradeRuleDto
{
    [Required] public EmployeeLevel Level { get; set; }
    public int? DaysPerYear { get; set; }
    public int? CarryOverDays { get; set; }
    public int? CarryOverMonths { get; set; }
}
