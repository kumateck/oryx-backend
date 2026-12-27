using APP.Utils;
using DOMAIN.Entities.Ehs;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace APP.Tests.Ehs;

/// <summary>Printing on a real PostgreSQL: the queries, and prints at the same time as other work.</summary>
public sealed class EhsPrintPostgresTests(EhsDatabase database) : IClassFixture<EhsDatabase>
{
    private static readonly string[] Keys = [PermissionKeys.CanViewAllIncidents, PermissionKeys.CanPrintIncident, PermissionKeys.CanEditIncident, PermissionKeys.CanViewInjuryDetails, PermissionKeys.CanViewAllEhsAudits, PermissionKeys.CanPrintEhsAudit,
        PermissionKeys.CanViewAllEhsInspections, PermissionKeys.CanPrintEhsInspection, PermissionKeys.CanViewEhsFile, PermissionKeys.CanCreateEhsFinding];
    private readonly EhsFixture ehs = new(database.Options);

    [EhsPostgresFact]
    public async Task Prints_at_the_same_time_each_leave_one_line_and_do_not_stop_a_change()
    {
        var person = await ehs.Person(Keys); var id = await ehs.Report(person, status: EhsReportStatus.InProgress); var type = await ehs.Choice(EhsListKind.FindingType, "Unsafe");
        await ehs.Action(id, person);
        var prints = Enumerable.Range(0, 6).Select(place => ehs.Prints(person).Report(EhsReportKind.Incident, id, new() { WithInjuryDetails = place % 2 == 0 }, person)).ToList();
        var adding = ehs.Findings(person).Add(new() { ReportId = id, Title = "Wet floor", Description = "At the door", TypeId = type, Version = 0 }, person);
        Assert.All(await Task.WhenAll(prints), sheet => { Assert.True(sheet.IsSuccess, sheet.IsSuccess ? "" : sheet.Error.Description); Assert.Single(sheet.Value.Actions); });
        Assert.True((await adding).IsSuccess);
        await using var db = database.Open(); var lines = await db.EhsHistory.Where(item => item.ReportId == id && item.Change.StartsWith("Printed")).ToListAsync();
        Assert.Equal((6, 3), (lines.Count(item => item.Change == "Printed" && !item.Private), lines.Count(item => item.Private)));
        Assert.Equal(1, (await db.EhsReports.SingleAsync(item => item.Id == id)).Version);
    }

    [EhsPostgresFact]
    public async Task Inspections_and_audits_print_with_their_parts()
    {
        var person = await ehs.Person(Keys); var audit = await ehs.Audit(person, EhsInspectionStatus.Submitted, team: [await ehs.Person()]); var inspection = await ehs.Inspection(person, EhsInspectionStatus.Submitted);
        await ehs.InspectionAction(audit, person, days: -1); await ehs.InspectionAction(inspection, person);
        var first = (await ehs.Prints(person).Audit(audit, new(), person)).Value; Assert.Single(first.Audit.Team); Assert.Equal(2, first.Audit.Questions.Count); Assert.True(Assert.Single(first.Actions).Overdue);
        var second = (await ehs.Prints(person).Inspection(inspection, new(), person)).Value; Assert.Equal(2, second.Inspection.Questions.Count); Assert.False(Assert.Single(second.Actions).Overdue);
    }
}
