using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Ehs;
using DOMAIN.Entities.Employees;

namespace DOMAIN.Entities.StaffTraining;

/// <summary>Something people are trained for, such as running the blister line or supervising a shift.</summary>
public class Skill : BaseEntity
{
    [StringLength(200)] public string Name { get; set; }
    [StringLength(1000)] public string Description { get; set; }

    /// <summary>How long training lasts before it must be repeated. Empty when it does not run out.</summary>
    public int? ValidMonths { get; set; }

    /// <summary>People trained in it count as supervisors when a shift is checked.</summary>
    public bool IsSupervisory { get; set; }

    /// <summary>Records of it are safety certificates, so the EHS team sees them too. Records of any other skill stay with HR.</summary>
    public bool IsSafetyCertificate { get; set; }

    /// <summary>Who usually issues the certificate. Only a suggestion when training is recorded.</summary>
    [StringLength(200)] public string UsuallyIssuedBy { get; set; }

    /// <summary>The production steps that need it.</summary>
    public List<SkillOperation> Operations { get; set; } = [];
}

public class SkillOperation
{
    public Guid SkillId { get; set; }
    public Skill Skill { get; set; }
    public Guid OperationId { get; set; }
    public Operation Operation { get; set; }
}

/// <summary>One person trained in one skill on one day. A mistake is withdrawn with a reason, never changed or removed.</summary>
public class TrainingRecord : BaseEntity
{
    public Guid EmployeeId { get; set; }
    public Employee Employee { get; set; }
    public Guid SkillId { get; set; }
    public Skill Skill { get; set; }
    public DateTime CompletedOn { get; set; }

    /// <summary>The last day the training counts. Empty when it does not run out.</summary>
    public DateTime? ExpiresOn { get; set; }
    [StringLength(200)] public string Trainer { get; set; }
    [StringLength(1000)] public string Note { get; set; }

    /// <summary>The number on the certificate.</summary>
    [StringLength(100)] public string DocumentNumber { get; set; }
    [StringLength(200)] public string IssuedBy { get; set; }
    public DateTime? WithdrawnAt { get; set; }
    public Guid? WithdrawnById { get; set; }
    [StringLength(1000)] public string WithdrawnReason { get; set; }
}

public class SaveSkillRequest
{
    public string Name { get; set; }
    public string Description { get; set; }
    public int? ValidMonths { get; set; }
    public bool IsSupervisory { get; set; }

    /// <summary>Left out, it stays as it is.</summary>
    public bool? IsSafetyCertificate { get; set; }

    /// <summary>Left out, it stays as it is. An empty text takes it away.</summary>
    public string UsuallyIssuedBy { get; set; }
    public List<Guid> OperationIds { get; set; } = [];
}

public class SkillDto
{
    public Guid Id { get; set; }
    public string Name { get; set; }
    public string Description { get; set; }
    public int? ValidMonths { get; set; }
    public bool IsSupervisory { get; set; }
    public bool IsSafetyCertificate { get; set; }
    public string UsuallyIssuedBy { get; set; }
    public List<NamedItemDto> Operations { get; set; } = [];

    /// <summary>How many people hold it today.</summary>
    public int PeopleTrained { get; set; }
}

public class NamedItemDto
{
    public Guid Id { get; set; }
    public string Name { get; set; }
}

public class SkillOptionDto : NamedItemDto
{
    public int? ValidMonths { get; set; }
    public bool IsSupervisory { get; set; }
    public bool IsSafetyCertificate { get; set; }
    public string UsuallyIssuedBy { get; set; }
}

public class TraineeDto : NamedItemDto
{
    public string StaffNumber { get; set; }
}

public class CreateTrainingRecordsRequest
{
    public Guid SkillId { get; set; }
    public List<Guid> EmployeeIds { get; set; } = [];
    public DateTime CompletedOn { get; set; }

    /// <summary>Left empty, it is worked out from how long the skill lasts.</summary>
    public DateTime? ExpiresOn { get; set; }
    public string Trainer { get; set; }
    public string Note { get; set; }

    /// <summary>The number on the certificate, the same for everybody in this request.</summary>
    public string DocumentNumber { get; set; }
    public string IssuedBy { get; set; }
}

public class WithdrawTrainingRecordRequest
{
    public string Reason { get; set; }
}

public enum TrainingState
{
    Current = 0,
    /// <summary>Still counts, and runs out within 30 days.</summary>
    EndingSoon = 1,
    Expired = 2,
    Withdrawn = 3,
    /// <summary>The person was trained again later.</summary>
    Replaced = 4
}

public class TrainingRecordDto
{
    public Guid Id { get; set; }
    public Guid EmployeeId { get; set; }
    public string Name { get; set; }
    public string StaffNumber { get; set; }
    public string DepartmentName { get; set; }
    public Guid SkillId { get; set; }
    public string SkillName { get; set; }
    public DateTime CompletedOn { get; set; }
    public DateTime? ExpiresOn { get; set; }
    public string Trainer { get; set; }
    public string Note { get; set; }
    public TrainingState State { get; set; }
    public string RecordedBy { get; set; }
    public string WithdrawnReason { get; set; }
    public string DocumentNumber { get; set; }
    public string IssuedBy { get; set; }
    /// <summary>The EHS team sees this record as well.</summary>
    public bool IsSafetyCertificate { get; set; }
    /// <summary>The person no longer works here.</summary>
    public bool Left { get; set; }
    public List<EhsFileDto> Files { get; set; } = [];
}
