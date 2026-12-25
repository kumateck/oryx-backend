using APP.Services.Authorization;
using APP.Services.Shifts;
using APP.Utils;
using DOMAIN.Entities.Ehs;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Ehs;

/// <summary>
/// Actions on a report, an inspection, an audit, a regulation or a licence. The EHS team gives, changes, checks and cancels them; only the responsible person starts and finishes one.
/// Every change locks that record, so that an action cannot change while somebody closes the record it belongs to.
/// </summary>
public sealed class EhsActions(ApplicationDbContext db)
{
    // One answer for "does not exist" and "not yours", so nobody can find out which actions exist.
    internal static readonly Error NoAction = Error.NotFound("Ehs.Action", "The action was not found.");
    private static readonly Error Locked = Error.Conflict("Ehs.Locked", "This action is no longer open for changes.");
    private static readonly Error NoRecord = Error.Forbidden("Ehs.Record", "Only somebody who may see the record behind this action can do that.");
    private static readonly Error NotYours = Error.Forbidden("Ehs.NotYours", "Only the responsible person can do that.");
    private static readonly Error OwnAction = Error.Forbidden("Ehs.OwnAction", "Somebody else must check your action.");
    private static readonly Error NeedsReason = Error.Validation("Ehs.Reason", "Give a reason of 1000 characters or fewer.");

    /// <summary>The change recorded when an action goes back to the responsible person.</summary>
    private const string ReturnedChange = "Action returned", PersonChange = "Action responsible person";
    internal const string FindingChange = "Action finding";

    public Task<Result<Guid>> Give(CreateEhsActionRequest request, Guid actor) => EhsWork.Write<Guid>(db, (request.ReportId ?? request.InspectionId ?? request.RegulationId ?? request.LicenceId).ToString(), PermissionKeys.CanCreateEhsAction, actor, async grants =>
    {
        var record = await EhsRecord.Load(db, request.ReportId, request.InspectionId, request.RegulationId, request.LicenceId);
        if (record is null || !await record.SeenBy(new EhsAccess(db, actor, grants))) return EhsReports.NoReport;
        if (record.Closed() is { } closed) return closed;
        var action = new EhsAction { Id = Guid.NewGuid(), ReportId = record.ReportId, Report = record.Report, InspectionId = record.InspectionId, Inspection = record.Inspection,
            RegulationId = record.RegulationId, Regulation = record.Regulation, LicenceId = record.LicenceId, Licence = record.Licence };
        if (await Problem(action, request) is { } problem) return problem;
        await EhsWork.Lock(db, "numbers");
        Fill(action, request);
        action.Number = await NextNumber();
        db.EhsActions.Add(action);
        Note(action, "Action given", null, $"{action.Title}; {await NameOf(action.ResponsibleId)}; {Day(action.DueDate)}");
        EhsAlerts.Assigned(db, action, actor);
        await db.SaveChangesAsync();
        return action.Id;
    });

    /// <summary>Changes an action somebody still works on. Another person or due date needs a reason.</summary>
    public Task<Result<Guid>> Save(Guid id, UpdateEhsActionRequest request, Guid actor) => ByTeam(id, PermissionKeys.CanEditEhsAction, request.Version, actor, async action =>
    {
        if (!Working(action)) return action.Status == EhsActionStatus.Done ? Error.Conflict("Ehs.Done", "This action is done. Return it first, then change it.") : Locked;
        if (await Problem(action, request) is { } problem) return problem;
        var moved = request.ResponsibleId != action.ResponsibleId;
        var reason = moved || Date(request.DueDate) != action.DueDate ? EhsReports.Clean(request.Reason) : null;
        if ((moved || Date(request.DueDate) != action.DueDate) && (reason is null || EhsReports.TooLong(reason, 1000))) return NeedsReason;
        var before = await Values(action);
        Fill(action, request);
        foreach (var ((field, was), (_, now)) in before.Zip(await Values(action)))
            // Two people can have the same name.
            if (was != now || moved && field == PersonChange) Note(action, field, was, now, field is PersonChange or DueChange ? reason : null);
        if (!moved) return null;
        // The new person has not started yet.
        action.Status = EhsActionStatus.Open;
        EhsAlerts.Assigned(db, action, actor);
        return null;
    });

    public Task<Result<Guid>> Start(Guid id, int version, Guid actor) => ByResponsible(id, version, actor, action =>
    {
        if (action.Status != EhsActionStatus.Open) return Fails(Error.Conflict("Ehs.Started", "This action was already started."));
        action.Status = EhsActionStatus.InProgress;
        Note(action, "Action started", null, null);
        return Fine;
    });

    /// <summary>The responsible person says it is finished, with a comment or file. By the rules it is then checked, or closed at once.</summary>
    public Task<Result<Guid>> Finish(Guid id, FinishEhsActionRequest request, Guid actor) => ByResponsible(id, request.Version, actor, async action =>
    {
        if (!Working(action)) return Locked;
        if (EhsReports.TooLong(request.Comment, 4000)) return CommentLength;
        if (string.IsNullOrWhiteSpace(request.Comment) && !await HasEvidence(action)) return Error.Validation("Ehs.Evidence", "Say what you did, or add a file.");
        if (!string.IsNullOrWhiteSpace(request.Comment)) AddComment(action, request.Comment);
        action.Status = EhsActionStatus.Done;
        action.DoneAt = DateTime.UtcNow;
        Note(action, "Action done", null, null);
        if (!(await EhsSetup.Rules(db)).ActionsAreChecked) Accept(action, actor);
        return null;
    });

    public Task<Result<Guid>> Close(Guid id, int version, Guid actor) => ByTeam(id, PermissionKeys.CanCloseEhsAction, version, actor, async action =>
    {
        if (await CannotCheck(action, actor) is { } refused) return refused;
        Accept(action, actor);
        return null;
    });

    public Task<Result<Guid>> Return(Guid id, EhsReasonRequest request, Guid actor) => ByTeam(id, PermissionKeys.CanCloseEhsAction, request.Version, actor, async action =>
    {
        if (await CannotCheck(action, actor) is { } refused) return refused;
        if (Reason(request) is not { } reason) return NeedsReason;
        action.Status = EhsActionStatus.InProgress;
        action.DoneAt = null;
        Note(action, ReturnedChange, null, null, reason);
        EhsAlerts.Returned(db, action, actor);
        return null;
    });

    public Task<Result<Guid>> Cancel(Guid id, EhsReasonRequest request, Guid actor) => ByTeam(id, PermissionKeys.CanCancelEhsAction, request.Version, actor, action =>
    {
        if (Over(action)) return Fails(Locked);
        if (Reason(request) is not { } reason) return Fails(NeedsReason);
        action.Status = EhsActionStatus.Cancelled;
        Note(action, "Action cancelled", null, null, reason);
        return Fine;
    });

    /// <summary>A comment overwrites nothing, so it needs no version and does not disturb somebody who changes the action.</summary>
    public Task<Result<Guid>> CommentOwn(Guid id, AddEhsCommentRequest request, Guid actor) => Change(id, PermissionKeys.CanViewOwnEhsWork, actor, true, action => Comment(action, request, Working(action)));

    public Task<Result<Guid>> CommentTeam(Guid id, AddEhsCommentRequest request, Guid actor) => Change(id, PermissionKeys.CanEditEhsAction, actor, false, action => Comment(action, request, !Over(action)));

    /// <summary>Whether this person may close or return an action: never their own, while the rules ask for a second person.</summary>
    internal static bool MayCheck(EhsAction action, EhsRules rules, Guid actor) => !rules.ActionsAreChecked || action.ResponsibleId != actor;

    internal static bool Working(EhsAction action) => action.Status is EhsActionStatus.Open or EhsActionStatus.InProgress;
    internal static bool Over(EhsAction action) => action.Status is EhsActionStatus.Closed or EhsActionStatus.Cancelled;

    /// <summary>Users who can be given an action: they can sign in and may open their own EHS work.</summary>
    internal static IQueryable<DOMAIN.Entities.Users.User> CanBeResponsible(ApplicationDbContext db) => PermissionHolders.Query(db, [PermissionKeys.CanViewOwnEhsWork]);

    private async Task<Error> CannotCheck(EhsAction action, Guid actor) => action.Status != EhsActionStatus.Done ? Error.Conflict("Ehs.NotDone", "This action is not waiting to be checked.")
        : MayCheck(action, await EhsSetup.Rules(db), actor) ? null : OwnAction;

    private void Accept(EhsAction action, Guid actor)
    {
        action.Status = EhsActionStatus.Closed;
        action.ClosedAt = DateTime.UtcNow;
        action.ClosedById = actor;
        Note(action, "Action closed", null, null);
    }

    private static readonly Error CommentLength = Error.Validation("Ehs.Comment", "Write a comment of 4000 characters or fewer.");

    private Task<Result<Guid>> Comment(EhsAction action, AddEhsCommentRequest request, bool open)
    {
        if (!open) return Task.FromResult<Result<Guid>>(Locked);
        if (string.IsNullOrWhiteSpace(request.Text) || EhsReports.TooLong(request.Text, 4000)) return Task.FromResult<Result<Guid>>(CommentLength);
        return Task.FromResult<Result<Guid>>(AddComment(action, request.Text));
    }

    private Guid AddComment(EhsAction action, string text)
    {
        var comment = new EhsComment { Id = Guid.NewGuid(), ActionId = action.Id, Text = text.Trim() };
        db.EhsComments.Add(comment);
        // The comment itself is on the action's page; the history says only that there is one.
        Note(action, "Comment added", null, null);
        return comment.Id;
    }

    /// <summary>A comment or file by the responsible person, added since the action was last returned.</summary>
    private async Task<bool> HasEvidence(EhsAction action)
    {
        var since = await db.EhsHistory.Where(item => item.PartId == action.Id && item.Change == ReturnedChange).MaxAsync(item => (DateTime?)item.CreatedAt) ?? DateTime.UnixEpoch;
        return await db.EhsComments.AnyAsync(item => item.ActionId == action.Id && item.CreatedById == action.ResponsibleId && item.CreatedAt > since)
            || await db.EhsFiles.AnyAsync(item => item.ActionId == action.Id && item.CreatedById == action.ResponsibleId && item.CreatedAt > since);
    }

    private static string Reason(EhsReasonRequest request) => EhsReports.TooLong(request.Reason, 1000) ? null : EhsReports.Clean(request.Reason);
    private static readonly Task<Error> Fine = Task.FromResult<Error>(null);
    private static Task<Error> Fails(Error error) => Task.FromResult(error);

    private Task<Result<Guid>> ByTeam(Guid id, string key, int version, Guid actor, Func<EhsAction, Task<Error>> step) => Change(id, key, actor, false, action => Step(action, version, step));
    private Task<Result<Guid>> ByResponsible(Guid id, int version, Guid actor, Func<EhsAction, Task<Error>> step) => Change(id, PermissionKeys.CanViewOwnEhsWork, actor, true, action => Step(action, version, step));

    private static async Task<Result<Guid>> Step(EhsAction action, int version, Func<EhsAction, Task<Error>> step)
    {
        if (action.Version != version) return EhsWork.Changed;
        if (await step(action) is { } problem) return problem;
        action.Version++;
        return action.Id;
    }

    private async Task<Result<Guid>> Change(Guid id, string key, Guid actor, bool own, Func<EhsAction, Task<Result<Guid>>> change)
    {
        // An action never moves to another record, so this may be read before the lock.
        var recordId = await db.EhsActions.Where(item => item.Id == id).Select(item => item.ReportId ?? item.InspectionId ?? item.RegulationId ?? item.LicenceId).FirstOrDefaultAsync() ?? Guid.Empty;
        return await EhsWork.Write<Guid>(db, recordId.ToString(), key, actor, async grants =>
        {
            var access = new EhsAccess(db, actor, grants);
            var action = await WithRecord(db.EhsActions).FirstOrDefaultAsync(item => item.Id == id);
            if (action is null || !await access.Sees(action)) return NoAction;
            if (own && action.ResponsibleId != actor) return NotYours;
            var record = EhsRecord.Of(action);
            if (!own && !await record.SeenBy(access)) return NoRecord;
            if (record.Closed() is not null) return Locked;
            var changed = await change(action);
            if (changed.IsSuccess) await db.SaveChangesAsync();
            return changed;
        });
    }

    /// <summary>With the record behind each action and its sites, which every check of what somebody may see needs.</summary>
    internal static IQueryable<EhsAction> WithRecord(IQueryable<EhsAction> actions) => actions.Include(item => item.Report).ThenInclude(item => item.Site).Include(item => item.Inspection).ThenInclude(item => item.Sites).ThenInclude(item => item.Site)
        .Include(item => item.Regulation).ThenInclude(item => item.Sites).ThenInclude(item => item.Site).Include(item => item.Licence).ThenInclude(item => item.Sites).ThenInclude(item => item.Site).AsSplitQuery();

    /// <summary>Nobody has to finish what follows from a regulation or licence that ended. Used while that record is locked.</summary>
    internal static async Task CancelWith(ApplicationDbContext db, IQueryable<EhsAction> actions)
    {
        foreach (var action in await actions.Where(item => item.Status != EhsActionStatus.Closed && item.Status != EhsActionStatus.Cancelled).ToListAsync())
        {
            action.Status = EhsActionStatus.Cancelled;
            action.Version++;
            db.EhsHistory.Add(new EhsHistory { Id = Guid.NewGuid(), RegulationId = action.RegulationId, LicenceId = action.LicenceId, PartId = action.Id, Change = "Action cancelled", Reason = "The record it belongs to was ended." });
        }
    }

    private async Task<Error> Problem(EhsAction action, SaveEhsActionRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Title) || EhsReports.TooLong(request.Title, 200)) return Error.Validation("Ehs.Title", "Say in 200 characters or fewer what must be done.");
        if (EhsReports.TooLong(request.Description, 4000)) return Error.Validation("Ehs.Details", "Keep the description to 4000 characters or fewer.");
        if (request.FindingId is { } finding && !await db.EhsFindings.AnyAsync(item => item.Id == finding && item.ReportId == action.ReportId && item.InspectionId == action.InspectionId)) return Error.Validation("Ehs.Finding", "Choose one of the findings of this record.");
        if ((action.DueDate == default || Date(request.DueDate) != action.DueDate) && Date(request.DueDate) < DateTime.UtcNow.Date) return Error.Validation("Ehs.DueDate", "Choose today or a later day as the due date.");
        if (request.ResponsibleId != action.ResponsibleId && !await CanBeResponsible(db).AnyAsync(user => user.Id == request.ResponsibleId))
            return Error.Validation("Ehs.Responsible", "Choose somebody who can sign in and may see their own EHS work.");
        if (request.ResponsibleId != action.ResponsibleId && action.Inspection is { } inspection && (await EhsInspections.NotResponsible(db, inspection)).Contains(request.ResponsibleId))
            return Error.Validation("Ehs.Auditor", "Somebody who audits cannot be responsible for an action from their own audit.");
        return null;
    }

    private static void Fill(EhsAction action, SaveEhsActionRequest request)
    {
        action.Title = request.Title.Trim();
        action.Description = EhsReports.Clean(request.Description);
        action.FindingId = request.FindingId;
        action.ResponsibleId = request.ResponsibleId;
        action.DueDate = Date(request.DueDate);
    }

    private const string DueChange = "Action due date";

    private async Task<List<(string Field, string Value)>> Values(EhsAction action) =>
    [
        ("Action title", action.Title), ("Action description", action.Description),
        (FindingChange, action.FindingId is null ? null : await db.EhsFindings.IgnoreQueryFilters().Where(item => item.Id == action.FindingId).Select(item => item.Title).FirstOrDefaultAsync()),
        (PersonChange, await NameOf(action.ResponsibleId)), (DueChange, Day(action.DueDate)),
    ];

    private async Task<string> NextNumber()
    {
        var prefix = $"ACT-{DateTime.UtcNow.Year}-";
        var taken = await db.EhsActions.IgnoreQueryFilters().Where(item => item.Number.StartsWith(prefix)).Select(item => item.Number).ToListAsync();
        return $"{prefix}{taken.Select(number => int.TryParse(number.AsSpan(prefix.Length), out var last) ? last : 0).DefaultIfEmpty(0).Max() + 1:0000}";
    }

    private Task<string> NameOf(Guid user) => db.Users.IgnoreQueryFilters().Where(item => item.Id == user).Select(item => item.FirstName + " " + item.LastName).FirstOrDefaultAsync();
    private static string Day(DateTime date) => ShiftRules.Day(date);
    private static DateTime Date(DateOnly day) => day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

    private void Note(EhsAction action, string change, string was, string now, string reason = null) =>
        db.EhsHistory.Add(new EhsHistory { Id = Guid.NewGuid(), ReportId = action.ReportId, InspectionId = action.InspectionId, RegulationId = action.RegulationId, LicenceId = action.LicenceId, PartId = action.Id, Change = change, OldValue = was, NewValue = now, Reason = reason });
}
