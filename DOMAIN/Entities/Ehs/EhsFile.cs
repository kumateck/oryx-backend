using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.StaffTraining;

namespace DOMAIN.Entities.Ehs;

/// <summary>What a file was added to.</summary>
public enum EhsFileOwner
{
    Report = 0,
    Inspection = 1,
    Finding = 2,
    Action = 3,
    Regulation = 4,
    /// <summary>A check of a regulation.</summary>
    Assessment = 5,
    LicenceTerm = 6,
    /// <summary>A training record, for its certificate.</summary>
    TrainingRecord = 7
}

/// <summary>
/// A photo or document on an EHS record. It is private: only its own address opens it, after checking who asks.
/// Exactly one of the owners is filled.
/// </summary>
public class EhsFile : BaseEntity
{
    /// <summary>The storage folder. The general file addresses refuse it.</summary>
    public const string Bucket = "ehs-files";

    public Guid? ReportId { get; set; }
    public EhsReport Report { get; set; }
    public Guid? InspectionId { get; set; }
    public EhsInspection Inspection { get; set; }
    public Guid? FindingId { get; set; }
    public EhsFinding Finding { get; set; }
    public Guid? ActionId { get; set; }
    public EhsAction Action { get; set; }
    public Guid? RegulationId { get; set; }
    public EhsRegulation Regulation { get; set; }
    public Guid? AssessmentId { get; set; }
    public EhsAssessment Assessment { get; set; }
    public Guid? LicenceTermId { get; set; }
    public EhsLicenceTerm LicenceTerm { get; set; }
    /// <summary>The comment on the action it was sent with.</summary>
    public Guid? CommentId { get; set; }
    public EhsComment Comment { get; set; }

    /// <summary>The training record whose certificate it is.</summary>
    public Guid? TrainingRecordId { get; set; }
    public TrainingRecord TrainingRecord { get; set; }

    /// <summary>The question of the inspection it answers.</summary>
    public Guid? QuestionId { get; set; }
    public EhsInspectionQuestion Question { get; set; }

    [StringLength(200)] public string Name { get; set; }
    [StringLength(100)] public string ContentType { get; set; }
    public long Size { get; set; }
    /// <summary>It shows an injury, so it also needs the injury details permission.</summary>
    public bool ShowsInjury { get; set; }
}

public class EhsFileDto
{
    public Guid Id { get; set; }
    public string Name { get; set; }
    public string ContentType { get; set; }
    public long Size { get; set; }
    public bool ShowsInjury { get; set; }
}
