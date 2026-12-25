namespace DOMAIN.Entities.Reviews;

/// <summary>What a person did on a document, as its signature line names it.</summary>
public enum DocumentSignerRole
{
    Prepared = 0,
    Checked = 1,
    Approved = 2,
    Received = 3,
    Dispatched = 4,
    Disposition = 5,
    Closed = 6,
}

/// <summary>One signature line that somebody has filled. A line nobody has filled is left out, and is signed by hand.</summary>
public class DocumentSignerDto
{
    public DocumentSignerRole Role { get; set; }
    public string Name { get; set; }
    /// <summary>The signature the person saved in their settings, or nothing when they have none.</summary>
    public string Signature { get; set; }
    public DateTime? SignedAt { get; set; }
}
