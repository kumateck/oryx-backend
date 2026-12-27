using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.Employees;

namespace DOMAIN.Entities.MedicalChecks;

/// <summary>A check the company asks of its staff, such as a yearly examination or an eye test, and who needs it.</summary>
public class MedicalCheckType : BaseEntity
{
    [StringLength(100)] public string Name { get; set; }
    [StringLength(500)] public string Description { get; set; }
    /// <summary>Months until it is due again. Empty when it is done once.</summary>
    public int? RepeatMonths { get; set; }
    public int ReminderDays { get; set; } = 30;
    /// <summary>Everybody needs it. Otherwise only the departments listed.</summary>
    public bool ForEveryone { get; set; } = true;
    public bool IsActive { get; set; } = true;
    public List<MedicalCheckTypeDepartment> Departments { get; set; } = [];
}

public class MedicalCheckTypeDepartment
{
    public Guid MedicalCheckTypeId { get; set; }
    public MedicalCheckType MedicalCheckType { get; set; }
    public Guid DepartmentId { get; set; }
    public Department Department { get; set; }
}

/// <summary>
/// The result of one check: whether the person can do their work, not what the doctor found. Only HR sees it.
/// </summary>
public class MedicalCheck : BaseEntity
{
    public const int LongestLimits = 500;
    public const int LongestNote = 1000;

    public Guid EmployeeId { get; set; }
    public Employee Employee { get; set; }
    public Guid MedicalCheckTypeId { get; set; }
    public MedicalCheckType MedicalCheckType { get; set; }
    public DateTime CheckedOn { get; set; }
    public MedicalResult Result { get; set; }
    /// <summary>Work the person must not do for now.</summary>
    [StringLength(LongestLimits)] public string Limits { get; set; }
    [StringLength(200)] public string Provider { get; set; }
    [StringLength(LongestNote)] public string Note { get; set; }
    public DateTime? NextDueOn { get; set; }
}

public enum MedicalResult
{
    Fit,
    FitWithLimits,
    NotFit
}
