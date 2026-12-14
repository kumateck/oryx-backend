using DOMAIN.Entities.Base;
using DOMAIN.Entities.ShiftSchedules;

namespace DOMAIN.Entities.ShiftTypes;

public class ShiftType : BaseEntity
{
    public string ShiftName { get; set; }

    public RotationType RotationType { get; set; }

    public TimeOnly StartTime { get; set; }

    public TimeOnly EndTime { get; set; }

    public List<ShiftSchedule> ShiftSchedules { get; set; }

    public List<DayOfWeek> ApplicableDays { get; set; }

    /// <summary>Minutes of the shift that are an unpaid break. A paid break is working time, so it is left at 0.</summary>
    public int UnpaidBreakMinutes { get; set; }

    /// <summary>Whether people are rostered on public holidays. Otherwise those days are left free.</summary>
    public bool RunsOnHolidays { get; set; }

}

public enum RotationType
{
    Fixed,
    Rotational
}