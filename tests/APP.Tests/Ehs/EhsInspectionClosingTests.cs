using System.Reflection;
using System.Text.Json;
using API.Controllers;
using APP.Services.Approvals;
using APP.Tests.Repository;
using APP.Utils;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Ehs;
using DOMAIN.Entities.Notifications;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using SHARED;
using Xunit;

namespace APP.Tests.Ehs;

/// <summary>Closing, returning and opening an inspection again, and inspections in the overview.</summary>
public sealed class EhsInspectionClosingTests
{
    private const string View = PermissionKeys.CanViewAllEhsInspections, Ask = PermissionKeys.CanRequestEhsInspectionClosure, End = PermissionKeys.CanCloseEhsInspection, Again = PermissionKeys.CanReopenEhsInspection;
    private readonly EhsFixture ehs = new();

    private static string Code<T>(Result<T> result) => result.IsSuccess ? "" : result.Error.Code;
    private Task<Guid> Submitted(Guid? inspector = null) => ehs.Inspection(inspector ?? Guid.NewGuid(), EhsInspectionStatus.Submitted);
    private async Task<EhsInspection> Stored(Guid id) { await using var db = ehs.Db(); return await db.EhsInspections.AsNoTracking().SingleAsync(item => item.Id == id); }
    private async Task<EhsInspectionDto> Shown(Guid person, Guid id) => (await ehs.InspectionViews(person).Get(id, person)).Value;
    private async Task<List<string>> Queue(Guid person)
    {
        await using var db = ehs.Db();
        var roles = await db.UserRoles.Where(link => link.UserId == person).Select(link => link.RoleId).ToListAsync();
        return (await DirectApprovals.Waiting(db, person, roles, null, DirectApprovalTypes.EhsInspection)).Select(item => item.Document.Code).ToList();
    }

    [Theory]
    [InlineData(EhsInspectionStatus.Assigned, "Ehs.NotSubmitted")] [InlineData(EhsInspectionStatus.InProgress, "Ehs.NotSubmitted")] [InlineData(EhsInspectionStatus.Submitted, "")]
    [InlineData(EhsInspectionStatus.AwaitingClosure, "Ehs.Locked")] [InlineData(EhsInspectionStatus.Closed, "Ehs.Locked")] [InlineData(EhsInspectionStatus.Cancelled, "Ehs.Locked")]
    public async Task Only_a_submitted_inspection_can_be_asked_for(EhsInspectionStatus status, string answer)
    {
        var asker = await ehs.Person(View, Ask); var id = await ehs.Inspection(Guid.NewGuid(), status);
        Assert.Equal(answer, Code(await ehs.Inspections(asker).RequestClosure(id, 0, asker)));
    }

    [Fact]
    public async Task Every_action_must_be_closed_or_cancelled_first_and_still_when_it_is_closed()
    {
        var asker = await ehs.Person(View, Ask); var closer = await ehs.Person(View, End); var id = await Submitted();
        var open = await ehs.InspectionAction(id, Guid.NewGuid(), EhsActionStatus.Done); await ehs.InspectionAction(id, Guid.NewGuid(), EhsActionStatus.Closed);
        string number; await using (var db = ehs.Db()) number = (await db.EhsActions.SingleAsync(item => item.Id == open)).Number;
        Assert.Equal([$"Close or cancel action {number}."], (await Shown(asker, id)).MissingToClose);
        var refused = await ehs.Inspections(asker).RequestClosure(id, 0, asker);
        Assert.Equal("Ehs.NotReady", Code(refused)); Assert.Contains(number, refused.Error.Description);
        async Task Set(EhsActionStatus status) { await using var db = ehs.Db(); (await db.EhsActions.SingleAsync(item => item.Id == open)).Status = status; await db.SaveChangesAsync(); }
        await Set(EhsActionStatus.Closed);
        Assert.Empty((await Shown(asker, id)).MissingToClose);
        Assert.Equal("", Code(await ehs.Inspections(asker).RequestClosure(id, 0, asker)));
        await Set(EhsActionStatus.Open);
        Assert.Equal("Ehs.NotReady", Code(await ehs.Inspections(closer).Close(id, 1, closer)));
        Assert.Equal(EhsInspectionStatus.AwaitingClosure, (await Stored(id)).Status);
        await using (var db = ehs.Db()) Assert.Empty(await db.ApprovalActionLogs.ToListAsync());
    }

    [Fact]
    public async Task Without_a_set_up_it_waits_for_anybody_with_the_key_but_the_asker_and_the_system_never_closes_it()
    {
        var asker = await ehs.Person(View, Ask, End); var closer = await ehs.Person(View, End); var id = await Submitted();
        Assert.Equal("", Code(await ehs.Inspections(asker).RequestClosure(id, 0, asker)));
        var waiting = await Stored(id);
        Assert.Equal((EhsInspectionStatus.AwaitingClosure, asker, 1), (waiting.Status, waiting.ClosureRequestedById, waiting.Version));
        await using (var db = ehs.Db()) Assert.Empty(await db.ApprovalActionLogs.ToListAsync());
        Assert.Equal((false, true), ((await Shown(asker, id)).MayDecideClosure, (await Shown(closer, id)).MayDecideClosure));
        Assert.Empty(await Queue(asker));
        // The queue names the number and the site, never the title.
        Assert.Equal([$"{waiting.Number} · Example site"], await Queue(closer));
        Assert.Equal("Approval.OwnWork", Code(await ehs.Inspections(asker).Close(id, 1, asker)));
        Assert.Equal("Approval.OwnWork", Code(await ehs.Inspections(asker).ReturnClosure(id, new() { Reason = "Mine", Version = 1 }, asker)));
        Assert.Equal("", Code(await ehs.Inspections(closer).Close(id, 1, closer)));
        var closed = await Stored(id);
        Assert.Equal((EhsInspectionStatus.Closed, closer, 2), (closed.Status, closed.ClosedById, closed.Version)); Assert.NotNull(closed.ClosedAt);
        Assert.Empty(await Queue(closer));
        Assert.Equal("Ehs.NotWaiting", Code(await ehs.Inspections(closer).Close(id, 2, closer)));
    }

    [Fact]
    public async Task Stages_in_settings_sign_in_turn_and_somebody_named_may_close_what_they_asked_for()
    {
        var asker = await ehs.Person(View, Ask, End); var second = await ehs.Person(View, End); var id = await Submitted();
        await using (var db = ehs.Db()) await TestWorkflow.Set(db, DirectApprovalTypes.EhsInspection, asker, second);
        Assert.Equal("", Code(await ehs.Inspections(asker).RequestClosure(id, 0, asker)));
        Assert.Equal("Approval.Unauthorized", Code(await ehs.Inspections(second).Close(id, 1, second)));
        Assert.Equal("", Code(await ehs.Inspections(asker).Close(id, 1, asker)));
        Assert.Equal((EhsInspectionStatus.AwaitingClosure, 2), ((await Stored(id)).Status, (await Stored(id)).Version));
        Assert.Equal((0, 1), ((await Queue(asker)).Count, (await Queue(second)).Count));
        Assert.Equal("", Code(await ehs.Inspections(second).Close(id, 2, second)));
        Assert.Equal(EhsInspectionStatus.Closed, (await Stored(id)).Status);
    }

    [Fact]
    public async Task Only_somebody_who_may_see_the_inspection_decides_it()
    {
        var asker = await ehs.Person(View, Ask); var inspector = await ehs.Person(PermissionKeys.CanViewOwnEhsWork, End); var blind = await ehs.Person(End);
        var manager = await ehs.Person(PermissionKeys.CanViewTeamEhsInspections, End); var elsewhere = await ehs.Person(PermissionKeys.CanViewTeamEhsInspections, End); await ehs.Manages(manager, inspector);
        var id = await Submitted(inspector);
        Assert.Equal("", Code(await ehs.Inspections(asker).RequestClosure(id, 0, asker)));
        Assert.Single(await Queue(manager));
        // Carrying it out gives no right to close it.
        foreach (var person in new[] { inspector, blind, elsewhere })
        {
            Assert.Empty(await Queue(person));
            Assert.Equal("Ehs.Inspection", Code(await ehs.Inspections(person).Close(id, 1, person)));
            await using var db = ehs.Db();
            Assert.Equal("Approval.Department", Code(await DirectApprovals.Decide(db, DirectApprovalTypes.EhsInspection, id, person, ApprovalStatus.Approved)));
        }
        Assert.Equal("", Code(await ehs.Inspections(manager).Close(id, 1, manager)));
    }

    [Fact]
    public async Task Returning_needs_a_reason_and_tells_the_asker_without_it()
    {
        const string secret = "Ama Mensah broke an arm";
        var asker = await ehs.Person(View, Ask); var closer = await ehs.Person(View, End); var inspector = await ehs.Person(PermissionKeys.CanViewOwnEhsWork); var id = await Submitted(inspector);
        Assert.Equal("", Code(await ehs.Inspections(asker).RequestClosure(id, 0, asker)));
        foreach (var reason in new[] { null, " ", new string('a', 1001) }) Assert.Equal("Ehs.Reason", Code(await ehs.Inspections(closer).ReturnClosure(id, new() { Reason = reason, Version = 1 }, closer)));
        Assert.Equal("", Code(await ehs.Inspections(closer).ReturnClosure(id, new() { Reason = secret, Version = 1 }, closer)));
        var stored = await Stored(id);
        Assert.Equal((EhsInspectionStatus.Submitted, (Guid?)null, (DateTime?)null, 2), (stored.Status, stored.ClosureRequestedById, stored.ClosureRequestedAt, stored.Version));
        Assert.Equal(secret, (await Shown(asker, id)).StatusReason);
        // The inspector still reads the answers, not what the EHS team wrote.
        Assert.Null((await ehs.InspectionViews(inspector).GetOwn(id, inspector)).Value.StatusReason);
        await using var db = ehs.Db();
        var alert = await db.Set<AlertDispatchRequest>().SingleAsync(item => item.Type == NotificationType.ApprovalRejected);
        Assert.Equal([asker], alert.AssignedUserIds); Assert.Contains(stored.Number, alert.Message); Assert.DoesNotContain(stored.Title, alert.Message);
        Assert.DoesNotContain(secret, JsonSerializer.Serialize(new object[] { await db.Set<AlertDispatchRequest>().ToListAsync(), await db.Notifications.ToListAsync(), await db.ApprovalActionLogs.ToListAsync(), await db.DocumentApprovals.ToListAsync() }));
    }

    [Fact]
    public async Task It_is_locked_until_it_is_opened_again_with_a_reason()
    {
        var officer = await ehs.Person(View, Ask, End, Again, PermissionKeys.CanCancelEhsInspection, PermissionKeys.CanReturnEhsInspection, PermissionKeys.CanEditEhsInspection, PermissionKeys.CanCreateEhsFinding, PermissionKeys.CanCreateEhsAction, PermissionKeys.CanAddEhsFile, PermissionKeys.CanViewOwnEhsWork);
        var closer = await ehs.Person(View, End); var id = await Submitted(officer);
        Assert.Equal("Ehs.NotClosed", Code(await ehs.Inspections(officer).Reopen(id, new() { Reason = "Early" }, officer)));
        Assert.Equal("", Code(await ehs.Inspections(officer).RequestClosure(id, 0, officer)));
        async Task Locked(int version)
        {
            Assert.Equal("Ehs.Locked", Code(await ehs.Inspections(officer).Answer(id, new() { Version = version }, officer)));
            Assert.Equal("Ehs.Locked", Code(await ehs.Inspections(officer).Return(id, new() { Reason = "Why", Version = version }, officer)));
            Assert.Equal("Ehs.Locked", Code(await ehs.Findings(officer).Add(new() { InspectionId = id, Title = "New", Description = "New", Version = version }, officer)));
            Assert.Equal("Ehs.Locked", Code(await ehs.Actions(officer).Give(new() { InspectionId = id, Title = "New", ResponsibleId = officer }, officer)));
            Assert.Equal("Ehs.Locked", Code(await ehs.Files(officer).Add(EhsFileOwner.Inspection, id, EhsFixture.File(), false, officer)));
        }
        await Locked(1);
        Assert.Equal("Ehs.Waiting", Code(await ehs.Inspections(officer).Cancel(id, new() { Reason = "Late", Version = 1 }, officer)));
        Assert.Equal("", Code(await ehs.Inspections(closer).Close(id, 1, closer)));
        await Locked(2);
        Assert.Equal("Ehs.Locked", Code(await ehs.Inspections(officer).Cancel(id, new() { Reason = "Late", Version = 2 }, officer)));
        Assert.Equal("Ehs.Reason", Code(await ehs.Inspections(officer).Reopen(id, new() { Version = 2 }, officer)));
        Assert.Equal("", Code(await ehs.Inspections(officer).Reopen(id, new() { Reason = "New facts", Version = 2 }, officer)));
        var opened = await Stored(id);
        Assert.Equal((EhsInspectionStatus.Submitted, (Guid?)null, (DateTime?)null, (Guid?)null), (opened.Status, opened.ClosedById, opened.ClosedAt, opened.ClosureRequestedById));
        Assert.Equal("New facts", (await Shown(officer, id)).StatusReason);
        // The answers stay locked, and it goes the whole way again.
        Assert.Equal("Ehs.Submitted", Code(await ehs.Inspections(officer).Answer(id, new() { Version = 3 }, officer)));
        Assert.Equal("", Code(await ehs.Inspections(officer).RequestClosure(id, 3, officer)));
        Assert.Equal("", Code(await ehs.Inspections(closer).Close(id, 4, closer)));
        Assert.Null((await Shown(officer, id)).StatusReason);
        Assert.Equal(["Closed", "Closed", "Closing requested", "Closing requested", "Opened again"], (await ehs.InspectionViews(officer).History(id, officer)).Value.Select(item => item.Change).Order());
    }

    [Theory]
    [InlineData("ask", Ask)] [InlineData("close", End)] [InlineData("return", End)] [InlineData("reopen", Again)]
    public async Task Each_step_needs_its_own_key_the_sight_of_the_inspection_and_the_version_that_was_read(string step, string key)
    {
        string[] others = [Ask, End, Again, PermissionKeys.CanCloseIncident, PermissionKeys.CanCloseObservation, PermissionKeys.CanRequestIncidentClosure, PermissionKeys.CanReopenIncident, PermissionKeys.CanEditEhsInspection, PermissionKeys.CanReturnEhsInspection];
        var allowed = await ehs.Person(View, key); var without = await ehs.Person([View, .. others.Where(item => item != key)]); var blind = await ehs.Person(key);
        var id = await ehs.Inspection(Guid.NewGuid(), step switch { "ask" => EhsInspectionStatus.Submitted, "reopen" => EhsInspectionStatus.Closed, _ => EhsInspectionStatus.AwaitingClosure });
        async Task<string> Take(Guid person, int version = 0) => Code(step switch
        {
            "ask" => await ehs.Inspections(person).RequestClosure(id, version, person),
            "close" => await ehs.Inspections(person).Close(id, version, person),
            "return" => await ehs.Inspections(person).ReturnClosure(id, new() { Reason = "Why", Version = version }, person),
            _ => await ehs.Inspections(person).Reopen(id, new() { Reason = "Why", Version = version }, person),
        });
        Assert.Equal("Ehs.Permission", await Take(without)); Assert.Equal("Ehs.Inspection", await Take(blind)); Assert.Equal("Ehs.Changed", await Take(allowed, 7));
        Assert.Equal(0, (await Stored(id)).Version);
        Assert.Equal("", await Take(allowed)); Assert.Equal(1, (await Stored(id)).Version);
    }

    [Theory]
    [InlineData(nameof(EhsInspectionsController.RequestEhsInspectionClosure), Ask)] [InlineData(nameof(EhsInspectionsController.CloseEhsInspection), End)]
    [InlineData(nameof(EhsInspectionsController.ReturnEhsInspectionClosure), End)] [InlineData(nameof(EhsInspectionsController.ReopenEhsInspection), Again)]
    public void Every_step_has_an_address_with_its_key(string name, string key)
    {
        var method = typeof(EhsInspectionsController).GetMethod(name)!;
        Assert.Equal(key, method.GetCustomAttribute<AuthorizeAttribute>()?.Policy); Assert.Null(method.GetCustomAttribute<AllowAnonymousAttribute>());
        Assert.Single(PermissionUtils.GeneratePermissions(), item => item.Key == key);
    }

    [Fact]
    public async Task It_stays_when_the_account_of_the_inspector_or_the_site_is_deleted_and_can_still_be_closed()
    {
        var inspector = await ehs.Person(PermissionKeys.CanViewOwnEhsWork); var asker = await ehs.Person(View, Ask); var closer = await ehs.Person(View, End); var id = await Submitted(inspector);
        await using (var db = ehs.Db())
        {
            (await db.Users.SingleAsync(item => item.Id == inspector)).DeletedAt = DateTime.UtcNow;
            foreach (var site in await db.Sites.ToListAsync()) site.DeletedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
        }
        var line = Assert.Single((await ehs.InspectionViews(closer).List(new(), closer)).Value.Data);
        Assert.Equal((id, (string)null), (line.Id, line.Inspector));
        Assert.Null((await Shown(closer, id)).Inspector);
        Assert.Equal("", Code(await ehs.Inspections(asker).RequestClosure(id, 0, asker)));
        Assert.Single(await Queue(closer));
        Assert.Equal("", Code(await ehs.Inspections(closer).Close(id, 1, closer)));
    }

    [Fact]
    public async Task The_overview_counts_the_inspections_this_person_may_see_and_their_actions()
    {
        var inspector = await ehs.Person(); var all = await ehs.Person(View); var manager = await ehs.Person(PermissionKeys.CanViewTeamEhsInspections); await ehs.Manages(manager, inspector); var reports = await ehs.Person(PermissionKeys.CanViewAllIncidents);
        await ehs.Inspection(inspector, days: -1); await ehs.Inspection(inspector, EhsInspectionStatus.InProgress); var submitted = await Submitted(inspector); await ehs.Inspection(Guid.NewGuid(), EhsInspectionStatus.AwaitingClosure);
        var closed = await ehs.Inspection(inspector, EhsInspectionStatus.Closed); await ehs.Inspection(inspector, EhsInspectionStatus.Cancelled);
        await ehs.InspectionAction(submitted, inspector, days: -2); await ehs.InspectionAction(submitted, inspector, EhsActionStatus.Done); await ehs.InspectionAction(submitted, inspector, EhsActionStatus.Closed); await ehs.InspectionAction(closed, inspector);
        async Task<EhsOverviewDto> Seen(Guid person) => (await ehs.Overview(person).Get(person)).Value;
        static (int, int, int, int) Numbers(EhsOverviewInspectionsDto shown) => (shown.ToDo, shown.Overdue, shown.Submitted, shown.AwaitingClosure);
        var whole = await Seen(all);
        Assert.Equal((2, 1, 1, 1), Numbers(whole.Inspections)); Assert.Empty(whole.Kinds); Assert.Equal((2, 1, 1), (whole.OpenActions, whole.OverdueActions, whole.ActionsToCheck));
        Assert.Equal((2, 1, 1, 0), Numbers((await Seen(manager)).Inspections));
        var other = await Seen(reports); Assert.Null(other.Inspections); Assert.Equal(0, other.OpenActions);
        Assert.Equal("Ehs.Permission", Code(await ehs.Overview(all).Records(new(), all)));
    }
}
