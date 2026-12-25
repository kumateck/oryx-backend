using APP.Utils;
using DOMAIN.Entities.Ehs;
using DOMAIN.Entities.Notifications;
using Microsoft.EntityFrameworkCore;
using SHARED;
using Xunit;

namespace APP.Tests.Ehs;

/// <summary>Findings, actions and reminders on a real PostgreSQL: its queries, its locks and two people at once.</summary>
public sealed class EhsActionPostgresTests(EhsDatabase database) : IClassFixture<EhsDatabase>
{
    private static readonly string[] Keys = [PermissionKeys.CanViewAllIncidents, PermissionKeys.CanEditIncident, PermissionKeys.CanCreateEhsFinding, PermissionKeys.CanEditEhsFinding, PermissionKeys.CanDeleteEhsFinding, PermissionKeys.CanCreateEhsAction,
        PermissionKeys.CanEditEhsAction, PermissionKeys.CanCloseEhsAction, PermissionKeys.CanCancelEhsAction, PermissionKeys.CanViewAllEhsActions, PermissionKeys.CanViewOwnEhsWork, PermissionKeys.CanAddEhsFile, PermissionKeys.CanViewEhsFile];
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);
    private readonly EhsFixture ehs = new(database.Options);

    private static T Good<T>(Result<T> result) { Assert.True(result.IsSuccess, result.IsSuccess ? "" : result.Error.Description); return result.Value; }
    private Task<Guid> Record(Guid person) => ehs.Report(person, status: EhsReportStatus.InProgress);
    private static CreateEhsActionRequest Action(Guid report, Guid person, int number = 1) => new() { ReportId = report, Title = $"Fix {number}", ResponsibleId = person, DueDate = Today.AddDays(1) };

    [EhsPostgresFact]
    public async Task The_whole_way_of_a_finding_and_its_action()
    {
        var officer = await ehs.Person(Keys); var worker = await ehs.Person(PermissionKeys.CanViewOwnEhsWork, PermissionKeys.CanAddEhsFile, PermissionKeys.CanViewEhsFile); var report = await Record(officer);
        var form = new CreateEhsFindingRequest
        {
            ReportId = report, Title = "No handrail", Description = "None", TypeId = await ehs.Choice(EhsListKind.FindingType, "Unsafe"), SiteIds = [await ehs.Site()],
            CauseTypeIds = [await ehs.Choice(EhsListKind.CauseType, "Equipment")], EffectTypeIds = [await ehs.Choice(EhsListKind.EffectType, "Injury")],
        };
        var finding = Good(await ehs.Findings(officer).Add(form, officer));
        form.CauseTypeIds = []; form.EffectTypeIds.Add(await ehs.Choice(EhsListKind.EffectType, "Damage")); form.SiteIds = [await ehs.Site()]; form.Version = 1;
        Good(await ehs.Findings(officer).Save(finding, form, officer));
        var action = Action(report, worker); action.FindingId = finding;
        var id = Good(await ehs.Actions(officer).Give(action, officer));
        Good(await ehs.Actions(worker).Start(id, 0, worker));
        var comment = Good(await ehs.Actions(worker).CommentOwn(id, new() { Text = "See the photo" }, worker));
        Good(await ehs.Files(worker).Add(EhsFileOwner.Action, id, EhsFixture.File(), false, worker, comment));
        Good(await ehs.Actions(worker).Finish(id, new() { Version = 1 }, worker));
        Good(await ehs.Actions(officer).Return(id, new() { Reason = "Loose", Version = 2 }, officer));
        Assert.Equal("Ehs.Evidence", (await ehs.Actions(worker).Finish(id, new() { Version = 3 }, worker)).Error.Code);
        Good(await ehs.Actions(worker).Finish(id, new() { Comment = "Fixed", Version = 3 }, worker));
        Good(await ehs.Actions(officer).Close(id, 4, officer));

        var listed = Assert.Single(Good(await ehs.Findings(officer).List(report, officer)));
        Assert.Equal((2, 0, 1, 1), (listed.EffectTypes.Count, listed.CauseTypes.Count, listed.Sites.Count, listed.ActionCount));
        Assert.Equal(finding, Assert.Single(Good(await ehs.ActionViews(officer).OfReport(report, officer))).FindingId);
        var shown = Good(await ehs.ActionViews(officer).Get(id, officer));
        Assert.Equal((EhsActionStatus.Closed, 5, 2, "No handrail"), (shown.Status, shown.Version, shown.Comments.Count, shown.Finding));
        Assert.Single(shown.Comments[0].Files);
        Assert.Contains(Good(await ehs.Views(officer).History(EhsReportKind.Incident, report, officer)), item => item.Part == shown.Number && item.Reason == "Loose");
        Assert.Single(Good(await ehs.ActionViews(officer).List(new() { Search = "fix", ResponsibleId = worker, From = Today, To = Today.AddDays(2), Status = EhsActionStatus.Closed }, officer)).Data);
        Assert.Empty(Good(await ehs.ActionViews(officer).List(new() { Overdue = true, ResponsibleId = worker }, officer)).Data);
        Assert.Single(Good(await ehs.ActionViews(worker).Own(true, 1, 20, worker)).Data);
        Assert.Contains(Good(await ehs.ActionViews(officer).People()), person => person.Id == worker);
    }

    [EhsPostgresFact]
    public async Task People_giving_actions_at_once_each_get_their_own_number()
    {
        var officer = await ehs.Person(Keys); var records = new[] { await Record(officer), await Record(officer) };
        var ids = (await Task.WhenAll(Enumerable.Range(0, 8).Select(number => ehs.Actions(officer).Give(Action(records[number % 2], officer, number), officer)))).Select(Good).ToList();
        await using var db = database.Open();
        Assert.Equal(8, await db.EhsActions.Where(item => ids.Contains(item.Id)).Select(item => item.Number).Distinct().CountAsync());
    }

    [EhsPostgresFact]
    public async Task Two_people_changing_the_same_action_or_finding_at_once_do_not_overwrite_each_other()
    {
        var officer = await ehs.Person(Keys); var worker = await ehs.Person(PermissionKeys.CanViewOwnEhsWork); var report = await Record(officer); var id = Good(await ehs.Actions(officer).Give(Action(report, worker), officer));
        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(number => number % 2 == 0
            ? ehs.Actions(officer).Cancel(id, new() { Reason = "No longer needed" }, officer) : ehs.Actions(worker).Finish(id, new() { Comment = "Done" }, worker)));
        Assert.Single(results, item => item.IsSuccess);

        var type = await ehs.Choice(EhsListKind.FindingType, "Unsafe");
        var finding = Good(await ehs.Findings(officer).Add(new() { ReportId = report, Title = "First", Description = "First", TypeId = type }, officer));
        var saved = await Task.WhenAll(Enumerable.Range(0, 6).Select(number => ehs.Findings(officer).Save(finding, new() { Title = $"Title {number}", Description = "Same", TypeId = type, Version = 1 }, officer)));
        Assert.Single(saved, item => item.IsSuccess);
        Assert.All(saved.Where(item => item.IsFailure), item => Assert.Equal("Ehs.Changed", item.Error.Code));
    }

    [EhsPostgresFact]
    public async Task A_finding_is_not_removed_while_somebody_gives_it_an_action()
    {
        var officer = await ehs.Person(Keys); var report = await Record(officer); var type = await ehs.Choice(EhsListKind.FindingType, "Unsafe");
        var finding = Good(await ehs.Findings(officer).Add(new() { ReportId = report, Title = "First", Description = "First", TypeId = type }, officer));
        var action = Action(report, officer); action.FindingId = finding;
        var results = await Task.WhenAll(ehs.Actions(officer).Give(action, officer), ehs.Findings(officer).Remove(finding, 1, officer));
        Assert.Single(results, item => item.IsSuccess);
    }

    [EhsPostgresFact]
    public async Task Servers_that_remind_at_the_same_moment_send_one_reminder()
    {
        var worker = await ehs.Person(); var id = await ehs.Action(await Record(worker), worker);
        await using var db = database.Open();
        await db.EhsActions.Where(item => item.Id == id).ExecuteUpdateAsync(set => set.SetProperty(item => item.DueDate, DateTime.UtcNow.Date.AddDays(-1)));
        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => ehs.Reminders().RemindActions(DateTime.UtcNow)));
        await ehs.Reminders().RemindActions(DateTime.UtcNow);
        var alert = Assert.Single(await db.Set<AlertDispatchRequest>().Where(item => item.RelatedEntityId == id && item.Type == NotificationType.EhsActionDue).ToListAsync());
        Assert.Equal([worker], alert.AssignedUserIds);
    }
}
