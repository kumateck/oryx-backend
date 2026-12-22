using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.RndTrialBatches;

namespace DOMAIN.Entities.RndDocuments;

public class RndDocumentSummaryDto
{
    public Guid Id { get; set; }
    public Guid RndProjectId { get; set; }
    public string ProjectCode { get; set; }
    public string ProjectTitle { get; set; }
    public RndDocumentKind Kind { get; set; }
    public string Code { get; set; }
    public int Version { get; set; }
    public string Title { get; set; }
    public RndDocumentStatus Status { get; set; }
    public string ChangeReason { get; set; }
    public Guid? SupersedesId { get; set; }
    public Guid? RndFormulationId { get; set; }
    public int? FormulaVersion { get; set; }
    public Guid? RndTechnologyTransferId { get; set; }
    public DateTime? LockedAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public RndPersonDto Author { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public RndPersonDto SubmittedBy { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public RndPersonDto ReviewedBy { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public RndPersonDto ApprovedBy { get; set; }
}

public class RndDocumentDto : RndDocumentSummaryDto
{
    /// <summary>Who signed the printed document so far; filled on the detail only.</summary>
    public List<DOMAIN.Entities.Reviews.DocumentSignerDto> Signers { get; set; } = [];
    public RndDocumentContent Content { get; set; }
    public string ContentHash { get; set; }
    public List<RndDocumentSummaryDto> Versions { get; set; } = [];
    public List<RndSignatureDto> Signatures { get; set; } = [];
    public List<RndEventDto> Events { get; set; } = [];
}

public class CreateRndDocumentRequest
{
    [Required] public Guid RndProjectId { get; set; }
    public RndDocumentKind Kind { get; set; }
    [Required, StringLength(500)] public string Title { get; set; }
    /// <summary>Required for a procedure.</summary>
    public Guid? RndFormulationId { get; set; }
    /// <summary>Required for a transfer protocol and a transfer report.</summary>
    public Guid? RndTechnologyTransferId { get; set; }
    [Required] public RndDocumentContent Content { get; set; }
}

public class SaveRndDocumentRequest
{
    [Required, StringLength(500)] public string Title { get; set; }
    public Guid? RndFormulationId { get; set; }
    [Required] public RndDocumentContent Content { get; set; }
    /// <summary>The fingerprint the editor loaded, so one person's changes never overwrite another's.</summary>
    [Required] public string LoadedHash { get; set; }
}

public class SignRndRequest
{
    [StringLength(2000)] public string Comment { get; set; }
    [Required] public string Password { get; set; }
}
