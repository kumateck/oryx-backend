using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.RndFormulations;
using DOMAIN.Entities.RndProjects;
using DOMAIN.Entities.RndTechnologyTransfers;
using DOMAIN.Entities.Users;

namespace DOMAIN.Entities.RndDocuments;

/// <summary>
/// One version of a written, reviewed and approved R&amp;D document. Every kind shares this lifecycle; only the content
/// differs. A new version leaves the old one in force until the new one is approved.
/// </summary>
public class RndDocument : BaseEntity
{
    public Guid RndProjectId { get; set; }
    public RndProject RndProject { get; set; }
    public RndDocumentKind Kind { get; set; }
    /// <summary>Shared by every version of the same document.</summary>
    [StringLength(100)] public string Code { get; set; }
    public int Version { get; set; }
    [StringLength(500)] public string Title { get; set; }
    public RndDocumentStatus Status { get; set; }
    [StringLength(2000)] public string ChangeReason { get; set; }
    public Guid? SupersedesId { get; set; }
    public RndDocument Supersedes { get; set; }
    /// <summary>The formula a procedure makes.</summary>
    public Guid? RndFormulationId { get; set; }
    public RndFormulation RndFormulation { get; set; }
    /// <summary>The transfer a transfer protocol or report belongs to.</summary>
    public Guid? RndTechnologyTransferId { get; set; }
    public RndTechnologyTransfer RndTechnologyTransfer { get; set; }
    public string ContentJson { get; set; }
    /// <summary>SHA-256 of <see cref="ContentJson"/>.</summary>
    [StringLength(64)] public string ContentHash { get; set; }
    /// <summary>A trial has used this version, so its content cannot change.</summary>
    public DateTime? LockedAt { get; set; }
    public Guid AuthorId { get; set; }
    public User Author { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public Guid? SubmittedById { get; set; }
    public User SubmittedBy { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public Guid? ReviewedById { get; set; }
    public User ReviewedBy { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public Guid? ApprovedById { get; set; }
    public User ApprovedBy { get; set; }
}

public enum RndDocumentKind
{
    ProductDesign = 0,
    Procedure = 1,
    StabilityProtocol = 2,
    TransferProtocol = 3,
    TransferReport = 4,
    DevelopmentReport = 5,
}

public enum RndDocumentStatus
{
    Draft = 0,
    InReview = 1,
    /// <summary>A reviewer has signed. Approval is still needed.</summary>
    Reviewed = 2,
    Approved = 3,
    Superseded = 4,
    /// <summary>A draft that was given up, with a reason.</summary>
    Withdrawn = 5,
}
