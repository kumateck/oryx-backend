using System.ComponentModel.DataAnnotations;
using APP.IRepository;
using APP.Services.Authorization;
using APP.Utils;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.Recruitment;
using DOMAIN.Entities.StaffRequisitions;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;
using SHARED.Services.Identity;

namespace APP.Repository;

/// <summary>From an approved staff requisition to a new employee: the vacancy, who applied, interviews, the offer and the invitation to join.</summary>
public class RecruitmentRepository(ApplicationDbContext context, IEmployeeRepository employees, ICurrentUserService currentUser) : IRecruitmentRepository
{
    private static readonly Error NoVacancy = Error.NotFound("Vacancy.NotFound", "Vacancy not found.");
    private static readonly Error NotOpen = Error.Conflict("Vacancy.NotOpen", "This vacancy is no longer open.");
    private static readonly Error NoCandidate = Error.NotFound("Candidate.NotFound", "Candidate not found.");
    private static readonly Error Moved = Error.Conflict("Candidate.Changed", "This candidate has moved on. Reload and try again.");

    public async Task<Result<Paginateable<IEnumerable<VacancyDto>>>> GetVacancies(int page, int pageSize, string searchQuery, VacancyStatus? status)
    {
        var query = Vacancies();
        if (status is { } wanted) query = query.Where(item => item.Status == wanted);
        if (!string.IsNullOrWhiteSpace(searchQuery))
        {
            var text = searchQuery.Trim().ToLower();
            query = query.Where(item => item.Designation.Name.ToLower().Contains(text) || item.Department.Name.ToLower().Contains(text));
        }
        return await PaginationHelper.GetPaginatedResultAsync(Read(query.OrderBy(item => item.Status).ThenByDescending(item => item.CreatedAt)), page, pageSize, item => item);
    }

    public async Task<Result<VacancyDto>> GetVacancy(Guid id) =>
        await Read(Vacancies().Where(item => item.Id == id)).FirstOrDefaultAsync() is { } found ? found : NoVacancy;

    public async Task<Result<List<VacancyChoiceDto>>> GetChoices() =>
        await context.StaffRequisitions.AsNoTracking()
            .Where(item => item.StaffRequisitionStatus == StaffRequisitionStatus.Approved && !context.Vacancies.Any(row => row.StaffRequisitionId == item.Id))
            .OrderBy(item => item.RequestUrgency).Select(item => new VacancyChoiceDto
            {
                Id = item.Id, Designation = item.Designation.Name, Department = item.Department.Name, Positions = item.StaffRequired, NeededBy = item.RequestUrgency,
            }).ToListAsync();

    public async Task<Result<Guid>> CreateVacancy(CreateVacancyRequest request)
    {
        if (Problem(request.Description, request.ClosingDate, true) is { } problem) return problem;
        var requisition = await context.StaffRequisitions.AsNoTracking().FirstOrDefaultAsync(item => item.Id == request.StaffRequisitionId);
        if (requisition is null) return Error.NotFound("StaffRequisition.NotFound", "Staff requisition not found.");
        if (requisition.StaffRequisitionStatus != StaffRequisitionStatus.Approved) return Error.Validation("Vacancy.Requisition", "Only an approved staff requisition can become a vacancy.");
        var exists = Error.Conflict("Vacancy.Exists", "This staff requisition already has a vacancy.");
        if (await context.Vacancies.AnyAsync(item => item.StaffRequisitionId == requisition.Id)) return exists;
        var vacancy = new Vacancy
        {
            Id = Guid.NewGuid(), StaffRequisitionId = requisition.Id, DepartmentId = requisition.DepartmentId, DesignationId = requisition.DesignationId,
            Positions = requisition.StaffRequired, Description = Clean(request.Description), ClosingDate = Day(request.ClosingDate),
        };
        context.Vacancies.Add(vacancy);
        try { await context.SaveChangesAsync(); }
        catch (DbUpdateException error) when (error.InnerException is Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation }) { return exists; }
        return vacancy.Id;
    }

    public async Task<Result> UpdateVacancy(Guid id, UpdateVacancyRequest request)
    {
        var vacancy = await context.Vacancies.FirstOrDefaultAsync(item => item.Id == id);
        if (vacancy is null) return NoVacancy;
        if (vacancy.Status != VacancyStatus.Open) return NotOpen;
        if (Problem(request.Description, request.ClosingDate, request.ClosingDate?.Date != vacancy.ClosingDate?.Date) is { } problem) return problem;
        (vacancy.Description, vacancy.ClosingDate) = (Clean(request.Description), Day(request.ClosingDate));
        return await Save(NotOpen);
    }

    public async Task<Result> CloseVacancy(Guid id, RecruitmentReasonRequest request)
    {
        var vacancy = await context.Vacancies.FirstOrDefaultAsync(item => item.Id == id);
        if (vacancy is null) return NoVacancy;
        if (vacancy.Status != VacancyStatus.Open) return NotOpen;
        if (Reason(request.Reason) is { } problem) return problem;
        (vacancy.Status, vacancy.CloseReason) = (VacancyStatus.Closed, request.Reason.Trim());
        return await Save(NotOpen);
    }

    public async Task<Result<List<CandidateListDto>>> GetCandidates(Guid vacancyId)
    {
        if (!await context.Vacancies.AnyAsync(item => item.Id == vacancyId)) return NoVacancy;
        return await context.Candidates.AsNoTracking().Where(item => item.VacancyId == vacancyId).OrderBy(item => item.Name).Select(item => new CandidateListDto
        {
            Id = item.Id, VacancyId = item.VacancyId, Name = item.Name, Email = item.Email, PhoneNumber = item.PhoneNumber, Source = item.Source, Stage = item.Stage,
            InterviewAt = item.InterviewAt, Score = item.Notes.Average(note => (double?)note.Score), CreatedAt = item.CreatedAt,
        }).ToListAsync();
    }

    public async Task<Result<CandidateDto>> GetCandidate(Guid id)
    {
        var item = await context.Candidates.AsNoTracking().AsSplitQuery().Include(row => row.Vacancy).ThenInclude(row => row.Designation)
            .Include(row => row.Notes).ThenInclude(note => note.CreatedBy).FirstOrDefaultAsync(row => row.Id == id);
        if (item is null) return NoCandidate;
        var keys = await CurrentPermissionSet.Load(context, currentUser.UserId);
        var offers = keys.Contains(PermissionKeys.CanMakeJobOffer) || keys.Contains(PermissionKeys.CanHireCandidate);
        return new CandidateDto
        {
            Id = item.Id, VacancyId = item.VacancyId, VacancyName = item.Vacancy.Designation?.Name, VacancyStatus = item.Vacancy.Status, Name = item.Name, Email = item.Email,
            PhoneNumber = item.PhoneNumber, Source = item.Source, Summary = item.Summary, Stage = item.Stage, InterviewAt = item.InterviewAt, InterviewPlace = item.InterviewPlace,
            CloseReason = item.CloseReason, InvitedAt = item.InvitedAt, CreatedAt = item.CreatedAt, Score = item.Notes.Count == 0 ? null : item.Notes.Average(note => note.Score),
            Notes = item.Notes.OrderBy(note => note.CreatedAt).Select(note => new InterviewNoteDto
            {
                Id = note.Id, Score = note.Score, Text = note.Text, CreatedAt = note.CreatedAt, By = note.CreatedBy is null ? null : $"{note.CreatedBy.FirstName} {note.CreatedBy.LastName}".Trim(),
            }).ToList(),
            Offer = offers && item is { OfferedAt: { } offered, OfferType: { } type, OfferSalary: { } salary, OfferStartDate: { } start }
                ? new JobOfferDto { Type = type, Salary = salary, StartDate = start, OfferedAt = offered, Note = item.OfferNote } : null,
        };
    }

    public async Task<Result<Guid>> CreateCandidate(Guid vacancyId, SaveCandidateRequest request)
    {
        var vacancy = await context.Vacancies.AsNoTracking().FirstOrDefaultAsync(item => item.Id == vacancyId);
        if (vacancy is null) return NoVacancy;
        if (vacancy.Status != VacancyStatus.Open) return NotOpen;
        if (await Problem(vacancyId, null, request) is { } problem) return problem;
        var candidate = new Candidate { Id = Guid.NewGuid(), VacancyId = vacancyId };
        Fill(candidate, request);
        context.Candidates.Add(candidate);
        await context.SaveChangesAsync();
        return candidate.Id;
    }

    public async Task<Result> UpdateCandidate(Guid id, SaveCandidateRequest request)
    {
        var candidate = await Find(id);
        if (candidate is null) return NoCandidate;
        if (Over(candidate)) return Moved;
        if (await Problem(candidate.VacancyId, id, request) is { } problem) return problem;
        Fill(candidate, request);
        return await Save(Moved);
    }

    public Task<Result> Shortlist(Guid id) => Move(id, [CandidateStage.Applied], candidate => { candidate.Stage = CandidateStage.Shortlisted; return null; });

    public Task<Result> PlanInterview(Guid id, PlanInterviewRequest request) => Move(id, [CandidateStage.Applied, CandidateStage.Shortlisted, CandidateStage.Interview], candidate =>
    {
        var at = request.InterviewAt.ToUniversalTime();
        if (at < DateTime.UtcNow) return Error.Validation("Candidate.Interview", "Choose a time that is still to come.");
        if (request.Place?.Trim().Length > 200) return Error.Validation("Candidate.Place", "Keep the place under 200 characters.");
        (candidate.Stage, candidate.InterviewAt, candidate.InterviewPlace) = (CandidateStage.Interview, at, Clean(request.Place));
        return null;
    });

    public Task<Result> AddInterviewNote(Guid id, InterviewNoteRequest request) => Move(id, [CandidateStage.Interview], candidate =>
    {
        if (request.Score is < 1 or > 5) return Error.Validation("Candidate.Score", "Give a score from 1 to 5.");
        if (string.IsNullOrWhiteSpace(request.Text) || request.Text.Trim().Length > 4000) return Error.Validation("Candidate.Note", "Write what you found in up to 4000 characters.");
        context.InterviewNotes.Add(new InterviewNote { Id = Guid.NewGuid(), CandidateId = candidate.Id, Score = request.Score, Text = request.Text.Trim() });
        return null;
    });

    public async Task<Result> Close(Guid id, CloseCandidateRequest request)
    {
        var candidate = await Find(id);
        if (candidate is null) return NoCandidate;
        if (Over(candidate)) return Moved;
        if (Reason(request.Reason) is { } problem) return problem;
        (candidate.Stage, candidate.CloseReason) = (request.Withdrew ? CandidateStage.Withdrawn : CandidateStage.Rejected, request.Reason.Trim());
        return await Save(Moved);
    }

    public Task<Result> Offer(Guid id, JobOfferRequest request) => Move(id, [CandidateStage.Shortlisted, CandidateStage.Interview, CandidateStage.Offered], candidate =>
    {
        if (!Enum.IsDefined(request.Type)) return Error.Validation("Candidate.OfferType", "Choose the type of employment.");
        if (request.Salary <= 0 || request.Salary > 100_000_000 || decimal.Round(request.Salary, 2) != request.Salary) return Error.Validation("Candidate.Salary", "Enter the monthly salary, with at most two decimals.");
        if (request.StartDate.Date < DateTime.UtcNow.Date) return Error.Validation("Candidate.StartDate", "Choose a first day from today on.");
        if (request.Note?.Trim().Length > 2000) return Error.Validation("Candidate.OfferNote", "Keep the note under 2000 characters.");
        (candidate.Stage, candidate.OfferedAt, candidate.OfferType) = (CandidateStage.Offered, DateTime.UtcNow, request.Type);
        (candidate.OfferSalary, candidate.OfferStartDate, candidate.OfferNote) = (request.Salary, Day(request.StartDate), Clean(request.Note));
        return null;
    });

    public Task<Result> AcceptOffer(Guid id) => Move(id, [CandidateStage.Offered], candidate => { candidate.Stage = CandidateStage.OfferAccepted; return null; });

    /// <summary>Emails the usual invitation to fill in the joining form. Doing it again sends a fresh one, and the earlier link stops working.</summary>
    public async Task<Result> Hire(Guid id)
    {
        var candidate = await Find(id);
        if (candidate is null) return NoCandidate;
        var again = candidate.Stage == CandidateStage.Hired;
        if (candidate.Stage != CandidateStage.OfferAccepted && !again) return Moved;
        if (candidate.OfferType is not { } type || currentUser.UserId is not { } actor) return Moved;
        if (string.IsNullOrWhiteSpace(candidate.Email)) return Error.Validation("Candidate.Email", "Add an email address first. The joining form is sent there.");
        // Somebody hired still fills a position after their application was erased.
        var hired = await context.Candidates.IgnoreQueryFilters().CountAsync(item => item.VacancyId == candidate.VacancyId && item.Stage == CandidateStage.Hired);
        if (!again && candidate.Vacancy.Status != VacancyStatus.Open) return NotOpen;
        if (!again && hired >= candidate.Vacancy.Positions) return Error.Conflict("Vacancy.Full", "Every position on this vacancy is filled.");

        var invited = await employees.OnboardEmployees(new OnboardEmployeeDto { EmailList = [new EmployeeInviteDto { Email = candidate.Email, Name = candidate.Name, EmployeeType = type }] }, actor);
        if (invited.IsFailure) return invited.Error;
        if (invited.Value.FirstOrDefault() is not { Sent: true } sent) return Error.Validation("Candidate.Invitation", invited.Value.FirstOrDefault()?.Problem ?? "The invitation could not be sent.");

        candidate.InvitedAt = DateTime.UtcNow;
        candidate.Stage = CandidateStage.Hired;
        if (!again && hired + 1 >= candidate.Vacancy.Positions) candidate.Vacancy.Status = VacancyStatus.Filled;
        return await Save(Moved);
    }

    /// <summary>Removes the person's details for good once they are no longer being considered. Only that somebody applied remains.</summary>
    public async Task<Result> Erase(Guid id)
    {
        var candidate = await context.Candidates.Include(item => item.Notes).FirstOrDefaultAsync(item => item.Id == id);
        if (candidate is null) return NoCandidate;
        if (!Over(candidate)) return Error.Conflict("Candidate.Open", "Close this candidate before erasing their details.");
        (candidate.Name, candidate.Email, candidate.PhoneNumber, candidate.Source, candidate.Summary) = ("Erased", null, null, null, null);
        (candidate.InterviewAt, candidate.InterviewPlace, candidate.CloseReason) = (null, null, null);
        (candidate.OfferType, candidate.OfferSalary, candidate.OfferStartDate, candidate.OfferedAt, candidate.OfferNote) = (null, null, null, null, null);
        var now = DateTime.UtcNow;
        (candidate.DeletedAt, candidate.LastDeletedById) = (now, currentUser.UserId);
        foreach (var note in candidate.Notes) (note.Text, note.Score, note.DeletedAt, note.LastDeletedById) = ("", 0, now, currentUser.UserId);
        return await Save(Moved);
    }

    private async Task<Result> Move(Guid id, CandidateStage[] from, Func<Candidate, Error> change)
    {
        var candidate = await Find(id);
        if (candidate is null) return NoCandidate;
        if (candidate.Vacancy.Status != VacancyStatus.Open) return NotOpen;
        if (!from.Contains(candidate.Stage)) return Moved;
        return change(candidate) is { } problem ? problem : await Save(Moved);
    }

    private IQueryable<Vacancy> Vacancies() => context.Vacancies.IgnoreQueryFilters().AsNoTracking().Where(item => item.DeletedAt == null);

    private static IQueryable<VacancyDto> Read(IQueryable<Vacancy> query) => query.Select(item => new VacancyDto
    {
        Id = item.Id, Designation = item.Designation.Name, Department = item.Department.Name, Positions = item.Positions, Description = item.Description,
        Hired = item.Candidates.Count(row => row.Stage == CandidateStage.Hired), Candidates = item.Candidates.Count(row => row.DeletedAt == null),
        Qualification = item.StaffRequisition.Qualification, EducationalQualification = item.StaffRequisition.EducationalQualification, ClosingDate = item.ClosingDate,
        NeededBy = item.StaffRequisition.RequestUrgency, Status = item.Status, CloseReason = item.CloseReason, CreatedAt = item.CreatedAt,
    });

    private Task<Candidate> Find(Guid id) => context.Candidates.Include(item => item.Vacancy).FirstOrDefaultAsync(item => item.Id == id);

    private static bool Over(Candidate candidate) => candidate.Stage is CandidateStage.Hired or CandidateStage.Rejected or CandidateStage.Withdrawn;

    private static Error Problem(string description, DateTime? closing, bool newDate)
    {
        if (description?.Trim().Length > 4000) return Error.Validation("Vacancy.Description", "Keep the description under 4000 characters.");
        return newDate && closing?.Date < DateTime.UtcNow.Date ? Error.Validation("Vacancy.ClosingDate", "Choose a closing date from today on.") : null;
    }

    private async Task<Error> Problem(Guid vacancyId, Guid? id, SaveCandidateRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > 200) return Error.Validation("Candidate.Name", "Enter the candidate's name in up to 200 characters.");
        var email = Clean(request.Email);
        if (email is null && Clean(request.PhoneNumber) is null) return Error.Validation("Candidate.Contact", "Enter an email address or a phone number.");
        if (email is not null && (email.Length > 100 || !new EmailAddressAttribute().IsValid(email))) return Error.Validation("Candidate.Email", "Enter a valid email address.");
        if (request.PhoneNumber?.Trim().Length > 40) return Error.Validation("Candidate.Phone", "Keep the phone number under 40 characters.");
        if (request.Source?.Trim().Length > 200) return Error.Validation("Candidate.Source", "Keep where they came from under 200 characters.");
        if (request.Summary?.Trim().Length > 4000) return Error.Validation("Candidate.Summary", "Keep the summary under 4000 characters.");
        var lower = email?.ToLowerInvariant();
        return lower is not null && await context.Candidates.AnyAsync(item => item.VacancyId == vacancyId && item.Id != id && item.Email != null && item.Email.ToLower() == lower)
            ? Error.Conflict("Candidate.Exists", "Someone with this email already applied for this vacancy.") : null;
    }

    private static Error Reason(string reason) =>
        string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 1000 ? Error.Validation("Recruitment.Reason", "Say why in up to 1000 characters.") : null;

    private static void Fill(Candidate candidate, SaveCandidateRequest request)
    {
        (candidate.Name, candidate.Email, candidate.PhoneNumber) = (request.Name.Trim(), Clean(request.Email), Clean(request.PhoneNumber));
        (candidate.Source, candidate.Summary) = (Clean(request.Source), Clean(request.Summary));
    }

    private async Task<Result> Save(Error changed)
    {
        try
        {
            await context.SaveChangesAsync();
            return Result.Success();
        }
        catch (DbUpdateConcurrencyException) { return changed; }
    }

    private static string Clean(string text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    private static DateTime? Day(DateTime? value) => value is { } day ? DateTime.SpecifyKind(day.Date, DateTimeKind.Utc) : null;
}
