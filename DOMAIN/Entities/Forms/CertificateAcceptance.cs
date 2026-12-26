#nullable enable
namespace DOMAIN.Entities.Forms;

public enum AcceptanceVerdict
{
    Complies = 0,
    DoesNotComply = 1,
    /// <summary>The result cannot be judged safely, so a person decides. Never a pass.</summary>
    NeedsReview = 2,
    /// <summary>A result is still missing.</summary>
    Pending = 3,
    /// <summary>Reported for information; not judged.</summary>
    Informational = 4,
}

/// <summary>Whose limit judged a test.</summary>
public enum LimitOrigin
{
    Specification = 0,
    Template = 1,
}

/// <summary>
/// How a certificate's tests were judged against typed limits. Stored on the worksheet response when the certificate is submitted,
/// so a later change of a limit does not alter it. Tests without a typed limit are not listed; they keep the certificate's usual check.
/// </summary>
public class CertificateAcceptanceDto
{
    /// <summary>The specification whose limits or template were used; null when the item has none.</summary>
    public Guid? SpecificationId { get; set; }
    public string? SpecificationRevision { get; set; }
    /// <summary>The specification must be approved before a certificate can be submitted with these limits.</summary>
    public bool SpecificationUnapproved { get; set; }
    /// <summary>When the certificate was submitted with these decisions; null while they are only a preview.</summary>
    public DateTime? RecordedAt { get; set; }
    public List<CertificateTestDecisionDto> Tests { get; set; } = [];
}

public class CertificateTestDecisionDto
{
    public Guid FormSectionId { get; set; }
    public LimitOrigin Origin { get; set; }
    /// <summary>The revision of the limits that were used.</summary>
    public int Revision { get; set; }
    public AcceptanceVerdict Verdict { get; set; }
    /// <summary>The decision; null while a person still has to make it.</summary>
    public bool? Complies { get; set; }
    /// <summary>Who decided, when the limits could not.</summary>
    public Guid? DecidedById { get; set; }
    public List<CertificateLimitDecisionDto> Limits { get; set; } = [];
}

public class CertificateLimitDecisionDto
{
    public Guid FormFieldId { get; set; }
    /// <summary>The limit in words.</summary>
    public string Text { get; set; } = "";
    /// <summary>The text states a limit the certificate can print. False for one a person judges, which keeps the template's wording.</summary>
    public bool Printed { get; set; }
    /// <summary>The results that were compared.</summary>
    public List<string> Results { get; set; } = [];
    public AcceptanceVerdict Verdict { get; set; }
    /// <summary>Why, in words.</summary>
    public string Reason { get; set; } = "";
    /// <summary>Something QC should notice although the result complies.</summary>
    public string? Note { get; set; }
}
