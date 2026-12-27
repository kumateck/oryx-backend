using System.Reflection;
using System.Text.Json;
using API.Authorization;
using API.Controllers;
using APP.Repository;
using APP.Services.Approvals;
using APP.Services.Ehs;
using APP.Tests.Repository;
using APP.Utils;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.Ehs;
using DOMAIN.Entities.Notifications;
using DOMAIN.Entities.Roles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SHARED;
using Xunit;

namespace APP.Tests.Ehs;

/// <summary>Closing, returning, opening again and cancelling a report, and the overview.</summary>
public sealed class EhsClosingTests
{
    private const EhsReportKind Incident = EhsReportKind.Incident, Observation = EhsReportKind.Observation;
    private readonly EhsFixture ehs = new();

    private static string Code<T>(Result<T> result) => result.IsSuccess ? "" : result.Error.Code;
    private static string View(EhsReportKind kind) => EhsAccess.AllKey(kind);
    private Task<Guid> Asker(EhsReportKind kind = Incident, params string[] more) => ehs.Person([View(kind), EhsReports.RequestKey(kind), .. more]);
    private Task<Guid> Closer(EhsReportKind kind = Incident, params string[] more) => ehs.Person([View(kind), EhsReports.CloseKey(kind), .. more]);

    /// <summary>A record the EHS team works on, with everything closing asks for.</summary>
    private async Task<Guid> Ready(EhsReportKind kind = Incident, Guid? reporter = null, Action<EhsReport> change = null)
    {
        var id = await ehs.Report(reporter ?? Guid.NewGuid(), kind, EhsReportStatus.InProgress);
        var type = await ehs.Choice(kind == Incident ? EhsListKind.IncidentType : EhsListKind.ObservationType, "Type"); var severity = await ehs.Choice(EhsListKind.Severity, "Minor");
        await using var db = ehs.Db();
        var report = await db.EhsReports.SingleAsync(item => item.Id == id);
        db.EhsReportTypes.Add(new EhsReportType { Id = Guid.NewGuid(), ReportId = id, TypeId = type });
        if (kind == Incident) { report.SeverityId = severity; report.WorkRelated = EhsWorkRelated.No; report.RootCause = "A loose step"; }
        change?.Invoke(report);
        await db.SaveChangesAsync();
        return id;
    }

    private async Task<Guid> Waiting(Guid asker, EhsReportKind kind = Incident, Guid? reporter = null)
    {
        var id = await Ready(kind, reporter);
        Assert.Equal("", Code(await ehs.Reports(asker).RequestClosure(kind, id, 0, asker)));
        return id;
    }

    private async Task<EhsReport> Stored(Guid id) { await using var db = ehs.Db(); return await db.EhsReports.AsNoTracking().SingleAsync(item => item.Id == id); }
    private async Task<EhsReportDto> Shown(Guid person, Guid id, EhsReportKind kind = Incident) => (await ehs.Views(person).Get(kind, id, person)).Value;
    private async Task<List<string>> Queue(Guid person, EhsReportKind kind = Incident, Guid? viewer = null)
    {
        await using var db = ehs.Db();
        var roles = await db.UserRoles.Where(link => link.UserId == person).Select(link => link.RoleId).ToListAsync();
        return (await DirectApprovals.Waiting(db, person, roles, viewer, DirectApprovalTypes.EhsClosureType(kind))).Select(item => item.Document.Code).ToList();
    }
    private async Task SetUp(EhsReportKind kind, params Guid[] people) { await using var db = ehs.Db(); await TestWorkflow.Set(db, DirectApprovalTypes.EhsClosureType(kind), people); }

    [Fact]
    public async Task Asking_is_refused_with_everything_that_is_missing()
    {
        var asker = await Asker(); var id = await ehs.Report(Guid.NewGuid(), status: EhsReportStatus.InProgress); var action = await ehs.Action(id, Guid.NewGuid()); await ehs.Action(id, Guid.NewGuid(), EhsActionStatus.Closed);
        string number; await using (var db = ehs.Db()) number = (await db.EhsActions.SingleAsync(item => item.Id == action)).Number;
        string[] missing = ["Choose at least one type.", "Choose the severity.", "Say whether it is work related.", "Enter the root cause.", $"Close or cancel action {number}."];
        Assert.Equal(missing, (await Shown(asker, id)).MissingToClose);
        var refused = await ehs.Reports(asker).RequestClosure(Incident, id, 0, asker);
        Assert.Equal("Ehs.NotReady", Code(refused));
        Assert.All(missing, line => Assert.Contains(line, refused.Error.Description));
        Assert.Equal((EhsReportStatus.InProgress, 0), ((await Stored(id)).Status, (await Stored(id)).Version));

        // An observation needs only its type.
        var watcher = await Asker(Observation); var seen = await ehs.Report(Guid.NewGuid(), Observation, EhsReportStatus.InProgress);
        Assert.Equal(["Choose at least one type."], (await Shown(watcher, seen, Observation)).MissingToClose);
        Assert.Empty((await Shown(watcher, await Ready(Observation), Observation)).MissingToClose);
    }

    [Theory]
    [InlineData(EhsActionStatus.Open, false)] [InlineData(EhsActionStatus.InProgress, false)] [InlineData(EhsActionStatus.Done, false)] [InlineData(EhsActionStatus.Closed, true)] [InlineData(EhsActionStatus.Cancelled, true)]
    public async Task Every_action_must_be_closed_or_cancelled(EhsActionStatus status, bool fine)
    {
        var asker = await Asker(); var id = await Ready(); await ehs.Action(id, Guid.NewGuid(), status);
        Assert.Equal(fine ? "" : "Ehs.NotReady", Code(await ehs.Reports(asker).RequestClosure(Incident, id, 0, asker)));
    }

    [Fact]
    public async Task The_root_cause_is_asked_for_only_by_the_rule_and_again_when_it_is_closed()
    {
        async Task Rule(bool needed)
        {
            var person = await ehs.Person(PermissionKeys.CanEditEhsRules); var rules = (await ehs.Setup(person).GetRules()).Value; rules.RootCauseNeeded = needed;
            Assert.True((await ehs.Setup(person).UpdateRules(rules, person)).IsSuccess);
        }
        var asker = await Asker(); var closer = await Closer(); var id = await Ready(change: report => report.RootCause = " ");
        Assert.Equal("Ehs.NotReady", Code(await ehs.Reports(asker).RequestClosure(Incident, id, 0, asker)));
        await Rule(false);
        Assert.Equal("", Code(await ehs.Reports(asker).RequestClosure(Incident, id, 0, asker)));
        await Rule(true);
        Assert.Equal("Ehs.NotReady", Code(await ehs.Reports(closer).Close(Incident, id, 1, closer)));
        Assert.Equal(EhsReportStatus.AwaitingClosure, (await Stored(id)).Status);
        await using (var db = ehs.Db()) Assert.Empty(await db.ApprovalActionLogs.ToListAsync());
        await Rule(false);
        Assert.Equal("", Code(await ehs.Reports(closer).Close(Incident, id, 1, closer)));
    }

    [Theory]
    [InlineData(Incident)] [InlineData(Observation)]
    public async Task Without_a_set_up_it_waits_for_anybody_with_the_key_but_the_asker(EhsReportKind kind)
    {
        var asker = await Asker(kind, EhsReports.CloseKey(kind)); var closer = await Closer(kind); var id = await Waiting(asker, kind);
        var waiting = await Stored(id);
        Assert.Equal((EhsReportStatus.AwaitingClosure, asker, 1), (waiting.Status, waiting.ClosureRequestedById, waiting.Version));
        await using (var db = ehs.Db()) Assert.Empty(await db.ApprovalActionLogs.ToListAsync());
        Assert.Equal((false, true), ((await Shown(asker, id, kind)).MayDecideClosure, (await Shown(closer, id, kind)).MayDecideClosure));
        Assert.Empty(await Queue(asker, kind));
        // The queue names the number and the site, never the title.
        Assert.Equal([$"{waiting.Number} · Example site"], await Queue(closer, kind));
        Assert.Equal("Approval.OwnWork", Code(await ehs.Reports(asker).Close(kind, id, 1, asker)));
        Assert.Equal("Approval.OwnWork", Code(await ehs.Reports(asker).ReturnClosure(kind, id, new() { Reason = "Mine", Version = 1 }, asker)));

        Assert.Equal("", Code(await ehs.Reports(closer).Close(kind, id, 1, closer)));
        var closed = await Stored(id);
        Assert.Equal((EhsReportStatus.Closed, closer, 2), (closed.Status, closed.ClosedById, closed.Version));
        Assert.NotNull(closed.ClosedAt);
        Assert.Empty(await Queue(closer, kind));
        Assert.Equal("Ehs.NotWaiting", Code(await ehs.Reports(closer).Close(kind, id, 2, closer)));
        Assert.Equal(["Closed", "Closing requested"], (await ehs.Views(closer).History(kind, id, closer)).Value.Select(item => item.Change).Order());
    }

    [Fact]
    public async Task Somebody_named_in_settings_may_close_what_they_asked_for()
    {
        var officer = await Asker(Incident, PermissionKeys.CanCloseIncident); var other = await Closer();
        await SetUp(Incident, officer); var id = await Waiting(officer);
        Assert.True((await Shown(officer, id)).MayDecideClosure);
        Assert.False((await Shown(other, id)).MayDecideClosure);
        Assert.Equal("Approval.Unauthorized", Code(await ehs.Reports(other).Close(Incident, id, 1, other)));
        Assert.Equal("", Code(await ehs.Reports(officer).Close(Incident, id, 1, officer)));
    }

    [Fact]
    public async Task With_two_stages_only_the_last_one_closes_it()
    {
        var asker = await Asker(); var first = await Closer(); var second = await Closer(); await SetUp(Incident, first, second); var id = await Waiting(asker);
        Assert.Equal("Approval.Unauthorized", Code(await ehs.Reports(second).Close(Incident, id, 1, second)));
        Assert.Equal("", Code(await ehs.Reports(first).Close(Incident, id, 1, first)));
        Assert.Equal((EhsReportStatus.AwaitingClosure, 2), ((await Stored(id)).Status, (await Stored(id)).Version));
        Assert.Equal((0, 1), ((await Queue(first)).Count, (await Queue(second)).Count));
        // Returned by the second, it starts again with the first.
        Assert.Equal("", Code(await ehs.Reports(second).ReturnClosure(Incident, id, new() { Reason = "Add photos", Version = 2 }, second)));
        Assert.Equal("", Code(await ehs.Reports(asker).RequestClosure(Incident, id, 3, asker)));
        Assert.Equal((1, 0), ((await Queue(first)).Count, (await Queue(second)).Count));
        Assert.Equal("", Code(await ehs.Reports(first).Close(Incident, id, 4, first)));
        Assert.Equal("", Code(await ehs.Reports(second).Close(Incident, id, 5, second)));
        Assert.Equal(EhsReportStatus.Closed, (await Stored(id)).Status);
    }

    [Fact]
    public async Task A_department_does_not_hide_it_but_the_record_must_be_visible()
    {
        var asker = await Asker(); var reporter = await ehs.Person(); var producer = await Closer(); var blind = await ehs.Person(PermissionKeys.CanCloseIncident);
        var manager = await ehs.Person(PermissionKeys.CanCloseIncident, PermissionKeys.CanViewTeamIncidents); var elsewhere = await ehs.Person(PermissionKeys.CanCloseIncident, PermissionKeys.CanViewTeamIncidents);
        await ehs.Manages(manager, reporter);
        await using (var db = ehs.Db())
        {
            var department = new Department { Id = Guid.NewGuid(), Name = "Tablets", Type = DepartmentType.Production };
            var shared = new Role { Id = Guid.NewGuid(), Name = "Shared", Type = DepartmentType.NonProduction };
            db.AddRange(department, shared, new IdentityUserRole<Guid> { UserId = blind, RoleId = shared.Id }, new IdentityUserRole<Guid> { UserId = producer, RoleId = shared.Id });
            (await db.Users.SingleAsync(item => item.Id == producer)).DepartmentId = department.Id;
            var workflow = await TestWorkflow.Set(db, DirectApprovalTypes.EhsObservation);
            db.Add(new ApprovalStage { Id = Guid.NewGuid(), ApprovalId = workflow, Order = 1, Required = true, RoleId = shared.Id });
            await db.SaveChangesAsync();
        }
        var id = await Waiting(asker, reporter: reporter);
        Assert.Equal((1, 1, 0, 0), ((await Queue(producer)).Count, (await Queue(manager)).Count, (await Queue(blind)).Count, (await Queue(elsewhere)).Count));
        foreach (var person in new[] { blind, elsewhere })
        {
            Assert.Equal("Ehs.Record", Code(await ehs.Reports(person).Close(Incident, id, 1, person)));
            Assert.Equal("Ehs.Record", Code(await ehs.Reports(person).ReturnClosure(Incident, id, new() { Reason = "No", Version = 1 }, person)));
            await using var db = ehs.Db();
            Assert.Equal("Approval.Department", Code(await DirectApprovals.Decide(db, DirectApprovalTypes.EhsIncident, id, person, ApprovalStatus.Approved)));
        }
        Assert.Equal("", Code(await ehs.Reports(producer).Close(Incident, id, 1, producer)));

        // A role that works across departments does not open a record its members may not see.
        var watcher = await Asker(Observation); await Waiting(watcher, Observation);
        await using (var db = ehs.Db())
        {
            var role = (await db.Roles.SingleAsync(item => item.Name == "Shared")).Id; var claim = new IdentityRoleClaim<Guid> { Id = 5, RoleId = role, ClaimType = AppConstants.Permission, ClaimValue = PermissionKeys.CanCloseObservation };
            db.AddRange(claim, new DOMAIN.Entities.Permissions.PermissionType { Id = Guid.NewGuid(), RoleClaimId = 5, Key = claim.ClaimValue, Type = "Access" });
            await db.SaveChangesAsync();
        }
        Assert.Empty(await Queue(blind, Observation));
    }

    [Fact]
    public async Task A_delegate_who_may_see_the_record_closes_for_the_approver_whatever_their_department()
    {
        var asker = await Asker(Incident, PermissionKeys.CanCloseIncident); var approver = await Closer(); var cover = await Closer(); var blind = await ehs.Person(PermissionKeys.CanCloseIncident);
        await SetUp(Incident, approver); var id = await Waiting(asker);
        await using (var db = ehs.Db())
        {
            var department = new Department { Id = Guid.NewGuid(), Name = "Syrups", Type = DepartmentType.Production }; db.Add(department);
            (await db.Users.SingleAsync(item => item.Id == cover)).DepartmentId = department.Id;
            db.AddRange(new[] { cover, asker, blind }.Select(person => new ApprovalDelegation { Id = Guid.NewGuid(), DelegatorId = approver, DelegateId = person, StartsAt = DateTime.UtcNow.AddHours(-1), EndsAt = DateTime.UtcNow.AddDays(1) }));
            await db.SaveChangesAsync();
        }
        Assert.Equal((1, 0, 0), ((await Queue(approver, viewer: cover)).Count, (await Queue(approver, viewer: asker)).Count, (await Queue(approver, viewer: blind)).Count));
        Assert.Equal((true, false), ((await Shown(cover, id)).MayDecideClosure, (await Shown(asker, id)).MayDecideClosure));
        Assert.NotEqual("", Code(await ehs.Reports(asker).Close(Incident, id, 1, asker)));
        Assert.Equal("", Code(await ehs.Reports(cover).Close(Incident, id, 1, cover)));
        Assert.Equal(cover, (await Stored(id)).ClosedById);
    }

    [Fact]
    public async Task Returning_needs_a_reason_unlocks_it_and_tells_the_asker_without_the_reason()
    {
        const string secret = "Ama Mensah broke an arm";
        var asker = await Asker(); var closer = await Closer(); var id = await Ready(change: item => item.Title = "Ama fell from a ladder");
        Assert.Equal("", Code(await ehs.Reports(asker).RequestClosure(Incident, id, 0, asker)));
        Assert.Equal("Ehs.Reason", Code(await ehs.Reports(closer).ReturnClosure(Incident, id, new() { Reason = " ", Version = 1 }, closer)));
        Assert.Equal("Ehs.Reason", Code(await ehs.Reports(closer).ReturnClosure(Incident, id, new() { Reason = new string('a', 1001), Version = 1 }, closer)));
        Assert.Equal("", Code(await ehs.Reports(closer).ReturnClosure(Incident, id, new() { Reason = secret, Version = 1 }, closer)));
        var report = await Stored(id);
        Assert.Equal((EhsReportStatus.InProgress, (Guid?)null, (DateTime?)null, 2), (report.Status, report.ClosureRequestedById, report.ClosureRequestedAt, report.Version));
        Assert.Equal(secret, (await Shown(asker, id)).StatusReason);
        await using var db = ehs.Db();
        var alert = await db.Set<AlertDispatchRequest>().SingleAsync(item => item.Type == NotificationType.ApprovalRejected);
        Assert.Equal([asker], alert.AssignedUserIds);
        Assert.Contains(report.Number, alert.Message);
        Assert.DoesNotContain(report.Title, alert.Message);
        // What leaves the EHS pages never has the reason in it.
        Assert.DoesNotContain(secret, JsonSerializer.Serialize(new object[] { await db.Set<AlertDispatchRequest>().ToListAsync(), await db.Notifications.ToListAsync(), await db.ApprovalActionLogs.ToListAsync(), await db.DocumentApprovals.ToListAsync() }));
    }

    [Theory]
    [InlineData(Incident)] [InlineData(Observation)]
    public async Task A_closed_record_is_locked_until_it_is_opened_again_with_a_reason(EhsReportKind kind)
    {
        string[] keys = [EhsReports.CloseKey(kind), EhsReports.ReopenKey(kind), EhsReports.CancelKey(kind), EhsReports.EditKey(kind), PermissionKeys.CanCreateEhsAction, PermissionKeys.CanCreateEhsFinding, PermissionKeys.CanAddEhsFile, PermissionKeys.CanEditInjuryDetails, PermissionKeys.CanViewInjuryDetails];
        var asker = await Asker(kind); var closer = await Closer(kind, keys); var id = await Waiting(asker, kind);
        Assert.Equal("Ehs.NotClosed", Code(await ehs.Reports(closer).Reopen(kind, id, new() { Reason = "Early", Version = 1 }, closer)));
        async Task Locked(int version)
        {
            Assert.Equal("Ehs.Locked", Code(await ehs.Reports(closer).Save(kind, id, new() { Title = "Other", Version = version }, closer)));
            Assert.Equal("Ehs.Locked", Code(kind == Incident ? await ehs.Reports(closer).SaveInvolved(id, null, new() { Name = "Kofi", Version = version }, closer) : await ehs.Reports(closer).SaveObservationPerson(id, null, new() { Name = "Kofi", Version = version }, closer)));
            Assert.Equal("Ehs.Locked", Code(await ehs.Findings(closer).Add(new() { ReportId = id, Title = "New", Description = "New", Version = version }, closer)));
            Assert.Equal("Ehs.Locked", Code(await ehs.Actions(closer).Give(new() { ReportId = id, Title = "New", ResponsibleId = closer }, closer)));
            Assert.Equal("Ehs.Locked", Code(await ehs.Files(closer).Add(EhsFileOwner.Report, id, EhsFixture.File(), false, closer)));
            Assert.Equal("Ehs.Locked", Code(await ehs.Reports(asker).RequestClosure(kind, id, version, asker)));
        }
        await Locked(1);
        Assert.Equal("", Code(await ehs.Reports(closer).Close(kind, id, 1, closer)));
        await Locked(2);
        Assert.Equal("Ehs.Locked", Code(await ehs.Reports(closer).Cancel(kind, id, new() { Reason = "Late", Version = 2 }, closer)));
        Assert.Equal("Ehs.Reason", Code(await ehs.Reports(closer).Reopen(kind, id, new() { Version = 2 }, closer)));
        Assert.Equal("", Code(await ehs.Reports(closer).Reopen(kind, id, new() { Reason = "New facts", Version = 2 }, closer)));
        var opened = await Stored(id);
        Assert.Equal((EhsReportStatus.InProgress, (Guid?)null, (DateTime?)null, (Guid?)null), (opened.Status, opened.ClosedById, opened.ClosedAt, opened.ClosureRequestedById));
        Assert.Equal("New facts", (await Shown(closer, id, kind)).StatusReason);
        // It goes the whole way again.
        Assert.Equal("", Code(await ehs.Reports(asker).RequestClosure(kind, id, 3, asker)));
        Assert.Equal("", Code(await ehs.Reports(closer).Close(kind, id, 4, closer)));
        Assert.Null((await Shown(closer, id, kind)).StatusReason);
    }

    [Fact]
    public async Task Cancelling_needs_a_reason_is_final_and_ends_the_unfinished_actions()
    {
        var officer = await ehs.Person(PermissionKeys.CanViewAllIncidents, PermissionKeys.CanCancelIncident, PermissionKeys.CanReopenIncident, PermissionKeys.CanRequestIncidentClosure); var worker = await ehs.Person(PermissionKeys.CanViewOwnEhsWork);
        var id = await Ready(); var open = await ehs.Action(id, worker); var done = await ehs.Action(id, worker, EhsActionStatus.Done); var closed = await ehs.Action(id, worker, EhsActionStatus.Closed);
        Assert.Equal("Ehs.Reason", Code(await ehs.Reports(officer).Cancel(Incident, id, new(), officer)));
        Assert.Equal("", Code(await ehs.Reports(officer).Cancel(Incident, id, new() { Reason = "Same as another one" }, officer)));
        Assert.Equal((EhsReportStatus.Cancelled, "Same as another one"), ((await Shown(officer, id)).Status, (await Shown(officer, id)).StatusReason));
        await using (var db = ehs.Db())
        {
            var states = await db.EhsActions.ToDictionaryAsync(item => item.Id, item => item.Status);
            Assert.Equal((EhsActionStatus.Cancelled, EhsActionStatus.Cancelled, EhsActionStatus.Closed), (states[open], states[done], states[closed]));
        }
        // The responsible person reads that it ended, not why the record did.
        var line = (await ehs.ActionViews(worker).Get(open, worker)).Value.History.Single();
        Assert.Equal(("Action cancelled", "The record it belongs to was cancelled."), (line.Change, line.Reason));
        Assert.Equal("Ehs.NotClosed", Code(await ehs.Reports(officer).Reopen(Incident, id, new() { Reason = "Back", Version = 1 }, officer)));
        Assert.Equal("Ehs.Locked", Code(await ehs.Reports(officer).Cancel(Incident, id, new() { Reason = "Again", Version = 1 }, officer)));
        Assert.Equal("Ehs.Locked", Code(await ehs.Actions(worker).Start(open, 1, worker)));

        // One nobody started on can be cancelled too; one that waits for a decision cannot.
        Assert.Equal("", Code(await ehs.Reports(officer).Cancel(Incident, await ehs.Report(Guid.NewGuid()), new() { Reason = "Not genuine" }, officer)));
        Assert.Equal("Ehs.Waiting", Code(await ehs.Reports(officer).Cancel(Incident, await Waiting(officer), new() { Reason = "Changed my mind", Version = 1 }, officer)));
    }

    [Fact]
    public async Task A_record_stays_when_the_accounts_of_its_people_are_deleted_and_can_still_be_closed()
    {
        var reporter = await ehs.Person(); var worker = await ehs.Person(PermissionKeys.CanViewOwnEhsWork); var asker = await Asker(); var closer = await Closer(more: PermissionKeys.CanViewAllEhsActions);
        var id = await Ready(reporter: reporter); var action = await ehs.Action(id, worker, EhsActionStatus.Closed);
        await using (var db = ehs.Db()) { foreach (var person in await db.Users.Where(item => item.Id == reporter || item.Id == worker).ToListAsync()) person.DeletedAt = DateTime.UtcNow; await db.SaveChangesAsync(); }
        Assert.Equal(id, Assert.Single((await ehs.Views(closer).List(Incident, new(), closer)).Value.Data).Id);
        Assert.Equal(id, Assert.Single((await ehs.Overview(closer).Records(new(), closer)).Value.Data).Id);
        Assert.Equal(action, Assert.Single((await ehs.ActionViews(closer).List(new(), closer)).Value.Data).Id);
        Assert.Equal("", Code(await ehs.Reports(asker).RequestClosure(Incident, id, 0, asker)));
        Assert.True((await Shown(closer, id)).MayDecideClosure);
        Assert.Equal("", Code(await ehs.Reports(closer).Close(Incident, id, 1, closer)));
    }

    public static TheoryData<EhsReportKind, string> Steps()
    {
        var steps = new TheoryData<EhsReportKind, string>();
        foreach (var kind in (EhsReportKind[])[Incident, Observation]) foreach (var step in (string[])["ask", "close", "return", "reopen", "cancel"]) steps.Add(kind, step);
        return steps;
    }

    [Theory]
    [MemberData(nameof(Steps))]
    public async Task Each_step_needs_its_own_key_for_its_own_kind_the_sight_of_the_record_and_the_version_that_was_read(EhsReportKind kind, string step)
    {
        var other = kind == Incident ? Observation : Incident;
        static string[] Keys(EhsReportKind of) => [EhsReports.RequestKey(of), EhsReports.CloseKey(of), EhsReports.ReopenKey(of), EhsReports.CancelKey(of), EhsReports.EditKey(of)];
        var key = step switch { "ask" => EhsReports.RequestKey(kind), "return" or "close" => EhsReports.CloseKey(kind), "reopen" => EhsReports.ReopenKey(kind), _ => EhsReports.CancelKey(kind) };
        var allowed = await ehs.Person(View(kind), key); var without = await ehs.Person([View(kind), View(other), .. Keys(kind).Where(item => item != key), .. Keys(other)]); var blind = await ehs.Person(key, View(other));
        var id = await Ready(kind);
        await ehs.SetStatus(id, step switch { "close" or "return" => EhsReportStatus.AwaitingClosure, "reopen" => EhsReportStatus.Closed, _ => EhsReportStatus.InProgress });
        async Task<string> Take(Guid person, int version = 0, EhsReportKind? of = null) => Code(step switch
        {
            "ask" => await ehs.Reports(person).RequestClosure(of ?? kind, id, version, person),
            "close" => await ehs.Reports(person).Close(of ?? kind, id, version, person),
            "return" => await ehs.Reports(person).ReturnClosure(of ?? kind, id, new() { Reason = "Why", Version = version }, person),
            "reopen" => await ehs.Reports(person).Reopen(of ?? kind, id, new() { Reason = "Why", Version = version }, person),
            _ => await ehs.Reports(person).Cancel(of ?? kind, id, new() { Reason = "Why", Version = version }, person),
        });
        Assert.Equal("Ehs.Permission", await Take(without));
        // The keys of the other kind do not reach it through the other address.
        Assert.Equal("Ehs.Record", await Take(without, 0, other));
        Assert.Equal("Ehs.Record", await Take(blind));
        Assert.Equal("Ehs.Changed", await Take(allowed, 7));
        Assert.Equal(0, (await Stored(id)).Version);
        Assert.Equal("", await Take(allowed));
        Assert.Equal(1, (await Stored(id)).Version);
    }

    [Fact]
    public async Task The_overview_counts_only_what_the_person_may_see()
    {
        var reporter = await ehs.Person(); var all = await ehs.Person(PermissionKeys.CanViewAllIncidents, PermissionKeys.CanViewAllObservations); var watcher = await ehs.Person(PermissionKeys.CanViewAllObservations);
        var manager = await ehs.Person(PermissionKeys.CanViewTeamIncidents); await ehs.Manages(manager, reporter);
        var team = await ehs.Report(reporter, status: EhsReportStatus.InProgress); var fresh = await ehs.Report(Guid.NewGuid()); var seen = await ehs.Report(Guid.NewGuid(), Observation, EhsReportStatus.AwaitingClosure); var over = await ehs.Report(reporter, status: EhsReportStatus.Closed);
        var late = await ehs.Action(team, reporter); await ehs.Action(team, reporter, EhsActionStatus.Done); await ehs.Action(team, reporter, EhsActionStatus.Closed); await ehs.Action(team, reporter, EhsActionStatus.Cancelled); await ehs.Action(over, reporter);
        await using (var db = ehs.Db())
        {
            foreach (var item in await db.EhsActions.Where(item => item.Id == late || item.Status == EhsActionStatus.Done).ToListAsync()) item.DueDate = DateTime.UtcNow.Date.AddDays(-1);
            db.EhsPeople.Add(new EhsPerson { Id = Guid.NewGuid(), ReportId = team, Name = "Kofi Secret", Fatal = true });
            (await db.EhsReports.SingleAsync(item => item.Id == team)).SomebodyHurt = true;
            await db.SaveChangesAsync();
        }
        async Task<EhsOverviewDto> Seen(Guid person) => (await ehs.Overview(person).Get(person)).Value;
        async Task<List<EhsOverviewLineDto>> Lines(Guid person, EhsOverviewQuery query = null) => (await ehs.Overview(person).Records(query ?? new(), person)).Value.Data.ToList();
        static (EhsReportKind, int, int, int)[] Kinds(EhsOverviewDto shown) => shown.Kinds.Select(item => (item.Kind, item.Reported, item.InProgress, item.AwaitingClosure)).ToArray();

        Assert.Equal([(Incident, 1, 1, 0), (Observation, 0, 0, 1)], Kinds(await Seen(all)));
        Assert.Equal([(Incident, 0, 1, 0)], Kinds(await Seen(manager)));
        Assert.Equal([(Observation, 0, 0, 1)], Kinds(await Seen(watcher)));
        var (whole, none) = (await Seen(manager), await Seen(watcher));
        Assert.Equal((2, 1, 1), (whole.OpenActions, whole.OverdueActions, whole.ActionsToCheck));
        Assert.Equal((0, 0, 0), (none.OpenActions, none.OverdueActions, none.ActionsToCheck));

        // Overdue work first, then the oldest; closed records are left out.
        Assert.Equal([team, fresh, seen], (await Lines(all)).Select(item => item.Id));
        Assert.Equal((2, 1, 1), ((await Lines(manager)).Single().OpenActions, (await Lines(manager)).Single().ClosedActions, (await Lines(manager)).Single().OverdueActions));
        Assert.Equal([seen], (await Lines(watcher)).Select(item => item.Id));
        Assert.Equal([team], (await Lines(all, new() { Overdue = true })).Select(item => item.Id));
        Assert.Equal([seen], (await Lines(all, new() { Status = EhsReportStatus.AwaitingClosure })).Select(item => item.Id));
        Assert.Equal([team, fresh], (await Lines(all, new() { Kind = Incident })).Select(item => item.Id));
        Assert.Empty(await Lines(all, new() { Status = EhsReportStatus.Closed }));
        Assert.DoesNotContain("Secret", JsonSerializer.Serialize(await Lines(all)));

        var stranger = await ehs.Person(PermissionKeys.CanViewOwnEhsWork, PermissionKeys.CanViewAllEhsActions);
        Assert.Equal(("Ehs.Permission", "Ehs.Permission"), (Code(await ehs.Overview(stranger).Get(stranger)), Code(await ehs.Overview(stranger).Records(new(), stranger))));
    }

    [Theory]
    [InlineData("RequestEhs{0}Closure", "CanRequest{0}Closure")] [InlineData("CloseEhs{0}", "CanClose{0}")] [InlineData("ReturnEhs{0}", "CanClose{0}")]
    [InlineData("ReopenEhs{0}", "CanReopen{0}")] [InlineData("CancelEhs{0}", "CanCancel{0}")]
    public void Every_step_has_an_address_with_its_key(string name, string key)
    {
        foreach (var (type, kind) in new[] { (typeof(EhsIncidentsController), "Incident"), (typeof(EhsObservationsController), "Observation") })
        {
            var method = type.GetMethod(string.Format(name, kind));
            Assert.Equal(string.Format(key, kind), method!.GetCustomAttribute<AuthorizeAttribute>()?.Policy);
            Assert.Null(method.GetCustomAttribute<AllowAnonymousAttribute>());
            Assert.Single(PermissionUtils.GeneratePermissions(), item => item.Key == string.Format(key, kind));
        }
    }

    [Theory]
    [InlineData(nameof(EhsWorkController.GetEhsOverview), true)] [InlineData(nameof(EhsWorkController.GetEhsOverviewRecords), false)]
    public void The_overview_needs_a_key_to_see_records(string name, bool inspections) =>
        Assert.Equal(new[] { PermissionKeys.CanViewAllIncidents, PermissionKeys.CanViewTeamIncidents, PermissionKeys.CanViewAllObservations, PermissionKeys.CanViewTeamObservations }
                .Concat(inspections ? [PermissionKeys.CanViewAllEhsInspections, PermissionKeys.CanViewTeamEhsInspections] : []).Order(),
            typeof(EhsWorkController).GetMethod(name)!.GetCustomAttribute<AnyPermissionAttribute>()!.Keys.Order());
}
