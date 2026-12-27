using DOMAIN.Entities.StaffTraining;

namespace DOMAIN.Entities.Ehs;

public class EhsCertificateQuery
{
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
    /// <summary>Part of a name, a certificate or a document number.</summary>
    public string SearchQuery { get; set; }
    public Guid? SkillId { get; set; }
    public Guid? DepartmentId { get; set; }
    public TrainingState? State { get; set; }
}

/// <summary>A training record of a skill that is marked as a safety certificate, as the person themself sees it.</summary>
public class EhsOwnCertificateDto
{
    public Guid Id { get; set; }
    public Guid SkillId { get; set; }
    public string Certificate { get; set; }
    public DateTime CompletedOn { get; set; }
    /// <summary>The last day it counts. Empty when it does not run out.</summary>
    public DateTime? ExpiresOn { get; set; }
    public string DocumentNumber { get; set; }
    public string IssuedBy { get; set; }
    public TrainingState State { get; set; }
    public List<EhsFileDto> Files { get; set; } = [];
}

/// <summary>The same for the EHS team.</summary>
public class EhsCertificateDto : EhsOwnCertificateDto
{
    public Guid EmployeeId { get; set; }
    public string Name { get; set; }
    public string Department { get; set; }
    /// <summary>The person no longer works here.</summary>
    public bool Left { get; set; }
    public string Trainer { get; set; }
    public string Note { get; set; }
    public string RecordedBy { get; set; }
    public string WithdrawnReason { get; set; }
}

/// <summary>A skill marked as a safety certificate.</summary>
public class EhsCertificateKindDto : EhsChoiceDto
{
    public int? ValidMonths { get; set; }
    public string UsuallyIssuedBy { get; set; }
}

/// <summary>What the pages for certificates choose from.</summary>
public class EhsCertificateOptionsDto
{
    public List<EhsCertificateKindDto> Certificates { get; set; }
    public List<EhsChoiceDto> Departments { get; set; }
}
