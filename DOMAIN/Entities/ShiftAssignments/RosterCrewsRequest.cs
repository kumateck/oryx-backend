using System.ComponentModel.DataAnnotations;

namespace DOMAIN.Entities.ShiftAssignments;

/// <summary>Puts one or more crews on a schedule, each following the same pattern from its own day of it.</summary>
public class RosterCrewsRequest
{
    [Required] public Guid ShiftPatternId { get; set; }
    [Required] public Guid ShiftCategoryId { get; set; }

    /// <summary>
    /// The date that is day 1 of the pattern. Keeping the same date for the next schedule continues the rotation
    /// without a break.
    /// </summary>
    [Required] public DateTime PatternStartDate { get; set; }

    [Required] public List<RosterCrew> Crews { get; set; } = [];

    /// <summary>Takes the crews' shifts still to come off this schedule first. Anyone refused keeps theirs.</summary>
    public bool ReplaceExisting { get; set; }

    /// <summary>Why the roster changes. Required once it is published.</summary>
    public string Reason { get; set; }
}

public class RosterCrew
{
    public Guid ShiftCrewId { get; set; }

    /// <summary>The day of the pattern this crew is on at <see cref="RosterCrewsRequest.PatternStartDate"/>, from 1.</summary>
    public int StartsOnDay { get; set; } = 1;
}
