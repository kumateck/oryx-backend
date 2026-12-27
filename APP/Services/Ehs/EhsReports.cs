using System.Globalization;
using APP.Utils;
using DOMAIN.Entities.Ehs;
using DOMAIN.Entities.Employees;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Ehs;

/// <summary>Incidents and observations: anybody reports one on a short page, and the EHS team completes it.</summary>
public sealed partial class EhsReports(ApplicationDbContext db)
{
    // One answer for "does not exist" and "not yours", so nobody can find out which records exist.
    internal static readonly Error NoReport = Error.NotFound("Ehs.Record", "The record was not found.");
    private static readonly Error NotOpen = Error.Conflict("Ehs.Locked", "This record is no longer open for changes.");
    private static readonly Error NotStarted = Error.Conflict("Ehs.NotStarted", "Start on this report first. The reporter can still correct it until then.");
    private static readonly Error IsIncident = Error.Validation("Ehs.Hurt", "Somebody was hurt, so this must be an incident and not an observation.");

    internal static string ReportKey(EhsReportKind kind) => kind == EhsReportKind.Incident ? PermissionKeys.CanReportIncident : PermissionKeys.CanReportObservation;
    internal static string EditKey(EhsReportKind kind) => kind == EhsReportKind.Incident ? PermissionKeys.CanEditIncident : PermissionKeys.CanEditObservation;
    internal static string RecordKey(EhsReportKind kind) => kind == EhsReportKind.Incident ? PermissionKeys.CanRecordIncident : PermissionKeys.CanRecordObservation;

    public Task<Result<Guid>> Report(EhsReportKind kind, ReportEhsRequest request, Guid actor) => EhsWork.Write<Guid>(db, "numbers", ReportKey(kind), actor, async _ =>
    {
        if (await Problem(kind, request, null) is { } problem) return problem;
        var report = new EhsReport { Id = Guid.NewGuid(), Kind = kind, Number = await NextNumber(kind), ReportedById = actor };
        Fill(report, request);
        db.EhsReports.Add(report);
        Note(report, "Reported", null, null);
        await EhsAlerts.Reported(db, report, actor);
        await db.SaveChangesAsync();
        return report.Id;
    });

    /// <summary>The EHS team records an incident or observation itself. It starts in progress, because nobody has to take it on first.</summary>
    public Task<Result<Guid>> Record(EhsReportKind kind, RecordEhsReportRequest request, Guid actor) => EhsWork.Write<Guid>(db, "lists", RecordKey(kind), actor, async grants =>
    {
        // A team key covers the people below somebody and never the person themself, who could then not go on with it.
        if (!grants.Contains(EhsAccess.AllKey(kind))) return EhsWork.Refused(EhsAccess.AllKey(kind));
        if (await ForWhom(request.ReportedForId, request.ReportedForName, null) is { } unknown) return unknown;
        if (request.TypeIds is not { Count: > 0 }) return Error.Validation("Ehs.Type", "Choose at least one type.");
        if (kind == EhsReportKind.Incident && request.SeverityId is null) return Error.Validation("Ehs.Severity", "Choose the severity.");
        var report = new EhsReport { Id = Guid.NewGuid(), Kind = kind, ReportedById = actor, Status = EhsReportStatus.InProgress, ReportedForId = request.ReportedForId, ReportedForName = request.ReportedForId is null ? Clean(request.ReportedForName) : null };
        if (await Complete(report, request, true) is { } problem) return problem;
        await EhsWork.Lock(db, "numbers");
        report.Number = await NextNumber(kind);
        db.EhsReports.Add(report);
        Note(report, RecordedChange, null, null);
        await EhsAlerts.Reported(db, report, actor);
        await db.SaveChangesAsync();
        return report.Id;
    });

    /// <summary>The reporter corrects their own report, until the EHS team starts on it.</summary>
    public Task<Result<Guid>> CorrectOwn(EhsReportKind kind, Guid id, ReportEhsRequest request, Guid actor) => EhsWork.Write<Guid>(db, id.ToString(), ReportKey(kind), actor, async _ =>
    {
        var report = await db.EhsReports.Include(item => item.Site).FirstOrDefaultAsync(item => item.Id == id && item.Kind == kind && item.ReportedById == actor);
        if (report is null) return NoReport;
        if (report.Status != EhsReportStatus.Reported) return Error.Conflict("Ehs.Locked", "The EHS team has started on this report, so you can no longer change it.");
        if (report.Version != request.Version) return EhsWork.Changed;
        if (await Problem(kind, request, report) is { } problem) return problem;
        var before = await Values(report);
        var urgent = EhsAlerts.Urgent(report);
        Fill(report, request);
        await Compare(report, before);
        // The first alert did not say that it is urgent.
        if (!urgent && EhsAlerts.Urgent(report)) await EhsAlerts.Reported(db, report, actor);
        return await Saved(report);
    });

    /// <summary>The EHS team takes a report on. From now on they change it, and the reporter only follows it.</summary>
    public Task<Result<Guid>> Start(EhsReportKind kind, Guid id, int version, Guid actor) => Change(kind, id, EditKey(kind), version, actor, (report, _) =>
    {
        if (report.Status != EhsReportStatus.Reported) return Fails(Error.Conflict("Ehs.Started", "Somebody already started on this report."));
        report.Status = EhsReportStatus.InProgress;
        Note(report, StartedChange, null, null);
        return Fine;
    });

    public Task<Result<Guid>> Save(EhsReportKind kind, Guid id, SaveEhsReportRequest request, Guid actor) => Change(kind, id, EditKey(kind), request.Version, actor, async (report, _) =>
    {
        if (Closed(report) is { } closed) return closed;
        var before = await Values(report);
        if (await Complete(report, request, false) is { } problem) return problem;
        await Compare(report, before);
        return null;
    });

    /// <summary>Checks what the EHS team filled in and puts it into the report. Nothing is changed when something is wrong.</summary>
    private async Task<Error> Complete(EhsReport report, SaveEhsReportRequest request, bool added)
    {
        var (kind, id) = (report.Kind, report.Id);
        if (await Basics(kind, request.Title, request.Details, request.HappenedAt, request.SiteId, request.ExactPlace, request.SomebodyHurt, added ? null : report) is { } problem) return problem;
        if (TooLong(request.RootCause, 4000) || TooLong(request.Notes, 4000)) return Error.Validation("Ehs.TooLong", "Keep the root cause and the notes to 4000 characters each.");
        if (!Enum.IsDefined(request.WorkRelated)) return Error.Validation("Ehs.WorkRelated", "Choose whether it is work related.");
        if (kind == EhsReportKind.Observation && (request.SeverityId is not null || request.WorkRelated != EhsWorkRelated.NotYetKnown))
            return Error.Validation("Ehs.Observation", "Only an incident has a severity and is marked as work related.");
        if (request.DepartmentId is { } department && department != report.DepartmentId && !await db.Departments.AnyAsync(item => item.Id == department))
            return Error.Validation("Ehs.Department", "Choose a department from the list.");
        if (!request.SomebodyHurt && await db.EhsPeople.AnyAsync(item => item.ReportId == id && (item.Fatal || item.Outcome != EhsInjuryOutcome.NotClassified || item.Injuries.Count > 0)))
            return Error.Validation("Ehs.Hurt", "Injuries are recorded for this incident, so somebody was hurt.");
        // The main site is never also another site, not even after the two were exchanged.
        var sites = (request.OtherSiteIds ?? report.OtherSites.Select(item => item.SiteId)).Distinct().Where(site => site != request.SiteId).ToList();
        var newSites = sites.Where(site => report.OtherSites.All(item => item.SiteId != site)).ToList();
        if (await db.Sites.CountAsync(item => newSites.Contains(item.Id)) != newSites.Count) return Error.Validation("Ehs.Site", "Choose the other sites from the list.");

        // A choice must not be deleted while it is given to this report.
        await EhsWork.Lock(db, "lists");
        var types = (request.TypeIds ?? []).Distinct().ToList();
        var typeKind = kind == EhsReportKind.Incident ? EhsListKind.IncidentType : EhsListKind.ObservationType;
        if (!await Chosen(typeKind, types, report.Types.Select(item => item.TypeId))) return Error.Validation("Ehs.Type", "Choose the types from the list.");
        if (request.SeverityId is { } severity && !await Chosen(EhsListKind.Severity, [severity], report.SeverityId is { } old ? [old] : [])) return Error.Validation("Ehs.Severity", "Choose a severity from the list.");

        Fill(report, request.Title, request.Details, request.HappenedAt, request.SiteId, request.ExactPlace, request.SomebodyHurt, request.StillDangerous);
        report.DepartmentId = request.DepartmentId;
        report.SeverityId = request.SeverityId;
        report.WorkRelated = request.WorkRelated;
        report.RootCause = Clean(request.RootCause);
        report.Notes = Clean(request.Notes);
        var removed = report.Types.Where(item => !types.Contains(item.TypeId)).ToList();
        db.EhsReportTypes.RemoveRange(removed);
        report.Types.RemoveAll(removed.Contains);
        db.EhsReportTypes.AddRange(types.Where(type => report.Types.All(item => item.TypeId != type)).ToList().Select(type => new EhsReportType { Id = Guid.NewGuid(), ReportId = id, TypeId = type }));
        var gone = report.OtherSites.Where(item => !sites.Contains(item.SiteId)).ToList();
        db.EhsReportSites.RemoveRange(gone);
        report.OtherSites.RemoveAll(gone.Contains);
        db.EhsReportSites.AddRange(newSites.Select(site => new EhsReportSite { Id = Guid.NewGuid(), ReportId = id, SiteId = site }));
        return null;
    }

    /// <summary>An observation in which somebody was hurt is an incident. It gets an incident number; the old one stays in its history.</summary>
    public Task<Result<Guid>> MakeIncident(Guid id, int version, Guid actor) => Change(EhsReportKind.Observation, id, PermissionKeys.CanEditObservation, version, actor, async (report, access) =>
    {
        if (!access.Holds(PermissionKeys.CanEditIncident)) return EhsWork.Refused(PermissionKeys.CanEditIncident);
        if (Closed(report) is { } closed) return closed;
        await EhsWork.Lock(db, "numbers");
        var old = report.Number;
        // Its types come from the other list, so they are chosen again.
        if (report.Types.Count > 0)
        {
            var ids = report.Types.Select(item => item.TypeId).ToList();
            Note(report, "Types", await Names(ids), null);
            db.EhsReportTypes.RemoveRange(report.Types);
        }
        // In an incident, who was involved is private. The lines written while it was an observation name the same people, so they become private too.
        foreach (var line in await db.EhsHistory.Where(item => item.ReportId == id && !item.Private && item.Change.StartsWith("Person ")).ToListAsync()) line.Private = true;
        report.Kind = EhsReportKind.Incident;
        report.Number = await NextNumber(EhsReportKind.Incident);
        Note(report, NumberChange, old, report.Number);
        await EhsAlerts.Reported(db, report, access.Actor);
        return null;
    });

    private const string NumberChange = "Number";
    internal const string StartedChange = "Started", RecordedChange = "Recorded";
    private static readonly Task<Error> Fine = Task.FromResult<Error>(null);
    private static Task<Error> Fails(Error error) => Task.FromResult(error);

    /// <summary>One change by the EHS team: locked, seen by this person, and not changed by somebody else since it was read.</summary>
    private Task<Result<Guid>> Change(EhsReportKind kind, Guid id, string key, int version, Guid actor, Func<EhsReport, EhsAccess, Task<Error>> change) => EhsWork.Write<Guid>(db, id.ToString(), key, actor, async grants =>
    {
        var access = new EhsAccess(db, actor, grants);
        var report = await db.EhsReports.Include(item => item.Types).Include(item => item.OtherSites).AsSplitQuery().FirstOrDefaultAsync(item => item.Id == id && item.Kind == kind);
        if (report is null || !await access.SeesAllOf(report)) return NoReport;
        if (report.Version != version) return EhsWork.Changed;
        return await change(report, access) is { } problem ? problem : await Saved(report);
    });

    private async Task<Result<Guid>> Saved(EhsReport report)
    {
        report.Version++;
        await db.SaveChangesAsync();
        return report.Id;
    }

    internal static Error Closed(EhsReport report) => report.Status switch { EhsReportStatus.InProgress => null, EhsReportStatus.Reported => NotStarted, _ => NotOpen };

    private async Task<string> NextNumber(EhsReportKind kind)
    {
        var prefix = $"{(kind == EhsReportKind.Incident ? "INC" : "OBS")}-{DateTime.UtcNow.Year}-";
        var taken = await db.EhsReports.IgnoreQueryFilters().Where(item => item.Number.StartsWith(prefix)).Select(item => item.Number).ToListAsync();
        // The number of an observation that became an incident is not given to another one.
        taken.AddRange(await db.EhsHistory.IgnoreQueryFilters().Where(item => item.Change == NumberChange && item.OldValue.StartsWith(prefix)).Select(item => item.OldValue).ToListAsync());
        return $"{prefix}{taken.Select(number => int.TryParse(number.AsSpan(prefix.Length), out var last) ? last : 0).DefaultIfEmpty(0).Max() + 1:0000}";
    }

    private async Task<Error> Problem(EhsReportKind kind, ReportEhsRequest request, EhsReport report)
    {
        if (await Basics(kind, request.Title, request.Details, request.HappenedAt, request.SiteId, request.ExactPlace, request.SomebodyHurt, report) is { } problem) return problem;
        return await ForWhom(request.ReportedForId, request.ReportedForName, report);
    }

    private async Task<Error> ForWhom(Guid? employee, string name, EhsReport report)
    {
        if (TooLong(name, 200)) return Error.Validation("Ehs.ReportedFor", "Keep the name to 200 characters or fewer.");
        return employee is { } person && person != report?.ReportedForId && !await WorksHere(person) ? Error.Validation("Ehs.ReportedFor", "Choose a colleague from the list, or type the name.") : null;
    }

    private async Task<Error> Basics(EhsReportKind kind, string title, string details, DateTime happenedAt, Guid siteId, string exactPlace, bool hurt, EhsReport report)
    {
        if (string.IsNullOrWhiteSpace(title) || TooLong(title, 200)) return Error.Validation("Ehs.Title", "Say in a few words what happened, in 200 characters or fewer.");
        if (string.IsNullOrWhiteSpace(details) || TooLong(details, 4000)) return Error.Validation("Ehs.Details", "Describe what happened, in 4000 characters or fewer.");
        if (TooLong(exactPlace, 300)) return Error.Validation("Ehs.Place", "Keep the exact place to 300 characters or fewer.");
        // A little room, because the clock of a computer may be ahead.
        if (Utc(happenedAt) > DateTime.UtcNow.AddMinutes(5) || happenedAt.Year < 2000) return Error.Validation("Ehs.HappenedAt", "Enter when it happened. That cannot be in the future.");
        if (siteId != report?.SiteId && !await db.Sites.AnyAsync(item => item.Id == siteId)) return Error.Validation("Ehs.Site", "Choose a site from the list.");
        return kind == EhsReportKind.Observation && hurt ? IsIncident : null;
    }

    private Task<bool> WorksHere(Guid employee) => db.Employees.AnyAsync(item => item.Id == employee && item.Status == EmployeeStatus.Active);

    /// <summary>Whether all of these are choices of the list. One that is switched off counts only where it was already chosen.</summary>
    private Task<bool> Chosen(EhsListKind kind, List<Guid> ids, IEnumerable<Guid> already) => Chosen(db, kind, ids, already);

    internal static async Task<bool> Chosen(ApplicationDbContext db, EhsListKind kind, List<Guid> ids, IEnumerable<Guid> already)
    {
        var kept = already.ToList();
        return await db.EhsListItems.CountAsync(item => item.Kind == kind && ids.Contains(item.Id) && (item.Active || kept.Contains(item.Id))) == ids.Count;
    }

    private static void Fill(EhsReport report, ReportEhsRequest request)
    {
        Fill(report, request.Title, request.Details, request.HappenedAt, request.SiteId, request.ExactPlace, request.SomebodyHurt, request.StillDangerous);
        report.ReportedForId = request.ReportedForId;
        report.ReportedForName = request.ReportedForId is null ? Clean(request.ReportedForName) : null;
    }

    private static void Fill(EhsReport report, string title, string details, DateTime happenedAt, Guid siteId, string exactPlace, bool hurt, bool dangerous)
    {
        report.Title = title.Trim();
        report.Details = details.Trim();
        report.HappenedAt = Utc(happenedAt);
        report.SiteId = siteId;
        report.ExactPlace = Clean(exactPlace);
        report.SomebodyHurt = hurt;
        report.StillDangerous = dangerous;
    }

    /// <summary>What the history shows of a report, by the name of each field.</summary>
    private async Task<List<(string Field, string Value)>> Values(EhsReport report, List<Guid> types = null) =>
    [
        ("Title", report.Title), ("Details", report.Details), (HappenedField, report.HappenedAt.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)),
        ("Site", await db.Sites.IgnoreQueryFilters().Where(item => item.Id == report.SiteId).Select(item => item.Name).FirstOrDefaultAsync()), ("Other sites", await SiteNames(report.OtherSites.Select(item => item.SiteId).ToList())), ("Exact place", report.ExactPlace),
        ("Department", report.DepartmentId is null ? null : await db.Departments.IgnoreQueryFilters().Where(item => item.Id == report.DepartmentId).Select(item => item.Name).FirstOrDefaultAsync()),
        ("Reported for", report.ReportedForId is null ? report.ReportedForName : await NameOf(report.ReportedForId.Value)),
        ("Somebody hurt", YesNo(report.SomebodyHurt)), ("Still dangerous", YesNo(report.StillDangerous)),
        ("Types", await Names(types ?? report.Types.Select(item => item.TypeId).ToList())), ("Severity", report.SeverityId is { } severity ? await Names([severity]) : null),
        ("Work related", report.WorkRelated switch { EhsWorkRelated.Yes => "Yes", EhsWorkRelated.No => "No", _ => "Not yet known" }),
        ("Root cause", report.RootCause), ("Notes", report.Notes),
    ];

    internal const string HappenedField = "Happened at";

    private async Task Compare(EhsReport report, List<(string Field, string Value)> before, List<Guid> types = null)
    {
        foreach (var ((field, was), (_, now)) in before.Zip(await Values(report, types)))
            if (was != now) Note(report, field, was, now);
    }

    private void Note(EhsReport report, string change, string was, string now, Guid? part = null, bool hidden = false, string reason = null) =>
        db.EhsHistory.Add(new EhsHistory { Id = Guid.NewGuid(), ReportId = report.Id, PartId = part, Change = change, OldValue = was, NewValue = now, Private = hidden, Reason = reason });

    private async Task<string> SiteNames(List<Guid> ids) => ids.Count == 0 ? null
        : string.Join(", ", await db.Sites.IgnoreQueryFilters().Where(item => ids.Contains(item.Id)).OrderBy(item => item.Name).Select(item => item.Name).ToListAsync());

    private Task<string> Names(List<Guid> ids) => Names(db, ids);

    internal static async Task<string> Names(ApplicationDbContext db, List<Guid> ids) => ids.Count == 0 ? null
        : string.Join(", ", await db.EhsListItems.IgnoreQueryFilters().Where(item => ids.Contains(item.Id)).OrderBy(item => item.Order).ThenBy(item => item.Name).Select(item => item.Name).ToListAsync());

    private Task<string> NameOf(Guid employee) => db.Employees.IgnoreQueryFilters().Where(item => item.Id == employee).Select(item => item.FirstName + " " + item.LastName).FirstOrDefaultAsync();

    private static string YesNo(bool value) => value ? "Yes" : "No";
    internal static string Clean(string text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    internal static bool TooLong(string text, int most) => text?.Trim().Length > most;
    internal static DateTime Utc(DateTime time) => time.Kind == DateTimeKind.Local ? time.ToUniversalTime() : DateTime.SpecifyKind(time, DateTimeKind.Utc);
}
