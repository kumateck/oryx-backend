namespace DOMAIN.Entities.Approvals;

/// <summary>
/// A document whose own status has no word for a rejection. It carries when it was rejected until it is sent for approval again.
/// </summary>
public interface IRejectable
{
    DateTime? ApprovalRejectedAt { get; set; }
}
