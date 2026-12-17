namespace DOMAIN.Entities.Approvals;

/// <summary>The current approval assignment on one of the caller's own requests.</summary>
public sealed record ApprovalRoutingDto(bool Pending, IReadOnlyList<string> Assignees);
