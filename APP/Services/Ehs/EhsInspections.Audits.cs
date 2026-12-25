using APP.Services.Shifts;
using DOMAIN.Entities.Ehs;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Ehs;

/// <summary>
/// What an audit has beyond an inspection: its type, scope and days, a team that may answer beside the lead auditor, and auditors from outside.
/// Only the lead submits. The team saves at the same time, so answers are compared question by question instead of by the version of the audit.
/// </summary>
public sealed partial class EhsInspections
{
    private const int MostAuditors = 50;

    public Task<Result<Guid>> PlanAudit(CreateEhsAuditRequest request, Guid actor) => Give(EhsInspectionKind.Audit, request, request.ChecklistId, actor);

    /// <summary>Changes an audit that is not submitted. Another lead auditor or other days need a reason; answers already given stay.</summary>
    public Task<Result<Guid>> SaveAudit(Guid id, UpdateEhsAuditRequest request, Guid actor) => Save(id, EhsInspectionKind.Audit, request, request.Reason, request.Version, actor);

    /// <summary>Keeps answers of the lead auditor or the team. Refused only when somebody else answered the same question meanwhile.</summary>
    public Task<Result<Guid>> AnswerAudit(Guid id, SaveEhsAuditAnswersRequest request, Guid actor) =>
        ByInspector(id, EhsInspectionKind.Audit, null, actor, inspection => Take(inspection, request.Answers, actor));

    /// <summary>The lead auditor hands the audit in, as they have seen it.</summary>
    public Task<Result<Guid>> SubmitAudit(Guid id, SubmitEhsAuditRequest request, Guid actor) => ByInspector(id, EhsInspectionKind.Audit, request.Version, actor, async inspection =>
    {
        if (inspection.InspectorId != actor) return Error.Forbidden("Ehs.NotLead", "Only the lead auditor can submit the audit.");
        if (EhsReports.TooLong(request.ClosingNotes, 4000)) return Error.Validation("Ehs.TooLong", "Keep the closing notes to 4000 characters or fewer.");
        var notes = EhsReports.Clean(request.ClosingNotes);
        if (notes is null && inspection.ChecklistId is null) return Error.Validation("Ehs.ClosingNotes", "Write closing notes. This audit has no checklist, so nothing else would be handed in.");
        if (await HandIn(inspection, request.Answers, actor) is { } problem) return problem;
        if (notes != inspection.Audit.ClosingNotes) Note(inspection, "Closing notes", inspection.Audit.ClosingNotes, notes);
        inspection.Audit.ClosingNotes = notes;
        return null;
    });

    /// <summary>The auditors who cannot be made responsible for an action of this record. Nobody for an inspection, or while the rule is off.</summary>
    internal static async Task<List<Guid>> NotResponsible(ApplicationDbContext db, EhsInspection inspection) =>
        inspection.Kind != EhsInspectionKind.Audit || !(await EhsSetup.Rules(db)).AuditorsNotResponsible ? []
            : [inspection.InspectorId, .. await db.EhsAuditMembers.Where(item => item.Audit.InspectionId == inspection.Id).Select(item => item.UserId).ToListAsync()];

    private static List<Guid> TeamOf(SaveEhsInspectionRequest request) => (request as SaveEhsAuditRequest)?.TeamIds ?? [];

    private async Task<Error> AuditProblem(EhsInspection inspection, SaveEhsAuditRequest request)
    {
        if (!Enum.IsDefined(request.Type)) return Error.Validation("Ehs.AuditType", "Say who audits.");
        if (request.Type == EhsAuditType.Internal && inspection.ChecklistId is null) return Error.Validation("Ehs.Checklist", "An internal audit needs a checklist.");
        if (string.IsNullOrWhiteSpace(request.Scope) || EhsReports.TooLong(request.Scope, 2000)) return Error.Validation("Ehs.Scope", "Say in 2000 characters or fewer what is audited.");
        if (EhsReports.TooLong(request.Standard, 500)) return Error.Validation("Ehs.Standard", "Keep the standard to 500 characters or fewer.");
        if (request.PlannedFrom == default || request.PlannedFrom > request.DueDate) return Error.Validation("Ehs.PlannedFrom", "The first day cannot be after the last one.");

        // The lead answers anyway, so a lead who was in the team before is simply no longer in it.
        request.TeamIds = (request.TeamIds ?? []).Distinct().Where(id => id != request.InspectorId).ToList();
        var added = request.TeamIds.Except(inspection.Audit?.Members.Select(item => item.UserId) ?? []).ToList();
        if (request.TeamIds.Count > MostAuditors || await EhsActions.CanBeResponsible(db).CountAsync(user => added.Contains(user.Id)) != added.Count)
            return Error.Validation("Ehs.Team", $"Choose at most {MostAuditors} people who can sign in and may see their own EHS work.");

        request.Outsiders = (request.Outsiders ?? []).Select(item => new EhsOutsiderDto { Name = EhsReports.Clean(item?.Name), Organisation = EhsReports.Clean(item?.Organisation) }).ToList();
        return request.Outsiders.Count > MostAuditors || request.Outsiders.Any(item => item.Name is null || EhsReports.TooLong(item.Name, 200) || EhsReports.TooLong(item.Organisation, 200))
            ? Error.Validation("Ehs.Outsiders", $"Name at most {MostAuditors} auditors from outside, each with a name and organisation of 200 characters or fewer.") : null;
    }

    private void FillAudit(EhsInspection inspection, SaveEhsAuditRequest request)
    {
        var audit = inspection.Audit;
        if (audit is null) db.EhsAudits.Add(audit = inspection.Audit = new EhsAudit { Id = Guid.NewGuid(), InspectionId = inspection.Id });
        audit.Type = request.Type;
        audit.Scope = EhsReports.Clean(request.Scope);
        audit.Standard = EhsReports.Clean(request.Standard);
        audit.PlannedFrom = Date(request.PlannedFrom);

        var gone = audit.Members.Where(item => !request.TeamIds.Contains(item.UserId)).ToList();
        var now = audit.Members.Select(item => item.UserId).ToList();
        db.EhsAuditMembers.RemoveRange(gone);
        db.EhsAuditMembers.AddRange(request.TeamIds.Except(now).Select(id => new EhsAuditMember { Id = Guid.NewGuid(), AuditId = audit.Id, UserId = id }));

        if (Shown(audit.Outsiders.OrderBy(item => item.Order).Select(item => (item.Name, item.Organisation))) == Shown(request.Outsiders.Select(item => (item.Name, item.Organisation)))) return;
        db.EhsAuditOutsiders.RemoveRange(audit.Outsiders.ToList());
        db.EhsAuditOutsiders.AddRange(request.Outsiders.Select((item, place) => new EhsAuditOutsider { Id = Guid.NewGuid(), AuditId = audit.Id, Name = item.Name, Organisation = item.Organisation, Order = place + 1 }));
    }

    private static string Shown(IEnumerable<(string Name, string Organisation)> outsiders) => string.Join("; ", outsiders.Select(item => item.Organisation is null ? item.Name : $"{item.Name} ({item.Organisation})"));

    private static readonly Dictionary<EhsAuditType, string> TypeNames = new() { [EhsAuditType.Internal] = "Internal", [EhsAuditType.CustomerOrSupplier] = "By a customer or supplier", [EhsAuditType.Authority] = "By an authority" };

    private async Task<List<(string Field, string Value)>> AuditValues(EhsAudit audit)
    {
        // Read from what the context holds, because the people and outsiders may have changed a moment ago.
        var team = db.EhsAuditMembers.Local.Where(item => item.AuditId == audit.Id).Select(item => item.UserId).ToList();
        var outsiders = Shown(db.EhsAuditOutsiders.Local.Where(item => item.AuditId == audit.Id).OrderBy(item => item.Order).Select(item => (item.Name, item.Organisation)));
        var names = await db.Users.IgnoreQueryFilters().Where(item => team.Contains(item.Id)).Select(item => item.FirstName + " " + item.LastName).ToListAsync();
        return
        [
            ("Kind of audit", TypeNames[audit.Type]), ("Scope", audit.Scope), ("Standard", audit.Standard), (FirstDayChange, ShiftRules.Day(audit.PlannedFrom)),
            (TeamChange, names.Count == 0 ? null : string.Join(", ", names.Order())), ("Auditors from outside", outsiders.Length == 0 ? null : outsiders),
        ];
    }

    /// <summary>A long list of names still fits in a line of the history.</summary>
    private static string Cut(string value) => value is { Length: > 4000 } ? value[..3999] + "…" : value;
}
