namespace DOMAIN.Entities.Approvals;

/// <summary>A document type a person always approves, and whether Settings has an approval document for it.</summary>
public class RequiredApprovalDto
{
    public string ItemType { get; set; }
    public bool Configured { get; set; }
    /// <summary>The document already in Settings for this type, when it exists but names no required approver.</summary>
    public Guid? ApprovalId { get; set; }
}
