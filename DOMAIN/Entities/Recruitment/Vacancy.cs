using System.ComponentModel.DataAnnotations;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.Designations;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.StaffRequisitions;

namespace DOMAIN.Entities.Recruitment;

public enum VacancyStatus
{
    Open,
    Filled,
    Closed
}

public enum CandidateStage
{
    Applied,
    Shortlisted,
    Interview,
    Offered,
    OfferAccepted,
    Hired,
    Rejected,
    Withdrawn
}

/// <summary>A job to fill, opened from an approved staff requisition.</summary>
public class Vacancy : BaseEntity
{
    public Guid StaffRequisitionId { get; set; }
    public StaffRequisition StaffRequisition { get; set; }
    public Guid DepartmentId { get; set; }
    public Department Department { get; set; }
    public Guid DesignationId { get; set; }
    public Designation Designation { get; set; }
    public int Positions { get; set; }
    [StringLength(4000)] public string Description { get; set; }
    public DateTime? ClosingDate { get; set; }
    public VacancyStatus Status { get; set; }
    [StringLength(1000)] public string CloseReason { get; set; }
    public List<Candidate> Candidates { get; set; } = [];
}

/// <summary>Somebody who applied. Erased, not hidden, when deleted: it is the private data of a person who does not work here.</summary>
public class Candidate : BaseEntity
{
    public Guid VacancyId { get; set; }
    public Vacancy Vacancy { get; set; }
    [StringLength(200)] public string Name { get; set; }
    [StringLength(320)] public string Email { get; set; }
    [StringLength(40)] public string PhoneNumber { get; set; }
    [StringLength(200)] public string Source { get; set; }
    [StringLength(4000)] public string Summary { get; set; }
    public CandidateStage Stage { get; set; }
    public DateTime? InterviewAt { get; set; }
    [StringLength(200)] public string InterviewPlace { get; set; }
    public EmployeeType? OfferType { get; set; }
    public decimal? OfferSalary { get; set; }
    public DateTime? OfferStartDate { get; set; }
    public DateTime? OfferedAt { get; set; }
    [StringLength(2000)] public string OfferNote { get; set; }
    [StringLength(1000)] public string CloseReason { get; set; }
    public DateTime? InvitedAt { get; set; }
    public List<InterviewNote> Notes { get; set; } = [];
}

public class InterviewNote : BaseEntity
{
    public Guid CandidateId { get; set; }
    public Candidate Candidate { get; set; }
    /// <summary>1 to 5.</summary>
    public int Score { get; set; }
    [StringLength(4000)] public string Text { get; set; }
}

public class CreateVacancyRequest
{
    public Guid StaffRequisitionId { get; set; }
    public string Description { get; set; }
    public DateTime? ClosingDate { get; set; }
}

public class UpdateVacancyRequest
{
    public string Description { get; set; }
    public DateTime? ClosingDate { get; set; }
}

public class RecruitmentReasonRequest
{
    public string Reason { get; set; }
}

public class SaveCandidateRequest
{
    public string Name { get; set; }
    public string Email { get; set; }
    public string PhoneNumber { get; set; }
    public string Source { get; set; }
    public string Summary { get; set; }
}

public class PlanInterviewRequest
{
    public DateTime InterviewAt { get; set; }
    public string Place { get; set; }
}

public class InterviewNoteRequest
{
    public int Score { get; set; }
    public string Text { get; set; }
}

public class JobOfferRequest
{
    public EmployeeType Type { get; set; }
    public decimal Salary { get; set; }
    public DateTime StartDate { get; set; }
    public string Note { get; set; }
}

public class CloseCandidateRequest
{
    /// <summary>True when the candidate pulled out, false when the company said no.</summary>
    public bool Withdrew { get; set; }
    public string Reason { get; set; }
}

/// <summary>An approved requisition with no vacancy yet.</summary>
public class VacancyChoiceDto
{
    public Guid Id { get; set; }
    public string Designation { get; set; }
    public string Department { get; set; }
    public int Positions { get; set; }
    public DateTime NeededBy { get; set; }
}

public class VacancyDto
{
    public Guid Id { get; set; }
    public string Designation { get; set; }
    public string Department { get; set; }
    public int Positions { get; set; }
    public int Hired { get; set; }
    public int Candidates { get; set; }
    public string Description { get; set; }
    public string Qualification { get; set; }
    public string EducationalQualification { get; set; }
    public DateTime? ClosingDate { get; set; }
    public DateTime NeededBy { get; set; }
    public VacancyStatus Status { get; set; }
    public string CloseReason { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class CandidateListDto
{
    public Guid Id { get; set; }
    public Guid VacancyId { get; set; }
    public string Name { get; set; }
    public string Email { get; set; }
    public string PhoneNumber { get; set; }
    public string Source { get; set; }
    public CandidateStage Stage { get; set; }
    public DateTime? InterviewAt { get; set; }
    public double? Score { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class CandidateDto : CandidateListDto
{
    public string VacancyName { get; set; }
    public VacancyStatus VacancyStatus { get; set; }
    public string Summary { get; set; }
    public string InterviewPlace { get; set; }
    public string CloseReason { get; set; }
    public DateTime? InvitedAt { get; set; }
    public List<InterviewNoteDto> Notes { get; set; } = [];

    /// <summary>Only for people who make offers or hire.</summary>
    public JobOfferDto Offer { get; set; }
}

public class JobOfferDto
{
    public EmployeeType Type { get; set; }
    public decimal Salary { get; set; }
    public DateTime StartDate { get; set; }
    public DateTime OfferedAt { get; set; }
    public string Note { get; set; }
}

public class InterviewNoteDto
{
    public Guid Id { get; set; }
    public int Score { get; set; }
    public string Text { get; set; }
    public string By { get; set; }
    public DateTime CreatedAt { get; set; }
}
