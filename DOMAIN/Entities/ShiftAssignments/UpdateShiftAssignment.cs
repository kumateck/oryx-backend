using System.ComponentModel.DataAnnotations;

namespace DOMAIN.Entities.ShiftAssignments;

public class UpdateShiftAssignment
{
    [Required] public Guid ShiftCategoryId { get; set; }

    /// <summary>The shift to add to or remove from. May be left out when the schedule has only one.</summary>
    public Guid? ShiftTypeId { get; set; }

    /// <summary>The first day to change.</summary>
    [Required] public DateTime ScheduleDate { get; set; }

    /// <summary>The last day to change. Left out, only <see cref="ScheduleDate"/> changes.</summary>
    public DateTime? EndDate { get; set; }

    public List<Guid> AddEmployeeIds { get; set; } = [];
    public List<Guid> RemoveEmployeeIds { get; set; } = [];

    /// <summary>Why the roster changes. Required once it is published.</summary>
    public string Reason { get; set; }
}
