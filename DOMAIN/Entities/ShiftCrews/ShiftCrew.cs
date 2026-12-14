using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.Employees;

namespace DOMAIN.Entities.ShiftCrews;

/// <summary>People from one department who work the same shifts. A person is in one crew at a time.</summary>
public class ShiftCrew : BaseEntity
{
    public string Name { get; set; }
    public Guid DepartmentId { get; set; }
    public Department Department { get; set; }
    public List<ShiftCrewMember> Members { get; set; } = [];
}

public class ShiftCrewMember
{
    public Guid Id { get; set; }
    public Guid ShiftCrewId { get; set; }
    public ShiftCrew ShiftCrew { get; set; }
    public Guid EmployeeId { get; set; }
    public Employee Employee { get; set; }
}

public class CreateShiftCrewRequest
{
    [Required, StringLength(100)] public string Name { get; set; }
    [Required] public Guid DepartmentId { get; set; }
    public List<Guid> EmployeeIds { get; set; } = [];
}

public class ShiftCrewDto
{
    public Guid Id { get; set; }
    public string Name { get; set; }
    public Guid DepartmentId { get; set; }
    public string DepartmentName { get; set; }
    public List<ShiftCrewMemberDto> Members { get; set; } = [];
}

/// <summary>Someone who could be put in one of the department's crews.</summary>
public class ShiftCrewCandidateDto
{
    public Guid EmployeeId { get; set; }
    public string Name { get; set; }
    public string StaffNumber { get; set; }

    /// <summary>The crew the person is in now, or null.</summary>
    public Guid? ShiftCrewId { get; set; }
    public string ShiftCrewName { get; set; }
}

public class ShiftCrewMemberDto
{
    public Guid EmployeeId { get; set; }
    public string Name { get; set; }
    public string StaffNumber { get; set; }

    /// <summary>False when the person has left or moved to another department, so the roster skips them.</summary>
    public bool CanBeRostered { get; set; }
}
