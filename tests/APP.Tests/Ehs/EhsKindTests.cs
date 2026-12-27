using APP.Services.Approvals;
using APP.Tests.Repository;
using APP.Utils;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Ehs;
using DOMAIN.Entities.Notifications;
using Microsoft.EntityFrameworkCore;
using SHARED;
using Xunit;

namespace APP.Tests.Ehs;

/// <summary>
/// Audits and inspections share a table, so each place that reads it is asked here whether it keeps them apart: with the keys of one kind the
/// other is never listed, counted, opened, changed or decided, and an address of one kind does not serve the other even to somebody with every key.
/// </summary>
public sealed class EhsKindTests
{
    private const EhsInspectionKind Inspection = EhsInspectionKind.Inspection, Audit = EhsInspectionKind.Audit;
    private static readonly string[] Shared = [PermissionKeys.CanViewOwnEhsWork, PermissionKeys.CanCreateEhsFinding, PermissionKeys.CanEditEhsFinding, PermissionKeys.CanDeleteEhsFinding, PermissionKeys.CanCreateEhsAction, PermissionKeys.CanEditEhsAction,
        PermissionKeys.CanCloseEhsAction, PermissionKeys.CanCancelEhsAction, PermissionKeys.CanAddEhsFile, PermissionKeys.CanViewEhsFile, PermissionKeys.CanRemoveEhsFile];
    private static readonly string[] InspectionKeys = [PermissionKeys.CanViewAllEhsInspections, PermissionKeys.CanViewTeamEhsInspections, PermissionKeys.CanCreateEhsInspection, PermissionKeys.CanEditEhsInspection, PermissionKeys.CanCancelEhsInspection,
        PermissionKeys.CanReturnEhsInspection, PermissionKeys.CanRequestEhsInspectionClosure, PermissionKeys.CanCloseEhsInspection, PermissionKeys.CanReopenEhsInspection];
    private static readonly string[] AuditKeys = [PermissionKeys.CanViewAllEhsAudits, PermissionKeys.CanViewTeamEhsAudits, PermissionKeys.CanCreateEhsAudit, PermissionKeys.CanEditEhsAudit, PermissionKeys.CanCancelEhsAudit,
        PermissionKeys.CanReturnEhsAudit, PermissionKeys.CanRequestEhsAuditClosure, PermissionKeys.CanCloseEhsAudit, PermissionKeys.CanReopenEhsAudit];
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);
    private readonly EhsFixture ehs = new();

    private static string Code<T>(Result<T> result) => result.IsSuccess ? "" : result.Error.Code;
    private static string[] KeysOf(EhsInspectionKind kind) => kind == Audit ? AuditKeys : InspectionKeys;
    private static EhsInspectionKind Other(EhsInspectionKind kind) => kind == Audit ? Inspection : Audit;
    private Task<Guid> Record(EhsInspectionKind kind, Guid person, EhsInspectionStatus status = EhsInspectionStatus.Assigned, int days = 5) => kind == Audit ? ehs.Audit(person, status, days) : ehs.Inspection(person, status, days);

    private async Task<List<Guid>> Listed(EhsInspectionKind kind, Guid person) => kind == Audit
        ? (await ehs.InspectionViews(person).Audits(new(), person)).Value.Data.Select(item => item.Id).ToList() : (await ehs.InspectionViews(person).List(new(), person)).Value.Data.Select(item => item.Id).ToList();
    private async Task<List<Guid>> Own(EhsInspectionKind kind, Guid person, bool finished = false) => kind == Audit
        ? (await ehs.InspectionViews(person).OwnAudits(finished, 1, 20, person)).Value.Data.Select(item => item.Id).ToList() : (await ehs.InspectionViews(person).Own(finished, 1, 20, person)).Value.Data.Select(item => item.Id).ToList();

    [Theory]
    [InlineData(Inspection)] [InlineData(Audit)]
    public async Task Lists_show_one_kind_to_all_to_a_manager_and_to_the_person_who_does_it(EhsInspectionKind kind)
    {
        var worker = await ehs.Person(PermissionKeys.CanViewOwnEhsWork); var all = await ehs.Person([.. InspectionKeys, .. AuditKeys]); var manager = await ehs.Person(PermissionKeys.CanViewTeamEhsInspections, PermissionKeys.CanViewTeamEhsAudits); await ehs.Manages(manager, worker);
        var mine = await Record(kind, worker); var done = await Record(kind, worker, EhsInspectionStatus.Submitted); await Record(Other(kind), worker); await Record(Other(kind), worker, EhsInspectionStatus.Submitted); var stranger = await Record(kind, Guid.NewGuid());
        Assert.Equal(new[] { mine, done, stranger }.Order(), (await Listed(kind, all)).Order()); Assert.Equal(new[] { mine, done }.Order(), (await Listed(kind, manager)).Order());
        Assert.Equal([mine], await Own(kind, worker)); Assert.Equal([done], await Own(kind, worker, true));
        var wrong = await ehs.Person([.. KeysOf(Other(kind)), .. Shared]);
        Assert.Equal("Ehs.Permission", kind == Audit ? Code(await ehs.InspectionViews(wrong).Audits(new(), wrong)) : Code(await ehs.InspectionViews(wrong).List(new(), wrong)));
    }

    [Theory]
    [InlineData(Inspection)] [InlineData(Audit)]
    public async Task Nothing_of_one_kind_is_read_through_the_other(EhsInspectionKind kind)
    {
        var worker = await ehs.Person(PermissionKeys.CanViewOwnEhsWork); var everything = await ehs.Person([.. InspectionKeys, .. AuditKeys, .. Shared]); var right = await ehs.Person([.. KeysOf(kind), .. Shared]); var wrong = await ehs.Person([.. KeysOf(Other(kind)), .. Shared]);
        var id = await Record(kind, worker, EhsInspectionStatus.Submitted); var action = await ehs.InspectionAction(id, Guid.NewGuid());
        async Task<string[]> Read(Guid person, EhsInspectionKind through) =>
        [
            through == Audit ? Code(await ehs.InspectionViews(person).GetAudit(id, person)) : Code(await ehs.InspectionViews(person).Get(id, person)), Code(await ehs.InspectionViews(person).History(id, person, through)),
            Code(await ehs.Findings(person).OfInspection(id, person, through)), Code(await ehs.ActionViews(person).OfInspection(id, person, through)),
        ];
        Assert.All(await Read(right, kind), code => Assert.Equal("", code)); Assert.All(await Read(wrong, kind), Assert.NotEmpty);
        // Even with every key the address of the other kind does not know it.
        Assert.All(await Read(everything, Other(kind)), Assert.NotEmpty); Assert.All(await Read(wrong, Other(kind)), Assert.NotEmpty);
        Assert.NotEqual("", kind == Audit ? Code(await ehs.InspectionViews(worker).GetOwn(id, worker)) : Code(await ehs.InspectionViews(worker).GetOwnAudit(id, worker)));
        Assert.Equal("", Code(await ehs.ActionViews(right).Get(action, right))); Assert.Equal("Ehs.Action", Code(await ehs.ActionViews(wrong).Get(action, wrong)));
        Assert.Equal(kind, (await ehs.ActionViews(right).Get(action, right)).Value.InspectionKind); Assert.Equal(kind, Assert.Single((await ehs.ActionViews(right).OfInspection(id, right, kind)).Value).InspectionKind);
    }

    [Theory]
    [InlineData(Inspection, "edit")] [InlineData(Inspection, "return")] [InlineData(Inspection, "cancel")] [InlineData(Inspection, "ask")] [InlineData(Inspection, "close")] [InlineData(Inspection, "refuse")] [InlineData(Inspection, "reopen")] [InlineData(Inspection, "finding")] [InlineData(Inspection, "action")] [InlineData(Inspection, "file")]
    [InlineData(Audit, "edit")] [InlineData(Audit, "return")] [InlineData(Audit, "cancel")] [InlineData(Audit, "ask")] [InlineData(Audit, "close")] [InlineData(Audit, "refuse")] [InlineData(Audit, "reopen")] [InlineData(Audit, "finding")] [InlineData(Audit, "action")] [InlineData(Audit, "file")]
    public async Task Each_step_takes_the_key_of_the_kind_that_is_stored(EhsInspectionKind kind, string step)
    {
        var worker = await ehs.Person(PermissionKeys.CanViewOwnEhsWork); var type = await ehs.Choice(EhsListKind.FindingType, "Unsafe"); var site = await ehs.Site();
        var id = await Record(kind, worker, step switch { "edit" or "file" => EhsInspectionStatus.Assigned, "close" or "refuse" => EhsInspectionStatus.AwaitingClosure, "reopen" => EhsInspectionStatus.Closed, _ => EhsInspectionStatus.Submitted });
        async Task<string> Take(Guid person, EhsInspectionKind through) => step switch
        {
            "edit" => through == Audit ? Code(await ehs.Inspections(person).SaveAudit(id, new() { Title = "Other", Scope = "Waste", SiteIds = [site], InspectorId = worker, PlannedFrom = Today, DueDate = Today.AddDays(5) }, person))
                : Code(await ehs.Inspections(person).Save(id, new() { Title = "Other", SiteIds = [site], InspectorId = worker, DueDate = Today.AddDays(5) }, person)),
            "return" => Code(await ehs.Inspections(person).Return(id, new() { Reason = "Again" }, person, through)), "cancel" => Code(await ehs.Inspections(person).Cancel(id, new() { Reason = "Twice" }, person, through)),
            "ask" => Code(await ehs.Inspections(person).RequestClosure(id, 0, person, through)), "close" => Code(await ehs.Inspections(person).Close(id, 0, person, through)),
            "refuse" => Code(await ehs.Inspections(person).ReturnClosure(id, new() { Reason = "Not yet" }, person, through)), "reopen" => Code(await ehs.Inspections(person).Reopen(id, new() { Reason = "New facts" }, person, through)),
            "finding" => Code(await ehs.Findings(person).Add(new() { InspectionId = id, Title = "A", Description = "B", TypeId = type }, person)), "action" => Code(await ehs.Actions(person).Give(new() { InspectionId = id, Title = "A", ResponsibleId = person, DueDate = Today }, person)),
            _ => Code(await ehs.Files(person).Add(EhsFileOwner.Inspection, id, EhsFixture.File(), false, person)),
        };
        string[] shared = ["finding", "action", "file"];
        var key = step switch { "edit" => 3, "cancel" => 4, "return" => 5, "ask" => 6, "close" or "refuse" => 7, "reopen" => 8, "file" => 3, _ => -1 };
        var (view, team) = (KeysOf(kind)[0], KeysOf(kind)[1]); string[] own = key < 0 ? Shared : [KeysOf(kind)[key], .. Shared];
        // The other kind's keys, all of them, with this kind's sight; then this key without sight; then out of the manager's reach.
        if (key >= 0) Assert.Equal("Ehs.Permission", await Take(await ehs.Person([view, .. KeysOf(kind).Where((_, place) => place > 1 && place != key), .. KeysOf(Other(kind)), .. Shared]), kind));
        string[] none = [kind == Audit ? "Ehs.Audit" : "Ehs.Inspection", "Ehs.Record"];
        Assert.Contains(await Take(await ehs.Person([.. own, .. KeysOf(Other(kind))]), kind), none); Assert.Contains(await Take(await ehs.Person([.. own, team]), kind), none);
        // Through the address of the other kind it does not exist.
        if (!shared.Contains(step)) Assert.Equal(kind == Audit ? "Ehs.Inspection" : "Ehs.Audit", await Take(await ehs.Person([.. InspectionKeys, .. AuditKeys, .. Shared]), Other(kind)));
        var manager = await ehs.Person([.. own, team]); await ehs.Manages(manager, worker);
        Assert.Equal("", await Take(manager, kind));
    }

    [Fact]
    public async Task Answering_and_submitting_do_not_reach_the_other_kind()
    {
        var worker = await ehs.Person(PermissionKeys.CanViewOwnEhsWork); var audit = await ehs.Audit(worker); var inspection = await ehs.Inspection(worker);
        Assert.Equal("Ehs.Inspection", Code(await ehs.Inspections(worker).Answer(audit, new(), worker))); Assert.Equal("Ehs.Inspection", Code(await ehs.Inspections(worker).Submit(audit, new(), worker)));
        Assert.Equal("Ehs.Audit", Code(await ehs.Inspections(worker).AnswerAudit(inspection, new(), worker))); Assert.Equal("Ehs.Audit", Code(await ehs.Inspections(worker).SubmitAudit(inspection, new(), worker)));
    }

    [Fact]
    public async Task Creating_takes_the_key_of_its_kind()
    {
        var audits = await ehs.Person([.. AuditKeys, .. Shared]); var inspections = await ehs.Person([.. InspectionKeys, .. Shared]); var checklist = await ehs.Checklist();
        await using (var db = ehs.Db()) { (await db.EhsChecklists.SingleAsync(item => item.Id == checklist)).UsedFor = EhsChecklistUse.Both; await db.SaveChangesAsync(); }
        CreateEhsAuditRequest audit = new() { ChecklistId = checklist, Title = "A", Scope = "B", SiteIds = [await ehs.Site()], InspectorId = audits, PlannedFrom = Today, DueDate = Today }; CreateEhsInspectionRequest inspection = new() { ChecklistId = checklist, Title = "A", SiteIds = audit.SiteIds, InspectorId = audits, DueDate = Today };
        Assert.Equal("Ehs.Permission", Code(await ehs.Inspections(inspections).PlanAudit(audit, inspections))); Assert.Equal("Ehs.Permission", Code(await ehs.Inspections(audits).Give(inspection, audits)));
        Assert.Equal("", Code(await ehs.Inspections(audits).PlanAudit(audit, audits))); Assert.Equal("", Code(await ehs.Inspections(inspections).Give(inspection, inspections)));
    }

    [Fact]
    public async Task The_overview_counts_no_audit_and_no_action_of_one()
    {
        var person = await ehs.Person([.. InspectionKeys, .. AuditKeys]); var audits = await ehs.Person(AuditKeys);
        var submitted = await ehs.Audit(person, EhsInspectionStatus.Submitted); await ehs.InspectionAction(submitted, person, days: -1); await ehs.Audit(person, days: -3); await ehs.Audit(person, EhsInspectionStatus.AwaitingClosure); await ehs.Inspection(person);
        var shown = (await ehs.Overview(person).Get(person)).Value;
        Assert.Equal((1, 0, 0, 0), (shown.Inspections.ToDo, shown.Inspections.Overdue, shown.Inspections.Submitted, shown.Inspections.AwaitingClosure)); Assert.Equal((0, 0), (shown.OpenActions, shown.OverdueActions));
        Assert.Equal("Ehs.Permission", Code(await ehs.Overview(audits).Get(audits)));
    }

    [Theory]
    [InlineData(Inspection)] [InlineData(Audit)]
    public async Task Each_kind_waits_in_its_own_approval_and_with_its_own_stages(EhsInspectionKind kind)
    {
        var asker = await ehs.Person([.. KeysOf(kind), .. Shared]); var closer = await ehs.Person([.. KeysOf(kind), .. Shared]); var wrong = await ehs.Person([.. KeysOf(Other(kind)), .. Shared]); var id = await Record(kind, Guid.NewGuid(), EhsInspectionStatus.Submitted);
        var (own, other) = (DirectApprovalTypes.EhsClosureType(kind), DirectApprovalTypes.EhsClosureType(Other(kind)));
        // Stages of the other kind must not count here.
        await using (var db = ehs.Db()) await TestWorkflow.Set(db, other, wrong);
        Assert.Equal("", Code(await ehs.Inspections(asker).RequestClosure(id, 0, asker, kind)));
        async Task<List<string>> Queue(Guid person) { await using var db = ehs.Db(); return (await DirectApprovals.Waiting(db, person, [], null)).Where(item => item.Document.Id == id).Select(item => item.Type.Name).ToList(); }
        Assert.Equal([own], await Queue(closer)); Assert.Empty(await Queue(asker)); Assert.Empty(await Queue(wrong));
        await using (var db = ehs.Db()) { Assert.Empty(await db.ApprovalActionLogs.ToListAsync()); Assert.True((await DirectApprovals.Decide(db, other, id, wrong, ApprovalStatus.Approved)).IsFailure); }
        Assert.Equal("Approval.OwnWork", Code(await ehs.Inspections(asker).Close(id, 1, asker, kind)));
        var shown = kind == Audit ? (EhsInspectionDto)(await ehs.InspectionViews(closer).GetAudit(id, closer)).Value : (await ehs.InspectionViews(closer).Get(id, closer)).Value; Assert.True(shown.MayDecideClosure);
        Assert.Equal("", Code(await ehs.Inspections(closer).ReturnClosure(id, new() { Reason = "Ama was hurt", Version = 1 }, closer, kind)));
        await using (var db = ehs.Db()) { var alert = await db.Set<AlertDispatchRequest>().SingleAsync(item => item.Type == NotificationType.ApprovalRejected); Assert.Equal(kind == Audit ? "EhsAudit" : "EhsInspection", alert.RelatedEntityType); Assert.StartsWith(kind == Audit ? "Audit " : "Inspection ", alert.Message); Assert.DoesNotContain("Ama", alert.Message); }
        var open = await ehs.InspectionAction(id, Guid.NewGuid()); Assert.Equal("Ehs.NotReady", Code(await ehs.Inspections(asker).RequestClosure(id, 2, asker, kind)));
        await using (var db = ehs.Db()) { (await db.EhsActions.SingleAsync(item => item.Id == open)).Status = EhsActionStatus.Closed; await db.SaveChangesAsync(); }
        Assert.Equal("", Code(await ehs.Inspections(asker).RequestClosure(id, 2, asker, kind))); Assert.Equal("", Code(await ehs.Inspections(closer).Close(id, 3, closer, kind)));
        Assert.Equal("", Code(await ehs.Inspections(asker).Reopen(id, new() { Reason = "New facts", Version = 4 }, asker, kind)));
    }
}
