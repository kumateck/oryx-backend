namespace DOMAIN.Entities.Ehs;

public class SaveEhsChecklistRequest
{
    public string Name { get; set; }
    public string Description { get; set; }
    /// <summary>Whether new inspections can use it.</summary>
    public bool Active { get; set; } = true;
    /// <summary>All questions in their order. One that is left out is removed.</summary>
    public List<SaveEhsQuestionRequest> Questions { get; set; } = [];
    public int Version { get; set; }
}

public class SaveEhsQuestionRequest
{
    /// <summary>Nothing for a new question.</summary>
    public Guid? Id { get; set; }
    public string Section { get; set; }
    public string Text { get; set; }
    public EhsQuestionType Type { get; set; }
    /// <summary>What can be chosen, for a single choice, dropdown or checkbox only.</summary>
    public List<string> Options { get; set; } = [];
    public bool Required { get; set; }
}

public class EhsChecklistLineDto
{
    public Guid Id { get; set; }
    public string Name { get; set; }
    public bool Active { get; set; }
    public int QuestionCount { get; set; }
    /// <summary>An inspection uses or used it, so it can be switched off but not deleted.</summary>
    public bool Used { get; set; }
    public int Version { get; set; }
}

public class EhsChecklistDto : EhsChecklistLineDto
{
    public string Description { get; set; }
    public List<EhsQuestionDto> Questions { get; set; } = [];
}

public class EhsQuestionDto
{
    public Guid Id { get; set; }
    public string Section { get; set; }
    public string Text { get; set; }
    public EhsQuestionType Type { get; set; }
    public List<string> Options { get; set; } = [];
    public bool Required { get; set; }
}

public class SaveEhsInspectionRequest
{
    public string Title { get; set; }
    public List<Guid> SiteIds { get; set; } = [];
    /// <summary>The user who carries it out.</summary>
    public Guid InspectorId { get; set; }
    public DateOnly DueDate { get; set; }
    /// <summary>For the inspector, who reads it.</summary>
    public string Notes { get; set; }
}

public class CreateEhsInspectionRequest : SaveEhsInspectionRequest
{
    public Guid ChecklistId { get; set; }
}

public class UpdateEhsInspectionRequest : SaveEhsInspectionRequest
{
    /// <summary>Needed when the inspector or the due date changes.</summary>
    public string Reason { get; set; }
    public int Version { get; set; }
}

/// <summary>Answers of an inspection. Questions that are left out keep the answer they have.</summary>
public class SaveEhsAnswersRequest
{
    public List<EhsAnswerRequest> Answers { get; set; } = [];
    public int Version { get; set; }
}

public class EhsAnswerRequest
{
    public Guid QuestionId { get; set; }
    /// <summary>The text, the day as 2026-12-31, the option, or Compliant, NotCompliant or NotApplicable. Nothing takes the answer away.</summary>
    public string Answer { get; set; }
    /// <summary>The options that were ticked, for a checkbox only.</summary>
    public List<string> Choices { get; set; } = [];
    public string Comment { get; set; }
}

public class EhsInspectionQuery
{
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
    /// <summary>Part of the number, the title or the name of the checklist.</summary>
    public string Search { get; set; }
    public EhsInspectionStatus? Status { get; set; }
    /// <summary>Only those not submitted and past their due date.</summary>
    public bool Overdue { get; set; }
    public Guid? InspectorId { get; set; }
    public Guid? SiteId { get; set; }
    /// <summary>Due on or after this day.</summary>
    public DateOnly? From { get; set; }
    /// <summary>Due on or before this day.</summary>
    public DateOnly? To { get; set; }
}

public class EhsInspectionLineDto
{
    public Guid Id { get; set; }
    public string Number { get; set; }
    public string Title { get; set; }
    public string ChecklistName { get; set; }
    public Guid InspectorId { get; set; }
    public string Inspector { get; set; }
    public List<EhsChoiceDto> Sites { get; set; } = [];
    public DateOnly DueDate { get; set; }
    /// <summary>Not submitted and past its due date. Worked out when it is read.</summary>
    public bool Overdue { get; set; }
    public EhsInspectionStatus Status { get; set; }
}

public class EhsInspectionDto : EhsInspectionLineDto
{
    public string Notes { get; set; }
    public string CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? SubmittedAt { get; set; }
    /// <summary>Why it was last returned, while the inspector works on it again.</summary>
    public string ReturnReason { get; set; }
    public int Version { get; set; }
    /// <summary>This person carries it out.</summary>
    public bool IsMine { get; set; }
    /// <summary>Findings or actions follow from it, so it can no longer be returned.</summary>
    public bool HasFollowUp { get; set; }
    public List<EhsInspectionAnswerDto> Questions { get; set; } = [];
    /// <summary>Files that do not answer a question.</summary>
    public List<EhsReportFileDto> Files { get; set; } = [];
}

public class EhsInspectionAnswerDto : EhsQuestionDto
{
    public string Answer { get; set; }
    /// <summary>The options that were ticked, for a checkbox.</summary>
    public List<string> Choices { get; set; } = [];
    public string Comment { get; set; }
    public string AnsweredBy { get; set; }
    public DateTime? AnsweredAt { get; set; }
    public List<EhsReportFileDto> Files { get; set; } = [];
}
