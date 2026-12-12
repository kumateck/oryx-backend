using System.ComponentModel.DataAnnotations;

namespace DOMAIN.Entities.ShiftAssignments;

public class AssignShiftRequest
{
    [Required] public List<Guid> EmployeeIds { get; set; }

    [Required] public Guid ShiftScheduleId { get; set; }

    [Required] public Guid ShiftCategoryId { get; set; }

    [Required] public Guid ShiftTypeId { get; set; }

    /// <summary>Why the roster changes. Required once it is published.</summary>
    public string Reason { get; set; }
}

public class ReturnShift
{
    public Guid ShiftCategoryId { get; set; }
    public Guid ShiftTypeId { get; set; }
    public DateTime ScheduleDate { get; set; }
}

public class SwapShiftRequest
{
    public Guid EmployeeId { get; set; }
    
    public Guid NewEmployeeId { get; set; }

    public Guid ShiftScheduleId { get; set; }

    public Guid ShiftCategoryId { get; set; }

    public Guid ShiftTypeId { get; set; }
    public DateTime ScheduleDate { get; set; }

    /// <summary>The new employee's shift on the same schedule that the first employee takes in exchange. Empty for a plain replacement.</summary>
    public ReturnShift Return { get; set; }

    /// <summary>Why the roster changes. Required once it is published.</summary>
    public string Reason { get; set; }
}
