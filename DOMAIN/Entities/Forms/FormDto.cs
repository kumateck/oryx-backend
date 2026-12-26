using DOMAIN.Entities.Attachments;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Products.Equipments;
using DOMAIN.Entities.QualityRoutines;
using DOMAIN.Entities.Users;
using SHARED;

namespace DOMAIN.Entities.Forms;

public class FormDto : BaseDto
{
    public string Name { get; set; }
    public FormType Type { get; set; }
    public List<FormSectionDto> Sections { get; set; } = [];
    public List<FormResponseDto> Responses { get; set; } = [];
    // public List<FormReviewerDto> Reviewers { get; set; } = [];
}

public class FormSectionDto : BaseDto
{
    public CollectionItemDto Form { get; set; }
    public string Name { get; set; }
    public string Description { get; set; }
    public QcEquipmentDto Instrument { get; set; }
    public int Order { get; set; }
    public List<FormFieldDto> Fields { get; set; } = [];
    public string Value { get; set; }
    public string GroupName { get; set; }
    public bool Complies { get; set; }
    public AnalysisType? AnalysisType { get; set; }
}

public class FormFieldDto : BaseDto
{
    public string FormulaConfigurationHash { get; set; }
    public CollectionItemDto FormSection { get; set; }
    public QuestionDto Question { get; set; }
    public bool Required { get; set; }
    /// <summary>The template's choice of whether this test prints on the certificate of analysis.</summary>
    public bool ReportOnCoa { get; set; }
    public string Description { get; set; }
    public int Rank { get; set; }
}

public class ResponseDto : BaseDto
{
    public CollectionItemDto Form { get; set; }
    public List<FormResponseDto> FormResponses { get; set; } = [];
}

public class ResponseDetailDto : ResponseDto
{
    public int? CoaSubjectKind { get; set; }
    public int CoaVersion { get; set; }
    public CertificateReturnKind? CoaReturnKind { get; set; }
    [System.ComponentModel.DataAnnotations.MaxLength(2000)] public string CoaReturnReason { get; set; }
    [System.ComponentModel.DataAnnotations.MaxLength(2000)] public string CertificateNotes { get; set; }

    /// <summary>Version of the pending COA evidence, sent as If-Match when approving.</summary>
    public string CoaReportingToken { get; set; }
    public UserDto ApprovedBy { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public FormDto EffectiveForm { get; set; }
    public Guid? MaterialSamplingId { get; set; }
    public CollectionItemDto BatchManufacturingRecord { get; set; }
    public CollectionItemDto MaterialBatch { get; set; }
    public Guid? ProductionActivityStepId { get; set; }
    public UserDto CheckedBy { get; set; }
    public DateTime? CheckedAt { get; set; }
    public bool Approved { get; set; }
    public bool Rejected { get; set; }
    public bool HasPendingApproval { get; set; }

    /// <summary>
    /// Fields of this response that do not print on the certificate: the template's "Report on COA" choice,
    /// overridden by the specification. A section with no reported field is left off the certificate and out of its conclusion.
    /// </summary>
    public List<Guid> CoaHiddenFieldIds { get; set; } = [];

    /// <summary>
    /// The tests judged against typed limits: the specification's own, else the template's. As submitted for a submitted certificate,
    /// otherwise as they would be judged now. Null for a certificate submitted before typed limits were used.
    /// </summary>
    public CertificateAcceptanceDto Acceptance { get; set; }
    /// <summary>For a certificate awaiting approval, how its tests would be judged if it were resubmitted now.</summary>
    public CertificateAcceptanceDto AcceptanceNow { get; set; }
}

public class FormResponseDto : WithAttachment
{
    public List<DOMAIN.Entities.ProductSpecifications.AssayReportedResultDto> CoaReportedResults { get; set; } = [];
    public string CoaReportingError { get; set; }
    /// <summary>The specification's choice of which formula outputs print on the certificate and which is compared; null keeps every output.</summary>
    public CoaOutputChoiceDto CoaOutputChoice { get; set; }
    public Guid ResponseId { get; set; }
    public Guid? ProductionActivityStepId { get; set; }
    public FormFieldDto FormField { get; set; }
    public string SectionName { get; set; }
    public bool Complies { get; set; }
    public string Value { get; set; }
    public UserDto CheckedBy { get; set; }
    public DateTime? CheckedAt { get; set; }
    public bool FormulaGoverned { get; set; }
    public bool FormulaRepairPending { get; set; }
    public bool FormulaRepairEvaluated { get; set; }
    public bool FormulaResultFinalized { get; set; }
    public Guid? FormulaExecutionId { get; set; }
    public string FormulaDisplayResultsJson { get; set; }
}

public class FormReviewerDto : BaseDto
{
    public CollectionItemDto Form { get; set; }
    public CollectionItemDto User { get; set; }
}
