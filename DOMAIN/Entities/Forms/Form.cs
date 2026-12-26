using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.AnalyticalTestRequests;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Formulas;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.MaterialSampling;
using DOMAIN.Entities.MaterialSpecifications;
using DOMAIN.Entities.Products.Equipments;
using DOMAIN.Entities.QualityRoutines;
using DOMAIN.Entities.Products.Production;
using DOMAIN.Entities.ProductSpecifications;
using DOMAIN.Entities.Users;

namespace DOMAIN.Entities.Forms;

public class Form : BaseEntity
{
    [StringLength(100000000)]
    public string Name { get; set; }
    public FormType Type { get; set; }
    public List<FormSection> Sections { get; set; } = [];
    public List<FormResponse> Responses { get; set; } = [];
    public List<FormAssignee> Assignees { get; set; } = [];
    public List<FormReviewer> Reviewers { get; set; } = [];
}

public enum FormType
{
    Default,
    Specification,
}

public class FormSection : BaseEntity
{
    public Guid FormId { get; set; }
    public Form Form { get; set; }

    [StringLength(100000000)]
    public string Name { get; set; }

    [StringLength(100000000)]
    public string Description { get; set; }
    public Guid? InstrumentId { get; set; }
    public QcEquipment Instrument { get; set; }
    public int Order { get; set; }
    public List<FormField> Fields { get; set; }

    [StringLength(10000000)]
    public string Value { get; set; }
    public Guid? MaterialSpecificationId { get; set; }
    public MaterialSpecification MaterialSpecification { get; set; }
    public Guid? ProductSpecificationId { get; set; }
    public ProductSpecification ProductSpecification { get; set; }

    [StringLength(1000000)]
    public string GroupName { get; set; }
    public bool Complies { get; set; }

    // Null means the section applies to every analysis type (shared); a set value restricts it to that one.
    public AnalysisType? AnalysisType { get; set; }
}

public class FormField : BaseEntity
{
    public Guid FormSectionId { get; set; }
    public FormSection FormSection { get; set; }
    public Guid QuestionId { get; set; }
    public Question Question { get; set; }
    public bool Required { get; set; }

    /// <summary>Whether this test prints on the certificate of analysis. A specification can override it (SpecificationCoaReporting).</summary>
    public bool ReportOnCoa { get; set; } = true;

    [StringLength(1000000)]
    public string Description { get; set; }
    public int Rank { get; set; }
}

public class Response : BaseEntity, IRequireApproval
{
    public int CoaVersion { get; set; }
    public CertificateReturnKind? CoaReturnKind { get; set; }
    [System.ComponentModel.DataAnnotations.MaxLength(2000)] public string CoaReturnReason { get; set; }
    [System.ComponentModel.DataAnnotations.MaxLength(2000)] public string CertificateNotes { get; set; }

    /// <summary>Immutable COA conversion evidence captured when the product certificate is submitted.</summary>
    public string AssayReportingSnapshotJson { get; set; }

    /// <summary>The limits that judged this certificate and their decisions (<see cref="CertificateAcceptanceDto"/>), kept when it is submitted.</summary>
    public string AcceptanceSnapshotJson { get; set; }
    public Guid FormId { get; set; }
    public Form Form { get; set; }
    public Guid? FormRevisionId { get; set; }
    public FormRevision FormRevision { get; set; }
    public Guid? BatchManufacturingRecordId { get; set; }
    public BatchManufacturingRecord BatchManufacturingRecord { get; set; }
    public Guid? MaterialBatchId { get; set; }
    public MaterialBatch MaterialBatch { get; set; }
    public Guid? MaterialSamplingId { get; set; }
    public DOMAIN.Entities.MaterialSampling.MaterialSampling MaterialSampling { get; set; }
    public Guid? ProductionActivityStepId { get; set; }
    public ProductionActivityStep ProductionActivityStep { get; set; }
    public Guid? RoutineTrackId { get; set; }
    public RoutineTrack RoutineTrack { get; set; }
    public List<FormResponse> FormResponses { get; set; } = [];
    public List<ResponseApproval> Approvals { get; set; } = [];
    public Guid? CheckedById { get; set; }
    public User CheckedBy { get; set; }
    public DateTime? CheckedAt { get; set; }
    public bool Approved { get; set; }
    public bool Rejected { get; set; }
    public ResponseRejectionOutcome? RejectionOutcome { get; set; }
    public int ReworkSequence { get; set; }
}

public class FormResponse : BaseEntity
{
    public Guid ResponseId { get; set; }
    public Response Response { get; set; }
    public Guid FormFieldId { get; set; }
    public FormField FormField { get; set; }
    public Guid? FormFieldRevisionId { get; set; }
    public FormFieldRevision FormFieldRevision { get; set; }

    [StringLength(100000000)]
    public string Value { get; set; }
    public bool? Complies { get; set; }
}

public class FormAssignee : BaseEntity
{
    public Guid FormId { get; set; }
    public Form Form { get; set; }
    public Guid? BatchManufacturingRecordId { get; set; }
    public BatchManufacturingRecord BatchManufacturingRecord { get; set; }
    public Guid? MaterialBatchId { get; set; }
    public MaterialBatch MaterialBatch { get; set; }
    public Guid? MaterialSamplingId { get; set; }
    public DOMAIN.Entities.MaterialSampling.MaterialSampling MaterialSampling { get; set; }
    public Guid? ProductionActivityStepId { get; set; }
    public ProductionActivityStep ProductionActivityStep { get; set; }
    public TestStage? Stage { get; set; }
    public Guid? RoutineTrackId { get; set; }
    public RoutineTrack RoutineTrack { get; set; }
    public List<FormFieldAssignee> FieldAssignees { get; set; } = [];
}

public class FormFieldAssignee : BaseEntity
{
    public Guid FormAssigneeId { get; set; }
    public FormAssignee FormAssignee { get; set; }
    public Guid FormFieldId { get; set; }
    public FormField FormField { get; set; }
    public Guid? AssigneeId { get; set; }
    public User Assignee { get; set; }
}

public class FormAssigneeDto : BaseDto
{
    public FormDto Form { get; set; }

    // public Guid? BatchManufacturingRecordId { get; set; }
    // public BatchManufacturingRecordDto BatchManufacturingRecord { get; set; }
    // public Guid? MaterialBatchId { get; set; }
    // public MaterialBatchReducedDto MaterialBatch { get; set; }
    public List<FormFieldAssigneeDto> FieldAssignees { get; set; } = [];
}

public class FormFieldAssigneeDto : BaseDto
{
    public FormFieldDto FormField { get; set; }
    public UserDto Assignee { get; set; }
}

public class ResponseApproval : ResponsibleApprovalStage
{
    public Guid Id { get; set; }

    public int ApprovalRound { get; set; } = 1;

    public Guid ResponseId { get; set; }

    public Response Response { get; set; }
    public Guid ApprovalId { get; set; }

    public Approval Approval { get; set; }
    public Guid? FormulaSubmissionSetId { get; set; }
    public ResponseFormulaSubmissionSet FormulaSubmissionSet { get; set; }
}

public class FormReviewer
{
    public Guid Id { get; set; }
    public Guid FormId { get; set; }
    public Form Form { get; set; }
    public Guid UserId { get; set; }
    public User User { get; set; }
}

public class CertificateOfAnalysisComplies
{
    public Guid FormSectionId { get; set; }
    public bool Complies { get; set; }
}
