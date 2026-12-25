using APP.Services.Approvals;
using APP.Utils;
using DOMAIN.Entities.Ehs;
using DOMAIN.Entities.Notifications;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace APP.Tests.Ehs;

/// <summary>Audits on a real PostgreSQL: auditors at the same time, numbers, and the queries.</summary>
public sealed class EhsAuditPostgresTests(EhsDatabase database) : IClassFixture<EhsDatabase>
{
    private static readonly string[] Officer = [PermissionKeys.CanViewAllEhsAudits, PermissionKeys.CanCreateEhsAudit, PermissionKeys.CanEditEhsAudit, PermissionKeys.CanReturnEhsAudit, PermissionKeys.CanCancelEhsAudit, PermissionKeys.CanRequestEhsAuditClosure,
        PermissionKeys.CanCloseEhsAudit, PermissionKeys.CanReopenEhsAudit, PermissionKeys.CanViewAllEhsInspections, PermissionKeys.CanCreateEhsInspection, PermissionKeys.CanCreateEhsFinding, PermissionKeys.CanCreateEhsAction, PermissionKeys.CanCancelEhsAction,
        PermissionKeys.CanViewAllEhsActions, PermissionKeys.CanViewOwnEhsWork, PermissionKeys.CanAddEhsFile, PermissionKeys.CanViewEhsFile, PermissionKeys.CanRemoveEhsFile];
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);
    private readonly EhsFixture ehs = new(database.Options);

    private static T Good<T>(SHARED.Result<T> result) { Assert.True(result.IsSuccess, result.IsSuccess ? "" : $"{result.Error.Code}: {result.Error.Description}"); return result.Value; }
    private async Task<List<Guid>> Questions(Guid id) { await using var db = database.Open(); return await db.EhsInspectionQuestions.Where(item => item.InspectionId == id).OrderBy(item => item.Order).Select(item => item.Id).ToListAsync(); }
    private async Task<Guid> Checklist() { var id = await ehs.Checklist(); await using var db = database.Open(); await db.EhsChecklists.Where(item => item.Id == id).ExecuteUpdateAsync(set => set.SetProperty(item => item.UsedFor, EhsChecklistUse.Both)); return id; }

    [EhsPostgresFact]
    public async Task Two_auditors_saving_at_once_keep_both_answers_and_the_same_question_is_answered_once()
    {
        var lead = await ehs.Person(Officer); var member = await ehs.Person(Officer);
        for (var round = 0; round < 5; round++)
        {
            var id = await ehs.Audit(lead, team: [member], types: [.. Enumerable.Repeat(EhsQuestionType.ShortAnswer, 6)]); var questions = await Questions(id);
            Task<SHARED.Result<Guid>> Save(Guid person, Guid question, string answer) => ehs.Inspections(person).AnswerAudit(id, new() { Answers = [new() { QuestionId = question, Answer = answer }] }, person);
            var apart = await Task.WhenAll(questions.Take(5).Select((question, place) => Save(place % 2 == 0 ? lead : member, question, $"Answer {place}")));
            Assert.All(apart, item => Good(item));
            var same = await Task.WhenAll(Enumerable.Range(0, 4).Select(place => Save(place % 2 == 0 ? lead : member, questions[5], $"Mine {place}")));
            Assert.Single(same, item => item.IsSuccess); Assert.All(same.Where(item => item.IsFailure), item => Assert.Equal("Ehs.AnswerChanged", item.Error.Code));
            await using var db = database.Open();
            var stored = await db.EhsInspectionQuestions.Where(item => item.InspectionId == id).OrderBy(item => item.Order).ToListAsync();
            Assert.Equal(["Answer 0", "Answer 1", "Answer 2", "Answer 3", "Answer 4"], stored.Take(5).Select(item => item.Answer)); Assert.All(stored, item => Assert.Equal(1, item.Version));
            Assert.Equal(6, (await db.EhsInspections.SingleAsync(item => item.Id == id)).Version);
        }
    }

    [EhsPostgresFact]
    public async Task Submitting_while_the_team_saves_hands_in_only_what_the_lead_has_seen()
    {
        var lead = await ehs.Person(Officer); var member = await ehs.Person(Officer);
        for (var round = 0; round < 8; round++)
        {
            var id = await ehs.Audit(lead, team: [member], types: [EhsQuestionType.ShortAnswer, EhsQuestionType.ShortAnswer]); var questions = await Questions(id);
            var submitting = ehs.Inspections(lead).SubmitAudit(id, new() { Answers = [new() { QuestionId = questions[0], Answer = "Dry" }] }, lead);
            var saving = ehs.Inspections(member).AnswerAudit(id, new() { Answers = [new() { QuestionId = questions[1], Answer = "Late" }] }, member);
            await Task.WhenAll(submitting, saving);
            Assert.True(submitting.Result.IsSuccess ^ saving.Result.IsSuccess);
            Assert.Equal(submitting.Result.IsSuccess ? "Ehs.Submitted" : "Ehs.Changed", (submitting.Result.IsSuccess ? saving.Result : submitting.Result).Error.Code);
        }
    }

    [EhsPostgresFact]
    public async Task Audits_and_inspections_made_at_once_each_count_in_their_own_series()
    {
        var officer = await ehs.Person(Officer); var checklist = await Checklist(); var site = await ehs.Site(); var year = DateTime.UtcNow.Year;
        async Task<int> Last(string prefix) { await using var db = database.Open(); return (await db.EhsInspections.Where(item => item.Number.StartsWith(prefix)).Select(item => item.Number).ToListAsync()).Select(item => int.Parse(item[prefix.Length..])).DefaultIfEmpty(0).Max(); }
        var (audits, inspections) = (await Last($"EHA-{year}-"), await Last($"INS-{year}-"));
        var made = await Task.WhenAll(Enumerable.Range(0, 12).Select(place => place % 2 == 0
            ? ehs.Inspections(officer).PlanAudit(new() { ChecklistId = place % 4 == 0 ? checklist : null, Type = EhsAuditType.Authority, Title = "At once", Scope = "Yard", SiteIds = [site], InspectorId = officer, PlannedFrom = Today, DueDate = Today }, officer)
            : ehs.Inspections(officer).Give(new() { ChecklistId = checklist, Title = "At once", SiteIds = [site], InspectorId = officer, DueDate = Today }, officer)));
        var ids = made.Select(Good).ToList();
        await using var db = database.Open();
        var numbers = await db.EhsInspections.Where(item => ids.Contains(item.Id)).OrderBy(item => item.Number).Select(item => item.Number).ToListAsync();
        Assert.Equal([.. Enumerable.Range(audits + 1, 6).Select(item => $"EHA-{year}-{item:0000}"), .. Enumerable.Range(inspections + 1, 6).Select(item => $"INS-{year}-{item:0000}")], numbers);
    }

    [EhsPostgresFact]
    public async Task An_audit_goes_the_whole_way_with_real_queries_and_no_inspection_list_shows_it()
    {
        var officer = await ehs.Person(Officer); var closer = await ehs.Person(Officer); var lead = await ehs.Person(PermissionKeys.CanViewOwnEhsWork); var member = await ehs.Person(PermissionKeys.CanViewOwnEhsWork); var next = await ehs.Person(PermissionKeys.CanViewOwnEhsWork);
        var site = await ehs.Site(); var type = await ehs.Choice(EhsListKind.FindingType, "Remark"); var before = Good(await ehs.Overview(officer).Get(officer));
        UpdateEhsAuditRequest Form(int version, params Guid[] team) => new() { Title = "Waste audit", Scope = "Waste", Standard = "ISO 14001", Type = EhsAuditType.CustomerOrSupplier, SiteIds = [site], InspectorId = lead, TeamIds = [.. team], Outsiders = [new() { Name = "Kofi Example" }, new() { Name = "Esi Example", Organisation = "Example Labs" }], PlannedFrom = Today, DueDate = Today.AddDays(2), Version = version };
        var first = Form(0, member);
        var id = Good(await ehs.Inspections(officer).PlanAudit(new() { ChecklistId = await Checklist(), Title = first.Title, Scope = first.Scope, Standard = first.Standard, Type = first.Type, SiteIds = first.SiteIds, InspectorId = lead, TeamIds = first.TeamIds, Outsiders = first.Outsiders, PlannedFrom = first.PlannedFrom, DueDate = first.DueDate }, officer));
        // Somebody leaves the team and comes back, which uses the same unique key again.
        Good(await ehs.Inspections(officer).SaveAudit(id, Form(0, next), officer)); Good(await ehs.Inspections(officer).SaveAudit(id, Form(1, member, next), officer));
        var questions = await Questions(id);
        Good(await ehs.Inspections(member).AnswerAudit(id, new() { Answers = [new() { QuestionId = questions[0], Answer = "NotCompliant", Comment = "Mixed" }] }, member));
        Good(await ehs.Inspections(lead).SubmitAudit(id, new() { ClosingNotes = "One remark", Version = 3 }, lead));
        Good(await ehs.Inspections(officer).Return(id, new() { Reason = "Look again", Version = 4 }, officer, EhsInspectionKind.Audit));
        Assert.Equal("Look again", Good(await ehs.InspectionViews(member).GetOwnAudit(id, member)).ReturnReason);
        Good(await ehs.Inspections(lead).SubmitAudit(id, new() { ClosingNotes = "One remark", Version = 5 }, lead));

        var finding = Good(await ehs.Findings(officer).Add(new() { InspectionId = id, Title = "Mixed waste", Description = "Paper with glass", TypeId = type, QuestionId = questions[0], Version = 6 }, officer));
        Assert.Equal("Ehs.Auditor", (await ehs.Actions(officer).Give(new() { InspectionId = id, Title = "Sort it", ResponsibleId = member, DueDate = Today }, officer)).Error.Code);
        var action = Good(await ehs.Actions(officer).Give(new() { InspectionId = id, FindingId = finding, Title = "Sort it", ResponsibleId = officer, DueDate = Today }, officer));
        Assert.Equal(EhsInspectionKind.Audit, Good(await ehs.ActionViews(officer).List(new() { Search = "EHA-" }, officer)).Data.Single(item => item.Id == action).InspectionKind);
        Assert.Single(Good(await ehs.Findings(officer).OfInspection(id, officer, EhsInspectionKind.Audit))); Assert.Single(Good(await ehs.ActionViews(officer).OfInspection(id, officer, EhsInspectionKind.Audit)));
        Good(await ehs.ActionViews(officer).Get(action, officer)); await ehs.Reminders().RemindActions(DateTime.UtcNow.AddDays(1));

        var shown = Good(await ehs.InspectionViews(officer).GetAudit(id, officer));
        Assert.Equal((2, 2, "Kofi Example", "One remark", true), (shown.Team.Count, shown.Outsiders.Count, shown.Outsiders[0].Name, shown.ClosingNotes, shown.HasFollowUp)); Assert.Equal(3, shown.NotResponsible.Count);
        var found = Good(await ehs.InspectionViews(officer).Audits(new() { Search = "waste", Status = EhsInspectionStatus.Submitted, Type = EhsAuditType.CustomerOrSupplier, SiteId = site, InspectorId = lead, From = Today, To = Today.AddDays(9) }, officer)).Data;
        Assert.Equal(id, Assert.Single(found).Id); Assert.Contains(Good(await ehs.InspectionViews(next).OwnAudits(true, 1, 20, next)).Data, item => item.Id == id && !item.IsLead);
        Assert.DoesNotContain(Good(await ehs.InspectionViews(officer).List(new() { PageSize = 100, Search = "Waste audit" }, officer)).Data, item => item.Id == id); Assert.Empty(Good(await ehs.InspectionViews(lead).Own(true, 1, 20, lead)).Data);

        Good(await ehs.Actions(officer).Cancel(action, new() { Reason = "Done otherwise" }, officer));
        Good(await ehs.Inspections(officer).RequestClosure(id, 7, officer, EhsInspectionKind.Audit));
        await using (var db = database.Open()) Assert.Equal(DirectApprovalTypes.EhsAudit, Assert.Single(await DirectApprovals.Waiting(db, closer, []), item => item.Document.Id == id).Type.Name);
        Good(await ehs.Inspections(closer).Close(id, 8, closer, EhsInspectionKind.Audit));
        Good(await ehs.Inspections(officer).Reopen(id, new() { Reason = "New facts", Version = 9 }, officer, EhsInspectionKind.Audit));
        Assert.NotEmpty(Good(await ehs.InspectionViews(officer).History(id, officer, EhsInspectionKind.Audit)));
        var after = Good(await ehs.Overview(officer).Get(officer)); Assert.Equal((before.Inspections.ToDo, before.Inspections.Submitted, before.OpenActions), (after.Inspections.ToDo, after.Inspections.Submitted, after.OpenActions));
        Good(await ehs.Inspections(officer).Cancel(id, new() { Reason = "Twice", Version = 10 }, officer, EhsInspectionKind.Audit));
    }

    [EhsPostgresFact]
    public async Task A_reminder_of_an_audit_is_sent_once_when_two_servers_run_at_once()
    {
        var id = await ehs.Audit(await ehs.Person(), days: -1);
        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => ehs.Reminders().RemindAudits(DateTime.UtcNow))); await ehs.Reminders().RemindInspections(DateTime.UtcNow);
        await using var db = database.Open();
        Assert.Equal(NotificationType.EhsAuditDue, Assert.Single(await db.Set<AlertDispatchRequest>().Where(item => item.RelatedEntityId == id).ToListAsync()).Type);
    }

    [EhsPostgresFact]
    public async Task The_database_itself_refuses_a_second_audit_for_one_record()
    {
        var id = await ehs.Audit(await ehs.Person());
        await using var db = database.Open(); db.EhsAudits.Add(new() { Id = Guid.NewGuid(), InspectionId = id, PlannedFrom = DateTime.UtcNow });
        Assert.Equal("23505", Assert.IsType<PostgresException>((await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync())).InnerException).SqlState);
    }
}

/// <summary>The audit migration on a database where inspections, checklists and rules are in use.</summary>
public sealed class EhsAuditMigrationTests(EhsDatabase database) : IClassFixture<EhsDatabase>
{
    [EhsPostgresFact]
    public async Task What_was_there_stays_an_inspection_a_checklist_for_inspections_and_a_rule_that_is_on()
    {
        var ehs = new EhsFixture(database.Options); var person = await ehs.Person(PermissionKeys.CanViewAllEhsInspections, PermissionKeys.CanViewAllEhsAudits, PermissionKeys.CanViewOwnEhsWork); var id = await ehs.Inspection(person);
        await using var db = database.Open();
        await EhsDatabase.Migrate(db, up: false, "_AddEhsAudits"); await EhsDatabase.Migrate(db, up: true, "_AddEhsAudits");
        Assert.Equal(EhsInspectionKind.Inspection, (await db.EhsInspections.SingleAsync()).Kind); Assert.Equal(EhsChecklistUse.Inspections, (await db.EhsChecklists.SingleAsync()).UsedFor); Assert.True((await db.EhsRules.SingleAsync()).AuditorsNotResponsible);
        Assert.All(await db.EhsInspectionQuestions.ToListAsync(), item => Assert.Equal(0, item.Version));
        Assert.Equal(id, Assert.Single((await ehs.InspectionViews(person).List(new(), person)).Value.Data).Id); Assert.Empty((await ehs.InspectionViews(person).Audits(new(), person)).Value.Data);
        // No role gets a new key.
        Assert.False(await db.RoleClaims.AnyAsync(item => item.RoleId == EhsDatabase.Role && item.ClaimValue.Contains("Audit")));
    }
}
