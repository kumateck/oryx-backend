namespace DOMAIN.Entities.Ehs;

public enum EhsRegulationStatus
{
    /// <summary>Nobody checked it yet.</summary>
    NotChecked = 0,
    /// <summary>The last check says it is met, and no licence under it ran out.</summary>
    Compliant = 1,
    Partly = 2,
    NotCompliant = 3,
    /// <summary>A licence under it that is still needed ran out, whatever the last check says.</summary>
    LicenceExpired = 4
}

public enum EhsLicenceStatus
{
    /// <summary>No term is recorded.</summary>
    None = 0,
    Valid = 1,
    /// <summary>It counts today, ends within the warning time, and no term continues it.</summary>
    EndsSoon = 2,
    /// <summary>It counted before and does not count today.</summary>
    Expired = 3,
    /// <summary>The first term starts later.</summary>
    NotValidYet = 4
}

public class SaveEhsRegulationRequest
{
    public string Title { get; set; }
    /// <summary>For example the number of the act. No two regulations have the same one.</summary>
    public string Reference { get; set; }
    public List<Guid> TypeIds { get; set; } = [];
    public Guid? GoverningBodyId { get; set; }
    /// <summary>What it asks of the company.</summary>
    public string Requirements { get; set; }
    /// <summary>Where it applies. None means everywhere.</summary>
    public List<Guid> SiteIds { get; set; } = [];
    /// <summary>The user who looks after it.</summary>
    public Guid ResponsibleId { get; set; }
    public string Notes { get; set; }
}

public class UpdateEhsRegulationRequest : SaveEhsRegulationRequest
{
    public int Version { get; set; }
}

public class CreateEhsAssessmentRequest
{
    public DateOnly Day { get; set; }
    public EhsAssessmentResult Result { get; set; }
    /// <summary>Needed unless the regulation is met.</summary>
    public string Comment { get; set; }
    public DateOnly NextCheck { get; set; }
    /// <summary>The version of the regulation that was read.</summary>
    public int Version { get; set; }
}

public class EhsRegulationQuery
{
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
    /// <summary>Part of the reference or title.</summary>
    public string Search { get; set; }
    public EhsRegulationStatus? Status { get; set; }
    /// <summary>Only those whose next check has come.</summary>
    public bool CheckDue { get; set; }
    public Guid? TypeId { get; set; }
    public Guid? GoverningBodyId { get; set; }
    /// <summary>Those that apply at this site, with those that apply everywhere.</summary>
    public Guid? SiteId { get; set; }
    public Guid? ResponsibleId { get; set; }
    /// <summary>Only those that ended, or only those in force. Left out: both.</summary>
    public bool? Ended { get; set; }
}

public class EhsRegulationLineDto
{
    public Guid Id { get; set; }
    public string Reference { get; set; }
    public string Title { get; set; }
    public List<EhsChoiceDto> Types { get; set; } = [];
    public EhsChoiceDto GoverningBody { get; set; }
    /// <summary>None means everywhere.</summary>
    public List<EhsChoiceDto> Sites { get; set; } = [];
    public Guid ResponsibleId { get; set; }
    public string Responsible { get; set; }
    /// <summary>Worked out when it is read.</summary>
    public EhsRegulationStatus Status { get; set; }
    public DateOnly? LastChecked { get; set; }
    public DateOnly? NextCheck { get; set; }
    /// <summary>The day of the next check has come. Never for one that ended.</summary>
    public bool CheckDue { get; set; }
    public bool Ended { get; set; }
}

public class EhsRegulationDto : EhsRegulationLineDto
{
    public string Requirements { get; set; }
    public string Notes { get; set; }
    public DateTime? EndedAt { get; set; }
    /// <summary>The names of the licences that ran out, for people who may see licences.</summary>
    public List<string> ExpiredLicences { get; set; } = [];
    /// <summary>It has checks, licences or actions, so it can only be ended.</summary>
    public bool Used { get; set; }
    public int Version { get; set; }
    /// <summary>The newest first.</summary>
    public List<EhsAssessmentDto> Assessments { get; set; } = [];
    public List<EhsReportFileDto> Files { get; set; } = [];
}

public class EhsAssessmentDto
{
    public Guid Id { get; set; }
    public DateOnly Day { get; set; }
    public EhsAssessmentResult Result { get; set; }
    public string Comment { get; set; }
    public DateOnly NextCheck { get; set; }
    public string By { get; set; }
    public DateTime At { get; set; }
    /// <summary>This person may add files to it: it is their own and the newest one.</summary>
    public bool MayAddFiles { get; set; }
    public List<EhsReportFileDto> Files { get; set; } = [];
}

/// <summary>What the pages of the regulations choose from.</summary>
public class EhsRegulationOptionsDto
{
    public List<EhsChoiceDto> Sites { get; set; }
    public List<EhsTypeChoiceDto> Types { get; set; }
    public List<EhsTypeChoiceDto> GoverningBodies { get; set; }
    /// <summary>Who can look after a regulation.</summary>
    public List<EhsPersonChoiceDto> People { get; set; }
}

public class SaveEhsLicenceRequest
{
    public string Name { get; set; }
    public Guid? RegulationId { get; set; }
    /// <summary>A governing body.</summary>
    public Guid? IssuedById { get; set; }
    /// <summary>Where it counts. None means everywhere.</summary>
    public List<Guid> SiteIds { get; set; } = [];
    /// <summary>The user who looks after it.</summary>
    public Guid ResponsibleId { get; set; }
    public string Notes { get; set; }
}

public class UpdateEhsLicenceRequest : SaveEhsLicenceRequest
{
    public int Version { get; set; }
}

public class CreateEhsLicenceTermRequest
{
    public string DocumentNumber { get; set; }
    public DateOnly FirstDay { get; set; }
    /// <summary>The last day it counts, or nothing when it does not run out.</summary>
    public DateOnly? LastDay { get; set; }
    /// <summary>The version of the licence that was read.</summary>
    public int Version { get; set; }
}

public class EhsRenewalAppliedRequest
{
    /// <summary>The day the company asked for it, or nothing to take it back.</summary>
    public DateOnly? Day { get; set; }
    public string Note { get; set; }
    public int Version { get; set; }
}

public class EhsLicenceQuery
{
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
    /// <summary>Part of the name or of a document number.</summary>
    public string Search { get; set; }
    public EhsLicenceStatus? Status { get; set; }
    public Guid? RegulationId { get; set; }
    public Guid? IssuedById { get; set; }
    /// <summary>Those that count at this site, with those that count everywhere.</summary>
    public Guid? SiteId { get; set; }
    public Guid? ResponsibleId { get; set; }
    /// <summary>Only those no longer needed, or only those still needed. Left out: both.</summary>
    public bool? Ended { get; set; }
}

public class EhsLicenceLineDto
{
    public Guid Id { get; set; }
    public string Name { get; set; }
    public EhsChoiceDto Regulation { get; set; }
    public EhsChoiceDto IssuedBy { get; set; }
    /// <summary>None means everywhere.</summary>
    public List<EhsChoiceDto> Sites { get; set; } = [];
    public Guid ResponsibleId { get; set; }
    public string Responsible { get; set; }
    /// <summary>Worked out when it is read.</summary>
    public EhsLicenceStatus Status { get; set; }
    /// <summary>The number of the document that counts today, or else of the last or first one.</summary>
    public string DocumentNumber { get; set; }
    /// <summary>The first day it counts, when that is still to come.</summary>
    public DateOnly? StartsOn { get; set; }
    /// <summary>The last day it counts without a gap, or the day it ran out. Empty when it does not run out.</summary>
    public DateOnly? EndsOn { get; set; }
    public DateOnly? RenewalAppliedOn { get; set; }
    public bool Ended { get; set; }
}

public class EhsLicenceDto : EhsLicenceLineDto
{
    public string Notes { get; set; }
    public string RenewalNote { get; set; }
    public DateTime? EndedAt { get; set; }
    /// <summary>It has terms or actions, so it can only be ended.</summary>
    public bool Used { get; set; }
    public int Version { get; set; }
    /// <summary>The newest first, with those that were withdrawn.</summary>
    public List<EhsLicenceTermDto> Terms { get; set; } = [];
}

public class EhsLicenceTermDto
{
    public Guid Id { get; set; }
    public string DocumentNumber { get; set; }
    public DateOnly FirstDay { get; set; }
    public DateOnly? LastDay { get; set; }
    /// <summary>It counts today.</summary>
    public bool Current { get; set; }
    /// <summary>The days without a licence between the term before and this one.</summary>
    public int GapDaysBefore { get; set; }
    public string RecordedBy { get; set; }
    public DateTime RecordedAt { get; set; }
    public DateTime? WithdrawnAt { get; set; }
    public string WithdrawnBy { get; set; }
    public string WithdrawReason { get; set; }
    public List<EhsReportFileDto> Files { get; set; } = [];
}

/// <summary>What the pages of the licences choose from.</summary>
public class EhsLicenceOptionsDto
{
    public List<EhsChoiceDto> Sites { get; set; }
    public List<EhsTypeChoiceDto> GoverningBodies { get; set; }
    /// <summary>The regulations in force, by reference and title.</summary>
    public List<EhsChoiceDto> Regulations { get; set; }
    /// <summary>Who can look after a licence.</summary>
    public List<EhsPersonChoiceDto> People { get; set; }
}
