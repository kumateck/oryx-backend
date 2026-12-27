using System.Reflection;
using System.Text.Json;
using API.Controllers;
using APP.Tests.ApprovedVendorLists;
using APP.Utils;
using DOMAIN.Entities.Alerts;
using DOMAIN.Entities.Ehs;
using DOMAIN.Entities.Notifications;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using SHARED;
using Xunit;

namespace APP.Tests.Ehs;

/// <summary>Recording an incident or observation in full: who may, what it needs, its other sites, its costs and what stays hidden about them. Once in memory and once on PostgreSQL.</summary>
public abstract class EhsIncidentStepRules
{
    private protected const EhsReportKind Incident = EhsReportKind.Incident, Observation = EhsReportKind.Observation;
    private protected static readonly string[] Recorder = [PermissionKeys.CanRecordIncident, PermissionKeys.CanViewAllIncidents, PermissionKeys.CanEditIncident];
    private protected static readonly string[] Costs = [PermissionKeys.CanViewIncidentCosts, PermissionKeys.CanCreateIncidentCost, PermissionKeys.CanEditIncidentCost, PermissionKeys.CanDeleteIncidentCost];
    private protected EhsFixture Ehs;

    private protected static string Code<T>(Result<T> result) => result.IsSuccess ? "" : result.Error.Code;
    private protected static T Good<T>(Result<T> result) { Assert.True(result.IsSuccess, result.IsSuccess ? "" : $"{result.Error.Code}: {result.Error.Description}"); return result.Value; }

    private protected async Task<RecordEhsReportRequest> Form(params Guid[] others) => new()
    {
        Title = " Forklift hit a rack ", Details = "The rack fell over.", HappenedAt = DateTime.UtcNow.AddHours(-1), SiteId = await Ehs.Site(), OtherSiteIds = [.. others], SomebodyHurt = true, WorkRelated = EhsWorkRelated.Yes,
        TypeIds = [await Ehs.Choice(EhsListKind.IncidentType, "Vehicle")], SeverityId = await Ehs.Choice(EhsListKind.Severity, "Serious"), ReportedForName = " A driver ",
    };

    private protected async Task<Guid> Recorded(Guid person, params Guid[] others) => Good(await Ehs.Reports(person).Record(Incident, await Form(others), person));

    private protected async Task<SaveEhsIncidentCostRequest> Cost(int version = 0, decimal rate = 100, decimal quantity = 2) => new()
    {
        Title = " New rack ", TypeId = await Ehs.Choice(EhsListKind.CostType, "Repair"), CurrencyId = await Ehs.Currency(), Date = DateOnly.FromDateTime(DateTime.UtcNow), Rate = rate, Quantity = quantity, Version = version,
    };

    protected async Task Recording_needs_its_key_and_sight_of_every_incident()
    {
        var form = await Form();
        async Task<string> Try(params string[] keys) { var person = await Ehs.Person(keys); return Code(await Ehs.Reports(person).Record(Incident, form, person)); }
        Assert.Equal("Ehs.Permission", await Try(PermissionKeys.CanReportIncident, PermissionKeys.CanViewAllIncidents, PermissionKeys.CanEditIncident));
        Assert.Equal("Ehs.Permission", await Try(PermissionKeys.CanRecordIncident, PermissionKeys.CanViewTeamIncidents));
        Assert.Equal("", await Try(PermissionKeys.CanRecordIncident, PermissionKeys.CanViewAllIncidents));
        // The other way in is not opened by it.
        var person = await Ehs.Person(Recorder);
        Assert.Equal("Ehs.Permission", Code(await Ehs.Reports(person).Report(Incident, new() { Title = "A", Details = "B", HappenedAt = form.HappenedAt, SiteId = form.SiteId }, person)));
    }

    protected async Task A_recorded_incident_is_complete_in_progress_and_told_to_the_team()
    {
        var person = await Ehs.Person(Recorder); var colleague = await Ehs.Person(Recorder); var (a, b) = (await Ehs.Site(), await Ehs.Site()); var form = await Form(a, b, a); form.OtherSiteIds.Add(form.SiteId);
        var id = Good(await Ehs.Reports(person).Record(Incident, form, person));
        var shown = Good(await Ehs.Views(person).Get(Incident, id, person));
        Assert.Equal((EhsReportStatus.InProgress, "Forklift hit a rack", form.SiteId, form.SeverityId, "A driver", true, 0), (shown.Status, shown.Title, shown.Site.Id, shown.Severity.Id, shown.ReportedFor, shown.SomebodyHurt, shown.Version));
        Assert.Matches($"^INC-{DateTime.UtcNow.Year}-[0-9]{{4}}$", shown.Number); Assert.Equal(form.TypeIds[0], Assert.Single(shown.Types).Id);
        // Each site once, and the main site is never one of the others.
        Assert.Equal(new[] { a, b }.Order(), shown.OtherSites.Select(item => item.Id).Order());
        Assert.Equal(["Recorded"], Good(await Ehs.Views(person).History(Incident, id, person)).Select(item => item.Change));
        await using var db = Ehs.Db();
        var alerts = await db.Set<AlertDispatchRequest>().Where(item => item.RelatedEntityId == id && item.Type == NotificationType.EhsIncidentReported).ToListAsync();
        Assert.NotEmpty(alerts); Assert.DoesNotContain("Forklift", JsonSerializer.Serialize(alerts)); Assert.Contains(colleague.ToString(), JsonSerializer.Serialize(alerts));
    }

    protected async Task It_needs_what_when_and_where_and_leaves_nothing_behind_when_refused()
    {
        var person = await Ehs.Person(Recorder); var numbers = new HashSet<string>();
        async Task<string> Try(Action<RecordEhsReportRequest> change) { var form = await Form(); change(form); return Code(await Ehs.Reports(person).Record(Incident, form, person)); }
        Assert.Equal("Ehs.Title", await Try(form => form.Title = " "));
        Assert.Equal("Ehs.Details", await Try(form => form.Details = null));
        Assert.Equal("Ehs.HappenedAt", await Try(form => form.HappenedAt = DateTime.UtcNow.AddDays(1)));
        Assert.Equal("Ehs.Site", await Try(form => form.SiteId = Guid.NewGuid()));
        Assert.Equal("Ehs.Site", await Try(form => form.OtherSiteIds = [Guid.NewGuid()]));
        Assert.Equal("Ehs.Type", await Try(form => form.TypeIds = []));
        Assert.Equal("Ehs.Type", await Try(form => form.TypeIds = [form.SeverityId!.Value]));
        Assert.Equal("Ehs.Severity", await Try(form => form.SeverityId = null));
        Assert.Equal("Ehs.Severity", await Try(form => form.SeverityId = form.TypeIds[0]));
        Assert.Equal("Ehs.ReportedFor", await Try(form => form.ReportedForId = Guid.NewGuid()));
        await using var db = Ehs.Db();
        Assert.False(await db.EhsReports.AnyAsync(item => item.ReportedById == person)); Assert.False(await db.EhsHistory.AnyAsync(item => item.CreatedById == person));
    }

    protected async Task Other_sites_are_changed_found_and_kept_by_an_older_screen()
    {
        var person = await Ehs.Person(Recorder); var (a, b) = (await Ehs.Site("North yard"), await Ehs.Site("South yard")); var id = await Recorded(person, a, b); var main = Good(await Ehs.Views(person).Get(Incident, id, person)).Site.Id;
        async Task<SaveEhsReportRequest> Read()
        {
            var shown = Good(await Ehs.Views(person).Get(Incident, id, person));
            return new() { Title = shown.Title, Details = shown.Details, HappenedAt = shown.HappenedAt, SiteId = shown.Site.Id, SomebodyHurt = shown.SomebodyHurt, TypeIds = shown.Types.Select(item => item.Id).ToList(), SeverityId = shown.Severity.Id, WorkRelated = shown.WorkRelated, Version = shown.Version };
        }
        async Task<Guid[]> Others() => Good(await Ehs.Views(person).Get(Incident, id, person)).OtherSites.Select(item => item.Id).Order().ToArray();
        async Task<bool> Found(Guid site) => Good(await Ehs.Views(person).List(Incident, new() { SiteId = site }, person)).Data.Any(item => item.Id == id);
        foreach (var site in new[] { main, a, b }) Assert.True(await Found(site));
        Assert.False(await Found(await Ehs.Site()));
        // A screen from before the other sites does not send them, and must not take them away.
        Good(await Ehs.Reports(person).Save(Incident, id, await Read(), person)); Assert.Equal(new[] { a, b }.Order(), await Others());
        // The main site and another one change places.
        var form = await Read(); form.SiteId = a; form.OtherSiteIds = [main, b]; Good(await Ehs.Reports(person).Save(Incident, id, form, person));
        Assert.Equal(new[] { main, b }.Order(), await Others()); Assert.True(await Found(main));
        form = await Read(); form.OtherSiteIds = []; Good(await Ehs.Reports(person).Save(Incident, id, form, person));
        Assert.Empty(await Others()); Assert.False(await Found(b));
        Assert.Equal(2, Good(await Ehs.Views(person).History(Incident, id, person)).Count(item => item.Change == "Other sites"));
    }

    protected async Task An_observation_is_recorded_in_full_without_what_belongs_to_an_incident()
    {
        string[] keys = [PermissionKeys.CanRecordObservation, PermissionKeys.CanViewAllObservations, PermissionKeys.CanAddEhsFile, PermissionKeys.CanViewEhsFile]; var person = await Ehs.Person(keys);
        var type = await Ehs.Choice(EhsListKind.ObservationType, "Wet floor"); var (main, other) = (await Ehs.Site("North yard"), await Ehs.Site("South yard"));
        async Task<Result<Guid>> Record(Action<RecordEhsReportRequest> change = null, params string[] with)
        {
            var form = new RecordEhsReportRequest { Title = " Oil on the floor ", Details = "By the pump.", HappenedAt = DateTime.UtcNow.AddHours(-1), SiteId = main, OtherSiteIds = [other], TypeIds = [type], RootCause = "A worn seal" };
            change?.Invoke(form); var who = with.Length == 0 ? person : await Ehs.Person(with); return await Ehs.Reports(who).Record(Observation, form, who);
        }
        // The key for incidents does not open it, and neither does sight of a team only.
        foreach (var wrong in new string[][] { [PermissionKeys.CanRecordIncident, PermissionKeys.CanViewAllIncidents, PermissionKeys.CanViewAllObservations], [PermissionKeys.CanRecordObservation, PermissionKeys.CanViewTeamObservations, PermissionKeys.CanViewAllIncidents], [PermissionKeys.CanReportObservation, PermissionKeys.CanEditObservation, PermissionKeys.CanViewAllObservations] })
            Assert.Equal("Ehs.Permission", Code(await Record(null, wrong)));
        Assert.Equal("Ehs.Type", Code(await Record(form => form.TypeIds = []))); Assert.Equal("Ehs.Hurt", Code(await Record(form => form.SomebodyHurt = true)));
        Assert.Equal("Ehs.Observation", Code(await Record(form => form.WorkRelated = EhsWorkRelated.Yes)));
        var severity = await Ehs.Choice(EhsListKind.Severity, "Minor"); Assert.Equal("Ehs.Observation", Code(await Record(form => form.SeverityId = severity)));
        var incidentType = await Ehs.Choice(EhsListKind.IncidentType, "Fall"); Assert.Equal("Ehs.Type", Code(await Record(form => form.TypeIds = [incidentType])));
        await using (var db = Ehs.Db()) Assert.False(await db.EhsReports.AnyAsync(item => item.ReportedById == person));

        var id = Good(await Record()); var shown = Good(await Ehs.Views(person).Get(Observation, id, person));
        Assert.Equal((EhsReportStatus.InProgress, "Oil on the floor", main, "A worn seal"), (shown.Status, shown.Title, shown.Site.Id, shown.RootCause)); Assert.Equal(other, Assert.Single(shown.OtherSites).Id); Assert.Matches($"^OBS-{DateTime.UtcNow.Year}-[0-9]{{4}}$", shown.Number);
        foreach (var site in new[] { main, other }) Assert.Contains(Good(await Ehs.Views(person).List(Observation, new() { SiteId = site }, person)).Data, item => item.Id == id);
        Assert.Equal("", Code(await Ehs.Files(person).Add(EhsFileOwner.Report, id, EhsFixture.File(), false, person)));
        // Its sites go with it when it turns out that somebody was hurt.
        var officer = await Ehs.Person([.. Recorder, PermissionKeys.CanEditObservation, PermissionKeys.CanViewAllObservations]); Good(await Ehs.Reports(officer).MakeIncident(id, shown.Version, officer));
        Assert.Equal(other, Assert.Single(Good(await Ehs.Views(officer).Get(Incident, id, officer)).OtherSites).Id);
    }

    protected async Task Costs_are_added_changed_and_removed_with_a_total_for_each_currency()
    {
        var person = await Ehs.Person([.. Recorder, .. Costs]); var id = await Recorded(person);
        var form = await Cost(0, 10.125m, 3); Good(await Ehs.Reports(person).AddCost(id, form, person));
        var dollars = await Cost(1, 0.3333m, 3); dollars.CurrencyId = await Ehs.Currency("US dollar", "USD"); Good(await Ehs.Reports(person).AddCost(id, dollars, person));
        var again = await Cost(2, 5, 1); again.CurrencyId = form.CurrencyId; again.ActionId = await Ehs.Action(id, person); again.Notes = " Paid in cash "; Good(await Ehs.Reports(person).AddCost(id, again, person));
        var read = Good(await Ehs.Views(person).Costs(id, person));
        // 30.375 is rounded up, never to the even side.
        Assert.Equal([("GHS", 35.38m), ("USD", 1.00m)], read.Totals.Select(item => (item.Currency.Symbol, item.Total)).OrderBy(item => item.Symbol));
        Assert.Equal("New rack", read.Costs[0].Title); var paid = read.Costs.Single(item => item.ActionId == again.ActionId); Assert.Equal(("Paid in cash", true), (paid.Notes, paid.Action.StartsWith("A-")));

        form.Version = 3; form.Quantity = 4; form.Title = "Two racks"; var changed = read.Costs.Single(item => item.Total == 30.38m).Id; Good(await Ehs.Reports(person).SaveCost(id, changed, form, person));
        Assert.Equal(40.50m, Good(await Ehs.Views(person).Costs(id, person)).Costs.Single(item => item.Id == changed).Total);
        Assert.Equal("Ehs.Changed", Code(await Ehs.Reports(person).RemoveCost(id, changed, 3, person)));
        Good(await Ehs.Reports(person).RemoveCost(id, changed, 4, person)); Assert.Equal(2, Good(await Ehs.Views(person).Costs(id, person)).Costs.Count);
        Assert.Equal("Ehs.Cost", Code(await Ehs.Reports(person).SaveCost(id, changed, await Cost(5), person)));
        // The cost of one incident is not reached through another.
        var other = await Recorded(person); Assert.Equal("Ehs.Cost", Code(await Ehs.Reports(person).RemoveCost(other, read.Costs.Single(item => item.Total == 5).Id, 0, person)));
        var history = Good(await Ehs.Views(person).History(Incident, id, person));
        Assert.Equal(["Cost added", "Cost added", "Cost added", "Cost quantity", "Cost removed", "Cost title", "Cost total", "Recorded"], history.Select(item => item.Change).Order(StringComparer.Ordinal));
        Assert.Contains(history, item => item.Change == "Cost total" && item is { OldValue: "30.38", NewValue: "40.50", Part: "Two racks" });
    }

    protected async Task A_cost_must_make_sense()
    {
        var person = await Ehs.Person([.. Recorder, .. Costs]); var id = await Recorded(person); var elsewhere = await Ehs.Action(await Recorded(person), person); var off = await Ehs.Choice(EhsListKind.CostType, "Off", false);
        async Task<string> Try(Action<SaveEhsIncidentCostRequest> change) { var form = await Cost(); change(form); return Code(await Ehs.Reports(person).AddCost(id, form, person)); }
        Assert.Equal("Ehs.Title", await Try(form => form.Title = " "));
        Assert.Equal("Ehs.Type", await Try(form => form.TypeId = off)); Assert.Equal("Ehs.Type", await Try(form => form.TypeId = Guid.Empty));
        Assert.Equal("Ehs.Currency", await Try(form => form.CurrencyId = Guid.NewGuid())); Assert.Equal("Ehs.Currency", await Try(form => form.CurrencyId = Guid.Empty));
        Assert.Equal("Ehs.Day", await Try(form => form.Date = form.Date.AddDays(1))); Assert.Equal("Ehs.Day", await Try(form => form.Date = default));
        foreach (var wrong in new[] { 0m, -1m, 1.00001m, 1_000_000_001m }) { Assert.Equal("Ehs.Rate", await Try(form => form.Rate = wrong)); Assert.Equal("Ehs.Quantity", await Try(form => form.Quantity = wrong)); }
        Assert.Equal("Ehs.Total", await Try(form => (form.Rate, form.Quantity) = (0.001m, 1)));
        Assert.Equal("Ehs.Action", await Try(form => form.ActionId = elsewhere));
        Assert.Equal("Ehs.TooLong", await Try(form => form.Notes = new string('a', 2001)));
        Assert.Equal("", await Try(form => (form.Rate, form.Quantity) = (1_000_000_000, 1_000_000_000)));
    }

    protected async Task Each_step_on_costs_needs_its_key_and_the_key_to_see_them()
    {
        var owner = await Ehs.Person([.. Recorder, .. Costs]); var id = await Recorded(owner); Good(await Ehs.Reports(owner).AddCost(id, await Cost(), owner)); var cost = Good(await Ehs.Views(owner).Costs(id, owner)).Costs[0].Id; var form = await Cost(1);
        foreach (var key in Costs)
        {
            async Task<string> Take(params string[] keys)
            {
                var person = await Ehs.Person(keys);
                return key switch
                {
                    PermissionKeys.CanViewIncidentCosts => Code(await Ehs.Views(person).Costs(id, person)), PermissionKeys.CanCreateIncidentCost => Code(await Ehs.Reports(person).AddCost(id, form, person)),
                    PermissionKeys.CanEditIncidentCost => Code(await Ehs.Reports(person).SaveCost(id, cost, form, person)), _ => Code(await Ehs.Reports(person).RemoveCost(id, cost, form.Version, person)),
                };
            }
            Assert.Equal("Ehs.Permission", await Take([.. Recorder, .. Costs.Where(item => item != key)]));
            if (key != PermissionKeys.CanViewIncidentCosts) Assert.Equal("Ehs.Permission", await Take([key, PermissionKeys.CanViewAllIncidents, PermissionKeys.CanEditIncident]));
            Assert.Equal("Ehs.Record", await Take(Costs)); Assert.Equal("Ehs.Record", await Take([.. Costs, PermissionKeys.CanViewTeamIncidents]));
            Assert.Equal("", await Take([key, PermissionKeys.CanViewIncidentCosts, PermissionKeys.CanViewAllIncidents]));
            if (key != PermissionKeys.CanViewIncidentCosts) form.Version++;
        }
    }

    protected async Task Costs_are_locked_with_the_incident()
    {
        var person = await Ehs.Person([.. Recorder, .. Costs]); var id = await Recorded(person); Good(await Ehs.Reports(person).AddCost(id, await Cost(), person)); var cost = Good(await Ehs.Views(person).Costs(id, person)).Costs[0].Id;
        foreach (var status in new[] { EhsReportStatus.Reported, EhsReportStatus.AwaitingClosure, EhsReportStatus.Closed, EhsReportStatus.Cancelled })
        {
            await Ehs.SetStatus(id, status); var expected = status == EhsReportStatus.Reported ? "Ehs.NotStarted" : "Ehs.Locked";
            Assert.Equal((expected, expected, expected), (Code(await Ehs.Reports(person).AddCost(id, await Cost(1), person)), Code(await Ehs.Reports(person).SaveCost(id, cost, await Cost(1), person)), Code(await Ehs.Reports(person).RemoveCost(id, cost, 1, person))));
            Assert.Single(Good(await Ehs.Views(person).Costs(id, person)).Costs);
        }
    }

    protected async Task Costs_show_nowhere_without_their_key()
    {
        var owner = await Ehs.Person([.. Recorder, .. Costs, PermissionKeys.CanPrintIncident, PermissionKeys.CanViewOwnEhsWork]); var reader = await Ehs.Person(PermissionKeys.CanViewAllIncidents, PermissionKeys.CanViewInjuryDetails, PermissionKeys.CanPrintIncident); var id = await Recorded(owner);
        var form = await Cost(); form.Title = "SecretCost"; form.Notes = "SecretNote"; Good(await Ehs.Reports(owner).AddCost(id, form, owner));
        var history = Good(await Ehs.Views(reader).History(Incident, id, reader)); Assert.Equal(["Recorded"], history.Select(item => item.Change));
        var asked = await Ehs.Prints(reader).Report(Incident, id, new() { WithCosts = true }, reader); Assert.Equal(("Ehs.Permission", ErrorType.Forbidden), (asked.Error.Code, asked.Error.Type));
        var plain = Good(await Ehs.Prints(owner).Report(Incident, id, new(), owner)); Assert.Null(plain.Costs);
        foreach (var answer in new object[] { plain, Good(await Ehs.Prints(reader).Report(Incident, id, new() { WithInjuryDetails = true }, reader)), Good(await Ehs.Views(reader).Get(Incident, id, reader)), Good(await Ehs.Views(owner).GetOwn(id, owner)), Good(await Ehs.Views(reader).List(Incident, new(), reader)) })
            Assert.DoesNotContain("Secret", JsonSerializer.Serialize(answer));
        var full = Good(await Ehs.Prints(owner).Report(Incident, id, new() { WithCosts = true }, owner)); Assert.Equal(("SecretCost", 200m), (full.Costs.Costs.Single().Title, full.Costs.Totals.Single().Total));
        Assert.Contains(Good(await Ehs.Views(owner).History(Incident, id, owner)), item => item.Change == "Printed with costs"); Assert.DoesNotContain(Good(await Ehs.Views(reader).History(Incident, id, reader)), item => item.Change.Contains("cost", StringComparison.OrdinalIgnoreCase));
        var officer = await Ehs.Person(PermissionKeys.CanViewAllObservations, PermissionKeys.CanPrintObservation, PermissionKeys.CanViewIncidentCosts); Assert.Equal("Ehs.Costs", Code(await Ehs.Prints(officer).Report(EhsReportKind.Observation, await Ehs.Report(officer, EhsReportKind.Observation), new() { WithCosts = true }, officer)));
    }

    protected async Task A_finding_of_a_report_is_complete_and_one_of_another_record_may_be_short()
    {
        string[] keys = [PermissionKeys.CanCreateEhsFinding, PermissionKeys.CanEditEhsFinding, PermissionKeys.CanViewAllObservations, PermissionKeys.CanViewAllEhsInspections, PermissionKeys.CanViewAllEhsAudits]; var person = await Ehs.Person([.. Recorder, .. keys]); var id = await Recorded(person);
        async Task<string> Try(Action<CreateEhsFindingRequest> change) { var form = await Ehs.Finding(id); change(form); return Code(await Ehs.Findings(person).Add(form, person)); }
        Assert.Equal("Ehs.Site", await Try(form => form.SiteIds = [])); Assert.Equal("Ehs.Criteria", await Try(form => form.Criteria = " "));
        Assert.Equal("Ehs.Cause", await Try(form => form.Cause = null)); Assert.Equal("Ehs.Cause", await Try(form => form.CauseTypeIds = []));
        Assert.Equal("Ehs.Effect", await Try(form => form.Effect = null)); Assert.Equal("Ehs.Effect", await Try(form => form.EffectTypeIds = []));
        Assert.Equal("", await Try(form => form.Recommendation = null));

        var observation = await Ehs.Report(person, EhsReportKind.Observation, EhsReportStatus.InProgress); var type = await Ehs.Choice(EhsListKind.FindingType, "Unsafe");
        Assert.Equal("Ehs.Site", Code(await Ehs.Findings(person).Add(new() { ReportId = observation, Title = "A", Description = "B", TypeId = type }, person))); Assert.Equal("", Code(await Ehs.Findings(person).Add(await Ehs.Finding(observation), person)));
        foreach (var inspection in new[] { await Ehs.Inspection(person, EhsInspectionStatus.Submitted), await Ehs.Audit(person, EhsInspectionStatus.Submitted) }) Assert.Equal("", Code(await Ehs.Findings(person).Add(new() { InspectionId = inspection, Title = "A", Description = "B", TypeId = type }, person)));

        // A short one from before stays as it is and is completed when somebody changes it.
        var old = Guid.NewGuid(); await using (var db = Ehs.Db()) { db.EhsFindings.Add(new() { Id = old, ReportId = id, Title = "Old", Description = "Old", TypeId = type }); await db.SaveChangesAsync(); }
        Assert.Contains(Good(await Ehs.Findings(person).List(id, person)), item => item.Id == old);
        Assert.Equal("Ehs.Site", Code(await Ehs.Findings(person).Save(old, new() { Title = "Old", Description = "Old", TypeId = type, Version = 1 }, person)));
        Assert.Equal("", Code(await Ehs.Findings(person).Save(old, await Ehs.Finding(id, 1), person)));
    }

    protected async Task The_person_who_recorded_it_sends_the_files_without_the_edit_key()
    {
        string[] files = [PermissionKeys.CanAddEhsFile, PermissionKeys.CanViewEhsFile, PermissionKeys.CanViewAllIncidents]; var person = await Ehs.Person([PermissionKeys.CanRecordIncident, .. files]); var id = await Recorded(person);
        Assert.Equal("Ehs.File", Code(await Ehs.Files(person).Add(EhsFileOwner.Report, id, EhsFixture.File([1, 2, 3]), false, person)));
        Assert.Equal("", Code(await Ehs.Files(person).Add(EhsFileOwner.Report, id, EhsFixture.File(), false, person)));
        await using (var db = Ehs.Db()) Assert.Equal(1, await db.EhsReports.CountAsync(item => item.ReportedById == person));
        var other = await Ehs.Person([PermissionKeys.CanRecordIncident, .. files]); Assert.Equal("Ehs.Permission", Code(await Ehs.Files(other).Add(EhsFileOwner.Report, id, EhsFixture.File(), false, other)));
        var reporter = await Ehs.Person([PermissionKeys.CanReportIncident, .. files]); Assert.Equal("Ehs.Locked", Code(await Ehs.Files(reporter).Add(EhsFileOwner.Report, await Ehs.Report(reporter, status: EhsReportStatus.InProgress), EhsFixture.File(), false, reporter)));
        await Ehs.SetStatus(id, EhsReportStatus.Closed); Assert.Equal("Ehs.Locked", Code(await Ehs.Files(person).Add(EhsFileOwner.Report, id, EhsFixture.File(), false, person)));
    }

    protected async Task A_cost_type_in_use_stays_and_a_deleted_currency_keeps_its_cost()
    {
        var person = await Ehs.Person([.. Recorder, .. Costs, PermissionKeys.CanDeleteEhsListItem]); var id = await Recorded(person); var form = await Cost(); Good(await Ehs.Reports(person).AddCost(id, form, person));
        await Ehs.Choice(EhsListKind.CostType, "Spare"); Assert.Equal("Ehs.ListUsed", Code(await Ehs.Setup(person).DeleteItem(form.TypeId, person)));
        await using (var db = Ehs.Db()) { (await db.Currencies.SingleAsync(item => item.Id == form.CurrencyId)).DeletedAt = DateTime.UtcNow; await db.SaveChangesAsync(); }
        var read = Good(await Ehs.Views(person).Costs(id, person)); Assert.Equal(("GHS", 200m), (Assert.Single(read.Costs).Currency.Symbol, Assert.Single(read.Totals).Total));
        // It can still be corrected, but a new cost cannot take that currency.
        form.Version = 1; form.Title = "Other"; Good(await Ehs.Reports(person).SaveCost(id, read.Costs[0].Id, form, person));
        form.Version = 2; Assert.Equal("Ehs.Currency", Code(await Ehs.Reports(person).AddCost(id, form, person)));
        var options = Good(await Ehs.Views(person).Options()); Assert.Contains(options.CostTypes, item => item.Id == form.TypeId); Assert.DoesNotContain(options.Currencies, item => item.Id == form.CurrencyId);
    }
}

public sealed class EhsIncidentStepsTests : EhsIncidentStepRules
{
    public EhsIncidentStepsTests() => Ehs = new();

    [Fact] public Task Who_records() => Recording_needs_its_key_and_sight_of_every_incident();
    [Fact] public Task Recorded_in_full() => A_recorded_incident_is_complete_in_progress_and_told_to_the_team();
    [Fact] public Task Refused_recording() => It_needs_what_when_and_where_and_leaves_nothing_behind_when_refused();
    [Fact] public Task Observations() => An_observation_is_recorded_in_full_without_what_belongs_to_an_incident();
    [Fact] public Task Other_sites() => Other_sites_are_changed_found_and_kept_by_an_older_screen();
    [Fact] public Task Cost_totals() => Costs_are_added_changed_and_removed_with_a_total_for_each_currency();
    [Fact] public Task Cost_checks() => A_cost_must_make_sense();
    [Fact] public Task Cost_keys() => Each_step_on_costs_needs_its_key_and_the_key_to_see_them();
    [Fact] public Task Cost_locks() => Costs_are_locked_with_the_incident();
    [Fact] public Task Hidden_costs() => Costs_show_nowhere_without_their_key();
    [Fact] public Task Finding_rule() => A_finding_of_a_report_is_complete_and_one_of_another_record_may_be_short();
    [Fact] public Task Files_after() => The_person_who_recorded_it_sends_the_files_without_the_edit_key();
    [Fact] public Task Choices_in_use() => A_cost_type_in_use_stays_and_a_deleted_currency_keeps_its_cost();

    [Theory]
    [InlineData("RecordEhsIncident", PermissionKeys.CanRecordIncident)] [InlineData("GetEhsIncidentCosts", PermissionKeys.CanViewIncidentCosts)] [InlineData("AddEhsIncidentCost", PermissionKeys.CanCreateIncidentCost)]
    [InlineData("UpdateEhsIncidentCost", PermissionKeys.CanEditIncidentCost)] [InlineData("RemoveEhsIncidentCost", PermissionKeys.CanDeleteIncidentCost)]
    [InlineData("RecordEhsObservation", PermissionKeys.CanRecordObservation)]
    public void Each_address_has_its_own_key_registered_once(string name, string key)
    {
        var method = (typeof(EhsIncidentsController).GetMethod(name) ?? typeof(EhsObservationsController).GetMethod(name))!;
        Assert.Equal(key, Assert.Single(method.GetCustomAttributes<AuthorizeAttribute>()).Policy); Assert.Empty(method.GetCustomAttributes<AllowAnonymousAttribute>());
        var item = Assert.Single(PermissionUtils.GeneratePermissions(), item => item.Key == key); Assert.Equal((PermissionModules.EnvironmentHealthAndSafety, name.EndsWith("Observation") ? "Observations" : "Incidents"), (item.Module, item.SubModule));
    }
}

public sealed class EhsIncidentStepsPostgresTests : EhsIncidentStepRules, IClassFixture<EhsDatabase>
{
    private readonly EhsDatabase database;
    public EhsIncidentStepsPostgresTests(EhsDatabase database) { this.database = database; Ehs = new(database.Options); }

    [EhsPostgresFact] public Task Who_records() => Recording_needs_its_key_and_sight_of_every_incident();
    [EhsPostgresFact] public Task Recorded_in_full() => A_recorded_incident_is_complete_in_progress_and_told_to_the_team();
    [EhsPostgresFact] public Task Refused_recording() => It_needs_what_when_and_where_and_leaves_nothing_behind_when_refused();
    [EhsPostgresFact] public Task Observations() => An_observation_is_recorded_in_full_without_what_belongs_to_an_incident();
    [EhsPostgresFact] public Task Other_sites() => Other_sites_are_changed_found_and_kept_by_an_older_screen();
    [EhsPostgresFact] public Task Cost_totals() => Costs_are_added_changed_and_removed_with_a_total_for_each_currency();
    [EhsPostgresFact] public Task Cost_checks() => A_cost_must_make_sense();
    [EhsPostgresFact] public Task Cost_keys() => Each_step_on_costs_needs_its_key_and_the_key_to_see_them();
    [EhsPostgresFact] public Task Cost_locks() => Costs_are_locked_with_the_incident();
    [EhsPostgresFact] public Task Hidden_costs() => Costs_show_nowhere_without_their_key();
    [EhsPostgresFact] public Task Finding_rule() => A_finding_of_a_report_is_complete_and_one_of_another_record_may_be_short();
    [EhsPostgresFact] public Task Files_after() => The_person_who_recorded_it_sends_the_files_without_the_edit_key();
    [EhsPostgresFact] public Task Choices_in_use() => A_cost_type_in_use_stays_and_a_deleted_currency_keeps_its_cost();

    [EhsPostgresFact]
    public async Task People_recording_at_once_each_get_their_own_number_and_people_saving_at_once_do_not_overwrite_each_other()
    {
        var person = await Ehs.Person([.. Recorder, .. Costs]); var reporter = await Ehs.Person(PermissionKeys.CanReportIncident); var form = await Form(await Ehs.Site());
        ReportEhsRequest small = new() { Title = "A", Details = "B", HappenedAt = form.HappenedAt, SiteId = form.SiteId };
        var made = await Task.WhenAll(Enumerable.Range(0, 8).Select(place => place % 2 == 0 ? Ehs.Reports(person).Record(Incident, form, person) : Ehs.Reports(reporter).Report(EhsReportKind.Incident, small, reporter)));
        var ids = made.Select(Good).ToList(); await using var db = database.Open();
        Assert.Equal(8, await db.EhsReports.Where(item => ids.Contains(item.Id)).Select(item => item.Number).Distinct().CountAsync());
        var cost = await Cost(); var site = await Ehs.Site();
        SaveEhsReportRequest whole = new() { Title = "Other", Details = "Other", HappenedAt = form.HappenedAt, SiteId = form.SiteId, SomebodyHurt = true, OtherSiteIds = [site], TypeIds = form.TypeIds, SeverityId = form.SeverityId };
        var saved = await Task.WhenAll(Enumerable.Range(0, 6).Select(place => place % 2 == 0 ? Ehs.Reports(person).AddCost(ids[0], cost, person) : Ehs.Reports(person).Save(EhsReportKind.Incident, ids[0], whole, person)));
        Assert.Single(saved, item => item.IsSuccess); Assert.All(saved.Where(item => item.IsFailure), item => Assert.Equal("Ehs.Changed", item.Error.Code));
    }
}

/// <summary>Its own database, because undoing the migration is refused once costs or other sites exist.</summary>
public sealed class EhsIncidentStepsMigrationTests(EhsDatabase database) : IClassFixture<EhsDatabase>
{
    private const string Name = "_AddEhsIncidentSteps";

    [EhsPostgresFact]
    public async Task The_migration_goes_back_only_while_nothing_would_be_lost_and_gives_nobody_a_key()
    {
        await using var db = database.Open(); var ehs = new EhsFixture(database.Options); var person = await ehs.Person();
        Assert.False(await db.RoleClaims.AnyAsync(item => item.ClaimValue == PermissionKeys.CanRecordIncident || item.ClaimValue == PermissionKeys.CanRecordObservation || item.ClaimValue.Contains("IncidentCost")));
        await EhsDatabase.Migrate(db, up: false, Name); await EhsDatabase.Migrate(db, up: true, Name);
        Assert.Equal(8, await db.EhsListItems.CountAsync(item => item.Kind == EhsListKind.CostType));
        db.EhsReportSites.Add(new() { Id = Guid.NewGuid(), ReportId = await ehs.Report(person), SiteId = await ehs.Site() }); await db.SaveChangesAsync();
        Assert.Contains("cannot be undone", (await Assert.ThrowsAsync<Npgsql.PostgresException>(() => EhsDatabase.Migrate(db, up: false, Name))).MessageText);
    }
}
