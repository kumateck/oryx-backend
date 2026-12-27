using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Sites;

namespace DOMAIN.Entities.Ehs;

/// <summary>How badly somebody was hurt, in the classes injury rates are counted in. A death is <see cref="EhsPerson.Fatal"/>.</summary>
public enum EhsInjuryOutcome
{
    NotClassified = 0,
    FirstAid = 1,
    /// <summary>Treatment beyond first aid, without losing a day.</summary>
    MedicalTreatment = 2,
    /// <summary>Could work, but not the usual work.</summary>
    RestrictedWork = 3,
    /// <summary>Could not work on a day after the one it happened on.</summary>
    LostTime = 4
}

public enum EhsWorkers
{
    Employees = 0,
    /// <summary>People of another company who work under this company's control.</summary>
    Contractors = 1
}

/// <summary>The hours worked at one site in one month. Injury rates divide by them.</summary>
public class EhsHours : BaseEntity
{
    /// <summary>The first day of the month.</summary>
    public DateTime Month { get; set; }
    public Guid SiteId { get; set; }
    public Site Site { get; set; }
    public EhsWorkers Workers { get; set; }
    public decimal Hours { get; set; }
    public int People { get; set; }
    [StringLength(500)] public string Note { get; set; }
    public int Version { get; set; }
}

public class EhsHoursDto
{
    public int Year { get; set; }
    public int Month { get; set; }
    public Guid SiteId { get; set; }
    public string Site { get; set; }
    public EhsWorkers Workers { get; set; }
    public decimal Hours { get; set; }
    public int People { get; set; }
    public string Note { get; set; }
    public int Version { get; set; }
}

/// <summary>The hours of one year with the sites they can be recorded for.</summary>
public class EhsHoursYearDto
{
    public int Year { get; set; }
    public List<EhsHoursDto> Hours { get; set; } = [];
    public List<EhsChoiceDto> Sites { get; set; } = [];
}

/// <summary>Records the hours of a site, month and group of workers, or corrects them.</summary>
public class SaveEhsHoursRequest
{
    public int Year { get; set; }
    public int Month { get; set; }
    public Guid SiteId { get; set; }
    public EhsWorkers Workers { get; set; }
    public decimal Hours { get; set; }
    public int People { get; set; }
    public string Note { get; set; }
    /// <summary>The number you read, or 0 for a first entry, so that a change by somebody else is noticed.</summary>
    public int Version { get; set; }
}

/// <summary>The hours employees clocked in one month, over all sites. Attendance does not say at which site somebody worked.</summary>
public class EhsClockedHoursDto
{
    public decimal Hours { get; set; }
    public int People { get; set; }
    /// <summary>Days with a clock-in or clock-out missing. Their hours are not in the total.</summary>
    public int DaysWithMissingPunch { get; set; }
    /// <summary>Days no attendance was uploaded for.</summary>
    public int DaysNotUploaded { get; set; }
}
