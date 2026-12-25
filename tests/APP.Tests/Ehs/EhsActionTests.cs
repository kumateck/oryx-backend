using System.Reflection;
using API.Authorization;
using API.Controllers;
using APP.Services.Ehs;
using APP.Utils;
using DOMAIN.Entities.Ehs;
using DOMAIN.Entities.Notifications;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using SHARED;
using Xunit;

namespace APP.Tests.Ehs;

/// <summary>Findings and actions: every step, who may take it, and what the responsible person sees.</summary>
public sealed class EhsActionTests
{
    private const EhsReportKind Incident = EhsReportKind.Incident;
    private static readonly string[] Files = [PermissionKeys.CanAddEhsFile, PermissionKeys.CanViewEhsFile, PermissionKeys.CanRemoveEhsFile];
    private static readonly string[] Worker = [PermissionKeys.CanViewOwnEhsWork, .. Files];
    private static readonly string[] Officer = [PermissionKeys.CanViewAllIncidents, PermissionKeys.CanEditIncident, PermissionKeys.CanCreateEhsFinding, PermissionKeys.CanEditEhsFinding, PermissionKeys.CanDeleteEhsFinding,
        PermissionKeys.CanCreateEhsAction, PermissionKeys.CanEditEhsAction, PermissionKeys.CanCloseEhsAction, PermissionKeys.CanCancelEhsAction, .. Worker];
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);
    private readonly EhsFixture ehs = new();

    private static string Code<T>(Result<T> result) => result.IsSuccess ? "" : result.Error.Code;
    private Task<Guid> Record(Guid? reporter = null, EhsReportKind kind = Incident) => ehs.Report(reporter ?? Guid.NewGuid(), kind, EhsReportStatus.InProgress);
    private async Task<Guid> Named(params string[] keys) => await ehs.Person(keys);

    private async Task<CreateEhsFindingRequest> Finding(Guid report, int version = 0) =>
        new() { ReportId = report, Title = " No handrail ", Description = "The stairs have no handrail.", TypeId = await ehs.Choice(EhsListKind.FindingType, "Unsafe"), Version = version };

    private static CreateEhsActionRequest Action(Guid report, Guid person, int days = 5) => new() { ReportId = report, Title = " Fit a handrail ", ResponsibleId = person, DueDate = Today.AddDays(days) };

    private async Task<Guid> Given(Guid officer, Guid worker, Guid? report = null)
    {
        var given = await ehs.Actions(officer).Give(Action(report ?? await Record(), worker), officer);
        Assert.True(given.IsSuccess, Code(given));
        return given.Value;
    }

    private async Task<Guid> Done(Guid officer, Guid worker)
    {
        var id = await Given(officer, worker);
        Assert.Equal("", Code(await ehs.Actions(worker).Finish(id, new() { Comment = "Fitted" }, worker)));
        return id;
    }

    private async Task<EhsAction> Stored(Guid id) { await using var db = ehs.Db(); return await db.EhsActions.AsNoTracking().SingleAsync(item => item.Id == id); }
    private async Task Rules(bool isChecked)
    {
        var person = await ehs.Person(PermissionKeys.CanEditEhsRules); var rules = (await ehs.Setup(person).GetRules()).Value;
        rules.ActionsAreChecked = isChecked;
        Assert.True((await ehs.Setup(person).UpdateRules(rules, person)).IsSuccess);
    }
    private async Task<List<AlertDispatchRequest>> Alerts(NotificationType type) { await using var db = ehs.Db(); return await db.Set<AlertDispatchRequest>().Where(item => item.Type == type).ToListAsync(); }

    [Fact]
    public async Task A_finding_is_added_changed_and_removed_with_its_history()
    {
        var officer = await Named(Officer); var report = await Record(); var site = await ehs.Site();
        var cause = await ehs.Choice(EhsListKind.CauseType, "Equipment"); var effect = await ehs.Choice(EhsListKind.EffectType, "Injury"); var other = await ehs.Choice(EhsListKind.CauseType, "Training");
        var form = await Finding(report); form.SiteIds = [site, site]; form.CauseTypeIds = [cause]; form.EffectTypeIds = [effect]; form.Cause = "Never fitted";
        var id = (await ehs.Findings(officer).Add(form, officer)).Value;
        var shown = Assert.Single((await ehs.Findings(officer).List(report, officer)).Value);
        Assert.Equal(("No handrail", site, cause, effect, "Never fitted", 0), (shown.Title, shown.Sites.Single().Id, shown.CauseTypes.Single().Id, shown.EffectTypes.Single().Id, shown.Cause, shown.ActionCount));

        form.CauseTypeIds = [other]; form.SiteIds = []; form.Title = "No handrail at all";
        Assert.Equal("Ehs.Changed", Code(await ehs.Findings(officer).Save(id, form, officer)));
        form.Version = 1;
        Assert.Equal("", Code(await ehs.Findings(officer).Save(id, form, officer)));
        shown = Assert.Single((await ehs.Findings(officer).List(report, officer)).Value);
        Assert.Equal((other, 0), (shown.CauseTypes.Single().Id, shown.Sites.Count));
        var history = (await ehs.Views(officer).History(Incident, report, officer)).Value;
        Assert.Equal(new[] { "Finding added", "Finding cause types", "Finding sites", "Finding title" }, history.Select(item => item.Change).Order());
        Assert.All(history, item => Assert.Equal("No handrail at all", item.Part));

        Assert.Equal("", Code(await ehs.Findings(officer).Remove(id, 2, officer)));
        Assert.Empty((await ehs.Findings(officer).List(report, officer)).Value);
        Assert.Equal("Ehs.Finding", Code(await ehs.Findings(officer).Remove(id, 3, officer)).Replace("Ehs.Record", "Ehs.Finding"));
    }

    [Fact]
    public async Task A_finding_needs_a_title_a_description_and_choices_from_the_right_lists()
    {
        var officer = await Named(Officer); var report = await Record(); var cause = await ehs.Choice(EhsListKind.CauseType, "Equipment"); var off = await ehs.Choice(EhsListKind.EffectType, "Off", false);
        async Task<string> Try(Action<CreateEhsFindingRequest> change) { var form = await Finding(report); change(form); return Code(await ehs.Findings(officer).Add(form, officer)); }
        Assert.Equal("Ehs.Title", await Try(form => form.Title = " "));
        Assert.Equal("Ehs.Details", await Try(form => form.Description = null));
        Assert.Equal("Ehs.Type", await Try(form => form.TypeId = cause));
        Assert.Equal("Ehs.Cause", await Try(form => form.CauseTypeIds = [form.TypeId]));
        Assert.Equal("Ehs.Effect", await Try(form => form.EffectTypeIds = [off]));
        Assert.Equal("Ehs.Site", await Try(form => form.SiteIds = [Guid.NewGuid()]));
        Assert.Equal("Ehs.TooLong", await Try(form => form.Recommendation = new string('a', 2001)));
        Assert.Equal("", await Try(_ => { }));
    }

    [Fact]
    public async Task A_finding_with_actions_stays_and_an_action_takes_only_findings_of_its_report()
    {
        var officer = await Named(Officer); var worker = await Named(Worker); var report = await Record(); var elsewhere = await Record();
        var id = (await ehs.Findings(officer).Add(await Finding(report), officer)).Value; var foreign = (await ehs.Findings(officer).Add(await Finding(elsewhere), officer)).Value;
        var form = Action(report, worker); form.FindingId = foreign;
        Assert.Equal("Ehs.Finding", Code(await ehs.Actions(officer).Give(form, officer)));
        form.FindingId = id;
        var action = (await ehs.Actions(officer).Give(form, officer)).Value;
        Assert.Equal(1, Assert.Single((await ehs.Findings(officer).List(report, officer)).Value).ActionCount);
        Assert.Equal("Ehs.FindingUsed", Code(await ehs.Findings(officer).Remove(id, 1, officer)));
        // The finding belongs to the record, so the responsible person does not see it.
        Assert.Null((await ehs.ActionViews(worker).Get(action, worker)).Value.Finding);
        Assert.Equal("No handrail", (await ehs.ActionViews(officer).Get(action, officer)).Value.Finding);
    }

    [Theory]
    [InlineData(PermissionKeys.CanCreateEhsFinding)] [InlineData(PermissionKeys.CanEditEhsFinding)] [InlineData(PermissionKeys.CanDeleteEhsFinding)]
    [InlineData(PermissionKeys.CanCreateEhsAction)] [InlineData(PermissionKeys.CanEditEhsAction)] [InlineData(PermissionKeys.CanCloseEhsAction)] [InlineData(PermissionKeys.CanCancelEhsAction)]
    public async Task Each_step_needs_its_own_key_and_the_sight_of_the_record(string key)
    {
        var officer = await Named(Officer); var worker = await Named(Worker); var report = await Record();
        var finding = (await ehs.Findings(officer).Add(await Finding(report), officer)).Value;
        var open = await Given(officer, worker, report); var done = await Done(officer, worker);
        var form = await Finding(report, 1);
        async Task<string> Take(Guid person) => key switch
        {
            PermissionKeys.CanCreateEhsFinding => Code(await ehs.Findings(person).Add(form, person)),
            PermissionKeys.CanEditEhsFinding => Code(await ehs.Findings(person).Save(finding, form, person)),
            PermissionKeys.CanDeleteEhsFinding => Code(await ehs.Findings(person).Remove(finding, 1, person)),
            PermissionKeys.CanCreateEhsAction => Code(await ehs.Actions(person).Give(Action(report, worker), person)),
            PermissionKeys.CanEditEhsAction => Code(await ehs.Actions(person).Save(open, new() { Title = "Other", ResponsibleId = worker, DueDate = Today.AddDays(5) }, person)),
            PermissionKeys.CanCloseEhsAction => Code(await ehs.Actions(person).Close(done, 1, person)),
            _ => Code(await ehs.Actions(person).Cancel(open, new() { Reason = "Not needed" }, person)),
        };
        var without = await Named(Officer.Where(item => item != key).ToArray()); var blind = await Named(key); var otherKind = await Named(key, PermissionKeys.CanViewAllObservations);
        Assert.Equal("Ehs.Permission", await Take(without));
        Assert.Contains(await Take(blind), new[] { "Ehs.Record", "Ehs.Action" });
        Assert.Contains(await Take(otherKind), new[] { "Ehs.Record", "Ehs.Action" });
        Assert.Equal("", await Take(await Named(key, PermissionKeys.CanViewAllIncidents)));
    }

    [Fact]
    public async Task Seeing_every_action_does_not_give_the_steps_of_the_team()
    {
        var officer = await Named(Officer); var id = await Given(officer, await Named(Worker));
        var viewer = await Named(PermissionKeys.CanViewAllEhsActions, PermissionKeys.CanCancelEhsAction);
        var shown = (await ehs.ActionViews(viewer).Get(id, viewer)).Value;
        Assert.Equal((false, false, false), (shown.IsMine, shown.SeesRecord, shown.MayCheck));
        Assert.Equal(ErrorType.Forbidden, (await ehs.Actions(viewer).Cancel(id, new() { Reason = "No" }, viewer)).Error.Type);
    }

    [Fact]
    public async Task An_action_gets_a_number_and_needs_a_title_a_day_and_somebody_who_can_open_it()
    {
        var officer = await Named(Officer); var worker = await Named(Worker); var noKey = await Named(); var report = await Record();
        async Task<string> Try(Action<CreateEhsActionRequest> change) { var form = Action(report, worker); change(form); return Code(await ehs.Actions(officer).Give(form, officer)); }
        Assert.Equal("Ehs.Title", await Try(form => form.Title = ""));
        Assert.Equal("Ehs.DueDate", await Try(form => form.DueDate = Today.AddDays(-1)));
        Assert.Equal("Ehs.DueDate", await Try(form => form.DueDate = default));
        Assert.Equal("Ehs.Responsible", await Try(form => form.ResponsibleId = Guid.NewGuid()));
        Assert.Equal("Ehs.Responsible", await Try(form => form.ResponsibleId = noKey));
        Assert.Equal("", await Try(form => form.DueDate = Today));
        await using (var db = ehs.Db()) { (await db.Users.SingleAsync(item => item.Id == worker)).IsDisabled = true; await db.SaveChangesAsync(); }
        Assert.Equal("Ehs.Responsible", await Try(_ => { }));

        var second = await Stored(await Given(officer, officer, report));
        Assert.Equal(($"ACT-{DateTime.UtcNow.Year}-0002", "Fit a handrail", EhsActionStatus.Open), (second.Number, second.Title, second.Status));
        Assert.Equal("Ehs.NotStarted", Code(await ehs.Actions(officer).Give(Action(await ehs.Report(officer), officer), officer)));
        Assert.DoesNotContain((await ehs.ActionViews(officer).People()).Value, person => person.Id == noKey || person.Id == worker);
    }

    [Fact]
    public async Task The_responsible_person_starts_and_finishes_and_somebody_else_closes()
    {
        var officer = await Named(Officer); var worker = await Named(Worker); var colleague = await Named(Worker); var id = await Given(officer, worker);
        Assert.Equal("Ehs.Action", Code(await ehs.Actions(colleague).Start(id, 0, colleague)));
        Assert.Equal("Ehs.NotYours", Code(await ehs.Actions(officer).Start(id, 0, officer)));
        Assert.Equal("", Code(await ehs.Actions(worker).Start(id, 0, worker)));
        Assert.Equal("Ehs.Started", Code(await ehs.Actions(worker).Start(id, 1, worker)));
        Assert.Equal("Ehs.NotDone", Code(await ehs.Actions(officer).Close(id, 1, officer)));
        Assert.Equal("Ehs.Evidence", Code(await ehs.Actions(worker).Finish(id, new() { Comment = " ", Version = 1 }, worker)));
        Assert.Equal("Ehs.Changed", Code(await ehs.Actions(worker).Finish(id, new() { Comment = "Fitted", Version = 0 }, worker)));
        Assert.Equal("", Code(await ehs.Actions(worker).Finish(id, new() { Comment = "Fitted", Version = 1 }, worker)));
        var done = await Stored(id);
        Assert.Equal(EhsActionStatus.Done, done.Status); Assert.NotNull(done.DoneAt); Assert.Null(done.ClosedAt);

        Assert.Equal("Ehs.Permission", Code(await ehs.Actions(worker).Close(id, 2, worker)));
        Assert.Equal("", Code(await ehs.Actions(officer).Close(id, 2, officer)));
        var closed = await Stored(id);
        Assert.Equal((EhsActionStatus.Closed, officer), (closed.Status, closed.ClosedById));
        Assert.Equal("Ehs.Locked", Code(await ehs.Actions(officer).Cancel(id, new() { Reason = "Late", Version = 3 }, officer)));
        Assert.Equal("Ehs.Locked", Code(await ehs.Actions(officer).CommentTeam(id, new() { Text = "Late" }, officer)));
        Assert.Equal(new[] { "Action closed", "Action done", "Action given", "Action started", "Comment added" }, (await ehs.ActionViews(worker).Get(id, worker)).Value.History.Select(item => item.Change).Order());
    }

    [Fact]
    public async Task Nobody_checks_their_own_action_while_the_rules_ask_for_a_second_person()
    {
        var officer = await Named(Officer); var id = await Done(officer, officer);
        Assert.False((await ehs.ActionViews(officer).Get(id, officer)).Value.MayCheck);
        Assert.Equal("Ehs.OwnAction", Code(await ehs.Actions(officer).Close(id, 1, officer)));
        Assert.Equal("Ehs.OwnAction", Code(await ehs.Actions(officer).Return(id, new() { Reason = "Again", Version = 1 }, officer)));
        // Given to somebody else after it was done, it would be closed by the person who did it.
        Assert.Equal("Ehs.Done", Code(await ehs.Actions(officer).Save(id, new() { Title = "X", ResponsibleId = await Named(Worker), DueDate = Today, Reason = "Move", Version = 1 }, officer)));
        // One that waited when the rule was switched off can still be closed.
        await Rules(false);
        Assert.Equal("", Code(await ehs.Actions(officer).Close(id, 1, officer)));
    }

    [Fact]
    public async Task Without_a_second_person_done_closes_it()
    {
        await Rules(false);
        var worker = await Named(Worker); var closed = await Stored(await Done(await Named(Officer), worker));
        Assert.Equal((EhsActionStatus.Closed, worker), (closed.Status, closed.ClosedById));
        Assert.NotNull(closed.DoneAt);
    }

    [Fact]
    public async Task A_returned_action_needs_a_reason_and_new_evidence()
    {
        var officer = await Named(Officer); var worker = await Named(Worker); var id = await Done(officer, worker);
        Assert.Equal("Ehs.Reason", Code(await ehs.Actions(officer).Return(id, new() { Reason = " ", Version = 1 }, officer)));
        Assert.Equal("Ehs.Reason", Code(await ehs.Actions(officer).Return(id, new() { Reason = new string('a', 1001), Version = 1 }, officer)));
        Assert.Equal("", Code(await ehs.Actions(officer).Return(id, new() { Reason = "It is loose", Version = 1 }, officer)));
        var returned = await Stored(id);
        Assert.Equal((EhsActionStatus.InProgress, (DateTime?)null), (returned.Status, returned.DoneAt));
        Assert.Contains((await ehs.ActionViews(worker).Get(id, worker)).Value.History, item => item.Change == "Action returned" && item.Reason == "It is loose");
        Assert.Equal("Ehs.Evidence", Code(await ehs.Actions(worker).Finish(id, new() { Version = 2 }, worker)));
        // A file of somebody else is not what the responsible person did.
        Assert.True((await ehs.Files(officer).Add(EhsFileOwner.Action, id, EhsFixture.File(), false, officer)).IsSuccess);
        Assert.Equal("Ehs.Evidence", Code(await ehs.Actions(worker).Finish(id, new() { Version = 2 }, worker)));
        Assert.True((await ehs.Files(worker).Add(EhsFileOwner.Action, id, EhsFixture.File(), false, worker)).IsSuccess);
        Assert.Equal("", Code(await ehs.Actions(worker).Finish(id, new() { Version = 2 }, worker)));
    }

    [Fact]
    public async Task Another_person_or_date_needs_a_reason_and_starts_again()
    {
        var officer = await Named(Officer); var worker = await Named(Worker); var next = await Named(Worker); var id = await Given(officer, worker);
        Assert.True((await ehs.Actions(worker).Start(id, 0, worker)).IsSuccess);
        UpdateEhsActionRequest Form(Action<UpdateEhsActionRequest> change) { var form = new UpdateEhsActionRequest { Title = "Fit a handrail", ResponsibleId = worker, DueDate = Today.AddDays(5), Version = 1 }; change(form); return form; }
        Assert.Equal("Ehs.Reason", Code(await ehs.Actions(officer).Save(id, Form(form => form.ResponsibleId = next), officer)));
        Assert.Equal("Ehs.Reason", Code(await ehs.Actions(officer).Save(id, Form(form => form.DueDate = Today.AddDays(9)), officer)));
        Assert.Equal("", Code(await ehs.Actions(officer).Save(id, Form(form => form.Description = "On both sides"), officer)));
        Assert.Equal(EhsActionStatus.InProgress, (await Stored(id)).Status);
        Assert.Equal("", Code(await ehs.Actions(officer).Save(id, Form(form => { form.ResponsibleId = next; form.DueDate = Today.AddDays(9); form.Description = "On both sides"; form.Reason = "On leave"; form.Version = 2; }), officer)));
        Assert.Equal((EhsActionStatus.Open, next), ((await Stored(id)).Status, (await Stored(id)).ResponsibleId));
        var history = (await ehs.ActionViews(next).Get(id, next)).Value.History;
        Assert.Equal(["On leave", "On leave"], history.Where(item => item.Reason is not null).Select(item => item.Reason));
        Assert.Equal("Ehs.Action", Code(await ehs.ActionViews(worker).Get(id, worker)));
        Assert.Equal([next, worker], (await Alerts(NotificationType.EhsActionAssigned)).Select(item => item.AssignedUserIds.Single()).OrderBy(item => item == next ? 0 : 1));
    }

    [Fact]
    public async Task A_closed_or_waiting_record_locks_its_actions_findings_and_files()
    {
        var officer = await Named(Officer); var worker = await Named(Worker); var report = await Record(); var id = await Given(officer, worker, report);
        foreach (var status in new[] { EhsReportStatus.AwaitingClosure, EhsReportStatus.Closed, EhsReportStatus.Cancelled })
        {
            await ehs.SetStatus(report, status);
            Assert.Equal("Ehs.Locked", Code(await ehs.Findings(officer).Add(await Finding(report), officer)));
            Assert.Equal("Ehs.Locked", Code(await ehs.Actions(officer).Give(Action(report, worker), officer)));
            Assert.Equal("Ehs.Locked", Code(await ehs.Actions(worker).Start(id, 0, worker)));
            Assert.Equal("Ehs.Locked", Code(await ehs.Actions(worker).CommentOwn(id, new() { Text = "Late" }, worker)));
            Assert.Equal("Ehs.Locked", Code(await ehs.Files(worker).Add(EhsFileOwner.Action, id, EhsFixture.File(), false, worker)));
        }
    }

    [Fact]
    public async Task Comments_carry_files_and_photos_of_injuries_stay_private()
    {
        var officer = await Named(Officer); var worker = await Named(Worker); var id = await Given(officer, worker);
        var medic = await Named([.. Officer, PermissionKeys.CanViewInjuryDetails]);
        Assert.Equal("Ehs.Comment", Code(await ehs.Actions(worker).CommentOwn(id, new() { Text = " " }, worker)));
        Assert.Equal("Ehs.NotYours", Code(await ehs.Actions(officer).CommentOwn(id, new() { Text = "Hello" }, officer)));
        Assert.Equal("Ehs.Permission", Code(await ehs.Actions(worker).CommentTeam(id, new() { Text = "Hello" }, worker)));
        var mine = (await ehs.Actions(worker).CommentOwn(id, new() { Text = "Look at this" }, worker)).Value;
        var theirs = (await ehs.Actions(officer).CommentTeam(id, new() { Text = "Thank you" }, officer)).Value;
        Assert.Equal("Ehs.Comment", Code(await ehs.Files(worker).Add(EhsFileOwner.Action, id, EhsFixture.File(), false, worker, theirs)));
        Assert.True((await ehs.Files(worker).Add(EhsFileOwner.Action, id, EhsFixture.File(name: "rail.jpg"), false, worker, mine)).IsSuccess);
        Assert.True((await ehs.Files(worker).Add(EhsFileOwner.Action, id, EhsFixture.File(name: "wound.jpg"), true, worker, mine)).IsSuccess);

        var shown = (await ehs.ActionViews(officer).Get(id, officer)).Value;
        Assert.Equal(["Look at this", "Thank you"], shown.Comments.Select(item => item.Text));
        Assert.Equal("rail.jpg", Assert.Single(shown.Comments[0].Files).Name);
        Assert.Empty(shown.Files);
        Assert.Equal(2, (await ehs.ActionViews(medic).Get(id, medic)).Value.Comments[0].Files.Count);
        // A comment does not disturb somebody who has the action open.
        Assert.Equal(0, shown.Version);
    }

    [Fact]
    public async Task The_responsible_person_sees_only_the_head_of_the_record()
    {
        var officer = await Named(Officer); var worker = await Named(Worker); var stranger = await Named(Worker); var report = await Record(); var id = await Given(officer, worker, report);
        await using (var db = ehs.Db()) { var record = await db.EhsReports.SingleAsync(item => item.Id == report); record.Details = "Secret details"; record.RootCause = "Secret cause"; await db.SaveChangesAsync(); }
        var shown = (await ehs.ActionViews(worker).Get(id, worker)).Value;
        Assert.Equal((true, false, "Example", "Example site", EhsReportStatus.InProgress), (shown.IsMine, shown.SeesRecord, shown.ReportTitle, shown.Site, shown.ReportStatus));
        Assert.DoesNotContain("Secret", System.Text.Json.JsonSerializer.Serialize(shown));
        Assert.Equal("Ehs.Action", Code(await ehs.ActionViews(stranger).Get(id, stranger)));
        Assert.Equal("Ehs.Record", Code(await ehs.ActionViews(worker).OfReport(report, worker)));
        Assert.Equal("Ehs.Record", Code(await ehs.Findings(worker).List(report, worker)));
        Assert.Single((await ehs.ActionViews(officer).OfReport(report, officer)).Value);
    }

    [Fact]
    public async Task The_lists_show_own_team_or_all_and_what_is_overdue()
    {
        var worker = await Named(Worker); var stranger = await Named(Worker); var manager = await Named(PermissionKeys.CanViewTeamEhsActions); var all = await Named(PermissionKeys.CanViewAllEhsActions);
        await ehs.Manages(manager, worker);
        var report = await Record(); var late = await ehs.Action(report, worker); var closed = await ehs.Action(report, worker, EhsActionStatus.Closed); var other = await ehs.Action(report, stranger);
        await using (var db = ehs.Db()) { foreach (var item in await db.EhsActions.Where(item => item.Id == late || item.Id == closed).ToListAsync()) item.DueDate = DateTime.UtcNow.Date.AddDays(-1); await db.SaveChangesAsync(); }
        async Task<List<Guid>> Seen(Guid person, EhsActionQuery query = null) => (await ehs.ActionViews(person).List(query ?? new(), person)).Value.Data.Select(item => item.Id).ToList();

        Assert.Equal([late, closed], await Seen(manager));
        Assert.Equal([late, other, closed], await Seen(all));
        Assert.Equal([late], await Seen(all, new() { Overdue = true }));
        Assert.Equal([other], await Seen(all, new() { ResponsibleId = stranger }));
        Assert.Equal([closed], await Seen(all, new() { Status = EhsActionStatus.Closed }));
        Assert.Equal([other], await Seen(all, new() { From = Today }));
        Assert.Equal([late, closed], await Seen(all, new() { To = Today.AddDays(-1) }));
        Assert.Equal([late], await Seen(all, new() { Search = (await Stored(late)).Number.ToLower() }));
        Assert.Equal("Ehs.Permission", Code(await ehs.ActionViews(worker).List(new(), worker)));
        Assert.True(Assert.Single((await ehs.ActionViews(worker).Own(false, 1, 20, worker)).Value.Data).Overdue);
        Assert.Equal(closed, Assert.Single((await ehs.ActionViews(worker).Own(true, 1, 20, worker)).Value.Data).Id);
        Assert.Empty((await ehs.ActionViews(manager).Own(false, 1, 20, manager)).Value.Data);
    }

    [Theory]
    [InlineData(nameof(EhsFindingsController.CreateEhsFinding), PermissionKeys.CanCreateEhsFinding)]
    [InlineData(nameof(EhsFindingsController.UpdateEhsFinding), PermissionKeys.CanEditEhsFinding)]
    [InlineData(nameof(EhsFindingsController.DeleteEhsFinding), PermissionKeys.CanDeleteEhsFinding)]
    [InlineData(nameof(EhsActionsController.CreateEhsAction), PermissionKeys.CanCreateEhsAction)]
    [InlineData(nameof(EhsActionsController.UpdateEhsAction), PermissionKeys.CanEditEhsAction)]
    [InlineData(nameof(EhsActionsController.CommentOnEhsAction), PermissionKeys.CanEditEhsAction)]
    [InlineData(nameof(EhsActionsController.CloseEhsAction), PermissionKeys.CanCloseEhsAction)]
    [InlineData(nameof(EhsActionsController.ReturnEhsAction), PermissionKeys.CanCloseEhsAction)]
    [InlineData(nameof(EhsActionsController.CancelEhsAction), PermissionKeys.CanCancelEhsAction)]
    [InlineData(nameof(EhsWorkController.GetOwnEhsActions), PermissionKeys.CanViewOwnEhsWork)]
    [InlineData(nameof(EhsWorkController.StartEhsAction), PermissionKeys.CanViewOwnEhsWork)]
    [InlineData(nameof(EhsWorkController.FinishEhsAction), PermissionKeys.CanViewOwnEhsWork)]
    [InlineData(nameof(EhsWorkController.CommentOnOwnEhsAction), PermissionKeys.CanViewOwnEhsWork)]
    public void Every_address_that_changes_something_names_its_key(string name, string key)
    {
        var method = Assert.Single(new[] { typeof(EhsFindingsController), typeof(EhsActionsController), typeof(EhsWorkController) }.Select(type => type.GetMethod(name)).OfType<MethodInfo>());
        Assert.Equal(key, method.GetCustomAttribute<AuthorizeAttribute>()?.Policy);
        Assert.Null(method.GetCustomAttribute<AllowAnonymousAttribute>());
    }

    [Fact]
    public void Every_address_that_reads_for_several_kinds_names_the_keys_that_count()
    {
        string[] records = [PermissionKeys.CanViewAllIncidents, PermissionKeys.CanViewTeamIncidents, PermissionKeys.CanViewAllObservations, PermissionKeys.CanViewTeamObservations];
        string[] lists = [PermissionKeys.CanViewAllEhsActions, PermissionKeys.CanViewTeamEhsActions];
        static IEnumerable<string> Keys(Type type, string name) => type.GetMethod(name)!.GetCustomAttribute<AnyPermissionAttribute>()!.Keys.Order();
        Assert.Equal(records.Order(), Keys(typeof(EhsFindingsController), nameof(EhsFindingsController.GetEhsFindings)));
        Assert.Equal(records.Order(), Keys(typeof(EhsActionsController), nameof(EhsActionsController.GetEhsActionsOfReport)));
        Assert.Equal(lists.Order(), Keys(typeof(EhsActionsController), nameof(EhsActionsController.GetEhsActions)));
        string[] inspections = [PermissionKeys.CanViewAllEhsInspections, PermissionKeys.CanViewTeamEhsInspections];
        Assert.Equal(inspections.Order(), Keys(typeof(EhsFindingsController), nameof(EhsFindingsController.GetEhsFindingsOfInspection)));
        Assert.Equal(inspections.Order(), Keys(typeof(EhsActionsController), nameof(EhsActionsController.GetEhsActionsOfInspection)));
        Assert.Equal(new[] { PermissionKeys.CanViewOwnEhsWork }.Concat(lists).Concat(records).Concat(inspections).Concat([PermissionKeys.CanViewAllEhsAudits, PermissionKeys.CanViewTeamEhsAudits, PermissionKeys.CanViewEhsRegulations, PermissionKeys.CanViewEhsLicences]).Order(), Keys(typeof(EhsActionsController), nameof(EhsActionsController.GetEhsAction)));
    }
}
