using APP.Services.Ehs;
using APP.Utils;
using DOMAIN.Entities.Ehs;
using DOMAIN.Entities.Notifications;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace APP.Tests.Ehs;

/// <summary>Who is told about EHS work, what an alert may say, and that no reminder is sent twice.</summary>
public sealed class EhsAlertTests
{
    private static readonly string[] Officer = [PermissionKeys.CanViewAllIncidents, PermissionKeys.CanEditIncident, PermissionKeys.CanViewAllObservations, PermissionKeys.CanEditObservation, PermissionKeys.CanCreateEhsAction, PermissionKeys.CanCloseEhsAction];
    private static readonly DateTime Today = DateTime.UtcNow.Date;
    private readonly EhsFixture ehs = new();

    private async Task<List<AlertDispatchRequest>> Alerts(params NotificationType[] types) { await using var db = ehs.Db(); return await db.Set<AlertDispatchRequest>().Where(item => types.Contains(item.Type)).OrderBy(item => item.CreatedAt).ToListAsync(); }

    private async Task<Guid> Due(Guid person, int days, EhsActionStatus status = EhsActionStatus.Open, EhsReportStatus record = EhsReportStatus.InProgress)
    {
        var id = await ehs.Action(await ehs.Report(person, status: record), person, status);
        await using var db = ehs.Db();
        var action = await db.EhsActions.SingleAsync(item => item.Id == id);
        action.DueDate = Today.AddDays(days); action.CreatedAt = Today.AddDays(-30);
        await db.SaveChangesAsync();
        return id;
    }

    private Task<int> Run(int day = 0) => ehs.Reminders().RemindActions(Today.AddDays(day).AddHours(1));

    private static ReportEhsRequest Report(Guid site, bool hurt = false, bool dangerous = false) =>
        new() { Title = "Ama Hidden broke an arm", Details = "Ama Hidden fell", HappenedAt = DateTime.UtcNow, SiteId = site, SomebodyHurt = hurt, StillDangerous = dangerous, ReportedForName = "Ama Hidden", ExactPlace = "Hidden place" };

    [Fact]
    public async Task A_report_tells_the_people_who_complete_that_kind_and_not_the_reporter()
    {
        var officer = await ehs.Person(Officer); var reader = await ehs.Person(PermissionKeys.CanViewAllIncidents); await ehs.Person(PermissionKeys.CanEditIncident);
        var reporter = await ehs.Person([.. Officer, PermissionKeys.CanReportIncident, PermissionKeys.CanReportObservation]); var site = await ehs.Site();
        Assert.True((await ehs.Reports(reporter).Report(EhsReportKind.Incident, Report(site, hurt: true), reporter)).IsSuccess);
        Assert.True((await ehs.Reports(reporter).Report(EhsReportKind.Observation, new() { Title = "Wet floor", Details = "Wet", HappenedAt = DateTime.UtcNow, SiteId = site }, reporter)).IsSuccess);

        var incident = Assert.Single(await Alerts(NotificationType.EhsIncidentReported));
        Assert.Equal([officer], incident.AssignedUserIds);
        Assert.Equal(("EhsIncident", "High"), (incident.RelatedEntityType, incident.RelatedEntityPriority));
        Assert.Contains("Example site", incident.Message);
        // Somebody was hurt, so not even the title, which is in the reporter's words, leaves the EHS pages.
        foreach (var secret in new[] { "Hidden", "arm" }) Assert.DoesNotContain(secret, System.Text.Json.JsonSerializer.Serialize(incident));
        var observation = Assert.Single(await Alerts(NotificationType.EhsObservationReported));
        Assert.Equal(("EhsObservation", "Normal"), (observation.RelatedEntityType, observation.RelatedEntityPriority));
        Assert.EndsWith("was reported at Example site: Wet floor.", observation.Message);
        Assert.DoesNotContain(reader, observation.AssignedUserIds);
    }

    [Fact]
    public async Task A_correction_tells_again_only_when_it_becomes_urgent()
    {
        await ehs.Person(Officer); var reporter = await ehs.Person(PermissionKeys.CanReportIncident); var form = Report(await ehs.Site());
        var id = (await ehs.Reports(reporter).Report(EhsReportKind.Incident, form, reporter)).Value;
        form.ExactPlace = "Stairs";
        Assert.True((await ehs.Reports(reporter).CorrectOwn(EhsReportKind.Incident, id, form, reporter)).IsSuccess);
        Assert.Single(await Alerts(NotificationType.EhsIncidentReported));
        form.StillDangerous = true; form.Version = 1;
        Assert.True((await ehs.Reports(reporter).CorrectOwn(EhsReportKind.Incident, id, form, reporter)).IsSuccess);
        Assert.Equal(["Normal", "High"], (await Alerts(NotificationType.EhsIncidentReported)).Select(item => item.RelatedEntityPriority).OrderDescending());
    }

    [Fact]
    public async Task A_refused_report_or_action_tells_nobody()
    {
        await ehs.Person(Officer); var reporter = await ehs.Person(PermissionKeys.CanReportIncident); var form = Report(await ehs.Site()); form.Title = "";
        Assert.True((await ehs.Reports(reporter).Report(EhsReportKind.Incident, form, reporter)).IsFailure);
        Assert.Empty(await Alerts(NotificationType.EhsIncidentReported));
    }

    [Fact]
    public async Task The_responsible_person_hears_that_an_action_was_given_or_returned_without_the_reason()
    {
        var officer = await ehs.Person([.. Officer, PermissionKeys.CanViewOwnEhsWork]); var worker = await ehs.Person(PermissionKeys.CanViewOwnEhsWork); var report = await ehs.Report(officer, status: EhsReportStatus.InProgress);
        CreateEhsActionRequest To(Guid person) => new() { ReportId = report, Title = "Fit a handrail", Description = "Ama Hidden fell here", ResponsibleId = person, DueDate = DateOnly.FromDateTime(Today) };
        var id = (await ehs.Actions(officer).Give(To(worker), officer)).Value;
        Assert.True((await ehs.Actions(officer).Give(To(officer), officer)).IsSuccess);
        Assert.True((await ehs.Actions(worker).Finish(id, new() { Comment = "Done" }, worker)).IsSuccess);
        Assert.True((await ehs.Actions(officer).Return(id, new() { Reason = "Ama Hidden says it is loose", Version = 1 }, officer)).IsSuccess);
        var given = Assert.Single(await Alerts(NotificationType.EhsActionAssigned)); var returned = Assert.Single(await Alerts(NotificationType.EhsActionReturned));
        Assert.Equal((worker, worker, id), (given.AssignedUserIds.Single(), returned.AssignedUserIds.Single(), returned.RelatedEntityId));
        Assert.Contains("Fit a handrail", given.Message);
        Assert.DoesNotContain("Hidden", given.Message + returned.Message);
    }

    [Fact]
    public async Task An_action_is_reminded_once_before_its_date_and_again_while_it_is_late()
    {
        var worker = await ehs.Person(); var manager = await ehs.Person(); await ehs.Manages(manager, worker); await Due(worker, 3);
        Assert.Equal(0, await Run(-1));
        Assert.Equal(1, await Run()); Assert.Equal(0, await Run()); Assert.Equal(0, await Run(3));
        Assert.Equal(1, await Run(4)); Assert.Equal(0, await Run(4)); Assert.Equal(0, await Run(10));
        Assert.Equal(1, await Run(11)); Assert.Equal(0, await Run(12));
        var alerts = await Alerts(NotificationType.EhsActionDue);
        Assert.Equal([worker], alerts[0].AssignedUserIds);
        // The manager hears of it only once it is late.
        Assert.All(alerts.Skip(1), item => Assert.Equal([worker, manager], item.AssignedUserIds));
        Assert.Equal(["Due", "Overdue", "Overdue"], alerts.Select(item => item.RelatedEntityStatus));
    }

    [Fact]
    public async Task The_rules_decide_when_and_whom_and_changing_them_makes_no_long_silence()
    {
        var person = await ehs.Person(PermissionKeys.CanEditEhsRules); var worker = await ehs.Person(); await ehs.Manages(person, worker);
        async Task Set(int before, int repeat) { var rules = (await ehs.Setup(person).GetRules()).Value; rules.RemindDaysBefore = before; rules.RepeatOverdueDays = repeat; rules.TellManagerWhenOverdue = false; Assert.True((await ehs.Setup(person).UpdateRules(rules, person)).IsSuccess); }
        await Set(0, 1); await Due(worker, 1);
        Assert.Equal(0, await Run()); Assert.Equal(1, await Run(1));
        foreach (var day in Enumerable.Range(2, 5)) Assert.Equal(1, await Run(day));
        await Set(0, 5);
        Assert.Equal(0, await Run(10)); Assert.Equal(1, await Run(11));
        Assert.All(await Alerts(NotificationType.EhsActionDue), item => Assert.Equal([worker], item.AssignedUserIds));
    }

    [Fact]
    public async Task Work_that_is_finished_or_locked_is_not_reminded_and_a_new_date_starts_afresh()
    {
        var worker = await ehs.Person();
        foreach (var status in new[] { EhsActionStatus.Done, EhsActionStatus.Closed, EhsActionStatus.Cancelled }) await Due(worker, -1, status);
        await Due(worker, -1, record: EhsReportStatus.Closed);
        var fresh = await ehs.Action(await ehs.Report(worker, status: EhsReportStatus.InProgress), worker);
        await using (var db = ehs.Db()) { (await db.EhsActions.SingleAsync(item => item.Id == fresh)).DueDate = Today.AddDays(1); await db.SaveChangesAsync(); }
        Assert.Equal(0, await Run());
        var late = await Due(worker, -1);
        Assert.Equal(1, await Run());
        await using (var db = ehs.Db()) { (await db.EhsActions.SingleAsync(item => item.Id == late)).DueDate = Today.AddDays(2); await db.SaveChangesAsync(); }
        Assert.Equal(1, await Run()); Assert.Equal(0, await Run());
    }

    [Fact]
    public void The_new_kinds_start_at_200_and_an_administrator_can_make_rules_for_them()
    {
        var kinds = Enum.GetValues<NotificationType>().Where(item => item.ToString().StartsWith("Ehs")).ToList();
        Assert.Equal([200, 201, 202, 203, 204, 205, 206, 207, 208, 209, 210, 211, 212], kinds.Select(item => (int)item));
        Assert.All(kinds, item => Assert.Contains(item, NotificationUtils.CongigurableNotifications()));
    }
}
