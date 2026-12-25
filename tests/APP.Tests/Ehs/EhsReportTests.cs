using APP.Services.Ehs;
using APP.Utils;
using DOMAIN.Entities.Ehs;
using DOMAIN.Entities.Employees;
using Microsoft.EntityFrameworkCore;
using SHARED;
using Xunit;

namespace APP.Tests.Ehs;

/// <summary>Reporting an incident or observation, completing it, its people, its history and who sees which part.</summary>
public sealed class EhsReportTests
{
    private const EhsReportKind Incident = EhsReportKind.Incident, Observation = EhsReportKind.Observation;
    private static readonly string[] Officer = [PermissionKeys.CanViewAllIncidents, PermissionKeys.CanEditIncident, PermissionKeys.CanViewAllObservations, PermissionKeys.CanEditObservation, PermissionKeys.CanViewEhsFile, PermissionKeys.CanAddEhsFile];
    private static readonly string[] Medic = [.. Officer, PermissionKeys.CanViewInjuryDetails, PermissionKeys.CanEditInjuryDetails];
    private static readonly string[] Worker = [PermissionKeys.CanReportIncident, PermissionKeys.CanReportObservation, PermissionKeys.CanViewOwnEhsWork, PermissionKeys.CanViewEhsFile, PermissionKeys.CanAddEhsFile];
    private readonly EhsFixture ehs = new();

    private static ReportEhsRequest Short(Guid site) => new() { Title = " Slipped on the stairs ", Details = "The stairs were wet.", HappenedAt = DateTime.UtcNow.AddHours(-1), SiteId = site, ExactPlace = " " };

    private async Task<Guid> Reported(Guid person, EhsReportKind kind = Incident)
    {
        var made = await ehs.Reports(person).Report(kind, Short(await ehs.Site()), person);
        Assert.True(made.IsSuccess, made.IsSuccess ? "" : made.Error.Description);
        return made.Value;
    }

    private async Task<Guid> Started(Guid officer, EhsReportKind kind = Incident)
    {
        var id = await Reported(await ehs.Person(Worker), kind);
        Assert.True((await ehs.Reports(officer).Start(kind, id, 0, officer)).IsSuccess);
        return id;
    }

    private async Task<EhsReport> Stored(Guid id) { await using var db = ehs.Db(); return await db.EhsReports.AsNoTracking().Include(item => item.Types).SingleAsync(item => item.Id == id); }

    private async Task<SaveEhsReportRequest> Form(Guid id)
    {
        var report = await Stored(id);
        return new()
        {
            Title = report.Title, Details = report.Details, HappenedAt = report.HappenedAt, SiteId = report.SiteId, ExactPlace = report.ExactPlace, DepartmentId = report.DepartmentId, SomebodyHurt = report.SomebodyHurt,
            StillDangerous = report.StillDangerous, TypeIds = report.Types.Select(item => item.TypeId).ToList(), SeverityId = report.SeverityId, WorkRelated = report.WorkRelated, RootCause = report.RootCause, Notes = report.Notes, Version = report.Version,
        };
    }

    private static string Code<T>(Result<T> result) => result.IsSuccess ? "" : result.Error.Code;

    [Fact]
    public async Task Anybody_with_the_key_reports_and_gets_a_number_of_the_kind()
    {
        var worker = await ehs.Person(Worker);
        var first = await Stored(await Reported(worker)); var second = await Stored(await Reported(worker)); var other = await Stored(await Reported(worker, Observation));
        var year = DateTime.UtcNow.Year;
        Assert.Equal([$"INC-{year}-0001", $"INC-{year}-0002", $"OBS-{year}-0001"], [first.Number, second.Number, other.Number]);
        Assert.Equal((worker, EhsReportStatus.Reported, "Slipped on the stairs", null), (first.ReportedById, first.Status, first.Title, first.ExactPlace));
        var only = await ehs.Person(PermissionKeys.CanReportObservation);
        Assert.Equal("Ehs.Permission", Code(await ehs.Reports(only).Report(Incident, Short(await ehs.Site()), only)));
    }

    [Fact]
    public async Task A_report_needs_what_happened_when_and_where()
    {
        var worker = await ehs.Person(Worker); var site = await ehs.Site();
        async Task<string> Try(Action<ReportEhsRequest> change, EhsReportKind kind = Incident) { var form = Short(site); change(form); return Code(await ehs.Reports(worker).Report(kind, form, worker)); }

        Assert.Equal("Ehs.Title", await Try(form => form.Title = " "));
        Assert.Equal("Ehs.Title", await Try(form => form.Title = new string('a', 201)));
        Assert.Equal("Ehs.Details", await Try(form => form.Details = null));
        Assert.Equal("Ehs.HappenedAt", await Try(form => form.HappenedAt = DateTime.UtcNow.AddHours(1)));
        Assert.Equal("Ehs.HappenedAt", await Try(form => form.HappenedAt = default));
        Assert.Equal("Ehs.Site", await Try(form => form.SiteId = Guid.NewGuid()));
        Assert.Equal("Ehs.ReportedFor", await Try(form => form.ReportedForId = Guid.NewGuid()));
        var left = await ehs.Employee("Former", status: EmployeeStatus.Inactive);
        Assert.Equal("Ehs.ReportedFor", await Try(form => form.ReportedForId = left));
        Assert.Equal("Ehs.Hurt", await Try(form => form.SomebodyHurt = true, Observation));
        Assert.Equal("", await Try(form => form.SomebodyHurt = true));
    }

    [Fact]
    public async Task The_reporter_corrects_and_follows_it_until_the_team_starts()
    {
        var worker = await ehs.Person(Worker); var stranger = await ehs.Person(Worker); var officer = await ehs.Person(Officer);
        var id = await Reported(worker); var form = Short((await Stored(id)).SiteId); form.Details = "The stairs were wet and dark.";
        Assert.Equal("Ehs.Record", Code(await ehs.Reports(stranger).CorrectOwn(Incident, id, form, stranger)));
        Assert.Equal("Ehs.Record", Code(await ehs.Reports(worker).CorrectOwn(Observation, id, form, worker)));
        Assert.True((await ehs.Reports(worker).CorrectOwn(Incident, id, form, worker)).IsSuccess);
        Assert.Equal("Ehs.Changed", Code(await ehs.Reports(worker).CorrectOwn(Incident, id, form, worker)));

        Assert.Equal("Ehs.Changed", Code(await ehs.Reports(officer).Start(Incident, id, 0, officer)));
        Assert.True((await ehs.Reports(officer).Start(Incident, id, 1, officer)).IsSuccess);
        Assert.Equal("Ehs.Started", Code(await ehs.Reports(officer).Start(Incident, id, 2, officer)));
        form.Version = 2;
        Assert.Equal("Ehs.Locked", Code(await ehs.Reports(worker).CorrectOwn(Incident, id, form, worker)));

        var team = await Form(id); team.Details = "Somebody told us more."; team.ExactPlace = "Block B";
        Assert.True((await ehs.Reports(officer).Save(Incident, id, team, officer)).IsSuccess);
        team.Details = "And more."; team.Version++;
        Assert.True((await ehs.Reports(officer).Save(Incident, id, team, officer)).IsSuccess);
        var own = (await ehs.Views(worker).GetOwn(id, worker)).Value;
        Assert.Equal(("The stairs were wet and dark.", null, EhsReportStatus.InProgress), (own.Details, own.ExactPlace, own.Status));
        Assert.Equal("Ehs.Record", Code(await ehs.Views(stranger).GetOwn(id, stranger)));
        Assert.Equal("Ehs.Record", Code(await ehs.Views(worker).Get(Incident, id, worker)));
        Assert.Single((await ehs.Views(worker).Own(1, 20, worker)).Value.Data);
        Assert.Empty((await ehs.Views(stranger).Own(1, 20, stranger)).Value.Data);
    }

    [Fact]
    public async Task The_team_completes_it_and_the_history_says_what_changed()
    {
        var officer = await ehs.Person(Officer); var id = await Started(officer);
        var type = await ehs.Choice(EhsListKind.IncidentType, "Fall"); var severity = await ehs.Choice(EhsListKind.Severity, "Minor");
        var form = await Form(id); form.TypeIds = [type, type]; form.SeverityId = severity; form.WorkRelated = EhsWorkRelated.Yes; form.RootCause = "No handrail"; form.StillDangerous = true;
        Assert.True((await ehs.Reports(officer).Save(Incident, id, form, officer)).IsSuccess);

        var shown = (await ehs.Views(officer).Get(Incident, id, officer)).Value;
        Assert.Equal((type, severity, EhsWorkRelated.Yes, "No handrail", 2), (Assert.Single(shown.Types).Id, shown.Severity.Id, shown.WorkRelated, shown.RootCause, shown.Version));
        var history = (await ehs.Views(officer).History(Incident, id, officer)).Value;
        Assert.Equal(new[] { "Reported", "Root cause", "Severity", "Started", "Still dangerous", "Types", "Work related" }, history.Select(item => item.Change).Order());
        Assert.Equal(("No", "Yes"), history.Where(item => item.Change == "Still dangerous").Select(item => (item.OldValue, item.NewValue)).Single());

        form.Version = 2; form.TypeIds = [];
        Assert.True((await ehs.Reports(officer).Save(Incident, id, form, officer)).IsSuccess);
        Assert.Empty((await ehs.Views(officer).Get(Incident, id, officer)).Value.Types);
        form.Version = 2;
        Assert.Equal("Ehs.Changed", Code(await ehs.Reports(officer).Save(Incident, id, form, officer)));
    }

    [Fact]
    public async Task The_own_list_keeps_the_words_of_the_reporter()
    {
        var worker = await ehs.Person(Worker); var officer = await ehs.Person(Officer); var id = await Reported(worker);
        Assert.True((await ehs.Reports(officer).Start(Incident, id, (await Stored(id)).Version, officer)).IsSuccess);
        var form = await Form(id); form.Title = "Title of the team"; form.SeverityId = await ehs.Choice(EhsListKind.Severity, "Minor");
        var saved = await ehs.Reports(officer).Save(Incident, id, form, officer);
        Assert.True(saved.IsSuccess, Code(saved));
        var line = Assert.Single((await ehs.Views(worker).Own(1, 20, worker)).Value.Data);
        Assert.Equal(("Slipped on the stairs", (string)null), (line.Title, line.Severity));
        Assert.Equal("Title of the team", (await Stored(id)).Title);
    }

    [Fact]
    public async Task Only_choices_of_the_right_list_that_are_on_are_taken()
    {
        var officer = await ehs.Person(Officer); var id = await Started(officer);
        var wrong = await ehs.Choice(EhsListKind.ObservationType, "Wrong list"); var off = await ehs.Choice(EhsListKind.IncidentType, "Off", false); var on = await ehs.Choice(EhsListKind.IncidentType, "On");
        async Task<string> Try(Action<SaveEhsReportRequest> change) { var form = await Form(id); change(form); return Code(await ehs.Reports(officer).Save(Incident, id, form, officer)); }

        Assert.Equal("Ehs.Type", await Try(form => form.TypeIds = [wrong]));
        Assert.Equal("Ehs.Type", await Try(form => form.TypeIds = [off]));
        Assert.Equal("Ehs.Severity", await Try(form => form.SeverityId = on));
        Assert.Equal("Ehs.Department", await Try(form => form.DepartmentId = Guid.NewGuid()));
        Assert.Equal("Ehs.WorkRelated", await Try(form => form.WorkRelated = (EhsWorkRelated)9));
        Assert.Equal("", await Try(form => form.TypeIds = [on]));
        await using (var db = ehs.Db()) { (await db.EhsListItems.SingleAsync(item => item.Id == on)).Active = false; await db.SaveChangesAsync(); }
        // Switched off later, it stays on the reports that have it.
        Assert.Equal("", await Try(form => form.Notes = "Still fine"));

        var observation = await Started(officer, Observation); var other = await Form(observation); other.WorkRelated = EhsWorkRelated.No;
        Assert.Equal("Ehs.Observation", Code(await ehs.Reports(officer).Save(Observation, observation, other, officer)));
    }

    [Fact]
    public async Task Changes_need_the_key_of_the_kind_the_view_of_the_record_and_an_open_record()
    {
        var officer = await ehs.Person(Officer); var id = await Started(officer); var form = await Form(id);
        var reader = await ehs.Person(PermissionKeys.CanViewAllIncidents); var blind = await ehs.Person(PermissionKeys.CanEditIncident);
        var other = await ehs.Person(PermissionKeys.CanViewAllObservations, PermissionKeys.CanEditObservation);
        Assert.Equal("Ehs.Permission", Code(await ehs.Reports(reader).Save(Incident, id, form, reader)));
        Assert.Equal("Ehs.Record", Code(await ehs.Reports(blind).Save(Incident, id, form, blind)));
        // The address of the other kind does not reach it either.
        Assert.Equal("Ehs.Record", Code(await ehs.Reports(other).Save(Observation, id, form, other)));
        Assert.Equal("Ehs.Record", Code(await ehs.Views(other).Get(Observation, id, other)));

        var fresh = await Reported(await ehs.Person(Worker));
        Assert.Equal("Ehs.NotStarted", Code(await ehs.Reports(officer).Save(Incident, fresh, await Form(fresh), officer)));
        foreach (var status in new[] { EhsReportStatus.AwaitingClosure, EhsReportStatus.Closed, EhsReportStatus.Cancelled })
        {
            await ehs.SetStatus(id, status);
            Assert.Equal("Ehs.Locked", Code(await ehs.Reports(officer).Save(Incident, id, form, officer)));
            Assert.Equal("Ehs.Locked", Code(await ehs.Reports(officer).SaveWitness(id, null, new() { Name = "Late", Version = form.Version }, officer)));
        }
    }

    [Fact]
    public async Task Who_was_hurt_is_left_out_without_the_injury_permission()
    {
        var medic = await ehs.Person(Medic); var officer = await ehs.Person(Officer); var id = await Started(medic);
        var hurt = await ehs.Employee("Secret", "Colleague"); var injury = await ehs.Choice(EhsListKind.InjuryType, "Broken arm");
        Assert.Equal("Ehs.Permission", Code(await ehs.Reports(officer).SaveInvolved(id, null, new() { EmployeeId = hurt, Version = 1 }, officer)));
        Assert.True((await ehs.Reports(medic).SaveInvolved(id, null, new() { EmployeeId = hurt, InjuryTypeIds = [injury], Fatal = true, Version = 1 }, medic)).IsSuccess);
        Assert.True((await ehs.Reports(officer).SaveWitness(id, null, new() { Name = "Seen", Company = "Example Ltd", Version = 2 }, officer)).IsSuccess);
        Assert.True((await ehs.Files(medic).Add(EhsFileOwner.Report, id, EhsFixture.File(name: "arm.jpg"), true, medic)).IsSuccess);

        var full = (await ehs.Views(medic).Get(Incident, id, medic)).Value;
        Assert.Equal((2, 1, false, true), (full.People.Count, full.InvolvedCount, full.InjuryDetailsHidden, full.SomebodyHurt));
        Assert.Equal(injury, full.People.Single(item => item.Fatal).Injuries.Single().Id);
        Assert.Single(full.Files);

        var part = (await ehs.Views(officer).Get(Incident, id, officer)).Value;
        Assert.Equal((1, true, "Seen"), (part.InvolvedCount, part.InjuryDetailsHidden, Assert.Single(part.People).Name));
        Assert.Empty(part.Files);
        var answer = System.Text.Json.JsonSerializer.Serialize(new { part, History = (await ehs.Views(officer).History(Incident, id, officer)).Value });
        foreach (var secret in new[] { "Secret", "Broken arm", "Fatal\":true", "arm.jpg" }) Assert.DoesNotContain(secret, answer);
        Assert.Contains((await ehs.Views(medic).History(Incident, id, medic)).Value, item => item.NewValue?.Contains("Secret Colleague; Broken arm") == true && item.NewValue.EndsWith("Fatal"));

        var form = await Form(id); form.SomebodyHurt = false;
        Assert.Equal("Ehs.Hurt", Code(await ehs.Reports(medic).Save(Incident, id, form, medic)));
    }

    [Fact]
    public async Task Injuries_are_changed_and_people_removed_only_with_both_injury_keys()
    {
        var medic = await ehs.Person(Medic); var unseeing = await ehs.Person([.. Officer, PermissionKeys.CanEditInjuryDetails]); var id = await Started(medic);
        var one = await ehs.Choice(EhsListKind.InjuryType, "Cut"); var two = await ehs.Choice(EhsListKind.InjuryType, "Burn");
        SaveEhsInvolvedRequest Visitor(int version, params Guid[] injuries) => new() { Name = "Visitor", InjuryTypeIds = [.. injuries], Version = version };
        Assert.Equal(ErrorType.Forbidden, (await ehs.Reports(unseeing).SaveInvolved(id, null, Visitor(1, one), unseeing)).Error.Type);
        Assert.True((await ehs.Reports(medic).SaveInvolved(id, null, Visitor(1, one), medic)).IsSuccess);
        var person = (await ehs.Views(medic).Get(Incident, id, medic)).Value.People.Single().Id;
        Assert.True((await ehs.Reports(medic).SaveInvolved(id, person, Visitor(2, two), medic)).IsSuccess);
        Assert.Equal(two, (await ehs.Views(medic).Get(Incident, id, medic)).Value.People.Single().Injuries.Single().Id);
        // The witness addresses need another key, so they do not reach somebody who was involved.
        Assert.Equal("Ehs.Person", Code(await ehs.Reports(medic).SaveWitness(id, person, new() { Name = "X", Version = 3 }, medic)));
        Assert.Equal("Ehs.Person", Code(await ehs.Reports(medic).RemoveWitness(id, person, 3, medic)));
        Assert.True((await ehs.Reports(medic).RemoveInvolved(id, person, 3, medic)).IsSuccess);
        Assert.Empty((await ehs.Views(medic).Get(Incident, id, medic)).Value.People);
    }

    [Fact]
    public async Task A_person_is_an_employee_once_or_somebody_by_name()
    {
        var officer = await ehs.Person(Officer); var id = await Started(officer, Observation); var colleague = await ehs.Employee("Colleague");
        Task<Result<Guid>> Add(int version, Guid? employee, string name, EhsPersonRole role = EhsPersonRole.Witness) => ehs.Reports(officer).SaveObservationPerson(id, null, new() { EmployeeId = employee, Name = name, Role = role, Version = version }, officer);
        Assert.Equal("Ehs.Person", Code(await Add(1, null, " ")));
        Assert.Equal("Ehs.Person", Code(await Add(1, Guid.NewGuid(), null)));
        Assert.Equal("Ehs.Role", Code(await Add(1, colleague, null, (EhsPersonRole)7)));
        Assert.Equal("", Code(await Add(1, colleague, "ignored")));
        Assert.Equal("Ehs.PersonTwice", Code(await Add(2, colleague, null)));
        Assert.Equal("", Code(await Add(2, null, "Somebody", EhsPersonRole.Involved)));
        // Nobody is hurt in an observation, so its people are not private.
        var people = (await ehs.Views(officer).Get(Observation, id, officer)).Value.People;
        Assert.Equal(["Colleague Example", "Somebody"], people.Select(item => item.Name));
        Assert.True((await ehs.Reports(officer).RemoveObservationPerson(id, people[0].Id, 3, officer)).IsSuccess);
        Assert.Single((await ehs.Views(officer).Get(Observation, id, officer)).Value.People);
    }

    [Fact]
    public async Task An_observation_becomes_an_incident_and_its_number_is_not_used_again()
    {
        var officer = await ehs.Person(Officer); var half = await ehs.Person(PermissionKeys.CanViewAllObservations, PermissionKeys.CanEditObservation); var id = await Started(officer, Observation);
        var type = await ehs.Choice(EhsListKind.ObservationType, "Wet floor"); var form = await Form(id); form.TypeIds = [type];
        Assert.True((await ehs.Reports(officer).Save(Observation, id, form, officer)).IsSuccess);
        Assert.True((await ehs.Reports(officer).SaveObservationPerson(id, null, new() { Name = "Hurt after all", Version = 2 }, officer)).IsSuccess);
        Assert.Equal(ErrorType.Forbidden, (await ehs.Reports(half).MakeIncident(id, 3, half)).Error.Type);
        var old = (await Stored(id)).Number;
        Assert.True((await ehs.Reports(officer).MakeIncident(id, 3, officer)).IsSuccess);
        var now = await Stored(id);
        Assert.Equal((Incident, $"INC-{DateTime.UtcNow.Year}-0001"), (now.Kind, now.Number));
        Assert.Empty(now.Types);
        Assert.Contains((await ehs.Views(officer).History(Incident, id, officer)).Value, item => item.Change == "Number" && item.OldValue == old);
        // From now on the person involved is private.
        Assert.Empty((await ehs.Views(officer).Get(Incident, id, officer)).Value.People);
        Assert.DoesNotContain((await ehs.Views(officer).History(Incident, id, officer)).Value, item => $"{item.OldValue} {item.NewValue}".Contains("Hurt after all"));
        var medic = await ehs.Person(Medic);
        Assert.Contains((await ehs.Views(medic).History(Incident, id, medic)).Value, item => item.NewValue?.Contains("Hurt after all") == true);
        Assert.NotEqual(old, (await Stored(await Reported(officer = await ehs.Person(Worker), Observation))).Number);
    }

    [Fact]
    public async Task The_list_shows_all_or_the_team_and_is_filtered()
    {
        var manager = await ehs.Person(PermissionKeys.CanViewTeamIncidents); var worker = await ehs.Person(Worker); var stranger = await ehs.Person(Worker); var officer = await ehs.Person(Officer);
        await ehs.Manages(manager, worker);
        var ofWorker = await Reported(worker); await Reported(stranger); await Reported(worker, Observation);
        async Task<List<Guid>> Seen(Guid person, EhsReportQuery query = null) => (await ehs.Views(person).List(Incident, query ?? new(), person)).Value.Data.Select(item => item.Id).ToList();

        Assert.Equal([ofWorker], await Seen(manager));
        Assert.Equal(2, (await Seen(officer)).Count);
        Assert.Equal("Ehs.Permission", Code(await ehs.Views(worker).List(Incident, new(), worker)));
        Assert.Equal("Ehs.Permission", Code(await ehs.Views(manager).List(Observation, new(), manager)));
        Assert.True((await ehs.Views(manager).Get(Incident, ofWorker, manager)).IsSuccess);

        var report = await Stored(ofWorker);
        Assert.Equal([ofWorker], await Seen(officer, new() { SiteId = report.SiteId }));
        Assert.Equal([ofWorker], await Seen(officer, new() { Search = report.Number.ToLower() }));
        Assert.Equal(2, (await Seen(officer, new() { Search = "STAIRS", From = DateTime.UtcNow.AddDays(-1), Before = DateTime.UtcNow })).Count);
        Assert.Empty(await Seen(officer, new() { Before = DateTime.UtcNow.AddDays(-1) }));
        Assert.Empty(await Seen(officer, new() { Status = EhsReportStatus.Closed }));
        var page = (await ehs.Views(officer).List(Incident, new() { Page = 2, PageSize = 1 }, officer)).Value;
        Assert.Equal((1, 2, 2), (page.Data.Count(), page.PageCount, page.TotalRecordCount));
    }

    [Fact]
    public async Task The_pickers_give_no_more_than_names()
    {
        var worker = await ehs.Person(Worker); await ehs.Employee("Active"); await ehs.Employee("Gone", status: EmployeeStatus.Inactive); await ehs.Choice(EhsListKind.InjuryType, "Cut"); await ehs.Site();
        Assert.Equal("Active Example", Assert.Single((await ehs.Views(worker).People()).Value).Name);
        Assert.Equal(["Department", "Id", "Name"], typeof(EhsPersonChoiceDto).GetProperties().Select(item => item.Name).Order());
        var options = (await ehs.Views(worker).Options()).Value;
        Assert.Single(options.Sites); Assert.Single(options.InjuryTypes); Assert.Empty(options.IncidentTypes);
    }
}
