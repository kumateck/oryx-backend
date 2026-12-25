using APP.Services.Authorization;
using APP.Services.NotificationService;
using APP.Services.Shifts;
using APP.Utils;
using DOMAIN.Entities.Ehs;
using DOMAIN.Entities.Notifications;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;

namespace APP.Services.Ehs;

/// <summary>
/// Who is told about EHS work. An alert leaves the EHS pages, by email too, so it carries only numbers, sites, dates and titles:
/// never a person, an injury or a reason. Each is stored with the change it is about, so one is never sent without the other.
/// </summary>
internal static class EhsAlerts
{
    internal const string Incident = "EhsIncident", Observation = "EhsObservation", Action = "EhsAction", Inspection = "EhsInspection", Audit = "EhsAudit", Regulation = "EhsRegulation", Licence = "EhsLicence";

    internal static bool Urgent(EhsReport report) => report.SomebodyHurt || report.StillDangerous;

    /// <summary>Tells everybody who sees all reports of this kind and completes them, except the person who sent it.</summary>
    internal static async Task Reported(ApplicationDbContext db, EhsReport report, Guid actor)
    {
        var viewers = PermissionHolders.Query(db, [EhsAccess.AllKey(report.Kind)]).Select(user => user.Id);
        var team = await PermissionHolders.Query(db, [EhsReports.EditKey(report.Kind)]).Where(user => viewers.Contains(user.Id) && user.Id != actor).AsNoTracking().ToListAsync();
        var incident = report.Kind == EhsReportKind.Incident;
        // The title is still in the reporter's own words. When somebody was hurt it may well name them, so it stays out.
        var title = report.SomebodyHurt ? null : report.Title;
        var site = await db.Sites.IgnoreQueryFilters().Where(item => item.Id == report.SiteId).Select(item => item.Name).FirstOrDefaultAsync();
        new AlertRequestStager(db).Stage($"{(incident ? "Incident" : "Observation")} {report.Number} was reported at {site}{(title is null ? "" : $": {title}")}.",
            incident ? NotificationType.EhsIncidentReported : NotificationType.EhsObservationReported, users: team, relatedEntityType: incident ? Incident : Observation,
            relatedEntityId: report.Id, relatedEntityCode: report.Number, relatedEntityName: title, relatedEntityPriority: Urgent(report) ? "High" : "Normal");
    }

    /// <summary>Tells the person who asked for the closing. The reason may name somebody, so it is read in Oryx.</summary>
    internal static async Task ClosureReturned(ApplicationDbContext db, EhsReport report, Guid asked)
    {
        var incident = report.Kind == EhsReportKind.Incident;
        var site = await db.Sites.IgnoreQueryFilters().Where(item => item.Id == report.SiteId).Select(item => item.Name).FirstOrDefaultAsync();
        new AlertRequestStager(db).Stage($"{(incident ? "Incident" : "Observation")} {report.Number} at {site} was not closed. Open it to read why.", NotificationType.ApprovalRejected,
            users: [new User { Id = asked }], relatedEntityType: incident ? Incident : Observation, relatedEntityId: report.Id, relatedEntityCode: report.Number, relatedEntityStatus: "Returned");
    }

    internal static async Task ClosureReturned(ApplicationDbContext db, EhsInspection inspection, Guid asked)
    {
        var sites = await EhsInspections.SiteNames(db, inspection.Sites.Select(item => item.SiteId).ToList());
        new AlertRequestStager(db).Stage($"{(inspection.Kind == EhsInspectionKind.Audit ? "Audit" : "Inspection")} {inspection.Number} at {sites} was not closed. Open it to read why.", NotificationType.ApprovalRejected,
            users: [new User { Id = asked }], relatedEntityType: TypeOf(inspection), relatedEntityId: inspection.Id, relatedEntityCode: inspection.Number, relatedEntityStatus: "Returned");
    }

    /// <summary>Tells the person who must do it. Somebody who gives themself an action knows about it.</summary>
    internal static void Assigned(ApplicationDbContext db, EhsAction action, Guid actor)
    {
        if (action.ResponsibleId != actor) Stage(db, action, NotificationType.EhsActionAssigned, "was assigned", $"It is due on {ShiftRules.Day(action.DueDate)}.", [action.ResponsibleId], "Assigned");
    }

    internal static void Returned(ApplicationDbContext db, EhsAction action, Guid actor)
    {
        if (action.ResponsibleId != actor) Stage(db, action, NotificationType.EhsActionReturned, "was returned", "Open it to read why.", [action.ResponsibleId], "Returned");
    }

    internal static void Due(ApplicationDbContext db, EhsAction action, DateTime today, List<Guid> people, string key)
    {
        var late = action.DueDate < today;
        Stage(db, action, NotificationType.EhsActionDue, When(action.DueDate, today, "finished"), null, people, late ? "Overdue" : "Due", key);
    }

    /// <summary>Tells the people who carry it out: the inspector, or the auditors. Somebody who takes it themself knows about it.</summary>
    internal static async Task InspectionAssigned(ApplicationDbContext db, EhsInspection inspection, List<Guid> people, Guid actor)
    {
        if (people.Where(id => id != actor).Distinct().ToList() is { Count: > 0 } others)
            await Stage(db, inspection, inspection.Kind == EhsInspectionKind.Audit ? NotificationType.EhsAuditAssigned : NotificationType.EhsInspectionAssigned, "was assigned", $"It is due on {ShiftRules.Day(inspection.DueDate)}.", others, "Assigned");
    }

    internal static async Task InspectionReturned(ApplicationDbContext db, EhsInspection inspection, List<Guid> people, Guid actor)
    {
        if (people.Where(id => id != actor).Distinct().ToList() is { Count: > 0 } others)
            await Stage(db, inspection, inspection.Kind == EhsInspectionKind.Audit ? NotificationType.EhsAuditReturned : NotificationType.EhsInspectionReturned, "was returned", "Open it to read why.", others, "Returned");
    }

    private static string TypeOf(EhsInspection inspection) => inspection.Kind == EhsInspectionKind.Audit ? Audit : Inspection;

    internal static Task Due(ApplicationDbContext db, EhsInspection inspection, DateTime today, List<Guid> people, string key) =>
        Stage(db, inspection, inspection.Kind == EhsInspectionKind.Audit ? NotificationType.EhsAuditDue : NotificationType.EhsInspectionDue, When(inspection.DueDate, today, "submitted"), null, people, inspection.DueDate < today ? "Overdue" : "Due", key);

    private static string When(DateTime due, DateTime today, string done) =>
        due < today ? $"was due on {ShiftRules.Day(due)} and is not {done}" : due == today ? "is due today" : $"is due on {ShiftRules.Day(due)}";

    internal static void Ending(ApplicationDbContext db, EhsLicence licence, DateTime end, DateTime today, List<Guid> people, string key)
    {
        var over = end < today;
        new AlertRequestStager(db).Stage($"Licence {licence.Name} ({new EhsRecord(null, null, null, licence).Site}) {(over ? "ended" : end == today ? "ends today" : "ends")}{(end == today ? "" : $" on {ShiftRules.Day(end)}")}.", NotificationType.EhsLicenceEnding,
            users: people.Select(id => new User { Id = id }).ToList(), sourceKey: key, relatedEntityType: Licence, relatedEntityId: licence.Id, relatedEntityName: licence.Name, relatedEntityStatus: over ? "Expired" : "Ends soon");
    }

    internal static void CheckDue(ApplicationDbContext db, EhsRegulation regulation, DateTime due, DateTime today, List<Guid> people, string key) =>
        new AlertRequestStager(db).Stage($"The check of regulation {regulation.Reference}, {regulation.Title} ({new EhsRecord(null, null, regulation).Site}), {When(due, today, "recorded")}.", NotificationType.EhsRegulationCheckDue,
            users: people.Select(id => new User { Id = id }).ToList(), sourceKey: key, relatedEntityType: Regulation, relatedEntityId: regulation.Id, relatedEntityCode: regulation.Reference, relatedEntityName: regulation.Title, relatedEntityStatus: due < today ? "Overdue" : "Due");

    private static async Task Stage(ApplicationDbContext db, EhsInspection inspection, NotificationType type, string what, string then, List<Guid> people, string status, string key = null)
    {
        // The sites may have changed a moment ago, so they are read from what the context holds.
        var sites = await EhsInspections.SiteNames(db, db.EhsInspectionSites.Local.Where(item => item.InspectionId == inspection.Id).Select(item => item.SiteId).ToList());
        new AlertRequestStager(db).Stage($"EHS {(inspection.Kind == EhsInspectionKind.Audit ? "audit" : "inspection")} {inspection.Number}, {inspection.Title} ({sites}), {what}.{(then is null ? "" : $" {then}")}", type, users: people.Select(id => new User { Id = id }).ToList(),
            sourceKey: key, relatedEntityType: TypeOf(inspection), relatedEntityId: inspection.Id, relatedEntityCode: inspection.Number, relatedEntityName: inspection.Title, relatedEntityStatus: status);
    }

    private static void Stage(ApplicationDbContext db, EhsAction action, NotificationType type, string what, string then, List<Guid> people, string status, string key = null) =>
        new AlertRequestStager(db).Stage($"EHS action {action.Number}, {action.Title} ({EhsRecord.Of(action).Number}, {EhsRecord.Of(action).Site}), {what}.{(then is null ? "" : $" {then}")}", type,
            users: people.Select(id => new User { Id = id }).ToList(), sourceKey: key, relatedEntityType: Action, relatedEntityId: action.Id, relatedEntityCode: action.Number,
            relatedEntityName: action.Title, relatedEntityStatus: status);
}
