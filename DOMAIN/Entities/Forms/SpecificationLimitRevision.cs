using System.ComponentModel.DataAnnotations;

#nullable enable
namespace DOMAIN.Entities.Forms;

/// <summary>
/// The acceptance limits one product or material specification sets for a test of its template, as they were saved. They are used
/// instead of the template's limits. A change adds a revision; saved revisions are never edited or removed.
/// </summary>
public class SpecificationLimitRevision
{
    public Guid Id { get; set; }
    /// <summary>Exactly one of this and <see cref="ProductSpecificationId"/> is set.</summary>
    public Guid? MaterialSpecificationId { get; set; }
    public Guid? ProductSpecificationId { get; set; }
    public Guid FormSectionId { get; set; }
    public int Number { get; set; }
    /// <summary>The list of <see cref="FormSectionLimit"/>. Empty when the test went back to the template's limits.</summary>
    public string LimitsJson { get; set; } = "[]";
    [StringLength(1000)] public string Reason { get; set; } = "";
    public Guid SavedById { get; set; }
    public DateTime SavedAt { get; set; }
}

public class SaveSpecificationLimitsRequest
{
    /// <summary>Why the limits changed, in at least 10 characters.</summary>
    [Required, StringLength(1000)] public string Reason { get; set; } = "";
    /// <summary>The tests whose limits change. An empty list of limits goes back to the template's limits. A test that is left out keeps its limits.</summary>
    [Required] public List<SaveFormSectionLimitsRequest> Sections { get; set; } = [];
}

public class SpecificationLimitsDto
{
    public Guid SpecificationId { get; set; }
    /// <summary>The tests of the specification's templates, in template order.</summary>
    public List<SpecificationLimitTestDto> Tests { get; set; } = [];
}

public class SpecificationLimitTestDto
{
    public Guid FormSectionId { get; set; }
    public string Name { get; set; } = "";
    /// <summary>The test is on the specification's microbial template.</summary>
    public bool Microbial { get; set; }
    /// <summary>The test's questions, in template order.</summary>
    public List<LimitQuestionDto> Questions { get; set; } = [];
    public List<FormSectionLimitDto> TemplateLimits { get; set; } = [];
    /// <summary>The specification's own limits; empty when the test uses the template's.</summary>
    public List<FormSectionLimitDto> Limits { get; set; } = [];
    /// <summary>The revision of the specification's own limits; 0 when it never had any.</summary>
    public int Revision { get; set; }
    public string? Reason { get; set; }
    public string? SavedBy { get; set; }
    public DateTime? SavedAt { get; set; }
}

/// <summary>A specification's own limits of one test, as printed.</summary>
public class OwnLimitTextDto
{
    public Guid FormSectionId { get; set; }
    public string Text { get; set; } = "";
}

public class LimitQuestionDto
{
    public Guid FormFieldId { get; set; }
    public string Label { get; set; } = "";
    public QuestionType Type { get; set; }
    public List<string> Options { get; set; } = [];
    /// <summary>The microbial limit this specification already sets on the question, as printed. It decides the question instead.</summary>
    public string? MicrobialLimit { get; set; }
}
