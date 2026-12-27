using APP.Services.Approvals;
using APP.Services.Ehs;
using APP.Utils;
using DOMAIN.Entities.Ehs;
using DOMAIN.Entities.Notifications;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace APP.Tests.Ehs;

/// <summary>Checklists and inspections on a real PostgreSQL: people at the same time, the queries, and the migration on a database in use.</summary>
public sealed class EhsInspectionPostgresTests(EhsDatabase database) : IClassFixture<EhsDatabase>
{
    private static readonly string[] Officer = [PermissionKeys.CanViewAllEhsInspections, PermissionKeys.CanCreateEhsInspection, PermissionKeys.CanEditEhsInspection, PermissionKeys.CanReturnEhsInspection, PermissionKeys.CanCancelEhsInspection,
        PermissionKeys.CanCreateEhsFinding, PermissionKeys.CanCreateEhsAction, PermissionKeys.CanCloseEhsAction, PermissionKeys.CanViewAllEhsActions, PermissionKeys.CanViewOwnEhsWork, PermissionKeys.CanViewEhsChecklists, PermissionKeys.CanCreateEhsChecklist,
        PermissionKeys.CanEditEhsChecklist, PermissionKeys.CanDeleteEhsChecklist, PermissionKeys.CanAddEhsFile, PermissionKeys.CanViewEhsFile, PermissionKeys.CanRemoveEhsFile];
    private static readonly string[] Closers = [PermissionKeys.CanViewAllEhsInspections, PermissionKeys.CanRequestEhsInspectionClosure, PermissionKeys.CanCloseEhsInspection, PermissionKeys.CanReopenEhsInspection, PermissionKeys.CanCreateEhsAction, PermissionKeys.CanViewOwnEhsWork];
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);
    private readonly EhsFixture ehs = new(database.Options);

    private static T Good<T>(SHARED.Result<T> result) { Assert.True(result.IsSuccess, result.IsSuccess ? "" : $"{result.Error.Code}: {result.Error.Description}"); return result.Value; }

    [EhsPostgresFact]
    public async Task Inspections_made_at_once_each_get_their_own_number()
    {
        var officer = await ehs.Person(Officer); var checklist = await ehs.Checklist(); var site = await ehs.Site();
        var made = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => ehs.Inspections(officer).Give(new() { ChecklistId = checklist, Title = "At once", SiteIds = [site], InspectorId = officer, DueDate = Today }, officer)));
        var ids = made.Select(Good).ToList();
        await using var db = database.Open();
        Assert.Equal(8, await db.EhsInspections.Where(item => ids.Contains(item.Id)).Select(item => item.Number).Distinct().CountAsync());
    }

    [EhsPostgresFact]
    public async Task Answers_saved_at_once_do_not_overwrite_each_other()
    {
        var officer = await ehs.Person(Officer); var id = await ehs.Inspection(officer);
        await using var db = database.Open();
        var question = await db.EhsInspectionQuestions.Where(item => item.InspectionId == id && item.Order == 2).Select(item => item.Id).SingleAsync();
        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(number => ehs.Inspections(officer).Answer(id, new() { Answers = [new() { QuestionId = question, Answer = $"Answer {number}" }] }, officer)));
        Assert.Single(results, item => item.IsSuccess);
        Assert.All(results.Where(item => item.IsFailure), item => Assert.Equal("Ehs.Changed", item.Error.Code));
    }

    [EhsPostgresFact]
    public async Task An_inspection_never_copies_half_of_a_change_and_a_used_checklist_is_never_deleted()
    {
        var officer = await ehs.Person(Officer); var site = await ehs.Site();
        for (var round = 0; round < 5; round++)
        {
            var checklist = await ehs.Checklist(EhsQuestionType.ShortAnswer, EhsQuestionType.ShortAnswer, EhsQuestionType.ShortAnswer);
            var change = new SaveEhsChecklistRequest { Name = $"New {Guid.NewGuid():N}", Active = true, Questions = Enumerable.Range(0, 3).Select(number => new SaveEhsQuestionRequest { Text = $"New {number}", Type = EhsQuestionType.Date }).ToList() };
            var changing = ehs.Checklists(officer).Save(checklist, change, officer);
            var given = ehs.Inspections(officer).Give(new() { ChecklistId = checklist, Title = "Race", SiteIds = [site], InspectorId = officer, DueDate = Today }, officer);
            var removing = ehs.Checklists(officer).Remove(checklist, 1, officer);
            await Task.WhenAll(changing, given, removing);
            await using var db = database.Open();
            var there = await db.EhsChecklists.AnyAsync(item => item.Id == checklist);
            Assert.Equal(!there, removing.Result.IsSuccess);
            if (!given.Result.IsSuccess) { Assert.False(there); continue; }
            Assert.True(there);
            var types = await db.EhsInspectionQuestions.Where(item => item.InspectionId == given.Result.Value).Select(item => item.Type).ToListAsync();
            Assert.Equal(3, types.Count); Assert.Single(types.Distinct());
        }
    }

    [EhsPostgresFact]
    public async Task A_deleted_checklist_keeps_its_history_and_frees_its_name()
    {
        var officer = await ehs.Person(Officer); var name = $"Name {Guid.NewGuid():N}";
        SaveEhsChecklistRequest Form() => new() { Name = name, Active = true, Questions = [new() { Text = "Clean?", Type = EhsQuestionType.Compliance }] };
        var id = Good(await ehs.Checklists(officer).Add(Form(), officer));
        Good(await ehs.Checklists(officer).Remove(id, 0, officer));
        await using var db = database.Open();
        Assert.False(await db.EhsChecklists.AnyAsync(item => item.Id == id)); Assert.False(await db.EhsChecklistQuestions.AnyAsync(item => item.ChecklistId == id));
        Assert.Equal(1, await db.EhsHistory.CountAsync(item => item.ChecklistId == id && item.Change == "Checklist deleted"));
        Good(await ehs.Checklists(officer).Add(Form(), officer));
    }

    [EhsPostgresFact]
    public async Task Closing_is_decided_once_and_never_with_an_action_that_came_in_between()
    {
        var asker = await ehs.Person(Closers); var people = new[] { await ehs.Person(Closers), await ehs.Person(Closers) };
        for (var round = 0; round < 5; round++)
        {
            var id = await ehs.Inspection(asker, EhsInspectionStatus.Submitted);
            var asked = await Task.WhenAll(ehs.Inspections(asker).RequestClosure(id, 0, asker), ehs.Actions(asker).Give(new() { InspectionId = id, Title = "Late", ResponsibleId = asker, DueDate = Today }, asker));
            Assert.Single(asked, item => item.IsSuccess);
            Assert.Contains(asked.Single(item => item.IsFailure).Error.Code, new[] { "Ehs.NotReady", "Ehs.Locked" });

            var waits = await ehs.Inspection(asker, EhsInspectionStatus.Submitted);
            Good(await ehs.Inspections(asker).RequestClosure(waits, 0, asker));
            var results = await Task.WhenAll(ehs.Inspections(people[0]).Close(waits, 1, people[0]), ehs.Inspections(people[1]).ReturnClosure(waits, new() { Reason = "Not yet", Version = 1 }, people[1]), ehs.Inspections(people[1]).Close(waits, 1, people[1]));
            Assert.Single(results, item => item.IsSuccess);
            Assert.All(results.Where(item => item.IsFailure), item => Assert.Equal("Ehs.Changed", item.Error.Code));
            await using var db = database.Open();
            Assert.Single(await db.ApprovalActionLogs.Where(item => item.ModelId == waits).ToListAsync());
        }
    }

    [EhsPostgresFact]
    public async Task An_inspection_is_closed_opened_again_and_counted_with_real_queries()
    {
        var asker = await ehs.Person(Closers); var closer = await ehs.Person(Closers); var id = await ehs.Inspection(asker, EhsInspectionStatus.Submitted);
        await using (var db = database.Open()) { db.EhsInspectionSites.Add(new() { Id = Guid.NewGuid(), InspectionId = id, SiteId = await ehs.Site() }); await db.SaveChangesAsync(); }
        Good(await ehs.Inspections(asker).RequestClosure(id, 0, asker));
        // A site is deleted while it waits: the approver still finds it, by its number and sites.
        await using (var db = database.Open()) { var site = await db.EhsInspectionSites.Where(item => item.InspectionId == id).Select(item => item.SiteId).FirstAsync(); await db.Sites.Where(item => item.Id == site).ExecuteUpdateAsync(set => set.SetProperty(item => item.DeletedAt, DateTime.UtcNow)); }
        await using (var db = database.Open()) Assert.EndsWith(" · Example site, Example site", Assert.Single(await DirectApprovals.Waiting(db, closer, [], only: DirectApprovalTypes.EhsInspection), item => item.Document.Id == id).Document.Code);
        Assert.True(Good(await ehs.InspectionViews(closer).Get(id, closer)).MayDecideClosure);
        Good(await ehs.Inspections(closer).ReturnClosure(id, new() { Reason = "Add a photo", Version = 1 }, closer));
        Assert.Equal("Add a photo", Good(await ehs.InspectionViews(asker).Get(id, asker)).StatusReason);
        Good(await ehs.Inspections(asker).RequestClosure(id, 2, asker)); Good(await ehs.Inspections(closer).Close(id, 3, closer));
        Assert.Equal("Test Person", Good(await ehs.InspectionViews(asker).Get(id, asker)).ClosedBy);
        var before = Good(await ehs.Overview(asker).Get(asker));
        Good(await ehs.Inspections(asker).Reopen(id, new() { Reason = "New facts", Version = 4 }, asker));
        await ehs.InspectionAction(id, asker, days: -1);
        var after = Good(await ehs.Overview(asker).Get(asker));
        Assert.Equal((1, 1, 1), (after.Inspections.Submitted - before.Inspections.Submitted, after.OpenActions - before.OpenActions, after.OverdueActions - before.OverdueActions));
    }

    [EhsPostgresFact]
    public async Task The_same_checklist_name_at_once_makes_one()
    {
        var officer = await ehs.Person(Officer); var name = $"Name {Guid.NewGuid():N}";
        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => ehs.Checklists(officer).Add(new() { Name = name, Questions = [new() { Text = "Clean?", Type = EhsQuestionType.Compliance }] }, officer)));
        Assert.Single(results, item => item.IsSuccess);
        Assert.All(results.Where(item => item.IsFailure), item => Assert.Equal("Ehs.ChecklistName", item.Error.Code));
    }

    [EhsPostgresFact]
    public async Task A_reminder_is_sent_once_when_two_servers_run_at_once()
    {
        var worker = await ehs.Person(); var id = await ehs.Inspection(worker, days: -1);
        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => ehs.Reminders().RemindInspections(DateTime.UtcNow)));
        await using var db = database.Open();
        Assert.Equal(1, await db.Set<AlertDispatchRequest>().CountAsync(item => item.RelatedEntityId == id && item.Type == NotificationType.EhsInspectionDue));
    }

    [EhsPostgresFact]
    public async Task An_inspection_is_changed_answered_returned_and_followed_up_with_real_queries()
    {
        var officer = await ehs.Person(Officer); var next = await ehs.Person(Officer); var site = await ehs.Site(); var other = await ehs.Site(); var type = await ehs.Choice(EhsListKind.FindingType, "Unsafe");
        var checklist = Good(await ehs.Checklists(officer).Add(new() { Name = $"Round {Guid.NewGuid():N}", Questions = [new() { Text = "Clean?", Type = EhsQuestionType.Compliance, Required = true }, new() { Text = "Tags", Type = EhsQuestionType.Checkbox, Options = ["Red", "Green"] }, new() { Text = "Signed", Type = EhsQuestionType.Signature, Required = true }] }, officer));
        var read = Good(await ehs.Checklists(officer).Get(checklist));
        var form = new SaveEhsChecklistRequest { Name = read.Name, Active = true, Version = read.Version, Questions = read.Questions.AsEnumerable().Reverse().Select(item => new SaveEhsQuestionRequest { Id = item.Id, Text = item.Text, Type = item.Type, Options = item.Options, Required = item.Required }).ToList() };
        Good(await ehs.Checklists(officer).Save(checklist, form, officer));
        Assert.NotEmpty(Good(await ehs.Checklists(officer).List())); Assert.NotEmpty(Good(await ehs.Checklists(officer).Choices())); Assert.NotEmpty(Good(await ehs.Checklists(officer).History(checklist)));

        var id = Good(await ehs.Inspections(officer).Give(new() { ChecklistId = checklist, Title = "Yard round", SiteIds = [site, other], InspectorId = officer, DueDate = Today }, officer));
        Good(await ehs.Inspections(officer).Save(id, new() { Title = "Yard round", SiteIds = [other], InspectorId = next, DueDate = Today.AddDays(2), Reason = "On leave" }, officer));
        Good(await ehs.Inspections(officer).Save(id, new() { Title = "Yard round", SiteIds = [site, other], InspectorId = next, DueDate = Today.AddDays(2), Version = 1 }, officer));
        var questions = Good(await ehs.InspectionViews(next).GetOwn(id, next)).Questions;
        var clean = questions.Single(item => item.Text == "Clean?").Id;
        Good(await ehs.Files(next).Add(EhsFileOwner.Inspection, id, EhsFixture.File(), false, next, questionId: questions.Single(item => item.Text == "Signed").Id));
        SaveEhsAnswersRequest answers(int version, string answer) => new() { Version = version, Answers = [new() { QuestionId = clean, Answer = answer, Comment = "Oil" }, new() { QuestionId = questions.Single(item => item.Text == "Tags").Id, Choices = ["Green", "Red"] }] };
        var version = Good(await ehs.InspectionViews(next).GetOwn(id, next)).Version;
        Good(await ehs.Inspections(next).Answer(id, answers(version, "Compliant"), next)); Good(await ehs.Inspections(next).Submit(id, new() { Version = version + 1 }, next));
        Good(await ehs.Inspections(officer).Return(id, new() { Reason = "Look again", Version = version + 2 }, officer));
        Good(await ehs.Inspections(next).Submit(id, answers(version + 3, "NotCompliant"), next));

        var finding = Good(await ehs.Findings(officer).Add(new() { InspectionId = id, Title = "Oil", Description = "Oil on the floor", TypeId = type, QuestionId = clean, Version = version + 4 }, officer));
        var action = Good(await ehs.Actions(officer).Give(new() { InspectionId = id, FindingId = finding, Title = "Clean it", ResponsibleId = next, DueDate = Today }, officer));
        Assert.Equal("Clean?", Assert.Single(Good(await ehs.Findings(officer).OfInspection(id, officer))).Question);
        Assert.Equal(action, Assert.Single(Good(await ehs.ActionViews(officer).OfInspection(id, officer))).Id);
        var line = Good(await ehs.ActionViews(officer).List(new() { Search = "Clean it" }, officer)).Data.Single(item => item.Id == action);
        Assert.Contains(", ", line.Site); Assert.Equal(id, line.InspectionId);
        Assert.Contains(Good(await ehs.ActionViews(next).Own(false, 1, 20, next)).Data, item => item.Id == action);
        Good(await ehs.ActionViews(next).Get(action, next));

        var shown = Good(await ehs.InspectionViews(officer).Get(id, officer));
        Assert.Equal((2, EhsInspectionStatus.Submitted, true), (shown.Sites.Count, shown.Status, shown.HasFollowUp));
        Assert.Contains(Good(await ehs.InspectionViews(officer).History(id, officer)), item => item is { OldValue: "Compliant", NewValue: "Not compliant" });
        var found = Good(await ehs.InspectionViews(officer).List(new() { Search = "yard", Status = EhsInspectionStatus.Submitted, SiteId = site, InspectorId = next, From = Today, To = Today.AddDays(9) }, officer)).Data;
        Assert.Equal(id, Assert.Single(found).Id);
        Assert.Contains(Good(await ehs.InspectionViews(next).Own(true, 1, 20, next)).Data, item => item.Id == id);
        Good(await ehs.InspectionViews(officer).List(new() { Overdue = true }, officer));
        Good(await ehs.Inspections(officer).Cancel(id, new() { Reason = "Wrong site", Version = shown.Version }, officer));
        await ehs.Reminders().RemindInspections(DateTime.UtcNow.AddDays(9)); await ehs.Reminders().RemindActions(DateTime.UtcNow.AddDays(9));
    }

    [EhsPostgresFact]
    public async Task The_database_itself_refuses_history_of_two_records_or_none()
    {
        var person = await ehs.Person(); var report = await ehs.Report(person); var checklist = await ehs.Checklist();
        foreach (var row in new[] { new EhsHistory { Id = Guid.NewGuid(), Change = "None" }, new EhsHistory { Id = Guid.NewGuid(), Change = "Two", ReportId = report, ChecklistId = checklist } })
        {
            await using var db = database.Open(); db.EhsHistory.Add(row);
            var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            Assert.Equal("23514", Assert.IsType<PostgresException>(error.InnerException).SqlState);
        }
    }
}

/// <summary>The second EHS migration on a database where the first one is in use.</summary>
public sealed class EhsChecklistMigrationTests(EhsDatabase database) : IClassFixture<EhsDatabase>
{
    [EhsPostgresFact]
    public async Task The_checklist_migration_keeps_every_record_that_was_there()
    {
        var ehs = new EhsFixture(database.Options); var person = await ehs.Person(); var report = await ehs.Report(person); var action = await ehs.Action(report, person);
        await using var db = database.Open();
        db.EhsHistory.Add(new() { Id = Guid.NewGuid(), ReportId = report, Change = "Reported" });
        db.EhsFiles.Add(new() { Id = Guid.NewGuid(), Name = "photo.jpg", ReportId = report });
        await db.SaveChangesAsync(); db.ChangeTracker.Clear();
        await EhsDatabase.Migrate(db, up: false, "_AddEhsAudits"); await EhsDatabase.Migrate(db, up: false, "_AddEhsChecklists");
        await EhsDatabase.Migrate(db, up: true, "_AddEhsChecklists"); await EhsDatabase.Migrate(db, up: true, "_AddEhsAudits");
        Assert.Equal(report, (await db.EhsHistory.SingleAsync()).ReportId); Assert.Equal("photo.jpg", (await db.EhsFiles.SingleAsync()).Name);
        Assert.True(await db.EhsActions.AnyAsync(item => item.Id == action));
        Assert.Empty(await db.EhsChecklists.ToListAsync());
        await ehs.Inspection(person);
        Assert.Single(await db.EhsInspections.ToListAsync());
    }
}
