using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Base;

namespace DOMAIN.Entities.Ehs;

/// <summary>How a question of a checklist is answered. Those that a form of the quality department has as well keep the number they have there.</summary>
public enum EhsQuestionType
{
    ShortAnswer = 0,
    LongAnswer = 1,
    Paragraph = 2,
    Date = 3,
    SingleChoice = 4,
    Dropdown = 5,
    /// <summary>Any number of the options.</summary>
    Checkbox = 6,
    File = 7,
    Signature = 8,
    /// <summary>Compliant, not compliant or not applicable. "Not compliant" needs a comment.</summary>
    Compliance = 100
}

/// <summary>The answers to a question of the type Compliance.</summary>
public enum EhsCompliance
{
    Compliant = 0,
    NotCompliant = 1,
    NotApplicable = 2
}

/// <summary>What can be made from a checklist.</summary>
public enum EhsChecklistUse
{
    Inspections = 0,
    Audits = 1,
    Both = 2
}

/// <summary>Questions for inspections and audits. An inspection copies them, so a later change here does not reach it.</summary>
public class EhsChecklist : BaseEntity
{
    [StringLength(200)] public string Name { get; set; }
    /// <summary>The name in capitals, so the same name cannot be used twice.</summary>
    [StringLength(200)] public string NameKey { get; set; }
    [StringLength(2000)] public string Description { get; set; }
    /// <summary>Whether new inspections and audits can use it.</summary>
    public bool Active { get; set; } = true;
    public EhsChecklistUse UsedFor { get; set; }
    public int Version { get; set; }
    public List<EhsChecklistQuestion> Questions { get; set; } = [];
}

public class EhsChecklistQuestion : BaseEntity
{
    public Guid ChecklistId { get; set; }
    public EhsChecklist Checklist { get; set; }
    [StringLength(200)] public string Section { get; set; }
    [StringLength(1000)] public string Text { get; set; }
    public EhsQuestionType Type { get; set; }
    public List<string> Options { get; set; } = [];
    public bool Required { get; set; }
    public int Order { get; set; }
}
