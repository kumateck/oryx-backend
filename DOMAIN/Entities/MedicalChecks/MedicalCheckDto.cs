using DOMAIN.Entities.Employees;

namespace DOMAIN.Entities.MedicalChecks;

public class SaveMedicalCheckTypeRequest
{
    public string Name { get; set; }
    public string Description { get; set; }
    public int? RepeatMonths { get; set; }
    public int ReminderDays { get; set; } = 30;
    public bool ForEveryone { get; set; } = true;
    public bool IsActive { get; set; } = true;
    public List<Guid> DepartmentIds { get; set; } = [];
}

public class MedicalChoiceDto
{
    public Guid Id { get; set; }
    public string Name { get; set; }
}

public class MedicalCheckTypeDto : MedicalChoiceDto
{
    public string Description { get; set; }
    public int? RepeatMonths { get; set; }
    public int ReminderDays { get; set; }
    public bool ForEveryone { get; set; }
    public bool IsActive { get; set; }
    public List<MedicalChoiceDto> Departments { get; set; } = [];
    /// <summary>Checks were recorded, so it can be switched off but not deleted.</summary>
    public bool IsUsed { get; set; }
}

public class MedicalCheckTypesDto
{
    public List<MedicalCheckTypeDto> Types { get; set; } = [];
    public List<MedicalChoiceDto> Departments { get; set; } = [];
}

public class SaveMedicalCheckRequest
{
    public DateTime CheckedOn { get; set; }
    public MedicalResult Result { get; set; }
    public string Limits { get; set; }
    public string Provider { get; set; }
    public string Note { get; set; }
    /// <summary>Empty uses the usual time between checks.</summary>
    public DateTime? NextDueOn { get; set; }
}

public class CreateMedicalCheckRequest : SaveMedicalCheckRequest
{
    public Guid EmployeeId { get; set; }
    public Guid MedicalCheckTypeId { get; set; }
}

public class MedicalCheckDto
{
    public Guid Id { get; set; }
    public Guid EmployeeId { get; set; }
    public string EmployeeName { get; set; }
    public string StaffNumber { get; set; }
    public string Department { get; set; }
    public Guid MedicalCheckTypeId { get; set; }
    public string CheckName { get; set; }
    public DateTime CheckedOn { get; set; }
    public MedicalResult Result { get; set; }
    public string Limits { get; set; }
    public string Provider { get; set; }
    public string Note { get; set; }
    public DateTime? NextDueOn { get; set; }
    public string RecordedBy { get; set; }
    public bool IsMine { get; set; }
}

public enum MedicalDueState
{
    NeverDone,
    Overdue,
    DueSoon
}

/// <summary>Somebody who needs a check now or soon.</summary>
public class MedicalDueDto
{
    public Guid EmployeeId { get; set; }
    public string EmployeeName { get; set; }
    public string StaffNumber { get; set; }
    public string Department { get; set; }
    public Guid MedicalCheckTypeId { get; set; }
    public string CheckName { get; set; }
    public MedicalDueState State { get; set; }
    public DateTime? DueOn { get; set; }
    public DateTime? LastCheckedOn { get; set; }
    public MedicalResult? LastResult { get; set; }
    public bool IsMine { get; set; }
}

public class MedicalCheckOptionsDto
{
    public List<PersonChoiceDto> People { get; set; } = [];
    public List<MedicalCheckTypeDto> Types { get; set; } = [];
}
