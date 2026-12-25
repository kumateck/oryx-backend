using System.Reflection;
using API.Authorization;
using API.Controllers;
using APP.Utils;
using DOMAIN.Entities.Ehs;
using DOMAIN.Entities.Notifications;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.EntityFrameworkCore;
using SHARED;
using Xunit;

namespace APP.Tests.Ehs;

/// <summary>Audits: planning, answering together, submitting, and what only audits have.</summary>
public sealed class EhsAuditTests
{
    private static readonly string[] Files = [PermissionKeys.CanAddEhsFile, PermissionKeys.CanViewEhsFile, PermissionKeys.CanRemoveEhsFile];
    private static readonly string[] Worker = [PermissionKeys.CanViewOwnEhsWork, .. Files];
    private static readonly string[] Officer = [PermissionKeys.CanViewAllEhsAudits, PermissionKeys.CanCreateEhsAudit, PermissionKeys.CanEditEhsAudit, PermissionKeys.CanReturnEhsAudit, PermissionKeys.CanCancelEhsAudit,
        PermissionKeys.CanCreateEhsFinding, PermissionKeys.CanEditEhsFinding, PermissionKeys.CanCreateEhsAction, PermissionKeys.CanEditEhsAction, PermissionKeys.CanCloseEhsAction, .. Worker];
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);
    private readonly EhsFixture ehs = new();

    private static string Code<T>(Result<T> result) => result.IsSuccess ? "" : result.Error.Code;
    private async Task<EhsInspection> Stored(Guid id) { await using var db = ehs.Db(); return await db.EhsInspections.AsNoTracking().Include(item => item.Questions).Include(item => item.Sites).Include(item => item.Audit).ThenInclude(item => item.Members).AsSplitQuery().SingleAsync(item => item.Id == id); }
    private async Task<List<EhsInspectionQuestion>> Questions(Guid id) => (await Stored(id)).Questions.OrderBy(item => item.Order).ToList();
    private async Task<List<AlertDispatchRequest>> Alerts(NotificationType type) { await using var db = ehs.Db(); return await db.Set<AlertDispatchRequest>().Where(item => item.Type == type).OrderBy(item => item.CreatedAt).ToListAsync(); }
    private async Task<Guid> Checklist(EhsChecklistUse use = EhsChecklistUse.Audits) { var id = await ehs.Checklist(); await using var db = ehs.Db(); (await db.EhsChecklists.SingleAsync(item => item.Id == id)).UsedFor = use; await db.SaveChangesAsync(); return id; }
    private async Task<CreateEhsAuditRequest> Form(Guid lead, params Guid[] team) => new()
    {
        ChecklistId = await Checklist(), Title = " Waste audit ", SiteIds = [await ehs.Site()], InspectorId = lead, PlannedFrom = Today.AddDays(3), DueDate = Today.AddDays(5), Scope = " Waste streams ", Standard = "ISO 14001",
        TeamIds = [.. team], Outsiders = [new() { Name = " Kofi Example ", Organisation = "Example Labs" }],
    };
    private static EhsAuditAnswerRequest Given(Guid question, string answer, int version = 0, string comment = null) => new() { QuestionId = question, Answer = answer, Version = version, Comment = comment };

    [Fact]
    public async Task An_audit_has_its_own_number_a_team_and_a_copy_of_the_checklist()
    {
        var officer = await ehs.Person(Officer); var lead = await ehs.Person(Worker); var member = await ehs.Person(Worker);
        await using (var db = ehs.Db()) { db.EhsInspections.Add(new() { Id = Guid.NewGuid(), Number = $"INS-{DateTime.UtcNow.Year}-0007", Title = "Another kind" }); await db.SaveChangesAsync(); }
        var form = await Form(lead, member, member, lead);
        var id = (await ehs.Inspections(officer).PlanAudit(form, officer)).Value; var second = (await ehs.Inspections(officer).PlanAudit(form, officer)).Value;
        Assert.Equal([$"EHA-{DateTime.UtcNow.Year}-0001", $"EHA-{DateTime.UtcNow.Year}-0002"], [(await Stored(id)).Number, (await Stored(second)).Number]);
        var shown = (await ehs.InspectionViews(officer).GetAudit(id, officer)).Value;
        Assert.Equal(("Waste audit", "Waste streams", "ISO 14001", EhsAuditType.Internal, Today.AddDays(3), Today.AddDays(5), lead), (shown.Title, shown.Scope, shown.Standard, shown.Type, shown.PlannedFrom, shown.DueDate, shown.InspectorId));
        // The lead answers anyway and is not in the team as well.
        Assert.Equal(member, Assert.Single(shown.Team).Id); Assert.Equal(("Kofi Example", "Example Labs"), (Assert.Single(shown.Outsiders).Name, shown.Outsiders[0].Organisation));
        Assert.Equal((2, false, false), (shown.Questions.Count, shown.IsMine, shown.IsLead));
        Assert.Equal((true, true), ((await ehs.InspectionViews(lead).GetOwnAudit(id, lead)).Value.IsLead, (await ehs.InspectionViews(member).GetOwnAudit(id, member)).Value.IsMine));
        Assert.False((await ehs.InspectionViews(member).GetOwnAudit(id, member)).Value.IsLead);
        var alert = (await Alerts(NotificationType.EhsAuditAssigned))[0];
        Assert.Equal(new[] { lead, member }.Order(), alert.AssignedUserIds.Order()); Assert.Equal((id, "EhsAudit"), (alert.RelatedEntityId!.Value, alert.RelatedEntityType));
        Assert.DoesNotContain("Kofi", alert.Message); Assert.DoesNotContain("Test Person", alert.Message); Assert.Empty(await Alerts(NotificationType.EhsInspectionAssigned));
    }

    [Fact]
    public async Task An_audit_needs_a_scope_days_in_order_a_checklist_when_internal_and_auditors_who_can_open_it()
    {
        var officer = await ehs.Person(Officer); var lead = await ehs.Person(Worker); var noKey = await ehs.Person();
        async Task<string> Try(Action<CreateEhsAuditRequest> change) { var form = await Form(lead); change(form); return Code(await ehs.Inspections(officer).PlanAudit(form, officer)); }
        Assert.Equal("Ehs.Title", await Try(form => form.Title = " "));
        Assert.Equal("Ehs.Scope", await Try(form => form.Scope = " "));
        Assert.Equal("Ehs.AuditType", await Try(form => form.Type = (EhsAuditType)9));
        Assert.Equal("Ehs.Checklist", await Try(form => form.ChecklistId = null));
        Assert.Equal("Ehs.Checklist", await Try(form => { form.ChecklistId = Guid.NewGuid(); form.Type = EhsAuditType.Authority; }));
        Assert.Equal("Ehs.PlannedFrom", await Try(form => form.PlannedFrom = Today.AddDays(6)));
        Assert.Equal("Ehs.PlannedFrom", await Try(form => form.PlannedFrom = default));
        Assert.Equal("Ehs.Inspector", await Try(form => form.InspectorId = noKey));
        Assert.Equal("Ehs.Team", await Try(form => form.TeamIds = [noKey]));
        Assert.Equal("Ehs.Outsiders", await Try(form => form.Outsiders = [new() { Organisation = "Nobody named" }]));
        Assert.Equal("Ehs.DueDate", await Try(form => { form.PlannedFrom = Today.AddDays(-2); form.DueDate = Today.AddDays(-1); }));
        // An authority may come unannounced, so its audit can be recorded afterwards.
        Assert.Equal("", await Try(form => { form.Type = EhsAuditType.Authority; form.ChecklistId = null; form.PlannedFrom = Today.AddDays(-2); form.DueDate = Today.AddDays(-1); }));
    }

    [Theory]
    [InlineData(EhsChecklistUse.Inspections, true, false)] [InlineData(EhsChecklistUse.Audits, false, true)] [InlineData(EhsChecklistUse.Both, true, true)]
    public async Task A_checklist_is_offered_and_taken_only_for_what_it_is_for(EhsChecklistUse use, bool inspections, bool audits)
    {
        var officer = await ehs.Person([.. Officer, PermissionKeys.CanCreateEhsInspection]); var lead = await ehs.Person(Worker); var checklist = await Checklist(use);
        Assert.Equal((inspections, audits), ((await ehs.Checklists(officer).Choices()).Value.Any(item => item.Id == checklist), (await ehs.Checklists(officer).Choices(EhsInspectionKind.Audit)).Value.Any(item => item.Id == checklist)));
        Assert.Equal(inspections ? "" : "Ehs.Checklist", Code(await ehs.Inspections(officer).Give(new() { ChecklistId = checklist, Title = "Round", SiteIds = [await ehs.Site()], InspectorId = lead, DueDate = Today }, officer)));
        var form = await Form(lead); form.ChecklistId = checklist;
        Assert.Equal(audits ? "" : "Ehs.Checklist", Code(await ehs.Inspections(officer).PlanAudit(form, officer)));
    }

    [Fact]
    public async Task What_a_checklist_is_for_starts_as_inspections_and_stays_when_it_is_left_out()
    {
        var person = await ehs.Person(PermissionKeys.CanCreateEhsChecklist, PermissionKeys.CanEditEhsChecklist);
        SaveEhsChecklistRequest Request(int version, EhsChecklistUse? use) => new() { Name = "Waste", UsedFor = use, Version = version, Questions = [new() { Text = "Sorted?", Type = EhsQuestionType.Compliance }] };
        var id = (await ehs.Checklists(person).Add(Request(0, null), person)).Value;
        async Task<EhsChecklistUse> Use() => (await ehs.Checklists(person).Get(id)).Value.UsedFor;
        Assert.Equal(EhsChecklistUse.Inspections, await Use());
        Assert.Equal("", Code(await ehs.Checklists(person).Save(id, Request(0, EhsChecklistUse.Both), person))); Assert.Equal(EhsChecklistUse.Both, await Use());
        Assert.Equal("", Code(await ehs.Checklists(person).Save(id, Request(1, null), person))); Assert.Equal(EhsChecklistUse.Both, await Use());
        Assert.Equal("Ehs.ChecklistUse", Code(await ehs.Checklists(person).Save(id, Request(2, (EhsChecklistUse)7), person)));
        Assert.Contains((await ehs.Checklists(person).History(id)).Value, item => item is { Change: "Used for", OldValue: "Inspections", NewValue: "Inspections and audits" });
    }

    [Fact]
    public async Task Auditors_answer_different_questions_at_the_same_time_and_clash_only_on_the_same_one()
    {
        var lead = await ehs.Person(Worker); var member = await ehs.Person(Worker); var stranger = await ehs.Person(Worker); var id = await ehs.Audit(lead, team: [member]); var (first, second) = ((await Questions(id))[0].Id, (await Questions(id))[1].Id);
        async Task<Result<Guid>> Save(Guid person, params EhsAuditAnswerRequest[] answers) => await ehs.Inspections(person).AnswerAudit(id, new() { Answers = [.. answers] }, person);
        // Both read the audit before either saved.
        Assert.Equal("", Code(await Save(lead, Given(first, "Compliant")))); Assert.Equal("", Code(await Save(member, Given(second, "Dry"))));
        var clash = await Save(member, Given(first, "NotApplicable"), Given(second, "Wet", 1));
        Assert.Equal("Ehs.AnswerChanged", Code(clash)); Assert.Contains("Question 1", clash.Error.Description); Assert.DoesNotContain("Question 2", clash.Error.Description);
        // Nothing of a refused request is kept, and the same answer twice is no clash.
        Assert.Equal(["Compliant", "Dry"], (await Questions(id)).Select(item => item.Answer)); Assert.Equal("", Code(await Save(member, Given(first, "Compliant"))));
        Assert.Equal("", Code(await Save(member, Given(first, "NotApplicable", 1))));
        var shown = (await ehs.InspectionViews(lead).GetOwnAudit(id, lead)).Value;
        Assert.Equal((EhsInspectionStatus.InProgress, "NotApplicable", 2, 1), (shown.Status, shown.Questions[0].Answer, shown.Questions[0].Version, shown.Questions[1].Version));
        Assert.Equal(member, (await Questions(id))[0].AnsweredById);
        Assert.Equal("Ehs.Audit", Code(await Save(stranger, Given(first, "Compliant", 2)))); Assert.Equal("Ehs.Audit", Code(await ehs.InspectionViews(stranger).GetOwnAudit(id, stranger)));
    }

    [Fact]
    public async Task Only_the_lead_submits_what_they_have_seen_with_every_required_answer()
    {
        var lead = await ehs.Person(Worker); var member = await ehs.Person(Worker); var officer = await ehs.Person(Officer); var id = await ehs.Audit(lead, team: [member]); var first = (await Questions(id))[0].Id;
        SubmitEhsAuditRequest Send(int version, string notes = null, params EhsAuditAnswerRequest[] answers) => new() { Version = version, ClosingNotes = notes, Answers = [.. answers] };
        Assert.Equal("Ehs.NotLead", Code(await ehs.Inspections(member).SubmitAudit(id, Send(0), member))); Assert.Equal("Ehs.Audit", Code(await ehs.Inspections(officer).SubmitAudit(id, Send(0), officer)));
        Assert.Equal("Ehs.Unanswered", Code(await ehs.Inspections(lead).SubmitAudit(id, Send(0), lead)));
        Assert.Equal("", Code(await ehs.Inspections(member).AnswerAudit(id, new() { Answers = [Given(first, "NotCompliant")] }, member)));
        // The team saved something the lead has not seen.
        Assert.Equal("Ehs.Changed", Code(await ehs.Inspections(lead).SubmitAudit(id, Send(0), lead))); Assert.Equal("Ehs.NeedsComment", Code(await ehs.Inspections(lead).SubmitAudit(id, Send(1), lead)));
        Assert.Equal("Ehs.TooLong", Code(await ehs.Inspections(lead).SubmitAudit(id, Send(1, new string('a', 4001)), lead)));
        Assert.Equal("", Code(await ehs.Inspections(lead).SubmitAudit(id, Send(1, " One point ", Given(first, "NotCompliant", 1, "Mixed")), lead)));
        var shown = (await ehs.InspectionViews(officer).GetAudit(id, officer)).Value;
        Assert.Equal((EhsInspectionStatus.Submitted, "One point", "Mixed"), (shown.Status, shown.ClosingNotes, shown.Questions[0].Comment));
        Assert.Equal("Ehs.Submitted", Code(await ehs.Inspections(member).AnswerAudit(id, new() { Answers = [Given(first, "Compliant", 2)] }, member)));

        Assert.Equal("", Code(await ehs.Inspections(officer).Return(id, new() { Reason = "Ama forgot", Version = 2 }, officer, EhsInspectionKind.Audit)));
        var alert = Assert.Single(await Alerts(NotificationType.EhsAuditReturned));
        Assert.Equal(new[] { lead, member }.Order(), alert.AssignedUserIds.Order()); Assert.DoesNotContain("Ama", alert.Message); Assert.Empty(await Alerts(NotificationType.EhsInspectionReturned));
        Assert.Equal("Ama forgot", (await ehs.InspectionViews(member).GetOwnAudit(id, member)).Value.ReturnReason);
    }

    [Fact]
    public async Task An_audit_from_outside_without_a_checklist_is_handed_in_with_closing_notes()
    {
        var officer = await ehs.Person(Officer); var lead = await ehs.Person(Worker); var form = await Form(lead); form.ChecklistId = null; form.Type = EhsAuditType.Authority;
        var id = (await ehs.Inspections(officer).PlanAudit(form, officer)).Value;
        Assert.Null((await Stored(id)).ChecklistName); Assert.Empty(await Questions(id));
        Assert.Equal("Ehs.ClosingNotes", Code(await ehs.Inspections(lead).SubmitAudit(id, new() { ClosingNotes = " " }, lead)));
        Assert.Equal("", Code(await ehs.Files(lead).Add(EhsFileOwner.Inspection, id, EhsFixture.File("%PDF-1.7"u8.ToArray()), false, lead)));
        Assert.Equal("", Code(await ehs.Inspections(lead).SubmitAudit(id, new() { ClosingNotes = "Two remarks" }, lead)));
        Assert.Equal("", Code(await ehs.Findings(officer).Add(new() { InspectionId = id, Title = "Label", Description = "Missing", TypeId = await ehs.Choice(EhsListKind.FindingType, "Remark"), Version = 1 }, officer)));
        Assert.Single((await ehs.Findings(officer).OfInspection(id, officer, EhsInspectionKind.Audit)).Value);
        // Searching does not stumble over a missing checklist.
        Assert.Single((await ehs.InspectionViews(officer).Audits(new() { Search = "waste", Type = EhsAuditType.Authority }, officer)).Value.Data); Assert.Empty((await ehs.InspectionViews(officer).Audits(new() { Type = EhsAuditType.Internal }, officer)).Value.Data);
    }

    [Fact]
    public async Task Another_lead_or_day_needs_a_reason_and_only_new_people_are_told()
    {
        var officer = await ehs.Person(Officer); var lead = await ehs.Person(Worker); var member = await ehs.Person(Worker); var next = await ehs.Person(Worker); var form = await Form(lead, member); var id = (await ehs.Inspections(officer).PlanAudit(form, officer)).Value;
        UpdateEhsAuditRequest Change(int version, Action<UpdateEhsAuditRequest> change)
        {
            var sent = new UpdateEhsAuditRequest { Title = form.Title, SiteIds = form.SiteIds, InspectorId = lead, PlannedFrom = form.PlannedFrom, DueDate = form.DueDate, Scope = form.Scope, Standard = form.Standard, TeamIds = [member], Outsiders = [new() { Name = "Kofi Example", Organisation = "Example Labs" }], Version = version };
            change(sent); return sent;
        }
        async Task<string> Save(UpdateEhsAuditRequest sent) => Code(await ehs.Inspections(officer).SaveAudit(id, sent, officer));
        Assert.Equal("Ehs.Reason", await Save(Change(0, sent => sent.InspectorId = next))); Assert.Equal("Ehs.Reason", await Save(Change(0, sent => sent.DueDate = Today.AddDays(9)))); Assert.Equal("Ehs.Reason", await Save(Change(0, sent => sent.PlannedFrom = Today.AddDays(4))));
        Assert.Equal("", await Save(Change(0, _ => { })));
        Assert.Equal(["Assigned"], (await ehs.InspectionViews(officer).History(id, officer, EhsInspectionKind.Audit)).Value.Select(item => item.Change));
        // The lead changes places with somebody in the team.
        Assert.Equal("", await Save(Change(1, sent => { sent.InspectorId = member; sent.TeamIds = [lead, next, member]; sent.Outsiders = []; sent.Reason = "On leave"; })));
        var stored = await Stored(id); Assert.Equal(member, stored.InspectorId); Assert.Equal(new[] { lead, next }.Order(), stored.Audit.Members.Select(item => item.UserId).Order());
        Assert.Equal(new[] { lead, member, next }.Order(), (await Alerts(NotificationType.EhsAuditAssigned))[1].AssignedUserIds.Order());
        var history = (await ehs.InspectionViews(officer).History(id, officer, EhsInspectionKind.Audit)).Value;
        Assert.Contains(history, item => item is { Change: "Lead auditor", Reason: "On leave" }); Assert.Contains(history, item => item is { Change: "Team", Reason: null }); Assert.Contains(history, item => item is { Change: "Auditors from outside", OldValue: "Kofi Example (Example Labs)", NewValue: null });
        Assert.Equal("", await Save(Change(2, sent => { sent.InspectorId = member; sent.TeamIds = []; sent.Outsiders = []; })));
        Assert.Equal("Ehs.Audit", Code(await ehs.InspectionViews(lead).GetOwnAudit(id, lead)));
        // One without a checklist can never become an internal one.
        var outside = await Form(lead); outside.ChecklistId = null; outside.Type = EhsAuditType.CustomerOrSupplier; id = (await ehs.Inspections(officer).PlanAudit(outside, officer)).Value;
        Assert.Equal("Ehs.Checklist", await Save(Change(0, _ => { })));
    }

    [Theory]
    [InlineData(true, "Ehs.Auditor")] [InlineData(false, "")]
    public async Task An_auditor_is_not_responsible_for_an_action_of_their_own_audit_while_the_rule_is_on(bool rule, string code)
    {
        var officer = await ehs.Person([.. Officer, PermissionKeys.CanEditEhsRules]); var lead = await ehs.Person(Worker); var member = await ehs.Person(Worker); var other = await ehs.Person(Worker);
        if (!rule) Assert.True((await ehs.Setup(officer).UpdateRules(new() { RepeatOverdueDays = 7, AuditorsNotResponsible = false }, officer)).IsSuccess);
        var id = await ehs.Audit(lead, EhsInspectionStatus.Submitted, team: [member]);
        CreateEhsActionRequest Action(Guid person, Guid record) => new() { InspectionId = record, Title = "Sort it", ResponsibleId = person, DueDate = Today };
        Assert.Equal(code, Code(await ehs.Actions(officer).Give(Action(lead, id), officer))); Assert.Equal(code, Code(await ehs.Actions(officer).Give(Action(member, id), officer)));
        var action = (await ehs.Actions(officer).Give(Action(other, id), officer)).Value;
        Assert.Equal(code, Code(await ehs.Actions(officer).Save(action, new() { Title = "Sort it", ResponsibleId = member, DueDate = Today, Reason = "Leave" }, officer)));
        Assert.Equal(rule ? new[] { lead, member }.Order() : [], (await ehs.InspectionViews(officer).GetAudit(id, officer)).Value.NotResponsible.Order());
        // The rule is about audits only.
        var inspector = await ehs.Person([.. Officer, PermissionKeys.CanViewAllEhsInspections]); var inspection = await ehs.Inspection(inspector, EhsInspectionStatus.Submitted);
        Assert.Equal("", Code(await ehs.Actions(inspector).Give(Action(inspector, inspection), inspector)));
    }

    [Fact]
    public async Task The_team_adds_and_removes_the_files_that_answer_and_nobody_else()
    {
        var officer = await ehs.Person(Officer); var lead = await ehs.Person(Worker); var member = await ehs.Person(Worker); var stranger = await ehs.Person(Worker); var inspections = await ehs.Person([PermissionKeys.CanViewAllEhsInspections, PermissionKeys.CanEditEhsInspection, .. Files]);
        var id = await ehs.Audit(lead, team: [member], types: [EhsQuestionType.Signature, EhsQuestionType.File]); var signature = (await Questions(id))[0].Id;
        async Task<Result<EhsFileDto>> Add(Guid person, Guid? question = null) => await ehs.Files(person).Add(EhsFileOwner.Inspection, id, EhsFixture.File(), false, person, questionId: question);
        var signed = (await Add(member, signature)).Value.Id;
        Assert.Equal("Ehs.Signed", Code(await Add(lead, signature))); Assert.Equal("Ehs.File", Code(await Add(officer, (await Questions(id))[1].Id))); Assert.Equal("", Code(await Add(officer)));
        foreach (var person in new[] { stranger, inspections })
        {
            Assert.Equal("Ehs.Record", Code(await Add(person))); Assert.Equal("Ehs.File", Code(await ehs.Files(person).Open(signed, person))); Assert.Equal("Ehs.File", Code(await ehs.Files(person).Remove(signed, person)));
        }
        Assert.True((await ehs.Files(member).Open(signed, member)).IsSuccess); Assert.Equal("", Code(await ehs.Files(lead).Remove(signed, lead)));
        await ehs.SetInspectionStatus(id, EhsInspectionStatus.Submitted); Assert.Equal("Ehs.Locked", Code(await Add(member, signature)));
    }

    [Fact]
    public async Task An_audit_is_reminded_by_its_own_alert_to_the_lead_and_their_manager()
    {
        var lead = await ehs.Person(); var member = await ehs.Person(); var manager = await ehs.Person(); await ehs.Manages(manager, lead); var id = await ehs.Audit(lead, days: -1, team: [member]);
        Assert.Equal(0, await ehs.Reminders().RemindInspections(DateTime.UtcNow)); Assert.Equal(1, await ehs.Reminders().RemindAudits(DateTime.UtcNow)); Assert.Equal(0, await ehs.Reminders().RemindAudits(DateTime.UtcNow));
        var alert = Assert.Single(await Alerts(NotificationType.EhsAuditDue));
        Assert.Equal([lead, manager], alert.AssignedUserIds); Assert.Equal((id, "EhsAudit"), (alert.RelatedEntityId!.Value, alert.RelatedEntityType)); Assert.StartsWith("EHS audit ", alert.Message); Assert.Empty(await Alerts(NotificationType.EhsInspectionDue));
    }

    [Fact]
    public async Task An_audit_stays_when_the_accounts_of_its_auditors_are_deleted()
    {
        var officer = await ehs.Person(Officer); var lead = await ehs.Person(Worker); var member = await ehs.Person(Worker); var id = await ehs.Audit(lead, team: [member]);
        await using (var db = ehs.Db()) { foreach (var user in await db.Users.Where(item => item.Id == lead || item.Id == member).ToListAsync()) user.DeletedAt = DateTime.UtcNow; await db.SaveChangesAsync(); }
        Assert.Null(Assert.Single((await ehs.InspectionViews(officer).Audits(new(), officer)).Value.Data).Inspector);
        var team = Assert.Single((await ehs.InspectionViews(officer).GetAudit(id, officer)).Value.Team); Assert.Equal((member, (string)null), (team.Id, team.Name));
    }

    [Theory]
    [InlineData("GetEhsAuditChecklists", PermissionKeys.CanCreateEhsAudit)] [InlineData("CreateEhsAudit", PermissionKeys.CanCreateEhsAudit)] [InlineData("UpdateEhsAudit", PermissionKeys.CanEditEhsAudit)]
    [InlineData("ReturnEhsAudit", PermissionKeys.CanReturnEhsAudit)] [InlineData("CancelEhsAudit", PermissionKeys.CanCancelEhsAudit)] [InlineData("RequestEhsAuditClosure", PermissionKeys.CanRequestEhsAuditClosure)]
    [InlineData("CloseEhsAudit", PermissionKeys.CanCloseEhsAudit)] [InlineData("ReturnEhsAuditClosure", PermissionKeys.CanCloseEhsAudit)] [InlineData("ReopenEhsAudit", PermissionKeys.CanReopenEhsAudit)]
    [InlineData("GetOwnEhsAudits", PermissionKeys.CanViewOwnEhsWork)] [InlineData("GetOwnEhsAudit", PermissionKeys.CanViewOwnEhsWork)] [InlineData("SaveEhsAuditAnswers", PermissionKeys.CanViewOwnEhsWork)] [InlineData("SubmitEhsAudit", PermissionKeys.CanViewOwnEhsWork)]
    public void Each_address_names_its_key(string name, string key)
    {
        var method = typeof(EhsAuditsController).GetMethod(name)!;
        Assert.Equal(key, Assert.Single(method.GetCustomAttributes<AuthorizeAttribute>()).Policy); Assert.Empty(method.GetCustomAttributes<AllowAnonymousAttribute>());
        Assert.Single(PermissionUtils.GeneratePermissions(), item => item.Key == key);
    }

    [Fact]
    public void Reading_takes_the_audit_keys_and_no_inspection_key()
    {
        string[] view = [PermissionKeys.CanViewAllEhsAudits, PermissionKeys.CanViewTeamEhsAudits];
        AnyPermissionAttribute Any(Type controller, string name) => controller.GetMethod(name)!.GetCustomAttribute<AnyPermissionAttribute>()!;
        foreach (var name in new[] { "GetEhsAudits", "GetEhsAudit", "GetEhsAuditHistory" }) Assert.Equal(view, Any(typeof(EhsAuditsController), name).Keys);
        Assert.Equal(view, Any(typeof(EhsFindingsController), "GetEhsFindingsOfAudit").Keys); Assert.Equal(view, Any(typeof(EhsActionsController), "GetEhsActionsOfAudit").Keys);
        Assert.Equal([PermissionKeys.CanCreateEhsAudit, PermissionKeys.CanEditEhsAudit, .. view], Any(typeof(EhsAuditsController), "GetEhsAuditors").Keys);
        // The two tests name every address of the controller.
        Assert.Equal(17, typeof(EhsAuditsController).GetMethods().Count(item => item.GetCustomAttributes<HttpMethodAttribute>().Any()));
        // Nine for the work on audits, and the one to print them.
        Assert.Equal(10, PermissionUtils.GeneratePermissions().Count(item => item.SubModule == "EHS Audits"));
    }
}
