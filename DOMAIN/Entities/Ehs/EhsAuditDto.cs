namespace DOMAIN.Entities.Ehs;

/// <summary>An audit is planned like an inspection: the inspector is the lead auditor and the due date the last planned day.</summary>
public class SaveEhsAuditRequest : SaveEhsInspectionRequest
{
    public EhsAuditType Type { get; set; }
    public string Scope { get; set; }
    public string Standard { get; set; }
    /// <summary>The first planned day.</summary>
    public DateOnly PlannedFrom { get; set; }
    /// <summary>Users who may answer beside the lead auditor.</summary>
    public List<Guid> TeamIds { get; set; } = [];
    public List<EhsOutsiderDto> Outsiders { get; set; } = [];
}

public class CreateEhsAuditRequest : SaveEhsAuditRequest
{
    /// <summary>Needed for an internal audit. An audit from outside may have none.</summary>
    public Guid? ChecklistId { get; set; }
}

public class UpdateEhsAuditRequest : SaveEhsAuditRequest
{
    /// <summary>Needed when the lead auditor or one of the days changes.</summary>
    public string Reason { get; set; }
    public int Version { get; set; }
}

public class EhsOutsiderDto
{
    public string Name { get; set; }
    public string Organisation { get; set; }
}

/// <summary>Answers of an audit. Each names the version of its question, so two people can save different questions at the same time.</summary>
public class SaveEhsAuditAnswersRequest
{
    public List<EhsAuditAnswerRequest> Answers { get; set; } = [];
}

public class EhsAuditAnswerRequest : EhsAnswerRequest
{
    /// <summary>The version of the question that was read. Somebody else may have answered it since.</summary>
    public int Version { get; set; }
}

public class SubmitEhsAuditRequest : SaveEhsAuditAnswersRequest
{
    /// <summary>Needed when the audit has no checklist.</summary>
    public string ClosingNotes { get; set; }
    /// <summary>The version of the audit: the lead hands in what they have seen.</summary>
    public int Version { get; set; }
}

public class EhsAuditQuery : EhsInspectionQuery
{
    public EhsAuditType? Type { get; set; }
}

public class EhsAuditLineDto : EhsInspectionLineDto
{
    public EhsAuditType Type { get; set; }
    public DateOnly PlannedFrom { get; set; }
    /// <summary>The reader is the lead auditor, so they submit it.</summary>
    public bool IsLead { get; set; }
}

/// <summary>An audit with its questions, answers and files. "Inspector" is the lead auditor and "IsMine" is also true for the team.</summary>
public class EhsAuditDto : EhsInspectionDto
{
    public EhsAuditType Type { get; set; }
    public DateOnly PlannedFrom { get; set; }
    /// <summary>The reader is the lead auditor, so they submit it.</summary>
    public bool IsLead { get; set; }
    public string Scope { get; set; }
    public string Standard { get; set; }
    public string ClosingNotes { get; set; }
    public List<EhsChoiceDto> Team { get; set; } = [];
    public List<EhsOutsiderDto> Outsiders { get; set; } = [];
    /// <summary>The auditors, when the rules keep them from being responsible for an action of their own audit.</summary>
    public List<Guid> NotResponsible { get; set; } = [];
}
