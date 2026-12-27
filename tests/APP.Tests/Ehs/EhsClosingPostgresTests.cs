using APP.Services.Approvals;
using APP.Services.Ehs;
using APP.Tests.Repository;
using APP.Utils;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Ehs;
using Microsoft.EntityFrameworkCore;
using SHARED;
using Xunit;

namespace APP.Tests.Ehs;

/// <summary>Closing and the overview on a real PostgreSQL: its queries, and people who decide at the same moment.</summary>
public sealed class EhsClosingPostgresTests(EhsDatabase database) : IClassFixture<EhsDatabase>
{
    private const EhsReportKind Kind = EhsReportKind.Observation;
    private static readonly string[] Keys = [PermissionKeys.CanViewAllObservations, PermissionKeys.CanRequestObservationClosure, PermissionKeys.CanCloseObservation, PermissionKeys.CanReopenObservation,
        PermissionKeys.CanCancelObservation, PermissionKeys.CanCreateEhsAction, PermissionKeys.CanViewOwnEhsWork];
    private readonly EhsFixture ehs = new(database.Options);

    private static T Good<T>(Result<T> result) { Assert.True(result.IsSuccess, result.IsSuccess ? "" : result.Error.Description); return result.Value; }

    private async Task<Guid> Ready(Guid reporter)
    {
        var id = await ehs.Report(reporter, Kind, EhsReportStatus.InProgress); var type = await ehs.Choice(EhsListKind.ObservationType, "Type");
        await using var db = database.Open();
        db.EhsReportTypes.Add(new EhsReportType { Id = Guid.NewGuid(), ReportId = id, TypeId = type });
        await db.SaveChangesAsync();
        return id;
    }

    private async Task<EhsReport> Stored(Guid id) { await using var db = database.Open(); return await db.EhsReports.AsNoTracking().SingleAsync(item => item.Id == id); }

    [EhsPostgresFact]
    public async Task Two_people_who_decide_at_once_make_one_decision()
    {
        var asker = await ehs.Person(Keys); var people = new[] { await ehs.Person(Keys), await ehs.Person(Keys) };
        for (var round = 0; round < 5; round++)
        {
            var id = await Ready(asker);
            Good(await ehs.Reports(asker).RequestClosure(Kind, id, 0, asker));
            var results = await Task.WhenAll(ehs.Reports(people[0]).Close(Kind, id, 1, people[0]), ehs.Reports(people[1]).ReturnClosure(Kind, id, new() { Reason = "Not yet", Version = 1 }, people[1]),
                ehs.Reports(people[1]).Close(Kind, id, 1, people[1]));
            Assert.Single(results, item => item.IsSuccess);
            Assert.All(results.Where(item => item.IsFailure), item => Assert.Equal("Ehs.Changed", item.Error.Code));
            await using var db = database.Open();
            Assert.Single(await db.ApprovalActionLogs.Where(item => item.ModelId == id).ToListAsync());
            Assert.Equal(2, await db.EhsHistory.CountAsync(item => item.ReportId == id));
        }
    }

    [EhsPostgresFact]
    public async Task An_action_given_while_somebody_asks_to_close_never_ends_in_a_waiting_record()
    {
        var officer = await ehs.Person(Keys);
        for (var round = 0; round < 5; round++)
        {
            var id = await Ready(officer);
            var results = await Task.WhenAll(ehs.Reports(officer).RequestClosure(Kind, id, 0, officer),
                ehs.Actions(officer).Give(new() { ReportId = id, Title = "Late", ResponsibleId = officer, DueDate = DateOnly.FromDateTime(DateTime.UtcNow) }, officer));
            Assert.Single(results, item => item.IsSuccess);
            Assert.Contains(results.Single(item => item.IsFailure).Error.Code, new[] { "Ehs.NotReady", "Ehs.Locked" });
        }
    }

    [EhsPostgresFact]
    public async Task The_whole_way_with_two_stages_a_return_and_opening_again()
    {
        var asker = await ehs.Person(Keys); var first = await ehs.Person(Keys); var second = await ehs.Person(Keys); var id = await Ready(asker); Guid workflow;
        await using (var db = database.Open()) workflow = await TestWorkflow.Set(db, DirectApprovalTypes.EhsObservation, first, second);
        try
        {
            Good(await ehs.Reports(asker).RequestClosure(Kind, id, 0, asker));
            Assert.True(Good(await ehs.Views(first).Get(Kind, id, first)).MayDecideClosure);
            Good(await ehs.Reports(first).Close(Kind, id, 1, first));
            Good(await ehs.Reports(second).ReturnClosure(Kind, id, new() { Reason = "Add a photo", Version = 2 }, second));
            Assert.Equal("Add a photo", Good(await ehs.Views(asker).Get(Kind, id, asker)).StatusReason);
            Good(await ehs.Reports(asker).RequestClosure(Kind, id, 3, asker));
            // The site is deleted while it waits: the approver still finds it.
            await using (var db = database.Open()) { var site = (await Stored(id)).SiteId; await db.Sites.Where(item => item.Id == site).ExecuteUpdateAsync(set => set.SetProperty(item => item.DeletedAt, DateTime.UtcNow)); }
            await using (var db = database.Open()) Assert.Single((await DirectApprovals.Waiting(db, first, [], only: DirectApprovalTypes.EhsObservation)), item => item.Document.Id == id);
            Good(await ehs.Reports(first).Close(Kind, id, 4, first));
            Good(await ehs.Reports(second).Close(Kind, id, 5, second));
            Assert.Equal((EhsReportStatus.Closed, second), ((await Stored(id)).Status, (await Stored(id)).ClosedById));
            Good(await ehs.Reports(asker).Reopen(Kind, id, new() { Reason = "New facts", Version = 6 }, asker));
            Good(await ehs.Reports(asker).Cancel(Kind, id, new() { Reason = "Duplicate", Version = 7 }, asker));
            await using (var db = database.Open()) Assert.Equal([1, 1, 2, 2], await db.DocumentApprovals.Where(item => item.ModelId == id).OrderBy(item => item.Round).Select(item => item.Round).ToListAsync());
        }
        finally
        {
            await using var db = database.Open();
            await db.DocumentApprovals.Where(item => item.ApprovalId == workflow).ExecuteDeleteAsync(); await db.ApprovalStages.Where(item => item.ApprovalId == workflow).ExecuteDeleteAsync(); await db.Approvals.Where(item => item.Id == workflow).ExecuteDeleteAsync();
        }
    }

    [EhsPostgresFact]
    public async Task The_overview_counts_in_the_database()
    {
        var reporter = await ehs.Person(); var manager = await ehs.Person(PermissionKeys.CanViewTeamObservations, PermissionKeys.CanViewTeamIncidents); await ehs.Manages(manager, reporter);
        var one = await Ready(reporter); await Ready(reporter); await ehs.Action(one, reporter); await ehs.Action(one, reporter, EhsActionStatus.Done); await ehs.Action(one, reporter, EhsActionStatus.Closed);
        await using (var db = database.Open()) await db.EhsActions.Where(item => item.ReportId == one).ExecuteUpdateAsync(set => set.SetProperty(item => item.DueDate, DateTime.UtcNow.Date.AddDays(-2)));
        var shown = Good(await ehs.Overview(manager).Get(manager));
        Assert.Equal((2, 1, 1, 2), (shown.OpenActions, shown.OverdueActions, shown.ActionsToCheck, shown.Kinds.Single(item => item.Kind == Kind).InProgress));
        var lines = Good(await ehs.Overview(manager).Records(new() { Kind = Kind, Status = EhsReportStatus.InProgress }, manager)).Data.ToList();
        Assert.Equal((one, 2, 1, 1), (lines[0].Id, lines[0].OpenActions, lines[0].ClosedActions, lines[0].OverdueActions));
        Assert.Equal(2, lines.Count);
        Assert.Single(Good(await ehs.Overview(manager).Records(new() { Overdue = true }, manager)).Data);
    }
}
