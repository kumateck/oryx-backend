using DOMAIN.Entities.Base;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.ShiftRosters;
using DOMAIN.Entities.ShiftTypes;

namespace DOMAIN.Entities.ShiftSchedules;

public class ShiftScheduleDto : BaseDto
{
    public string ScheduleName { get; set; }

    public DateTime StartDate { get; set; }

    public DateTime EndDate { get; set; }

    public ScheduleFrequency Frequency { get; set; }
    public List<ShiftTypeDto> ShiftType { get; set; }

    public Guid DepartmentId { get; set; }

    public ScheduleStatus ScheduleStatus { get; set; }

    public RosterStatus RosterStatus { get; set; }

    public int RosterVersion { get; set; }

    public DepartmentDto Department { get; set; }

}
