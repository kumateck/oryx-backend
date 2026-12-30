using DOMAIN.Entities.Employees;
using DOMAIN.Entities.EmploymentContracts;
using DOMAIN.Entities.Leavers;
using DOMAIN.Entities.Recruitment;
using DOMAIN.Entities.StaffCases;
using APP.Utils;
using SHARED;

namespace APP.IRepository;

public interface IEmploymentContractRepository
{
    Task<Result<Paginateable<IEnumerable<EmploymentContractListDto>>>> GetContracts(int page, int pageSize, string searchQuery, Guid? departmentId, bool attentionOnly, bool? hasContract = null);
    Task<Result<EmploymentFileDto>> GetFile(Guid employeeId);
    Task<Result<Guid>> Create(SaveEmploymentContractRequest request);
    Task<Result> Update(Guid id, SaveEmploymentContractRequest request);
    Task<Result> Confirm(Guid id, ConfirmEmploymentRequest request);
    Task<Result> ExtendProbation(Guid id, ExtendProbationRequest request);
    Task<Result<EmploymentRulesDto>> GetRules();
    Task<Result> UpdateRules(EmploymentRulesDto request);
}

public interface ILeaverRepository
{
    Task<Result<Paginateable<IEnumerable<LeaverListDto>>>> GetLeavers(int page, int pageSize, string searchQuery, LeaverStatus? status);
    Task<Result<LeaverDto>> GetLeaver(Guid id);
    Task<Result<LeaverOptionsDto>> GetOptions();
    Task<Result<Guid>> Start(StartLeaverRequest request);
    Task<Result> Update(Guid id, UpdateLeaverRequest request);
    Task<Result> Clear(Guid id, Guid itemId, ClearLeaverItemRequest request);
    Task<Result> Complete(Guid id);
    Task<Result> Cancel(Guid id, CancelLeaverRequest request);
    Task<Result<LeaverChecklistDto>> GetChecklist();
    Task<Result> SaveChecklist(SaveLeaverChecklistRequest request);
}

public interface IRecruitmentRepository
{
    Task<Result<Paginateable<IEnumerable<VacancyDto>>>> GetVacancies(int page, int pageSize, string searchQuery, VacancyStatus? status);
    Task<Result<VacancyDto>> GetVacancy(Guid id);
    Task<Result<List<VacancyChoiceDto>>> GetChoices();
    Task<Result<Guid>> CreateVacancy(CreateVacancyRequest request);
    Task<Result> UpdateVacancy(Guid id, UpdateVacancyRequest request);
    Task<Result> CloseVacancy(Guid id, RecruitmentReasonRequest request);
    Task<Result<List<CandidateListDto>>> GetCandidates(Guid vacancyId);
    Task<Result<CandidateDto>> GetCandidate(Guid id);
    Task<Result<Guid>> CreateCandidate(Guid vacancyId, SaveCandidateRequest request);
    Task<Result> UpdateCandidate(Guid id, SaveCandidateRequest request);
    Task<Result> Shortlist(Guid id);
    Task<Result> PlanInterview(Guid id, PlanInterviewRequest request);
    Task<Result> AddInterviewNote(Guid id, InterviewNoteRequest request);
    Task<Result> Close(Guid id, CloseCandidateRequest request);
    Task<Result> Offer(Guid id, JobOfferRequest request);
    Task<Result> AcceptOffer(Guid id);
    Task<Result> Hire(Guid id);
    Task<Result> Erase(Guid id);
}

public interface IStaffCaseRepository
{
    Task<Result<Paginateable<IEnumerable<StaffCaseListDto>>>> GetCases(int page, int pageSize, string searchQuery, StaffCaseKind? kind, StaffCaseStatus? status);
    Task<Result<StaffCaseDto>> GetCase(Guid id);
    Task<Result<List<PersonChoiceDto>>> GetPeople();
    Task<Result<Guid>> Create(SaveStaffCaseRequest request);
    Task<Result> Update(Guid id, SaveStaffCaseRequest request);
    Task<Result> AddNote(Guid id, StaffCaseNoteRequest request);
    Task<Result> PlanHearing(Guid id, PlanHearingRequest request);
    Task<Result> Decide(Guid id, DecideStaffCaseRequest request);
    Task<Result> Appeal(Guid id, AppealStaffCaseRequest request);
    Task<Result> DecideAppeal(Guid id, DecideAppealRequest request);
    Task<Result> Close(Guid id);
}
