using System.Globalization;
using APP.Services.Shifts;
using APP.Utils;
using DOMAIN.Entities.Ehs;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Ehs;

/// <summary>
/// Inspections. The EHS team gives one to an inspector, returns or cancels it; only the inspector answers and submits it.
/// The questions are copied from the checklist when it is made.
/// </summary>
public sealed partial class EhsInspections(ApplicationDbContext db)
{
    // One answer for "does not exist" and "not yours", so nobody can find out which inspections exist.
    internal static readonly Error NoInspection = Error.NotFound("Ehs.Inspection", "The inspection was not found.");
    private static readonly Error Submitted = Error.Conflict("Ehs.Submitted", "This inspection is submitted, so it can no longer be changed.");
    private static readonly Error NeedsReason = Error.Validation("Ehs.Reason", "Give a reason of 1000 characters or fewer.");

    internal const string ReturnedChange = "Returned";
    private const string InspectorChange = "Inspector", DueChange = "Due date";

    // The checklist is locked, so that it is not changed or deleted while its questions are copied.
    public Task<Result<Guid>> Give(CreateEhsInspectionRequest request, Guid actor) => EhsWork.Write<Guid>(db, request.ChecklistId.ToString(), PermissionKeys.CanCreateEhsInspection, actor, async _ =>
    {
        var checklist = await db.EhsChecklists.AsNoTracking().Include(item => item.Questions).FirstOrDefaultAsync(item => item.Id == request.ChecklistId && item.Active);
        if (checklist is null) return Error.Validation("Ehs.Checklist", "Choose a checklist from the list.");
        var inspection = new EhsInspection { Id = Guid.NewGuid(), ChecklistId = checklist.Id, ChecklistName = checklist.Name };
        if (await Problem(inspection, request) is { } problem) return problem;
        await EhsWork.Lock(db, "numbers");
        inspection.Number = await NextNumber();
        Fill(inspection, request);
        db.EhsInspections.Add(inspection);
        db.EhsInspectionQuestions.AddRange(checklist.Questions.Select(item => new EhsInspectionQuestion
        {
            Id = Guid.NewGuid(), InspectionId = inspection.Id, Section = item.Section, Text = item.Text, Type = item.Type, Options = [.. item.Options], Required = item.Required, Order = item.Order,
        }));
        Note(inspection, "Assigned", null, $"{checklist.Name}; {await NameOf(inspection.InspectorId)}; {ShiftRules.Day(inspection.DueDate)}");
        await EhsAlerts.InspectionAssigned(db, inspection, actor);
        await db.SaveChangesAsync();
        return inspection.Id;
    });

    /// <summary>Changes an inspection that is not submitted. Another inspector or due date needs a reason; answers already given stay.</summary>
    public Task<Result<Guid>> Save(Guid id, UpdateEhsInspectionRequest request, Guid actor) => ByTeam(id, PermissionKeys.CanEditEhsInspection, request.Version, actor, async inspection =>
    {
        if (!Working(inspection)) return Over(inspection) ? EhsRecord.Locked : Submitted;
        if (await Problem(inspection, request) is { } problem) return problem;
        var moved = request.InspectorId != inspection.InspectorId;
        var asked = moved || Date(request.DueDate) != inspection.DueDate;
        var reason = Reason(request.Reason);
        if (asked && reason is null) return NeedsReason;
        var before = await Values(inspection, inspection.Sites.Select(item => item.SiteId).ToList());
        Fill(inspection, request);
        foreach (var ((field, was), (_, now)) in before.Zip(await Values(inspection, request.SiteIds)))
            // Two people can have the same name.
            if (was != now || moved && field == InspectorChange) Note(inspection, field, was, now, field is InspectorChange or DueChange ? reason : null);
        if (moved) await EhsAlerts.InspectionAssigned(db, inspection, actor);
        return null;
    });

    /// <summary>Keeps answers in between. Nothing is asked for yet, so a draft can always be saved.</summary>
    public Task<Result<Guid>> Answer(Guid id, SaveEhsAnswersRequest request, Guid actor) => ByInspector(id, request.Version, actor, inspection => Take(inspection, request.Answers, actor));

    /// <summary>Takes the last answers and hands the inspection in. From then on the answers are locked.</summary>
    public Task<Result<Guid>> Submit(Guid id, SaveEhsAnswersRequest request, Guid actor) => ByInspector(id, request.Version, actor, async inspection =>
    {
        if (await Take(inspection, request.Answers, actor) is { } problem) return problem;
        if (await Missing(inspection) is { } missing) return missing;
        inspection.Status = EhsInspectionStatus.Submitted;
        inspection.SubmittedAt = DateTime.UtcNow;
        Note(inspection, "Submitted", null, null);
        return null;
    });

    /// <summary>Gives it back to the inspector to correct, as long as nothing follows from its answers yet.</summary>
    public Task<Result<Guid>> Return(Guid id, EhsReasonRequest request, Guid actor) => ByTeam(id, PermissionKeys.CanReturnEhsInspection, request.Version, actor, async inspection =>
    {
        if (Over(inspection)) return EhsRecord.Locked;
        if (Working(inspection)) return EhsRecord.NotSubmitted;
        if (await FollowedUp(db, id)) return Error.Conflict("Ehs.FollowedUp", "Findings or actions already follow from these answers, so the inspection can no longer be returned.");
        if (Reason(request.Reason) is not { } reason) return NeedsReason;
        inspection.Status = EhsInspectionStatus.InProgress;
        inspection.SubmittedAt = null;
        Note(inspection, ReturnedChange, null, null, reason);
        await EhsAlerts.InspectionReturned(db, inspection, actor);
        return null;
    });

    /// <summary>It stays visible with the reason, and nobody has to finish its actions any more.</summary>
    public Task<Result<Guid>> Cancel(Guid id, EhsReasonRequest request, Guid actor) => ByTeam(id, PermissionKeys.CanCancelEhsInspection, request.Version, actor, async inspection =>
    {
        if (inspection.Status == EhsInspectionStatus.AwaitingClosure) return EhsReports.Waiting;
        if (Over(inspection)) return EhsRecord.Locked;
        if (Reason(request.Reason) is not { } reason) return NeedsReason;
        inspection.Status = EhsInspectionStatus.Cancelled;
        Note(inspection, EhsReports.CancelledChange, null, null, reason);
        foreach (var action in await Unfinished(db, id).ToListAsync())
        {
            action.Status = EhsActionStatus.Cancelled;
            action.Version++;
            Note(inspection, "Action cancelled", null, null, "The record it belongs to was cancelled.", action.Id);
        }
        return null;
    });

    /// <summary>The inspector still works on it.</summary>
    internal static bool Working(EhsInspection inspection) => inspection.Status is EhsInspectionStatus.Assigned or EhsInspectionStatus.InProgress;
    /// <summary>Waiting to be closed, closed or cancelled.</summary>
    private static bool Over(EhsInspection inspection) => inspection.Status is EhsInspectionStatus.AwaitingClosure or EhsInspectionStatus.Closed or EhsInspectionStatus.Cancelled;

    internal static async Task<bool> FollowedUp(ApplicationDbContext db, Guid id) => await db.EhsFindings.AnyAsync(item => item.InspectionId == id) || await db.EhsActions.AnyAsync(item => item.InspectionId == id);

    /// <summary>Puts the sent answers into the inspection.</summary>
    private async Task<Error> Take(EhsInspection inspection, List<EhsAnswerRequest> answers, Guid actor)
    {
        answers ??= [];
        var given = new List<(EhsInspectionQuestion Question, string Answer, string Comment)>();
        foreach (var sent in answers)
        {
            var question = inspection.Questions.FirstOrDefault(item => item.Id == sent.QuestionId);
            if (question is null || given.Any(item => item.Question == question)) return Error.Validation("Ehs.Answer", "One of the answers belongs to no question of this inspection. Reload it and try again.");
            if (EhsReports.TooLong(sent.Comment, 2000)) return Wrong(question, "keep the comment to 2000 characters or fewer.");
            var (answer, problem) = Read(question, sent);
            if (problem is not null) return Wrong(question, problem);
            if (answer != question.Answer || EhsReports.Clean(sent.Comment) != question.Comment) given.Add((question, answer, EhsReports.Clean(sent.Comment)));
        }
        if (given.Count == 0) return null;
        // Answers that were handed in once are kept in the history when they change. Before that, only that there were some.
        var returned = await db.EhsHistory.AnyAsync(item => item.InspectionId == inspection.Id && item.Change == ReturnedChange);
        if (!returned) Note(inspection, "Answers saved", null, given.Count.ToString(CultureInfo.InvariantCulture));
        foreach (var (question, answer, comment) in given)
        {
            if (returned && answer != question.Answer) Note(inspection, "Answer", Shown(question, question.Answer), Shown(question, answer), part: question.Id);
            if (returned && comment != question.Comment) Note(inspection, "Comment", question.Comment, comment, part: question.Id);
            question.Answer = answer;
            question.Comment = comment;
            question.AnsweredAt = answer is null && comment is null ? null : DateTime.UtcNow;
            question.AnsweredById = answer is null && comment is null ? null : actor;
        }
        inspection.Status = EhsInspectionStatus.InProgress;
        return null;
    }

    /// <summary>The answer as it is stored, or why it cannot be one.</summary>
    private static (string Answer, string Problem) Read(EhsInspectionQuestion question, EhsAnswerRequest sent)
    {
        var answer = EhsReports.Clean(sent.Answer);
        var choices = (sent.Choices ?? []).Distinct().ToList();
        if (question.Type != EhsQuestionType.Checkbox && choices.Count > 0) return (null, "it takes one answer.");
        switch (question.Type)
        {
            case EhsQuestionType.Checkbox:
                if (answer is not null || choices.Any(item => !question.Options.Contains(item))) return (null, "choose from its options.");
                return (choices.Count == 0 ? null : EhsChecklists.Together(question.Options.Where(choices.Contains).ToList()), null);
            case EhsQuestionType.File or EhsQuestionType.Signature:
                return answer is null ? (null, null) : (null, "it is answered with a file.");
            case EhsQuestionType.SingleChoice or EhsQuestionType.Dropdown:
                return answer is null || question.Options.Contains(answer) ? (answer, null) : (null, "choose one of its options.");
            case EhsQuestionType.Compliance:
                return answer is null || Enum.GetNames<EhsCompliance>().Contains(answer) ? (answer, null) : (null, "say whether it is compliant.");
            case EhsQuestionType.Date:
                return answer is null || DateOnly.TryParseExact(answer, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _) ? (answer, null) : (null, "enter a day.");
            default:
                var most = question.Type == EhsQuestionType.ShortAnswer ? 500 : 4000;
                return answer is null || answer.Length <= most ? (answer, null) : (null, $"keep the answer to {most} characters or fewer.");
        }
    }

    private static Error Wrong(EhsInspectionQuestion question, string problem) => Error.Validation("Ehs.Answer", $"“{Short(question.Text)}”: {problem}");

    /// <summary>What still has to be filled in before it can be submitted, or nothing.</summary>
    private async Task<Error> Missing(EhsInspection inspection)
    {
        var filed = (await db.EhsFiles.Where(item => item.InspectionId == inspection.Id && item.QuestionId != null).Select(item => item.QuestionId.Value).ToListAsync()).ToHashSet();
        var open = inspection.Questions.Where(item => item.Required && (EhsChecklists.Filed(item.Type) ? !filed.Contains(item.Id) : item.Answer is null)).OrderBy(item => item.Order).ToList();
        if (open.Count > 0) return Error.Validation("Ehs.Unanswered", $"{(open.Count == 1 ? "One question still needs" : $"{open.Count} questions still need")} an answer: {Named(open)}.");
        var silent = inspection.Questions.Where(item => item.Type == EhsQuestionType.Compliance && item.Answer == nameof(EhsCompliance.NotCompliant) && item.Comment is null).OrderBy(item => item.Order).ToList();
        return silent.Count == 0 ? null : Error.Validation("Ehs.NeedsComment", $"Say in a comment what is not compliant: {Named(silent)}.");
    }

    private static string Named(List<EhsInspectionQuestion> questions) => string.Join(", ", questions.Take(3).Select(item => $"“{Short(item.Text)}”")) + (questions.Count > 3 ? $" and {questions.Count - 3} more" : "");
    private static string Short(string text) => text.Length > 80 ? text[..79] + "…" : text;

    private static string Shown(EhsInspectionQuestion question, string answer) => answer is null ? null : question.Type switch
    {
        EhsQuestionType.Checkbox => string.Join(", ", EhsChecklists.Apart(answer)),
        EhsQuestionType.Compliance => answer switch { nameof(EhsCompliance.NotCompliant) => "Not compliant", nameof(EhsCompliance.NotApplicable) => "Not applicable", _ => answer },
        _ => answer,
    };

    private Task<Result<Guid>> ByTeam(Guid id, string key, int version, Guid actor, Func<EhsInspection, Task<Error>> step) => EhsWork.Write<Guid>(db, id.ToString(), key, actor, async grants =>
    {
        var inspection = await Load(id);
        if (inspection is null || !await new EhsAccess(db, actor, grants).SeesAllOf(inspection)) return NoInspection;
        return await Step(inspection, version, step);
    });

    private Task<Result<Guid>> ByInspector(Guid id, int version, Guid actor, Func<EhsInspection, Task<Error>> step) => EhsWork.Write<Guid>(db, id.ToString(), PermissionKeys.CanViewOwnEhsWork, actor, async _ =>
    {
        var inspection = await Load(id);
        if (inspection is null || inspection.InspectorId != actor) return NoInspection;
        if (!Working(inspection)) return Over(inspection) ? EhsRecord.Locked : Submitted;
        return await Step(inspection, version, step);
    });

    private async Task<Result<Guid>> Step(EhsInspection inspection, int version, Func<EhsInspection, Task<Error>> step)
    {
        if (inspection.Version != version) return EhsWork.Changed;
        if (await step(inspection) is { } problem) return problem;
        inspection.Version++;
        await db.SaveChangesAsync();
        return inspection.Id;
    }

    private Task<EhsInspection> Load(Guid id) => db.EhsInspections.Include(item => item.Sites).Include(item => item.Questions).AsSplitQuery().FirstOrDefaultAsync(item => item.Id == id);

    private async Task<Error> Problem(EhsInspection inspection, SaveEhsInspectionRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Title) || EhsReports.TooLong(request.Title, 200)) return Error.Validation("Ehs.Title", "Give the inspection a title of 200 characters or fewer.");
        if (EhsReports.TooLong(request.Notes, 4000)) return Error.Validation("Ehs.TooLong", "Keep the notes to 4000 characters or fewer.");
        request.SiteIds = (request.SiteIds ?? []).Distinct().ToList();
        if (request.SiteIds.Count == 0) return Error.Validation("Ehs.Site", "Choose at least one site.");
        var added = request.SiteIds.Where(site => inspection.Sites.All(item => item.SiteId != site)).ToList();
        if (await db.Sites.CountAsync(item => added.Contains(item.Id)) != added.Count) return Error.Validation("Ehs.Site", "Choose the sites from the list.");
        if (Date(request.DueDate) != inspection.DueDate && Date(request.DueDate) < DateTime.UtcNow.Date || request.DueDate == default) return Error.Validation("Ehs.DueDate", "Choose today or a later day as the due date.");
        if (request.InspectorId != inspection.InspectorId && !await EhsActions.CanBeResponsible(db).AnyAsync(user => user.Id == request.InspectorId))
            return Error.Validation("Ehs.Inspector", "Choose somebody who can sign in and may see their own EHS work.");
        return null;
    }

    private void Fill(EhsInspection inspection, SaveEhsInspectionRequest request)
    {
        inspection.Title = request.Title.Trim();
        inspection.Notes = EhsReports.Clean(request.Notes);
        inspection.InspectorId = request.InspectorId;
        inspection.DueDate = Date(request.DueDate);
        var gone = inspection.Sites.Where(item => !request.SiteIds.Contains(item.SiteId)).ToList();
        var now = inspection.Sites.Select(item => item.SiteId).ToList();
        db.EhsInspectionSites.RemoveRange(gone);
        db.EhsInspectionSites.AddRange(request.SiteIds.Where(site => !now.Contains(site)).Select(site => new EhsInspectionSite { Id = Guid.NewGuid(), InspectionId = inspection.Id, SiteId = site }));
    }

    private async Task<List<(string Field, string Value)>> Values(EhsInspection inspection, List<Guid> sites) =>
    [
        ("Title", inspection.Title), ("Sites", await SiteNames(db, sites)), (InspectorChange, await NameOf(inspection.InspectorId)), (DueChange, ShiftRules.Day(inspection.DueDate)), ("Notes", inspection.Notes),
    ];

    internal static async Task<string> SiteNames(ApplicationDbContext db, List<Guid> sites) =>
        string.Join(", ", await db.Sites.IgnoreQueryFilters().Where(item => sites.Contains(item.Id)).OrderBy(item => item.Name).Select(item => item.Name).ToListAsync());

    private async Task<string> NextNumber()
    {
        var prefix = $"INS-{DateTime.UtcNow.Year}-";
        var taken = await db.EhsInspections.IgnoreQueryFilters().Where(item => item.Number.StartsWith(prefix)).Select(item => item.Number).ToListAsync();
        return $"{prefix}{taken.Select(number => int.TryParse(number.AsSpan(prefix.Length), out var last) ? last : 0).DefaultIfEmpty(0).Max() + 1:0000}";
    }

    private Task<string> NameOf(Guid user) => db.Users.IgnoreQueryFilters().Where(item => item.Id == user).Select(item => item.FirstName + " " + item.LastName).FirstOrDefaultAsync();
    private static string Reason(string reason) => EhsReports.TooLong(reason, 1000) ? null : EhsReports.Clean(reason);
    private static DateTime Date(DateOnly day) => day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

    private void Note(EhsInspection inspection, string change, string was, string now, string reason = null, Guid? part = null) =>
        db.EhsHistory.Add(new EhsHistory { Id = Guid.NewGuid(), InspectionId = inspection.Id, PartId = part, Change = change, OldValue = was, NewValue = now, Reason = reason });
}
