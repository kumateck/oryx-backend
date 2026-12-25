namespace DOMAIN.Entities.Ehs;

public class SaveEhsFindingRequest
{
    public string Title { get; set; }
    public string Description { get; set; }
    public Guid TypeId { get; set; }
    public List<Guid> SiteIds { get; set; } = [];
    public string Cause { get; set; }
    public List<Guid> CauseTypeIds { get; set; } = [];
    public string Effect { get; set; }
    public List<Guid> EffectTypeIds { get; set; } = [];
    public string Criteria { get; set; }
    public string Recommendation { get; set; }
    /// <summary>The question of the inspection whose answer led to it, or nothing.</summary>
    public Guid? QuestionId { get; set; }
    /// <summary>The version of the record that was read: a finding is a part of it.</summary>
    public int Version { get; set; }
}

public class CreateEhsFindingRequest : SaveEhsFindingRequest
{
    /// <summary>What it belongs to: a report, or else an inspection.</summary>
    public Guid? ReportId { get; set; }
    public Guid? InspectionId { get; set; }
}

public class EhsFindingDto
{
    public Guid Id { get; set; }
    public string Title { get; set; }
    public string Description { get; set; }
    public EhsChoiceDto Type { get; set; }
    public List<EhsChoiceDto> Sites { get; set; } = [];
    public string Cause { get; set; }
    public List<EhsChoiceDto> CauseTypes { get; set; } = [];
    public string Effect { get; set; }
    public List<EhsChoiceDto> EffectTypes { get; set; } = [];
    public string Criteria { get; set; }
    public string Recommendation { get; set; }
    /// <summary>The question of the inspection whose answer led to it.</summary>
    public Guid? QuestionId { get; set; }
    public string Question { get; set; }
    /// <summary>How many actions it has. One that has any is not deleted.</summary>
    public int ActionCount { get; set; }
    public List<EhsReportFileDto> Files { get; set; } = [];
}

public class SaveEhsActionRequest
{
    public string Title { get; set; }
    public string Description { get; set; }
    /// <summary>One of the record's findings, or nothing.</summary>
    public Guid? FindingId { get; set; }
    /// <summary>The user who must do it.</summary>
    public Guid ResponsibleId { get; set; }
    public DateOnly DueDate { get; set; }
}

public class CreateEhsActionRequest : SaveEhsActionRequest
{
    /// <summary>What it belongs to: one of a report, an inspection or audit, a regulation or a licence.</summary>
    public Guid? ReportId { get; set; }
    public Guid? InspectionId { get; set; }
    public Guid? RegulationId { get; set; }
    public Guid? LicenceId { get; set; }
}

public class UpdateEhsActionRequest : SaveEhsActionRequest
{
    /// <summary>Needed when the person or the due date changes.</summary>
    public string Reason { get; set; }
    public int Version { get; set; }
}

public class FinishEhsActionRequest
{
    /// <summary>What was done. It may be left out when a comment or file already says so.</summary>
    public string Comment { get; set; }
    public int Version { get; set; }
}

public class EhsReasonRequest
{
    public string Reason { get; set; }
    public int Version { get; set; }
}

public class AddEhsCommentRequest
{
    public string Text { get; set; }
}

public class EhsActionQuery
{
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
    /// <summary>Part of the number or title of the action, or of the number of its record.</summary>
    public string Search { get; set; }
    public EhsActionStatus? Status { get; set; }
    /// <summary>Only work that is not finished and past its due date.</summary>
    public bool Overdue { get; set; }
    public Guid? ResponsibleId { get; set; }
    public Guid? SiteId { get; set; }
    /// <summary>Due on or after this day.</summary>
    public DateOnly? From { get; set; }
    /// <summary>Due on or before this day.</summary>
    public DateOnly? To { get; set; }
}

public class EhsActionLineDto
{
    public Guid Id { get; set; }
    public string Number { get; set; }
    public string Title { get; set; }
    public EhsActionStatus Status { get; set; }
    public DateOnly DueDate { get; set; }
    /// <summary>Not finished and past its due date. Worked out when it is read.</summary>
    public bool Overdue { get; set; }
    public Guid ResponsibleId { get; set; }
    public string Responsible { get; set; }
    public Guid? FindingId { get; set; }
    /// <summary>The record behind it. The responsible person sees no more of it than this.</summary>
    public Guid? ReportId { get; set; }
    public EhsReportKind? ReportKind { get; set; }
    public string ReportNumber { get; set; }
    public string ReportTitle { get; set; }
    public EhsReportStatus? ReportStatus { get; set; }
    /// <summary>The inspection or audit behind it, when that is no report.</summary>
    public Guid? InspectionId { get; set; }
    public EhsInspectionKind? InspectionKind { get; set; }
    public string InspectionNumber { get; set; }
    public string InspectionTitle { get; set; }
    public EhsInspectionStatus? InspectionStatus { get; set; }
    /// <summary>The regulation behind it, when it follows from one.</summary>
    public Guid? RegulationId { get; set; }
    public string RegulationReference { get; set; }
    public string RegulationTitle { get; set; }
    /// <summary>The licence behind it, when it follows from one.</summary>
    public Guid? LicenceId { get; set; }
    public string LicenceName { get; set; }
    /// <summary>The regulation or licence behind it ended, so the action is locked.</summary>
    public bool RecordEnded { get; set; }
    /// <summary>The site of the record, or all of them.</summary>
    public string Site { get; set; }
}

public class EhsCommentDto
{
    public Guid Id { get; set; }
    public string Text { get; set; }
    public string By { get; set; }
    public DateTime At { get; set; }
    public List<EhsReportFileDto> Files { get; set; } = [];
}

public class EhsActionDto : EhsActionLineDto
{
    public string Description { get; set; }
    /// <summary>The finding's title, for people who may see the record.</summary>
    public string Finding { get; set; }
    public string GivenBy { get; set; }
    public DateTime GivenAt { get; set; }
    public DateTime? DoneAt { get; set; }
    public DateTime? ClosedAt { get; set; }
    public string ClosedBy { get; set; }
    public int Version { get; set; }
    /// <summary>This person must do it.</summary>
    public bool IsMine { get; set; }
    /// <summary>This person may see the whole record, which the EHS team's steps need.</summary>
    public bool SeesRecord { get; set; }
    /// <summary>This person may close or return it once it is done: never their own work while a second person checks.</summary>
    public bool MayCheck { get; set; }
    public List<EhsCommentDto> Comments { get; set; } = [];
    /// <summary>Files that were not sent with a comment.</summary>
    public List<EhsReportFileDto> Files { get; set; } = [];
    public List<EhsHistoryDto> History { get; set; } = [];
}
