using APP.Services.Approvals;
using APP.IRepository;
using APP.Services.Employees;
using APP.Utils;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.StaffCases;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;
using SHARED.Services.Identity;

namespace APP.Repository;

/// <summary>
/// Discipline and grievance cases. Nobody sees a case that names them, whatever their permissions, and it is reported as not
/// found so they cannot tell that it exists.
/// </summary>
public class StaffCaseRepository(ApplicationDbContext context, ICurrentUserService currentUser) : IStaffCaseRepository
{
    private const int Long = 4000;
    private static readonly Error NotFound = Error.NotFound("StaffCase.NotFound", "Case not found.");
    private static readonly Error Moved = Error.Conflict("StaffCase.Changed", "This case has moved on. Reload it and try again.");

    public async Task<Result<Paginateable<IEnumerable<StaffCaseListDto>>>> GetCases(int page, int pageSize, string searchQuery, StaffCaseKind? kind, StaffCaseStatus? status)
    {
        var query = Visible().AsNoTracking();
        if (kind is { } wanted) query = query.Where(item => item.Kind == wanted);
        if (status is { } stage) query = query.Where(item => item.Status == stage);
        if (!string.IsNullOrWhiteSpace(searchQuery))
        {
            var text = searchQuery.Trim().ToLower();
            query = query.Where(item => item.Title.ToLower().Contains(text) || (item.Employee.FirstName + " " + item.Employee.LastName).ToLower().Contains(text)
                || item.Employee.StaffNumber.ToLower().Contains(text));
        }
        return await PaginationHelper.GetPaginatedResultAsync(
            query.OrderBy(item => item.Status == StaffCaseStatus.Closed).ThenByDescending(item => item.CreatedAt).Select(item => new StaffCaseListDto
            {
                Id = item.Id, Kind = item.Kind, EmployeeName = item.Employee.FirstName + " " + item.Employee.LastName, StaffNumber = item.Employee.StaffNumber,
                Department = item.Employee.Department.Name, Title = item.Title, Status = item.Status, Outcome = item.Outcome, HappenedOn = item.HappenedOn, HearingAt = item.HearingAt,
            }), page, pageSize, item => item);
    }

    public async Task<Result<StaffCaseDto>> GetCase(Guid id)
    {
        var me = currentUser.UserId;
        var found = await Visible().AsNoTracking().AsSplitQuery().Where(item => item.Id == id).Select(item => new StaffCaseDto
        {
            Id = item.Id, Kind = item.Kind, EmployeeId = item.EmployeeId, EmployeeName = item.Employee.FirstName + " " + item.Employee.LastName,
            StaffNumber = item.Employee.StaffNumber, Department = item.Employee.Department.Name, Title = item.Title, Details = item.Details, HappenedOn = item.HappenedOn,
            Status = item.Status, HearingAt = item.HearingAt, HearingPlace = item.HearingPlace, CreatedAt = item.CreatedAt,
            OpenedBy = item.CreatedBy == null ? null : item.CreatedBy.FirstName + " " + item.CreatedBy.LastName,
            Outcome = item.Outcome, OutcomeReason = item.OutcomeReason, OutcomeFrom = item.OutcomeFrom, OutcomeUntil = item.OutcomeUntil, DecidedAt = item.DecidedAt,
            DecidedBy = item.DecidedBy == null ? null : item.DecidedBy.FirstName + " " + item.DecidedBy.LastName, DecidedByMe = item.DecidedById != null && item.DecidedById == me,
            AppealReason = item.AppealReason, AppealedAt = item.AppealedAt, AppealOutcome = item.AppealOutcome, AppealAnswer = item.AppealAnswer, AppealDecidedAt = item.AppealDecidedAt,
            AppealDecidedBy = item.AppealDecidedBy == null ? null : item.AppealDecidedBy.FirstName + " " + item.AppealDecidedBy.LastName,
            Notes = item.Notes.OrderBy(note => note.CreatedAt).Select(note => new StaffCaseNoteDto
            {
                Id = note.Id, Text = note.Text, CreatedAt = note.CreatedAt, By = note.CreatedBy == null ? null : note.CreatedBy.FirstName + " " + note.CreatedBy.LastName,
            }).ToList(),
        }).FirstOrDefaultAsync();
        return found is null ? NotFound : found;
    }

    public async Task<Result<List<PersonChoiceDto>>> GetPeople() => await PersonChoices.Others(context, currentUser.UserId);

    public async Task<Result<Guid>> Create(SaveStaffCaseRequest request)
    {
        if (Problem(request) is { } problem) return problem;
        var person = await context.Employees.Where(item => item.Id == request.EmployeeId).Select(item => new { item.UserId }).FirstOrDefaultAsync();
        if (person is null) return Error.NotFound("Employee.NotFound", "Employee not found.");
        if (person.UserId is { } account && account == currentUser.UserId)
            return Error.Forbidden("StaffCase.Own", "Someone else must record a case that names you.");
        var item = new StaffCase { Id = Guid.NewGuid(), EmployeeId = request.EmployeeId, Kind = request.Kind };
        Fill(item, request);
        context.StaffCases.Add(item);
        await context.SaveChangesAsync();
        return item.Id;
    }

    public async Task<Result> Update(Guid id, SaveStaffCaseRequest request)
    {
        var item = await Find(id);
        if (item is null) return NotFound;
        if (!Undecided(item)) return Moved;
        if (request.EmployeeId != item.EmployeeId || request.Kind != item.Kind) return Error.Validation("StaffCase.Fixed", "The person and the kind of case stay as they were opened.");
        if (Problem(request) is { } problem) return problem;
        Fill(item, request);
        return await Save();
    }

    public async Task<Result> AddNote(Guid id, StaffCaseNoteRequest request)
    {
        var item = await Find(id);
        if (item is null) return NotFound;
        if (item.Status == StaffCaseStatus.Closed) return Error.Conflict("StaffCase.Closed", "This case is closed.");
        if (Text(request.Text, "StaffCase.Note", "Write the note") is { } problem) return problem;
        context.StaffCaseNotes.Add(new StaffCaseNote { Id = Guid.NewGuid(), StaffCaseId = item.Id, Text = request.Text.Trim() });
        return await Save();
    }

    public async Task<Result> PlanHearing(Guid id, PlanHearingRequest request)
    {
        var item = await Find(id);
        if (item is null) return NotFound;
        if (!Undecided(item)) return Moved;
        var at = request.HearingAt.ToUniversalTime();
        if (at < DateTime.UtcNow) return Error.Validation("StaffCase.Hearing", "Choose a time that is still to come.");
        if (request.Place?.Trim().Length > 200) return Error.Validation("StaffCase.Place", "Keep the place under 200 characters.");
        (item.HearingAt, item.HearingPlace, item.Status) = (at, Clean(request.Place), StaffCaseStatus.HearingPlanned);
        return await Save();
    }

    public async Task<Result> Decide(Guid id, DecideStaffCaseRequest request)
    {
        var item = await Find(id);
        if (item is null) return NotFound;
        if (!Undecided(item)) return Moved;
        if (await OtherDepartment(item)) return DirectApprovals.OtherDepartment;
        var grievance = request.Outcome is StaffCaseOutcome.GrievanceUpheld or StaffCaseOutcome.GrievancePartlyUpheld or StaffCaseOutcome.GrievanceNotUpheld;
        if (!Enum.IsDefined(request.Outcome) || grievance != (item.Kind == StaffCaseKind.Grievance)) return Error.Validation("StaffCase.Outcome", "Choose an outcome for this kind of case.");
        if (Text(request.Reason, "StaffCase.Reason", "Write the reason for the decision") is { } problem) return problem;

        var now = DateTime.UtcNow;
        var counts = StandingWarnings.Status(request.Outcome) is not null || request.Outcome == StaffCaseOutcome.VerbalWarning;
        if (counts && (request.Until is not { } until || until.Date < now.Date)) return Error.Validation("StaffCase.Until", "Enter the last day this counts, today or later.");
        if (request.Outcome == StaffCaseOutcome.Suspension && (request.From is not { } from || from.Date > request.Until!.Value.Date))
            return Error.Validation("StaffCase.From", "Enter the first day of the suspension, on or before its last.");

        (item.Outcome, item.OutcomeReason, item.Status) = (request.Outcome, request.Reason.Trim(), StaffCaseStatus.Decided);
        (item.DecidedAt, item.DecidedById) = (now, currentUser.UserId);
        item.OutcomeUntil = counts ? Day(request.Until!.Value) : null;
        item.OutcomeFrom = request.Outcome == StaffCaseOutcome.Suspension ? Day(request.From!.Value) : null;
        if (await StandingWarnings.Settle(context, item.Employee, null, now) is { } invalid) return invalid;
        return await Save();
    }

    public async Task<Result> Appeal(Guid id, AppealStaffCaseRequest request)
    {
        var item = await Find(id);
        if (item is null) return NotFound;
        if (item.Status != StaffCaseStatus.Decided) return Moved;
        if (Text(request.Reason, "StaffCase.Appeal", "Write why the decision is appealed") is { } problem) return problem;
        (item.AppealReason, item.AppealedAt, item.Status) = (request.Reason.Trim(), DateTime.UtcNow, StaffCaseStatus.Appealed);
        return await Save();
    }

    public async Task<Result> DecideAppeal(Guid id, DecideAppealRequest request)
    {
        var item = await Find(id);
        if (item is null) return NotFound;
        if (item.Status != StaffCaseStatus.Appealed) return Moved;
        if (item.DecidedById == currentUser.UserId) return Error.Forbidden("StaffCase.SameDecider", "You made the decision, so someone else must answer the appeal.");
        if (await OtherDepartment(item)) return DirectApprovals.OtherDepartment;
        if (!Enum.IsDefined(request.Outcome)) return Error.Validation("StaffCase.AppealOutcome", "Choose whether the decision stands.");
        if (Text(request.Answer, "StaffCase.Answer", "Write the answer to the appeal") is { } problem) return problem;

        var now = DateTime.UtcNow;
        (item.AppealOutcome, item.AppealAnswer, item.Status) = (request.Outcome, request.Answer.Trim(), StaffCaseStatus.Closed);
        (item.AppealDecidedAt, item.AppealDecidedById) = (now, currentUser.UserId);
        if (request.Outcome == AppealOutcome.DecisionWithdrawn)
        {
            item.OutcomeEndedAt = now;
            if (await StandingWarnings.Settle(context, item.Employee, StandingWarnings.Status(item.Outcome), now) is { } invalid) return invalid;
        }
        return await Save();
    }

    public async Task<Result> Close(Guid id)
    {
        var item = await Find(id);
        if (item is null) return NotFound;
        if (item.Status != StaffCaseStatus.Decided) return Moved;
        item.Status = StaffCaseStatus.Closed;
        return await Save();
    }

    /// <summary>Every case except those that name the signed-in person. They stay readable after the person's record is deleted.</summary>
    private IQueryable<StaffCase> Visible()
    {
        var me = currentUser.UserId;
        return context.StaffCases.IgnoreQueryFilters().Where(item => item.DeletedAt == null && (item.Employee.UserId == null || item.Employee.UserId != me));
    }

    /// <summary>Whether the production department rule of the shared approvals keeps this person from deciding the case.</summary>
    private async Task<bool> OtherDepartment(StaffCase item) =>
        !(await ApprovalDepartmentScope.For(context, currentUser.UserId.GetValueOrDefault())).Covers(item.Employee?.DepartmentId);

    private Task<StaffCase> Find(Guid id) => Visible().Include(item => item.Employee).FirstOrDefaultAsync(item => item.Id == id);

    private static bool Undecided(StaffCase item) => item.Status is StaffCaseStatus.Open or StaffCaseStatus.HearingPlanned;

    private static Error Problem(SaveStaffCaseRequest request)
    {
        if (!Enum.IsDefined(request.Kind)) return Error.Validation("StaffCase.Kind", "Choose discipline or grievance.");
        if (string.IsNullOrWhiteSpace(request.Title) || request.Title.Trim().Length > 200) return Error.Validation("StaffCase.Title", "Give the case a title of up to 200 characters.");
        if (request.HappenedOn.Date > DateTime.UtcNow.Date) return Error.Validation("StaffCase.Date", "Choose today or an earlier day.");
        return Text(request.Details, "StaffCase.Details", "Write what happened");
    }

    private static Error Text(string text, string code, string ask) =>
        string.IsNullOrWhiteSpace(text) || text.Trim().Length > Long ? Error.Validation(code, $"{ask} in up to {Long} characters.") : null;

    private static void Fill(StaffCase item, SaveStaffCaseRequest request) =>
        (item.Title, item.Details, item.HappenedOn) = (request.Title.Trim(), request.Details.Trim(), Day(request.HappenedOn));

    private async Task<Result> Save()
    {
        try
        {
            await context.SaveChangesAsync();
            return Result.Success();
        }
        catch (DbUpdateConcurrencyException) { return Moved; }
    }

    private static string Clean(string text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    private static DateTime Day(DateTime value) => DateTime.SpecifyKind(value.Date, DateTimeKind.Utc);
}
