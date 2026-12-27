using System.Reflection;
using API.Authorization;
using API.Controllers;
using APP.Utils;
using DOMAIN.Entities.Ehs;
using DOMAIN.Entities.Notifications;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using SHARED;
using Xunit;

namespace APP.Tests.Ehs;

/// <summary>Inspections: every step, who may take it, and what each person sees.</summary>
public sealed class EhsInspectionTests
{
    private static readonly string[] Files = [PermissionKeys.CanAddEhsFile, PermissionKeys.CanViewEhsFile, PermissionKeys.CanRemoveEhsFile];
    private static readonly string[] Worker = [PermissionKeys.CanViewOwnEhsWork, .. Files];
    private static readonly string[] Officer = [PermissionKeys.CanViewAllEhsInspections, PermissionKeys.CanCreateEhsInspection, PermissionKeys.CanEditEhsInspection, PermissionKeys.CanReturnEhsInspection, PermissionKeys.CanCancelEhsInspection,
        PermissionKeys.CanCreateEhsFinding, PermissionKeys.CanEditEhsFinding, PermissionKeys.CanDeleteEhsFinding, PermissionKeys.CanCreateEhsAction, PermissionKeys.CanEditEhsAction, PermissionKeys.CanCloseEhsAction, PermissionKeys.CanCancelEhsAction,
        PermissionKeys.CanViewEhsChecklists, PermissionKeys.CanEditEhsChecklist, .. Worker];
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);
    private readonly EhsFixture ehs = new();

    private static string Code<T>(Result<T> result) => result.IsSuccess ? "" : result.Error.Code;
    private async Task<EhsInspection> Stored(Guid id) { await using var db = ehs.Db(); return await db.EhsInspections.AsNoTracking().Include(item => item.Questions).Include(item => item.Sites).AsSplitQuery().SingleAsync(item => item.Id == id); }
    private async Task<List<EhsInspectionQuestion>> Questions(Guid id) => (await Stored(id)).Questions.OrderBy(item => item.Order).ToList();
    private async Task<CreateEhsInspectionRequest> Form(Guid inspector) => new() { ChecklistId = await ehs.Checklist(), Title = " Monthly round ", SiteIds = [await ehs.Site()], InspectorId = inspector, DueDate = Today.AddDays(5), Notes = "Take a torch" };
    private async Task<List<AlertDispatchRequest>> Alerts(NotificationType type) { await using var db = ehs.Db(); return await db.Set<AlertDispatchRequest>().Where(item => item.Type == type).OrderBy(item => item.CreatedAt).ToListAsync(); }

    private async Task<Guid> SubmittedBy(Guid worker)
    {
        var id = await ehs.Inspection(worker); var first = (await Questions(id))[0].Id;
        Assert.Equal("", Code(await ehs.Inspections(worker).Submit(id, new() { Answers = [new() { QuestionId = first, Answer = "NotCompliant", Comment = "Blocked" }] }, worker)));
        return id;
    }

    [Fact]
    public async Task An_inspection_copies_the_checklist_and_keeps_its_questions_when_that_changes()
    {
        var officer = await ehs.Person(Officer); var worker = await ehs.Person(Worker); var form = await Form(worker);
        var id = (await ehs.Inspections(officer).Give(form, officer)).Value; var second = (await ehs.Inspections(officer).Give(form, officer)).Value;
        var year = DateTime.UtcNow.Year;
        Assert.Equal([$"INS-{year}-0001", $"INS-{year}-0002"], [(await Stored(id)).Number, (await Stored(second)).Number]);

        var checklist = (await ehs.Checklists(officer).Get(form.ChecklistId)).Value;
        var changed = new SaveEhsChecklistRequest { Name = "Another name", Active = false, Questions = [new() { Id = checklist.Questions[0].Id, Text = "Another question", Type = EhsQuestionType.Date }] };
        Assert.Equal("", Code(await ehs.Checklists(officer).Save(form.ChecklistId, changed, officer)));
        var shown = (await ehs.InspectionViews(worker).GetOwn(id, worker)).Value;
        Assert.Equal([("Question 1", EhsQuestionType.Compliance, true), ("Question 2", EhsQuestionType.ShortAnswer, false)], shown.Questions.Select(item => (item.Text, item.Type, item.Required)));
        Assert.Equal((checklist.Name, "Monthly round", "Take a torch", EhsInspectionStatus.Assigned, true), (shown.ChecklistName, shown.Title, shown.Notes, shown.Status, shown.IsMine));
        // One that is switched off makes no new inspections.
        Assert.Equal("Ehs.Checklist", Code(await ehs.Inspections(officer).Give(form, officer)));
    }

    [Fact]
    public async Task An_inspection_needs_a_title_a_site_a_day_and_somebody_who_can_open_it()
    {
        var officer = await ehs.Person(Officer); var worker = await ehs.Person(Worker); var noKey = await ehs.Person();
        async Task<string> Try(Action<CreateEhsInspectionRequest> change) { var form = await Form(worker); change(form); return Code(await ehs.Inspections(officer).Give(form, officer)); }
        Assert.Equal("Ehs.Title", await Try(form => form.Title = " "));
        Assert.Equal("Ehs.Site", await Try(form => form.SiteIds = []));
        Assert.Equal("Ehs.Site", await Try(form => form.SiteIds = [Guid.NewGuid()]));
        Assert.Equal("Ehs.DueDate", await Try(form => form.DueDate = Today.AddDays(-1)));
        Assert.Equal("Ehs.DueDate", await Try(form => form.DueDate = default));
        Assert.Equal("Ehs.Inspector", await Try(form => form.InspectorId = noKey));
        Assert.Equal("Ehs.Checklist", await Try(form => form.ChecklistId = Guid.NewGuid()));
        Assert.Equal("", await Try(form => form.DueDate = Today));
    }

    [Fact]
    public async Task Answers_are_saved_in_between_and_submitting_asks_for_what_is_missing()
    {
        var worker = await ehs.Person(Worker); var officer = await ehs.Person(Officer); var id = await ehs.Inspection(worker); var (first, second) = ((await Questions(id))[0].Id, (await Questions(id))[1].Id);
        SaveEhsAnswersRequest Send(int version, params EhsAnswerRequest[] answers) => new() { Version = version, Answers = [.. answers] };
        Assert.Equal("Ehs.Unanswered", Code(await ehs.Inspections(worker).Submit(id, Send(0), worker)));
        Assert.Equal("", Code(await ehs.Inspections(worker).Answer(id, Send(0, new EhsAnswerRequest { QuestionId = second, Answer = " Dry " }), worker)));
        Assert.Equal("Ehs.Changed", Code(await ehs.Inspections(worker).Answer(id, Send(0, new EhsAnswerRequest { QuestionId = second, Answer = "Wet" }), worker)));
        // A draft may leave the comment for later; what is handed in may not.
        Assert.Equal("", Code(await ehs.Inspections(worker).Answer(id, Send(1, new EhsAnswerRequest { QuestionId = first, Answer = "NotCompliant" }), worker)));
        Assert.Equal("Ehs.NeedsComment", Code(await ehs.Inspections(worker).Submit(id, Send(2), worker)));
        var draft = (await ehs.InspectionViews(worker).GetOwn(id, worker)).Value;
        Assert.Equal((EhsInspectionStatus.InProgress, "Dry", 2), (draft.Status, draft.Questions[1].Answer, draft.Version));
        Assert.NotNull(draft.Questions[1].AnsweredAt);

        Assert.Equal("", Code(await ehs.Inspections(worker).Submit(id, Send(2, new EhsAnswerRequest { QuestionId = first, Answer = "NotCompliant", Comment = "Blocked by boxes" }), worker)));
        Assert.Equal("Ehs.Submitted", Code(await ehs.Inspections(worker).Answer(id, Send(3, new EhsAnswerRequest { QuestionId = second, Answer = "Wet" }), worker)));
        var shown = (await ehs.InspectionViews(officer).Get(id, officer)).Value;
        Assert.Equal((EhsInspectionStatus.Submitted, "Blocked by boxes", "Dry"), (shown.Status, shown.Questions[0].Comment, shown.Questions[1].Answer));
        Assert.NotNull(shown.SubmittedAt);
        Assert.Equal(new[] { "Answers saved", "Answers saved", "Answers saved", "Submitted" }, (await ehs.InspectionViews(officer).History(id, officer)).Value.Select(item => item.Change).Order());
    }

    [Theory]
    [InlineData(EhsQuestionType.ShortAnswer, "Dry", "")] [InlineData(EhsQuestionType.Date, "2026-02-28", "")] [InlineData(EhsQuestionType.Date, "2026-02-30", "Ehs.Answer")] [InlineData(EhsQuestionType.Date, "28/02/2026", "Ehs.Answer")]
    [InlineData(EhsQuestionType.SingleChoice, "Red", "")] [InlineData(EhsQuestionType.SingleChoice, "Pink", "Ehs.Answer")] [InlineData(EhsQuestionType.Dropdown, "Pink", "Ehs.Answer")] [InlineData(EhsQuestionType.Checkbox, "Red", "Ehs.Answer")]
    [InlineData(EhsQuestionType.Compliance, "NotApplicable", "")] [InlineData(EhsQuestionType.Compliance, "1", "Ehs.Answer")] [InlineData(EhsQuestionType.File, "photo.jpg", "Ehs.Answer")] [InlineData(EhsQuestionType.Signature, "Me", "Ehs.Answer")]
    public async Task Only_an_answer_of_the_right_kind_is_taken(EhsQuestionType type, string answer, string code)
    {
        var worker = await ehs.Person(Worker); var id = await ehs.Inspection(worker, types: type); var question = (await Questions(id))[0].Id;
        Assert.Equal(code, Code(await ehs.Inspections(worker).Answer(id, new() { Answers = [new() { QuestionId = question, Answer = answer }] }, worker)));
        Assert.Equal(code == "" ? answer : null, (await Questions(id))[0].Answer);
    }

    [Fact]
    public async Task Several_options_can_be_ticked_and_answers_belong_to_the_inspection()
    {
        var worker = await ehs.Person(Worker); var id = await ehs.Inspection(worker, types: EhsQuestionType.Checkbox); var question = (await Questions(id))[0].Id; var foreign = (await Questions(await ehs.Inspection(worker)))[0].Id;
        async Task<string> Try(int version, params EhsAnswerRequest[] answers) => Code(await ehs.Inspections(worker).Answer(id, new() { Version = version, Answers = [.. answers] }, worker));
        Assert.Equal("Ehs.Answer", await Try(0, new EhsAnswerRequest { QuestionId = question, Choices = ["Red", "Pink"] }));
        Assert.Equal("Ehs.Answer", await Try(0, new EhsAnswerRequest { QuestionId = foreign, Answer = "Compliant" }));
        Assert.Equal("", await Try(0, new EhsAnswerRequest { QuestionId = question, Choices = ["Blue", "Red"] }));
        var shown = (await ehs.InspectionViews(worker).GetOwn(id, worker)).Value.Questions[0];
        Assert.Equal(["Red", "Blue"], shown.Choices); Assert.Null(shown.Answer);
        Assert.Equal("", await Try(1, new EhsAnswerRequest { QuestionId = question }));
        Assert.Equal("Ehs.Unanswered", Code(await ehs.Inspections(worker).Submit(id, new() { Version = 2 }, worker)));
    }

    [Fact]
    public async Task A_returned_inspection_says_why_and_keeps_what_was_answered_before()
    {
        var officer = await ehs.Person(Officer); var worker = await ehs.Person(Worker); var id = await SubmittedBy(worker); var first = (await Questions(id))[0].Id;
        Assert.Equal("Ehs.Reason", Code(await ehs.Inspections(officer).Return(id, new() { Reason = " ", Version = 1 }, officer)));
        Assert.Equal("", Code(await ehs.Inspections(officer).Return(id, new() { Reason = "Look again", Version = 1 }, officer)));
        Assert.Equal("Ehs.NotSubmitted", Code(await ehs.Inspections(officer).Return(id, new() { Reason = "Again", Version = 2 }, officer)));
        var shown = (await ehs.InspectionViews(worker).GetOwn(id, worker)).Value;
        Assert.Equal((EhsInspectionStatus.InProgress, "Look again", "Blocked"), (shown.Status, shown.ReturnReason, shown.Questions[0].Comment)); Assert.Null(shown.SubmittedAt);
        Assert.Equal("", Code(await ehs.Inspections(worker).Submit(id, new() { Version = 2, Answers = [new() { QuestionId = first, Answer = "Compliant" }] }, worker)));
        var history = (await ehs.InspectionViews(officer).History(id, officer)).Value;
        Assert.Contains(history, item => item is { Change: "Answer", OldValue: "Not compliant", NewValue: "Compliant", Part: "Question 1" });
        Assert.Contains(history, item => item is { Change: "Comment", OldValue: "Blocked", NewValue: null });
        Assert.Null((await ehs.InspectionViews(officer).Get(id, officer)).Value.ReturnReason);

        var alert = Assert.Single(await Alerts(NotificationType.EhsInspectionReturned));
        Assert.Equal(worker, alert.AssignedUserIds.Single()); Assert.DoesNotContain("Look again", System.Text.Json.JsonSerializer.Serialize(alert));
    }

    [Fact]
    public async Task Findings_and_actions_follow_from_a_submitted_inspection_only()
    {
        var officer = await ehs.Person(Officer); var worker = await ehs.Person(Worker); var id = await ehs.Inspection(worker); var type = await ehs.Choice(EhsListKind.FindingType, "Unsafe"); var question = (await Questions(id))[0].Id;
        CreateEhsFindingRequest Finding(int version) => new() { InspectionId = id, Title = "Exit blocked", Description = "Boxes", TypeId = type, QuestionId = question, Version = version };
        CreateEhsActionRequest Action(Guid? finding = null) => new() { InspectionId = id, Title = "Clear it", ResponsibleId = worker, DueDate = Today, FindingId = finding };
        Assert.Equal("Ehs.NotSubmitted", Code(await ehs.Findings(officer).Add(Finding(0), officer)));
        Assert.Equal("Ehs.NotSubmitted", Code(await ehs.Actions(officer).Give(Action(), officer)));
        await ehs.SetInspectionStatus(id, EhsInspectionStatus.Submitted);

        var both = Finding(0); both.ReportId = await ehs.Report(worker, status: EhsReportStatus.InProgress);
        Assert.Equal("Ehs.Record", Code(await ehs.Findings(officer).Add(both, officer)));
        var foreign = Finding(0); foreign.QuestionId = (await Questions(await ehs.Inspection(worker)))[0].Id;
        Assert.Equal("Ehs.Question", Code(await ehs.Findings(officer).Add(foreign, officer)));
        var finding = (await ehs.Findings(officer).Add(Finding(0), officer)).Value;
        var shown = Assert.Single((await ehs.Findings(officer).OfInspection(id, officer)).Value);
        Assert.Equal((question, "Question 1"), (shown.QuestionId, shown.Question));
        Assert.Equal("Ehs.FollowedUp", Code(await ehs.Inspections(officer).Return(id, new() { Reason = "Again", Version = 1 }, officer)));

        var action = (await ehs.Actions(officer).Give(Action(finding), officer)).Value;
        Assert.Equal(finding, Assert.Single((await ehs.ActionViews(officer).OfInspection(id, officer)).Value).FindingId);
        var mine = (await ehs.ActionViews(worker).Get(action, worker)).Value;
        Assert.Equal((id, "Monthly round", "Example site", null, EhsInspectionStatus.Submitted), (mine.InspectionId, mine.InspectionTitle, mine.Site, mine.ReportId, mine.InspectionStatus));
        Assert.Equal("Example site", Assert.Single((await ehs.ActionViews(worker).Own(false, 1, 20, worker)).Value.Data).Site);
        Assert.Equal("", Code(await ehs.Actions(worker).Finish(action, new() { Comment = "Cleared" }, worker)));
        Assert.Equal("", Code(await ehs.Actions(officer).Close(action, 1, officer)));
        Assert.Contains((await ehs.InspectionViews(officer).History(id, officer)).Value, item => item.Change == "Action closed");

        foreach (var status in new[] { EhsInspectionStatus.InProgress, EhsInspectionStatus.AwaitingClosure, EhsInspectionStatus.Closed, EhsInspectionStatus.Cancelled })
        {
            var open = await ehsAction(); await ehs.SetInspectionStatus(id, status);
            Assert.Equal("Ehs.Locked", Code(await ehs.Actions(worker).Start(open, 0, worker)));
            Assert.Equal("Ehs.Locked", Code(await ehs.Files(worker).Add(EhsFileOwner.Action, open, EhsFixture.File(), false, worker)));
            Assert.Contains(Code(await ehs.Findings(officer).Add(Finding(1), officer)), new[] { "Ehs.Locked", "Ehs.NotSubmitted" });
            await ehs.SetInspectionStatus(id, EhsInspectionStatus.Submitted);
        }

        async Task<Guid> ehsAction() => (await ehs.Actions(officer).Give(Action(), officer)).Value;
    }

    [Theory]
    [InlineData(PermissionKeys.CanEditEhsInspection)] [InlineData(PermissionKeys.CanReturnEhsInspection)] [InlineData(PermissionKeys.CanCancelEhsInspection)]
    [InlineData(PermissionKeys.CanCreateEhsFinding)] [InlineData(PermissionKeys.CanCreateEhsAction)]
    public async Task Each_step_needs_its_own_key_and_the_sight_of_the_inspection(string key)
    {
        var worker = await ehs.Person(Worker); var open = await ehs.Inspection(worker); var submitted = await SubmittedBy(worker); var type = await ehs.Choice(EhsListKind.FindingType, "Unsafe"); var stored = await Stored(open);
        async Task<string> Take(Guid person) => key switch
        {
            PermissionKeys.CanEditEhsInspection => Code(await ehs.Inspections(person).Save(open, new() { Title = "Other", SiteIds = stored.Sites.Select(item => item.SiteId).ToList(), InspectorId = worker, DueDate = Today.AddDays(5) }, person)),
            PermissionKeys.CanReturnEhsInspection => Code(await ehs.Inspections(person).Return(submitted, new() { Reason = "Again", Version = 1 }, person)),
            PermissionKeys.CanCancelEhsInspection => Code(await ehs.Inspections(person).Cancel(open, new() { Reason = "Twice" }, person)),
            PermissionKeys.CanCreateEhsFinding => Code(await ehs.Findings(person).Add(new() { InspectionId = submitted, Title = "A", Description = "B", TypeId = type, Version = 1 }, person)),
            _ => Code(await ehs.Actions(person).Give(new() { InspectionId = submitted, Title = "A", ResponsibleId = worker, DueDate = Today }, person)),
        };
        Assert.Equal("Ehs.Permission", await Take(await ehs.Person(Officer.Where(item => item != key).ToArray())));
        Assert.Contains(await Take(await ehs.Person(key, PermissionKeys.CanViewAllIncidents)), new[] { "Ehs.Inspection", "Ehs.Record" });
        Assert.Contains(await Take(await ehs.Person(key, PermissionKeys.CanViewTeamEhsInspections)), new[] { "Ehs.Inspection", "Ehs.Record" });
        var manager = await ehs.Person(key, PermissionKeys.CanViewTeamEhsInspections); await ehs.Manages(manager, worker);
        Assert.Equal("", await Take(manager));
    }

    [Fact]
    public async Task Creating_and_answering_need_their_keys_and_only_the_inspector_answers()
    {
        var officer = await ehs.Person(Officer); var worker = await ehs.Person(Worker); var id = await ehs.Inspection(worker);
        var without = await ehs.Person(Officer.Where(item => item != PermissionKeys.CanCreateEhsInspection).ToArray());
        Assert.Equal("Ehs.Permission", Code(await ehs.Inspections(without).Give(await Form(worker), without)));
        Assert.Equal("Ehs.Inspection", Code(await ehs.Inspections(officer).Answer(id, new(), officer)));
        Assert.Equal("Ehs.Inspection", Code(await ehs.Inspections(officer).Submit(id, new(), officer)));
        Assert.Equal("Ehs.Inspection", Code(await ehs.InspectionViews(officer).GetOwn(id, officer)));
        Assert.Equal("Ehs.Inspection", Code(await ehs.InspectionViews(worker).Get(id, worker)));
        Assert.Equal("Ehs.Inspection", Code(await ehs.InspectionViews(worker).History(id, worker)));
        var noWork = await ehs.Person(); var theirs = await ehs.Inspection(noWork);
        Assert.Equal("Ehs.Permission", Code(await ehs.Inspections(noWork).Submit(theirs, new(), noWork)));
    }

    [Fact]
    public async Task Another_inspector_or_date_needs_a_reason_and_answers_stay()
    {
        var officer = await ehs.Person(Officer); var worker = await ehs.Person(Worker); var next = await ehs.Person(Worker); var id = await ehs.Inspection(worker); var stored = await Stored(id); var site = await ehs.Site(); var question = stored.Questions.OrderBy(item => item.Order).First().Id;
        Assert.Equal("", Code(await ehs.Inspections(worker).Answer(id, new() { Answers = [new() { QuestionId = question, Answer = "Compliant" }] }, worker)));
        UpdateEhsInspectionRequest Change(Action<UpdateEhsInspectionRequest> change) { var form = new UpdateEhsInspectionRequest { Title = stored.Title, SiteIds = [stored.Sites[0].SiteId], InspectorId = worker, DueDate = Today.AddDays(5), Version = 1 }; change(form); return form; }
        Assert.Equal("Ehs.Reason", Code(await ehs.Inspections(officer).Save(id, Change(form => form.InspectorId = next), officer)));
        Assert.Equal("Ehs.Reason", Code(await ehs.Inspections(officer).Save(id, Change(form => form.DueDate = Today.AddDays(9)), officer)));
        Assert.Equal("", Code(await ehs.Inspections(officer).Save(id, Change(form => { form.InspectorId = next; form.SiteIds = [site]; form.Reason = "On leave"; }), officer)));
        Assert.Equal("Ehs.Inspection", Code(await ehs.InspectionViews(worker).GetOwn(id, worker)));
        var shown = (await ehs.InspectionViews(next).GetOwn(id, next)).Value;
        Assert.Equal(("Compliant", site, EhsInspectionStatus.InProgress), (shown.Questions[0].Answer, shown.Sites.Single().Id, shown.Status));
        Assert.Equal(next, Assert.Single(await Alerts(NotificationType.EhsInspectionAssigned)).AssignedUserIds.Single());
        Assert.Equal("On leave", (await ehs.InspectionViews(officer).History(id, officer)).Value.Single(item => item.Change == "Inspector").Reason);
        await ehs.SetInspectionStatus(id, EhsInspectionStatus.Submitted);
        Assert.Equal("Ehs.Submitted", Code(await ehs.Inspections(officer).Save(id, Change(form => { form.InspectorId = next; form.Version = 2; }), officer)));
    }

    [Fact]
    public async Task A_cancelled_inspection_is_final_and_keeps_its_number()
    {
        var officer = await ehs.Person(Officer); var worker = await ehs.Person(Worker); var form = await Form(worker); var id = (await ehs.Inspections(officer).Give(form, officer)).Value;
        Assert.Equal("Ehs.Reason", Code(await ehs.Inspections(officer).Cancel(id, new(), officer)));
        Assert.Equal("", Code(await ehs.Inspections(officer).Cancel(id, new() { Reason = "Twice" }, officer)));
        Assert.Equal("Ehs.Locked", Code(await ehs.Inspections(officer).Cancel(id, new() { Reason = "Twice", Version = 1 }, officer)));
        Assert.Equal("Ehs.Locked", Code(await ehs.Inspections(worker).Submit(id, new() { Version = 1 }, worker)));
        Assert.EndsWith("-0002", (await Stored((await ehs.Inspections(officer).Give(form, officer)).Value)).Number);
    }

    [Fact]
    public async Task Cancelling_cancels_the_actions_nobody_finished()
    {
        var officer = await ehs.Person(Officer); var worker = await ehs.Person(Worker); var id = await SubmittedBy(worker);
        async Task<Guid> Given(string title) => (await ehs.Actions(officer).Give(new() { InspectionId = id, Title = title, ResponsibleId = worker, DueDate = Today }, officer)).Value;
        var closed = await Given("First"); var open = await Given("Second");
        Assert.Equal("", Code(await ehs.Actions(worker).Finish(closed, new() { Comment = "Done" }, worker))); Assert.Equal("", Code(await ehs.Actions(officer).Close(closed, 1, officer)));
        Assert.Equal("", Code(await ehs.Inspections(officer).Cancel(id, new() { Reason = "Wrong site", Version = 1 }, officer)));
        await using var db = ehs.Db();
        Assert.Equal((EhsActionStatus.Closed, EhsActionStatus.Cancelled), ((await db.EhsActions.SingleAsync(item => item.Id == closed)).Status, (await db.EhsActions.SingleAsync(item => item.Id == open)).Status));
        Assert.Single((await ehs.InspectionViews(officer).History(id, officer)).Value, item => item.Change == "Action cancelled");
    }

    [Fact]
    public async Task A_file_answers_its_question_and_only_the_inspector_adds_it()
    {
        var officer = await ehs.Person(Officer); var worker = await ehs.Person(Worker); var next = await ehs.Person(Worker); var stranger = await ehs.Person(Worker);
        var id = await ehs.Inspection(worker, types: [EhsQuestionType.Signature, EhsQuestionType.File, EhsQuestionType.ShortAnswer]); var questions = await Questions(id);
        async Task<Result<EhsFileDto>> Add(Guid person, Guid? question, byte[] content = null) => await ehs.Files(person).Add(EhsFileOwner.Inspection, id, EhsFixture.File(content), false, person, questionId: question);
        Assert.Equal("Ehs.Unanswered", Code(await ehs.Inspections(worker).Submit(id, new(), worker)));
        Assert.Equal("Ehs.Record", Code(await Add(stranger, questions[0].Id)));
        Assert.Equal("Ehs.File", Code(await Add(officer, questions[0].Id)));
        Assert.Equal("Ehs.Question", Code(await Add(worker, questions[2].Id)));
        Assert.Equal("Ehs.File", Code(await Add(worker, questions[0].Id, "%PDF-1.7"u8.ToArray())));
        var signed = (await Add(worker, questions[0].Id)).Value.Id;
        Assert.Equal("Ehs.Signed", Code(await Add(worker, questions[0].Id)));
        Assert.Equal("", Code(await Add(worker, questions[1].Id, "%PDF-1.7"u8.ToArray()))); Assert.Equal("", Code(await Add(worker, questions[1].Id)));
        Assert.Equal("", Code(await Add(officer, null)));
        var shown = (await ehs.InspectionViews(officer).Get(id, officer)).Value;
        Assert.Equal([1, 2, 0], shown.Questions.Select(item => item.Files.Count)); Assert.Single(shown.Files);

        Assert.Equal("Ehs.File", Code(await ehs.Files(officer).Remove(signed, officer)));
        Assert.Equal("Ehs.File", Code(await ehs.Files(stranger).Open(signed, stranger)));
        Assert.True((await ehs.Files(officer).Open(signed, officer)).IsSuccess);
        await using (var db = ehs.Db()) { (await db.EhsInspections.SingleAsync(item => item.Id == id)).InspectorId = next; await db.SaveChangesAsync(); }
        // The answers go to the new inspector with the inspection, and the one before no longer reaches it.
        Assert.Equal("Ehs.Record", Code(await ehs.Files(worker).Remove(signed, worker)));
        Assert.Equal("", Code(await ehs.Files(next).Remove(signed, next)));
        Assert.Equal("", Code(await Add(next, questions[0].Id)));
        Assert.Equal("", Code(await ehs.Inspections(next).Submit(id, new(), next)));
        Assert.Equal("Ehs.Locked", Code(await Add(next, questions[1].Id)));
    }

    [Fact]
    public async Task The_lists_show_own_team_or_all_and_what_is_overdue()
    {
        var worker = await ehs.Person(Worker); var stranger = await ehs.Person(Worker); var manager = await ehs.Person(PermissionKeys.CanViewTeamEhsInspections); var all = await ehs.Person(PermissionKeys.CanViewAllEhsInspections); await ehs.Manages(manager, worker);
        var late = await ehs.Inspection(worker, days: -2); var submitted = await ehs.Inspection(worker, EhsInspectionStatus.Submitted, -1); var other = await ehs.Inspection(stranger);
        async Task<List<Guid>> Seen(Guid person, EhsInspectionQuery query = null) => (await ehs.InspectionViews(person).List(query ?? new(), person)).Value.Data.Select(item => item.Id).ToList();
        Assert.Equal([late, submitted], await Seen(manager));
        Assert.Equal([late, submitted, other], await Seen(all));
        Assert.Equal([late], await Seen(all, new() { Overdue = true }));
        Assert.Equal([submitted], await Seen(all, new() { Status = EhsInspectionStatus.Submitted }));
        Assert.Equal([other], await Seen(all, new() { InspectorId = stranger }));
        Assert.Equal([other], await Seen(all, new() { From = Today }));
        Assert.Equal([late], await Seen(all, new() { To = Today.AddDays(-2) }));
        Assert.Equal([other], await Seen(all, new() { SiteId = (await Stored(other)).Sites[0].SiteId }));
        Assert.Equal([late], await Seen(all, new() { Search = (await Stored(late)).Number.ToLower() }));
        Assert.Equal("Ehs.Permission", Code(await ehs.InspectionViews(worker).List(new(), worker)));
        Assert.True(Assert.Single((await ehs.InspectionViews(worker).Own(false, 1, 20, worker)).Value.Data).Overdue);
        Assert.Equal(submitted, Assert.Single((await ehs.InspectionViews(worker).Own(true, 1, 20, worker)).Value.Data).Id);
        Assert.Equal("Ehs.Inspection", Code(await ehs.InspectionViews(manager).Get(other, manager)));
    }

    [Fact]
    public async Task An_inspection_is_reminded_like_an_action_until_it_is_submitted()
    {
        var worker = await ehs.Person(); var manager = await ehs.Person(); await ehs.Manages(manager, worker);
        var id = await ehs.Inspection(worker, days: 2); await ehs.Inspection(worker, EhsInspectionStatus.Submitted, -3); await ehs.Inspection(worker, EhsInspectionStatus.Cancelled, -3);
        await using (var db = ehs.Db()) { foreach (var item in await db.EhsInspections.ToListAsync()) item.CreatedAt = DateTime.UtcNow.AddDays(-30); await db.SaveChangesAsync(); }
        Task<int> Run(int day) => ehs.Reminders().RemindInspections(DateTime.UtcNow.Date.AddDays(day).AddHours(1));
        var sent = new List<int>(); foreach (var day in new[] { 0, 0, 2, 3, 3, 9, 10 }) sent.Add(await Run(day));
        Assert.Equal(new[] { 1, 0, 0, 1, 0, 0, 1 }, sent);
        Assert.Equal(0, await ehs.Reminders().RemindActions(DateTime.UtcNow.AddDays(10)));
        var alerts = await Alerts(NotificationType.EhsInspectionDue);
        Assert.All(alerts, item => Assert.Equal((id, "EhsInspection"), (item.RelatedEntityId!.Value, item.RelatedEntityType)));
        Assert.Equal([worker], alerts[0].AssignedUserIds); Assert.Equal([worker, manager], alerts[1].AssignedUserIds);
        Assert.Contains("is not submitted", alerts[1].Message); Assert.Contains("Example site", alerts[1].Message);
        Assert.DoesNotContain("Test Person", string.Concat(alerts.Select(item => item.Message)));
    }

    [Fact]
    public async Task An_action_of_an_inspection_is_reminded_while_that_is_submitted()
    {
        var officer = await ehs.Person(Officer); var worker = await ehs.Person(Worker); var id = await SubmittedBy(worker);
        Assert.Equal("", Code(await ehs.Actions(officer).Give(new() { InspectionId = id, Title = "Clear it", ResponsibleId = worker, DueDate = Today }, officer)));
        Assert.Equal(1, await ehs.Reminders().RemindActions(DateTime.UtcNow.AddDays(1)));
        Assert.Contains("Example site", Assert.Single(await Alerts(NotificationType.EhsActionDue)).Message);
        await ehs.SetInspectionStatus(id, EhsInspectionStatus.Closed);
        Assert.Equal(0, await ehs.Reminders().RemindActions(DateTime.UtcNow.AddDays(20)));
    }

    [Theory]
    [InlineData(nameof(EhsInspectionsController.GetEhsInspectionChecklists), PermissionKeys.CanCreateEhsInspection)]
    [InlineData(nameof(EhsInspectionsController.CreateEhsInspection), PermissionKeys.CanCreateEhsInspection)]
    [InlineData(nameof(EhsInspectionsController.UpdateEhsInspection), PermissionKeys.CanEditEhsInspection)]
    [InlineData(nameof(EhsInspectionsController.ReturnEhsInspection), PermissionKeys.CanReturnEhsInspection)]
    [InlineData(nameof(EhsInspectionsController.CancelEhsInspection), PermissionKeys.CanCancelEhsInspection)]
    [InlineData(nameof(EhsInspectionsController.GetOwnEhsInspections), PermissionKeys.CanViewOwnEhsWork)]
    [InlineData(nameof(EhsInspectionsController.GetOwnEhsInspection), PermissionKeys.CanViewOwnEhsWork)]
    [InlineData(nameof(EhsInspectionsController.SaveEhsAnswers), PermissionKeys.CanViewOwnEhsWork)]
    [InlineData(nameof(EhsInspectionsController.SubmitEhsInspection), PermissionKeys.CanViewOwnEhsWork)]
    public void Each_address_names_its_key(string name, string key)
    {
        var method = typeof(EhsInspectionsController).GetMethod(name)!;
        Assert.Equal(key, Assert.Single(method.GetCustomAttributes<AuthorizeAttribute>()).Policy);
        Assert.Empty(method.GetCustomAttributes<AllowAnonymousAttribute>());
    }

    [Fact]
    public void Reading_takes_the_view_key_for_all_or_for_the_team()
    {
        string[] view = [PermissionKeys.CanViewAllEhsInspections, PermissionKeys.CanViewTeamEhsInspections];
        foreach (var name in new[] { nameof(EhsInspectionsController.GetEhsInspections), nameof(EhsInspectionsController.GetEhsInspection), nameof(EhsInspectionsController.GetEhsInspectionHistory) })
            Assert.Equal(view, typeof(EhsInspectionsController).GetMethod(name)!.GetCustomAttribute<AnyPermissionAttribute>()!.Keys);
    }
}
