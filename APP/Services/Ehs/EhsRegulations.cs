using APP.Services.Authorization;
using APP.Services.Shifts;
using APP.Utils;
using DOMAIN.Entities.Ehs;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Ehs;

/// <summary>The regulations that apply to the company, and the checks of whether they are met.</summary>
public sealed class EhsRegulations(ApplicationDbContext db)
{
    // One answer for "does not exist" and "not yours", so nobody can find out which regulations exist.
    internal static readonly Error NoRegulation = Error.NotFound("Ehs.Regulation", "The regulation was not found.");
    internal static readonly Error Ended = Error.Conflict("Ehs.Ended", "This record has ended, so it can no longer be changed.");
    internal static readonly Error NotEnded = Error.Conflict("Ehs.NotEnded", "This record has not ended.");
    internal static readonly Error NeedsReason = Error.Validation("Ehs.Reason", "Give a reason of 1000 characters or fewer.");

    public Task<Result<Guid>> Add(SaveEhsRegulationRequest request, Guid actor) => EhsWork.Write<Guid>(db, "lists", PermissionKeys.CanCreateEhsRegulation, actor, async _ =>
    {
        var regulation = new EhsRegulation { Id = Guid.NewGuid() };
        if (await Problem(regulation, request) is { } problem) return problem;
        Fill(regulation, request);
        db.EhsRegulations.Add(regulation);
        Note(regulation, "Regulation added", null, $"{regulation.Reference}: {regulation.Title}");
        await db.SaveChangesAsync();
        return regulation.Id;
    });

    public Task<Result<Guid>> Save(Guid id, UpdateEhsRegulationRequest request, Guid actor) => Change(id, PermissionKeys.CanEditEhsRegulation, request.Version, actor, async regulation =>
    {
        if (regulation.EndedAt is not null) return Ended;
        // Choices and references may not change until this is saved.
        await EhsWork.Lock(db, "lists");
        if (await Problem(regulation, request) is { } problem) return problem;
        var moved = request.ResponsibleId != regulation.ResponsibleId;
        var before = await Values(regulation, regulation.Types.Select(item => item.TypeId).ToList(), regulation.Sites.Select(item => item.SiteId).ToList());
        Fill(regulation, request);
        foreach (var ((field, was), (_, now)) in before.Zip(await Values(regulation, request.TypeIds, request.SiteIds)))
            // Two people can have the same name.
            if (was != now || moved && field == PersonChange) Note(regulation, field, was, now);
        return null;
    });

    /// <summary>It no longer applies. It stays readable, nobody is reminded of it, and nobody has to finish its actions any more.</summary>
    public Task<Result<Guid>> End(Guid id, EhsReasonRequest request, Guid actor) => Change(id, PermissionKeys.CanEditEhsRegulation, request.Version, actor, async regulation =>
    {
        if (regulation.EndedAt is not null) return Ended;
        if (Reason(request.Reason) is not { } reason) return NeedsReason;
        regulation.EndedAt = DateTime.UtcNow;
        Note(regulation, "Ended", null, null, reason);
        await EhsActions.CancelWith(db, db.EhsActions.Where(item => item.RegulationId == id));
        return null;
    });

    /// <summary>It applies again. Actions that were cancelled with it stay cancelled.</summary>
    public Task<Result<Guid>> Resume(Guid id, EhsReasonRequest request, Guid actor) => Change(id, PermissionKeys.CanEditEhsRegulation, request.Version, actor, regulation =>
    {
        if (regulation.EndedAt is null) return Task.FromResult(NotEnded);
        if (Reason(request.Reason) is not { } reason) return Task.FromResult(NeedsReason);
        regulation.EndedAt = null;
        Note(regulation, "In force again", null, null, reason);
        return Task.FromResult<Error>(null);
    });

    /// <summary>Records whether it is met. A check is never changed afterwards; a new one follows it.</summary>
    public Task<Result<Guid>> Assess(Guid id, CreateEhsAssessmentRequest request, Guid actor)
    {
        var check = new EhsAssessment { Id = Guid.NewGuid(), RegulationId = id };
        return Change(id, PermissionKeys.CanAssessEhsRegulation, request.Version, actor, regulation =>
        {
            if (regulation.EndedAt is not null) return Task.FromResult(Ended);
            if (Problem(regulation, request) is { } problem) return Task.FromResult(problem);
            (check.Day, check.Result, check.Comment, check.NextCheck) = (Date(request.Day), request.Result, EhsReports.Clean(request.Comment), Date(request.NextCheck));
            db.EhsAssessments.Add(check);
            Note(regulation, "Checked", null, $"{ResultNames[check.Result]}; {ShiftRules.Day(check.Day)}; next check {ShiftRules.Day(check.NextCheck)}");
            return Task.FromResult<Error>(null);
        }, check.Id);
    }

    /// <summary>Deletes a regulation entered by mistake. One with checks, licences or actions can only be ended.</summary>
    public Task<Result<Guid>> Remove(Guid id, int version, Guid actor) => EhsWork.Write<Guid>(db, id.ToString(), PermissionKeys.CanDeleteEhsRegulation, actor, async grants =>
    {
        var regulation = await Load(id);
        if (regulation is null || !grants.Contains(PermissionKeys.CanViewEhsRegulations)) return NoRegulation;
        if (regulation.Version != version) return EhsWork.Changed;
        // A licence that is being put under it holds the same lock.
        await EhsWork.Lock(db, "lists");
        if (await Used(db, id)) return Error.Conflict("Ehs.RegulationUsed", "Checks, licences or actions belong to this regulation. End it instead.");
        db.EhsRegulationTypes.RemoveRange(regulation.Types);
        db.EhsRegulationSites.RemoveRange(regulation.Sites);
        db.EhsRegulations.Remove(regulation);
        await db.SaveChangesAsync();
        // Afterwards, because removing a record takes it out of the new lines that name it.
        Note(regulation, "Regulation deleted", $"{regulation.Reference}: {regulation.Title}", null);
        await db.SaveChangesAsync();
        return id;
    });

    internal static async Task<bool> Used(ApplicationDbContext db, Guid id) => await db.EhsAssessments.AnyAsync(item => item.RegulationId == id)
        || await db.EhsLicences.AnyAsync(item => item.RegulationId == id) || await db.EhsActions.AnyAsync(item => item.RegulationId == id);

    /// <summary>The check that counts: the newest day, and of the same day the one recorded last.</summary>
    internal static EhsAssessment Last(EhsRegulation regulation) => Newest(regulation).FirstOrDefault();
    internal static IEnumerable<EhsAssessment> Newest(EhsRegulation regulation) => regulation.Assessments.OrderByDescending(item => item.Day).ThenByDescending(item => item.CreatedAt);

    /// <summary>Files belong to a check when it is made. They are sent after it, so its own author may add them until the next one.</summary>
    internal static bool TakesFiles(EhsRegulation regulation, EhsAssessment check, Guid actor) => regulation.EndedAt is null && check.CreatedById == actor && Last(regulation).Id == check.Id;

    /// <summary>Whether the company meets it on this day, from the last check and the licences under it.</summary>
    internal static EhsRegulationStatus StatusOf(EhsRegulation regulation, DateTime today) =>
        Expired(regulation, today).Any() ? EhsRegulationStatus.LicenceExpired : Last(regulation)?.Result switch
        {
            null => EhsRegulationStatus.NotChecked,
            EhsAssessmentResult.Met => EhsRegulationStatus.Compliant,
            EhsAssessmentResult.Partly => EhsRegulationStatus.Partly,
            _ => EhsRegulationStatus.NotCompliant,
        };

    internal static IEnumerable<EhsLicence> Expired(EhsRegulation regulation, DateTime today) => regulation.Licences.Where(item => item.EndedAt is null && EhsTerms.Read(item.Terms, today, 0).Status == EhsLicenceStatus.Expired);

    internal static bool CheckDue(EhsRegulation regulation, DateTime today) => regulation.EndedAt is null && Last(regulation)?.NextCheck <= today;

    /// <summary>Who can look after a record: somebody who can sign in and open it, because the warnings lead there.</summary>
    internal static IQueryable<DOMAIN.Entities.Users.User> CanLookAfter(ApplicationDbContext db, string viewKey) => PermissionHolders.Query(db, [viewKey]);

    private async Task<Result<Guid>> Change(Guid id, string key, int version, Guid actor, Func<EhsRegulation, Task<Error>> step, Guid? made = null) => await EhsWork.Write<Guid>(db, id.ToString(), key, actor, async grants =>
    {
        var regulation = await Load(id);
        if (regulation is null || !grants.Contains(PermissionKeys.CanViewEhsRegulations)) return NoRegulation;
        if (regulation.Version != version) return EhsWork.Changed;
        if (await step(regulation) is { } problem) return problem;
        regulation.Version++;
        await db.SaveChangesAsync();
        return made ?? id;
    });

    private Task<EhsRegulation> Load(Guid id) => db.EhsRegulations.Include(item => item.Types).Include(item => item.Sites).Include(item => item.Assessments).AsSplitQuery().FirstOrDefaultAsync(item => item.Id == id);

    private static Error Problem(EhsRegulation regulation, CreateEhsAssessmentRequest request)
    {
        if (!Enum.IsDefined(request.Result)) return Error.Validation("Ehs.Result", "Say whether the regulation is met.");
        if (request.Day == default || Date(request.Day) > DateTime.UtcNow.Date) return Error.Validation("Ehs.Day", "Choose the day of the check, today or earlier.");
        if (Last(regulation) is { } last && Date(request.Day) < last.Day) return Error.Validation("Ehs.Day", $"The last check was on {ShiftRules.Day(last.Day)}. A new one cannot be older.");
        if (request.NextCheck <= request.Day) return Error.Validation("Ehs.NextCheck", "Choose a later day for the next check.");
        if (EhsReports.TooLong(request.Comment, 4000)) return Error.Validation("Ehs.Comment", "Write a comment of 4000 characters or fewer.");
        return request.Result != EhsAssessmentResult.Met && string.IsNullOrWhiteSpace(request.Comment) ? Error.Validation("Ehs.NeedsComment", "Say what is missing.") : null;
    }

    private async Task<Error> Problem(EhsRegulation regulation, SaveEhsRegulationRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Title) || EhsReports.TooLong(request.Title, 200)) return Error.Validation("Ehs.Title", "Give the regulation a title of 200 characters or fewer.");
        if (string.IsNullOrWhiteSpace(request.Reference) || EhsReports.TooLong(request.Reference, 100)) return Error.Validation("Ehs.Reference", "Give the regulation a reference of 100 characters or fewer.");
        if (EhsReports.TooLong(request.Requirements, 4000)) return Error.Validation("Ehs.TooLong", "Keep what it asks to 4000 characters or fewer.");
        if (EhsReports.TooLong(request.Notes, 4000)) return Error.Validation("Ehs.TooLong", "Keep the notes to 4000 characters or fewer.");
        request.TypeIds = (request.TypeIds ?? []).Distinct().ToList();
        if (request.TypeIds.Count == 0 || !await EhsReports.Chosen(db, EhsListKind.RegulationType, request.TypeIds, regulation.Types.Select(item => item.TypeId))) return Error.Validation("Ehs.RegulationType", "Choose at least one type from the list.");
        if (await BodyProblem(db, request.GoverningBodyId, regulation.GoverningBodyId) is { } body) return body;
        request.SiteIds = (request.SiteIds ?? []).Distinct().ToList();
        if (await SiteProblem(db, request.SiteIds, regulation.Sites.Select(item => item.SiteId)) is { } site) return site;
        if (await PersonProblem(db, request.ResponsibleId, regulation.ResponsibleId, PermissionKeys.CanViewEhsRegulations) is { } person) return person;
        var key = EhsSetup.KeyOf(request.Reference);
        return await db.EhsRegulations.AnyAsync(item => item.ReferenceKey == key && item.Id != regulation.Id) ? Error.Conflict("Ehs.ReferenceUsed", "There already is a regulation with that reference.") : null;
    }

    internal static async Task<Error> BodyProblem(ApplicationDbContext db, Guid? body, Guid? already) =>
        body is { } id && !await EhsReports.Chosen(db, EhsListKind.GoverningBody, [id], already is { } kept ? [kept] : []) ? Error.Validation("Ehs.GoverningBody", "Choose a governing body from the list.") : null;

    internal static async Task<Error> SiteProblem(ApplicationDbContext db, List<Guid> sites, IEnumerable<Guid> already)
    {
        var added = sites.Except(already).ToList();
        return await db.Sites.CountAsync(item => added.Contains(item.Id)) == added.Count ? null : Error.Validation("Ehs.Site", "Choose the sites from the list.");
    }

    internal static async Task<Error> PersonProblem(ApplicationDbContext db, Guid person, Guid already, string viewKey) =>
        person != already && !await CanLookAfter(db, viewKey).AnyAsync(user => user.Id == person) || person == Guid.Empty ? Error.Validation("Ehs.Responsible", "Choose somebody who can sign in and may open this record.") : null;

    private void Fill(EhsRegulation regulation, SaveEhsRegulationRequest request)
    {
        regulation.Title = request.Title.Trim();
        regulation.Reference = request.Reference.Trim();
        regulation.ReferenceKey = EhsSetup.KeyOf(request.Reference);
        regulation.GoverningBodyId = request.GoverningBodyId;
        regulation.Requirements = EhsReports.Clean(request.Requirements);
        regulation.ResponsibleId = request.ResponsibleId;
        regulation.Notes = EhsReports.Clean(request.Notes);
        var (types, sites) = (regulation.Types.ToList(), regulation.Sites.ToList());
        db.EhsRegulationTypes.RemoveRange(types.Where(item => !request.TypeIds.Contains(item.TypeId)));
        db.EhsRegulationTypes.AddRange(request.TypeIds.Except(types.Select(item => item.TypeId)).Select(type => new EhsRegulationType { Id = Guid.NewGuid(), RegulationId = regulation.Id, TypeId = type }));
        db.EhsRegulationSites.RemoveRange(sites.Where(item => !request.SiteIds.Contains(item.SiteId)));
        db.EhsRegulationSites.AddRange(request.SiteIds.Except(sites.Select(item => item.SiteId)).Select(site => new EhsRegulationSite { Id = Guid.NewGuid(), RegulationId = regulation.Id, SiteId = site }));
    }

    internal const string PersonChange = "Looked after by";

    private async Task<List<(string Field, string Value)>> Values(EhsRegulation regulation, List<Guid> types, List<Guid> sites) =>
    [
        ("Title", regulation.Title), ("Reference", regulation.Reference), ("Types", await EhsReports.Names(db, types)), ("Governing body", await NameOfItem(db, regulation.GoverningBodyId)),
        ("What it asks", regulation.Requirements), ("Sites", await SiteNames(db, sites)), (PersonChange, await NameOf(db, regulation.ResponsibleId)), ("Notes", regulation.Notes),
    ];

    internal static async Task<string> SiteNames(ApplicationDbContext db, List<Guid> sites) => sites.Count == 0 ? "All sites" : await EhsInspections.SiteNames(db, sites);
    internal static async Task<string> NameOfItem(ApplicationDbContext db, Guid? id) => id is { } value ? await EhsReports.Names(db, [value]) : null;
    internal static Task<string> NameOf(ApplicationDbContext db, Guid user) => db.Users.IgnoreQueryFilters().Where(item => item.Id == user).Select(item => item.FirstName + " " + item.LastName).FirstOrDefaultAsync();
    internal static string Reason(string reason) => EhsReports.TooLong(reason, 1000) ? null : EhsReports.Clean(reason);
    internal static DateTime Date(DateOnly day) => day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
    private static readonly Dictionary<EhsAssessmentResult, string> ResultNames = new() { [EhsAssessmentResult.Met] = "Meets it", [EhsAssessmentResult.Partly] = "Partly", [EhsAssessmentResult.NotMet] = "Does not meet it" };

    private void Note(EhsRegulation regulation, string change, string was, string now, string reason = null) =>
        db.EhsHistory.Add(new EhsHistory { Id = Guid.NewGuid(), RegulationId = regulation.Id, Change = change, OldValue = was, NewValue = now, Reason = reason });
}
