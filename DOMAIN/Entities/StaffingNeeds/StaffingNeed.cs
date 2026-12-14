using DOMAIN.Entities.Base;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.ShiftAssignments;
using DOMAIN.Entities.ShiftTypes;
using DOMAIN.Entities.StaffTraining;

namespace DOMAIN.Entities.StaffingNeeds;

/// <summary>The smallest team a line or room needs on a shift. A need for one shift replaces the line's need for every shift.</summary>
public class StaffingNeed : BaseEntity
{
    public Guid DepartmentId { get; set; }
    public Department Department { get; set; }

    /// <summary>The line or room, which the roster calls a shift category.</summary>
    public Guid ShiftCategoryId { get; set; }
    public ShiftCategory ShiftCategory { get; set; }

    /// <summary>Empty when the need is the same on every shift.</summary>
    public Guid? ShiftTypeId { get; set; }
    public ShiftType ShiftType { get; set; }

    /// <summary>Everyone on the line, supervisors included.</summary>
    public int MinimumPeople { get; set; }
    public int MinimumSupervisors { get; set; }
    public List<StaffingNeedSkill> Skills { get; set; } = [];
}

public class StaffingNeedSkill
{
    public Guid StaffingNeedId { get; set; }
    public StaffingNeed StaffingNeed { get; set; }
    public Guid SkillId { get; set; }
    public Skill Skill { get; set; }
    public int MinimumPeople { get; set; }
}

public class SaveStaffingNeedRequest
{
    public Guid DepartmentId { get; set; }
    public Guid ShiftCategoryId { get; set; }
    public Guid? ShiftTypeId { get; set; }
    public int MinimumPeople { get; set; }
    public int MinimumSupervisors { get; set; }
    public List<SaveStaffingNeedSkillRequest> Skills { get; set; } = [];
}

public class SaveStaffingNeedSkillRequest
{
    public Guid SkillId { get; set; }
    public int MinimumPeople { get; set; }
}

public class StaffingNeedDto
{
    public Guid Id { get; set; }
    public Guid DepartmentId { get; set; }
    public string DepartmentName { get; set; }
    public Guid ShiftCategoryId { get; set; }
    public string LineName { get; set; }
    public Guid? ShiftTypeId { get; set; }
    public string ShiftName { get; set; }
    public int MinimumPeople { get; set; }
    public int MinimumSupervisors { get; set; }
    public List<StaffingNeedSkillDto> Skills { get; set; } = [];
}

public class StaffingNeedSkillDto
{
    public Guid SkillId { get; set; }
    public string SkillName { get; set; }
    public int MinimumPeople { get; set; }
}

/// <summary>The same shortage on one line and shift, with every day it happens.</summary>
public class StaffingGapDto
{
    public string LineName { get; set; }
    public string ShiftName { get; set; }
    public string Reason { get; set; }
    public List<DateTime> Days { get; set; } = [];
}
