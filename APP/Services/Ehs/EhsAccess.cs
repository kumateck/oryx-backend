using APP.Services.Authorization;
using APP.Utils;
using DOMAIN.Entities.Ehs;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;

namespace APP.Services.Ehs;

/// <summary>
/// Who may see and work on an EHS record. People see what they reported or were given; the EHS team sees everything with the
/// "view all" keys; a manager with a "team" key sees what belongs to everybody below them. Injury details need their own key on top.
/// </summary>
internal sealed class EhsAccess
{
    private readonly ApplicationDbContext db;
    private readonly HashSet<string> grants;
    private HashSet<Guid> team;

    internal EhsAccess(ApplicationDbContext db, Guid actor, HashSet<string> grants) { this.db = db; Actor = actor; this.grants = grants; }

    internal static async Task<EhsAccess> For(ApplicationDbContext db, Guid actor) => new(db, actor, await CurrentPermissionSet.Load(db, actor));

    /// <summary>The same person as if they might not see injury details, for a sheet that must not show them.</summary>
    internal EhsAccess WithoutInjuries() => new(db, Actor, grants.Where(key => key != PermissionKeys.CanViewInjuryDetails).ToHashSet());

    internal Guid Actor { get; }
    internal bool Holds(string key) => grants.Contains(key);
    internal bool SeesInjuries => Holds(PermissionKeys.CanViewInjuryDetails);

    /// <summary>The whole report with its findings and actions. The reporter alone sees only what they reported.</summary>
    internal async Task<bool> SeesAllOf(EhsReport report) => SeesEvery(report.Kind) || SeesTeam(report.Kind) && await InTeam(report.ReportedById);

    /// <summary>The reports somebody with these permissions may see whole: the same rule as <see cref="SeesAllOf(EhsReport)"/>, for a list.</summary>
    internal async Task<IQueryable<EhsReport>> Visible()
    {
        var (allIncidents, allObservations) = (SeesEvery(EhsReportKind.Incident), SeesEvery(EhsReportKind.Observation));
        var (teamIncidents, teamObservations) = (SeesTeam(EhsReportKind.Incident), SeesTeam(EhsReportKind.Observation));
        var below = teamIncidents || teamObservations ? team ??= await Below(db, Actor) : [];
        return db.EhsReports.AsNoTracking().Where(item => item.Kind == EhsReportKind.Incident
            ? allIncidents || teamIncidents && below.Contains(item.ReportedById) : allObservations || teamObservations && below.Contains(item.ReportedById));
    }

    /// <summary>The inspections, or the audits, somebody with these permissions may see whole, for a list. Without a view key of that kind there are none.</summary>
    internal async Task<IQueryable<EhsInspection>> VisibleInspections(EhsInspectionKind kind)
    {
        var (all, some) = (Holds(EhsInspectionKeys.Of(kind).All), Holds(EhsInspectionKeys.Of(kind).Team));
        var below = some && !all ? team ??= await Below(db, Actor) : [];
        return db.EhsInspections.AsNoTracking().Where(item => item.Kind == kind && (all || below.Contains(item.InspectorId)));
    }
    internal bool SeesSome(EhsInspectionKind kind) => Holds(EhsInspectionKeys.Of(kind).All) || Holds(EhsInspectionKeys.Of(kind).Team);

    internal static string AllKey(EhsReportKind kind) => kind == EhsReportKind.Incident ? PermissionKeys.CanViewAllIncidents : PermissionKeys.CanViewAllObservations;
    internal bool SeesEvery(EhsReportKind kind) => Holds(AllKey(kind));
    internal bool SeesTeam(EhsReportKind kind) => Holds(kind == EhsReportKind.Incident ? PermissionKeys.CanViewTeamIncidents : PermissionKeys.CanViewTeamObservations);

    internal async Task<bool> SeesAllOf(EhsInspection inspection) =>
        Holds(EhsInspectionKeys.Of(inspection.Kind).All) || Holds(EhsInspectionKeys.Of(inspection.Kind).Team) && await InTeam(inspection.InspectorId);

    /// <summary>Whether this person answers it: the inspector, or for an audit the lead auditor and the team.</summary>
    internal async Task<bool> CarriesOut(EhsInspection inspection) => inspection.InspectorId == Actor
        || inspection.Kind == EhsInspectionKind.Audit && await db.EhsAuditMembers.AnyAsync(item => item.Audit.InspectionId == inspection.Id && item.UserId == Actor);

    internal async Task<bool> Sees(EhsAction action) => action.ResponsibleId == Actor || Holds(PermissionKeys.CanViewAllEhsActions)
        || Holds(PermissionKeys.CanViewTeamEhsActions) && await InTeam(action.ResponsibleId) || await SeesAllOfParent(action.Report, action.Inspection);

    internal async Task<bool> SeesAllOfParent(EhsReport report, EhsInspection inspection) =>
        report is not null ? await SeesAllOf(report) : inspection is not null && await SeesAllOf(inspection);

    private async Task<bool> InTeam(Guid person) => (team ??= await Below(db, Actor)).Contains(person);

    /// <summary>Everybody below this person through the reporting managers in HR, at any depth. Never the person themself.</summary>
    internal static async Task<HashSet<Guid>> Below(ApplicationDbContext db, Guid manager)
    {
        var links = (await db.Employees.AsNoTracking().Where(item => item.UserId != null && item.ReportingManagerId != null)
            .Select(item => new { Person = item.UserId.Value, Manager = item.ReportingManagerId.Value }).ToListAsync()).ToLookup(item => item.Manager, item => item.Person);
        var below = new HashSet<Guid>();
        var next = new Queue<Guid>([manager]);
        // Two people can be entered as each other's manager, so nobody is followed twice.
        while (next.TryDequeue(out var current))
            foreach (var person in links[current])
                if (person != manager && below.Add(person)) next.Enqueue(person);
        return below;
    }
}
