using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.ShiftTypes;

namespace DOMAIN.Entities.ShiftPatterns;

/// <summary>A cycle of shifts and days off that repeats, such as five mornings, two off, five nights, two off.</summary>
public class ShiftPattern : BaseEntity
{
    public string Name { get; set; }
    public List<ShiftPatternDay> Days { get; set; } = [];
}

public class ShiftPatternDay
{
    public Guid Id { get; set; }
    public Guid ShiftPatternId { get; set; }
    public ShiftPattern ShiftPattern { get; set; }

    /// <summary>The day of the cycle, starting at 1.</summary>
    public int Position { get; set; }

    /// <summary>Empty on a day off.</summary>
    public Guid? ShiftTypeId { get; set; }
    public ShiftType ShiftType { get; set; }
}

public class CreateShiftPatternRequest
{
    [Required, StringLength(100)] public string Name { get; set; }

    /// <summary>One entry for each day of the cycle, in order. A day off is null.</summary>
    [Required] public List<Guid?> Days { get; set; } = [];
}

public class ShiftPatternDto
{
    public Guid Id { get; set; }
    public string Name { get; set; }
    public List<ShiftPatternDayDto> Days { get; set; } = [];
    public decimal AverageWeeklyHours { get; set; }

    /// <summary>Why the server would refuse this pattern under the working-hours policy, or null.</summary>
    public string Problem { get; set; }

    /// <summary>Fatigue advice. It does not stop the pattern being used.</summary>
    public List<string> Warnings { get; set; } = [];
}

public class ShiftPatternDayDto
{
    public int Position { get; set; }
    public Guid? ShiftTypeId { get; set; }
    public string ShiftName { get; set; }
}
