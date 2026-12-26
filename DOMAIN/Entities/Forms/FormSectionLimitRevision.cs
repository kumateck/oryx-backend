using System.ComponentModel.DataAnnotations;

#nullable enable
namespace DOMAIN.Entities.Forms;

/// <summary>
/// The acceptance limits of one template test as they were saved. A change adds a revision; saved revisions are never edited or
/// removed, so the limits that applied at any time can still be shown.
/// </summary>
public class FormSectionLimitRevision
{
    public Guid Id { get; set; }
    public Guid FormSectionId { get; set; }
    public int Number { get; set; }
    /// <summary>The list of <see cref="FormSectionLimit"/>. Empty when the limits were taken away.</summary>
    public string LimitsJson { get; set; } = "[]";
    [StringLength(1000)] public string Reason { get; set; } = "";
    public Guid SavedById { get; set; }
    public DateTime SavedAt { get; set; }
}

public class SaveFormLimitsRequest
{
    /// <summary>Why the limits changed, in at least 10 characters. Only the first limits of a template no specification uses need none.</summary>
    [StringLength(1000)] public string? Reason { get; set; }
    /// <summary>The tests whose limits change. A test that is left out keeps its limits.</summary>
    [Required] public List<SaveFormSectionLimitsRequest> Sections { get; set; } = [];
}

public class SaveFormSectionLimitsRequest
{
    [Required] public Guid FormSectionId { get; set; }
    /// <summary>The revision the change was made from; 0 when the test had no limits.</summary>
    public int Revision { get; set; }
    /// <summary>All limits of the test. A result must meet every one. Empty takes the limits away.</summary>
    [Required] public List<FormSectionLimit> Limits { get; set; } = [];
}

public class FormLimitsDto
{
    public Guid FormId { get; set; }
    /// <summary>How many material and product specifications use the template. Changing a limit sends them for approval again.</summary>
    public int Specifications { get; set; }
    /// <summary>The tests that have had limits.</summary>
    public List<FormSectionLimitsDto> Sections { get; set; } = [];
}

public class FormSectionLimitsDto
{
    public Guid FormSectionId { get; set; }
    public int Revision { get; set; }
    public List<FormSectionLimitDto> Limits { get; set; } = [];
    public string Reason { get; set; } = "";
    public string? SavedBy { get; set; }
    public DateTime SavedAt { get; set; }
}

public class FormSectionLimitDto
{
    public required FormSectionLimit Limit { get; set; }
    /// <summary>The limit as printed, e.g. "NMT 0.2%".</summary>
    public string Text { get; set; } = "";
}
