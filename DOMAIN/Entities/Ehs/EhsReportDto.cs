namespace DOMAIN.Entities.Ehs;

/// <summary>The short page anybody fills in.</summary>
public class ReportEhsRequest
{
    public string Title { get; set; }
    public string Details { get; set; }
    public DateTime HappenedAt { get; set; }
    public Guid SiteId { get; set; }
    public string ExactPlace { get; set; }
    public bool SomebodyHurt { get; set; }
    public bool StillDangerous { get; set; }
    /// <summary>The colleague it is reported for, chosen from the staff or typed.</summary>
    public Guid? ReportedForId { get; set; }
    public string ReportedForName { get; set; }
    /// <summary>The version that was read. Not needed for a new report.</summary>
    public int Version { get; set; }
}

/// <summary>What the EHS team completes.</summary>
public class SaveEhsReportRequest
{
    public string Title { get; set; }
    public string Details { get; set; }
    public DateTime HappenedAt { get; set; }
    public Guid SiteId { get; set; }
    public string ExactPlace { get; set; }
    public Guid? DepartmentId { get; set; }
    public bool SomebodyHurt { get; set; }
    public bool StillDangerous { get; set; }
    public List<Guid> TypeIds { get; set; } = [];
    /// <summary>For an incident only.</summary>
    public Guid? SeverityId { get; set; }
    /// <summary>For an incident only.</summary>
    public EhsWorkRelated WorkRelated { get; set; }
    public string RootCause { get; set; }
    public string Notes { get; set; }
    /// <summary>The other sites, beside the main one. Left out, they stay as they are.</summary>
    public List<Guid> OtherSiteIds { get; set; }
    public int Version { get; set; }
}

/// <summary>An incident or observation recorded by the EHS team itself: what happened, when and where in one go. The rest follows afterwards.</summary>
public class RecordEhsReportRequest : SaveEhsReportRequest
{
    /// <summary>The colleague it is recorded for, chosen from the staff or typed.</summary>
    public Guid? ReportedForId { get; set; }
    public string ReportedForName { get; set; }
}

/// <summary>The version that was read, so a change by somebody else since then is noticed.</summary>
public class EhsVersionRequest
{
    public int Version { get; set; }
}

public class SaveEhsWitnessRequest
{
    /// <summary>An employee, or nothing for somebody from outside.</summary>
    public Guid? EmployeeId { get; set; }
    public string Name { get; set; }
    public string Company { get; set; }
    public int Version { get; set; }
}

/// <summary>Somebody in an observation. Observations have no injuries.</summary>
public class SaveEhsObservationPersonRequest : SaveEhsWitnessRequest
{
    public EhsPersonRole Role { get; set; }
}

/// <summary>Somebody involved in an incident, with their injuries.</summary>
public class SaveEhsInvolvedRequest : SaveEhsWitnessRequest
{
    public List<Guid> InjuryTypeIds { get; set; } = [];
    public bool Fatal { get; set; }
    /// <summary>For somebody who is not an employee: they work under this company's control. Left out, it stays as it is.</summary>
    public bool? Contractor { get; set; }
    /// <summary>Left out, it stays as it is.</summary>
    public EhsInjuryOutcome? Outcome { get; set; }
    /// <summary>Left out, it stays as it is.</summary>
    public int? DaysAway { get; set; }
    /// <summary>Left out, it stays as it is.</summary>
    public int? DaysRestricted { get; set; }
}

public class EhsReportQuery
{
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
    /// <summary>Part of the number or title.</summary>
    public string Search { get; set; }
    public EhsReportStatus? Status { get; set; }
    public Guid? TypeId { get; set; }
    public Guid? SeverityId { get; set; }
    public Guid? SiteId { get; set; }
    /// <summary>Happened at or after this moment.</summary>
    public DateTime? From { get; set; }
    /// <summary>Happened before this moment.</summary>
    public DateTime? Before { get; set; }
}

public class EhsReportLineDto
{
    public Guid Id { get; set; }
    public EhsReportKind Kind { get; set; }
    public string Number { get; set; }
    public string Title { get; set; }
    public DateTime HappenedAt { get; set; }
    public DateTime ReportedAt { get; set; }
    public string ReportedBy { get; set; }
    public string Site { get; set; }
    public List<string> OtherSites { get; set; } = [];
    public List<string> Types { get; set; }
    public string Severity { get; set; }
    public bool SomebodyHurt { get; set; }
    public bool StillDangerous { get; set; }
    public EhsReportStatus Status { get; set; }
}

public class EhsChoiceDto
{
    public Guid Id { get; set; }
    public string Name { get; set; }
}

/// <summary>A choice of an EHS list. One that is switched off is still needed to filter older records.</summary>
public class EhsTypeChoiceDto : EhsChoiceDto
{
    public bool Active { get; set; }
}

public class EhsPersonChoiceDto : EhsChoiceDto
{
    public string Department { get; set; }
}

public class EhsReportFileDto : EhsFileDto
{
    public string AddedBy { get; set; }
    public DateTime AddedAt { get; set; }
}

public class EhsPersonDto
{
    public Guid Id { get; set; }
    public EhsPersonRole Role { get; set; }
    public Guid? EmployeeId { get; set; }
    public string Name { get; set; }
    public string Company { get; set; }
    public bool Fatal { get; set; }
    public bool Contractor { get; set; }
    public EhsInjuryOutcome Outcome { get; set; }
    public int DaysAway { get; set; }
    public int DaysRestricted { get; set; }
    public List<EhsChoiceDto> Injuries { get; set; } = [];
}

/// <summary>The whole report, for people who may see it.</summary>
public class EhsReportDto
{
    public Guid Id { get; set; }
    public EhsReportKind Kind { get; set; }
    public string Number { get; set; }
    public string Title { get; set; }
    public string Details { get; set; }
    public DateTime HappenedAt { get; set; }
    public EhsChoiceDto Site { get; set; }
    public List<EhsChoiceDto> OtherSites { get; set; } = [];
    public string ExactPlace { get; set; }
    public EhsChoiceDto Department { get; set; }
    public string ReportedBy { get; set; }
    public DateTime ReportedAt { get; set; }
    public string ReportedFor { get; set; }
    public bool SomebodyHurt { get; set; }
    public bool StillDangerous { get; set; }
    public List<EhsChoiceDto> Types { get; set; } = [];
    public EhsChoiceDto Severity { get; set; }
    public EhsWorkRelated WorkRelated { get; set; }
    public string RootCause { get; set; }
    public string Notes { get; set; }
    public EhsReportStatus Status { get; set; }
    public int Version { get; set; }
    /// <summary>How many people were involved in an incident. Who they are needs the injury details permission.</summary>
    public int InvolvedCount { get; set; }
    /// <summary>The people this person may see: always the witnesses, and those involved in an incident with the injury details permission.</summary>
    public List<EhsPersonDto> People { get; set; } = [];
    /// <summary>The names of the people involved, their injuries and photos of injuries were left out.</summary>
    public bool InjuryDetailsHidden { get; set; }
    public List<EhsReportFileDto> Files { get; set; } = [];

    /// <summary>What still has to be done before it can be closed, while it is worked on or waits for closing. Empty when it is ready.</summary>
    public List<string> MissingToClose { get; set; } = [];
    public DateTime? ClosureRequestedAt { get; set; }
    public string ClosureRequestedBy { get; set; }
    /// <summary>It waits for closing, and this person may close or return it now.</summary>
    public bool MayDecideClosure { get; set; }
    public DateTime? ClosedAt { get; set; }
    public string ClosedBy { get; set; }
    /// <summary>Why it was last returned, opened again or cancelled, when that is how it came to where it is now.</summary>
    public string StatusReason { get; set; }
}

/// <summary>What the reporter sees of their own report: what they sent, and how far it is.</summary>
public class EhsOwnReportDto
{
    public Guid Id { get; set; }
    public EhsReportKind Kind { get; set; }
    public string Number { get; set; }
    public string Title { get; set; }
    public string Details { get; set; }
    public DateTime HappenedAt { get; set; }
    public EhsChoiceDto Site { get; set; }
    public string ExactPlace { get; set; }
    public DateTime ReportedAt { get; set; }
    public Guid? ReportedForId { get; set; }
    public string ReportedFor { get; set; }
    public bool SomebodyHurt { get; set; }
    public bool StillDangerous { get; set; }
    public EhsReportStatus Status { get; set; }
    public int Version { get; set; }
    public List<EhsReportFileDto> Files { get; set; } = [];
}

public class EhsHistoryDto
{
    public Guid Id { get; set; }
    public string Change { get; set; }
    /// <summary>The finding or action it is about, when it is not the record itself.</summary>
    public string Part { get; set; }
    public string OldValue { get; set; }
    public string NewValue { get; set; }
    public string Reason { get; set; }
    public string By { get; set; }
    public DateTime At { get; set; }
}

/// <summary>What the EHS forms and filters choose from.</summary>
public class EhsOptionsDto
{
    public List<EhsChoiceDto> Sites { get; set; }
    public List<EhsChoiceDto> Departments { get; set; }
    public List<EhsTypeChoiceDto> IncidentTypes { get; set; }
    public List<EhsTypeChoiceDto> ObservationTypes { get; set; }
    public List<EhsTypeChoiceDto> Severities { get; set; }
    public List<EhsTypeChoiceDto> InjuryTypes { get; set; }
    public List<EhsTypeChoiceDto> FindingTypes { get; set; }
    public List<EhsTypeChoiceDto> CauseTypes { get; set; }
    public List<EhsTypeChoiceDto> EffectTypes { get; set; }
    public List<EhsTypeChoiceDto> CostTypes { get; set; }
    public List<EhsCurrencyChoiceDto> Currencies { get; set; }
}
