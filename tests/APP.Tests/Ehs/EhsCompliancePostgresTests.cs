using APP.Services.Ehs;
using APP.Utils;
using DOMAIN.Entities.Ehs;
using DOMAIN.Entities.Notifications;
using Microsoft.EntityFrameworkCore;
using SHARED;
using Xunit;

namespace APP.Tests.Ehs;

/// <summary>Regulations and licences on a real PostgreSQL: people at the same time, and the queries.</summary>
public sealed class EhsCompliancePostgresTests(EhsDatabase database) : IClassFixture<EhsDatabase>
{
    private static readonly string[] Officer = [PermissionKeys.CanViewEhsRegulations, PermissionKeys.CanCreateEhsRegulation, PermissionKeys.CanEditEhsRegulation, PermissionKeys.CanDeleteEhsRegulation, PermissionKeys.CanAssessEhsRegulation, PermissionKeys.CanViewEhsLicences,
        PermissionKeys.CanCreateEhsLicence, PermissionKeys.CanEditEhsLicence, PermissionKeys.CanDeleteEhsLicence, PermissionKeys.CanRenewEhsLicence, PermissionKeys.CanWithdrawEhsLicenceTerm, PermissionKeys.CanCreateEhsAction, PermissionKeys.CanEditEhsAction, PermissionKeys.CanCloseEhsAction,
        PermissionKeys.CanViewAllEhsActions, PermissionKeys.CanViewOwnEhsWork, PermissionKeys.CanAddEhsFile, PermissionKeys.CanViewEhsFile, PermissionKeys.CanRemoveEhsFile];
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);
    private readonly EhsFixture ehs = new(database.Options);

    private static T Good<T>(Result<T> result) { Assert.True(result.IsSuccess, result.IsSuccess ? "" : $"{result.Error.Code}: {result.Error.Description}"); return result.Value; }

    [EhsPostgresFact]
    public async Task Two_people_recording_terms_at_once_never_leave_two_that_overlap()
    {
        var first = await ehs.Person(Officer); var second = await ehs.Person(Officer);
        for (var round = 0; round < 6; round++)
        {
            var id = await ehs.Licence(first);
            // Half of them guess the version the other leaves, so that the days decide and not only the version.
            var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(place => { var person = place % 2 == 0 ? first : second; return ehs.Licences(person).AddTerm(id, new() { DocumentNumber = $"D-{place}", FirstDay = Today.AddDays(place), LastDay = Today.AddDays(place + 10), Version = place % 2 }, person); }));
            Assert.Single(results, item => item.IsSuccess);
            Assert.All(results.Where(item => item.IsFailure), item => Assert.Contains(item.Error.Code, new[] { "Ehs.Changed", "Ehs.TermOverlap" }));
            await using var db = database.Open(); Assert.Equal(1, await db.EhsLicenceTerms.CountAsync(item => item.LicenceId == id));
        }
    }

    [EhsPostgresFact]
    public async Task The_same_reference_added_at_once_and_a_regulation_deleted_while_it_gets_a_licence()
    {
        var person = await ehs.Person(Officer); var type = await ehs.Choice(EhsListKind.RegulationType, "Fire"); var reference = Guid.NewGuid().ToString();
        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => ehs.Regulations(person).Add(new() { Title = "Fire", Reference = reference, TypeIds = [type], ResponsibleId = person }, person)));
        Assert.Single(results, item => item.IsSuccess); Assert.All(results.Where(item => item.IsFailure), item => Assert.Equal("Ehs.ReferenceUsed", item.Error.Code));
        for (var round = 0; round < 8; round++)
        {
            var id = await ehs.Regulation(person);
            var deleting = ehs.Regulations(person).Remove(id, 0, person); var adding = ehs.Licences(person).Add(new() { Name = "At once", RegulationId = id, ResponsibleId = person }, person);
            await Task.WhenAll(deleting, adding);
            Assert.True(deleting.Result.IsSuccess ^ adding.Result.IsSuccess);
        }
    }

    [EhsPostgresFact]
    public async Task An_action_given_while_the_licence_is_ended_is_cancelled_with_it_or_refused()
    {
        var person = await ehs.Person(Officer);
        for (var round = 0; round < 8; round++)
        {
            var id = await ehs.Licence(person);
            var ending = ehs.Licences(person).End(id, new() { Reason = "Sold" }, person); var giving = ehs.Actions(person).Give(new() { LicenceId = id, Title = "Papers", ResponsibleId = person, DueDate = Today }, person);
            await Task.WhenAll(ending, giving); Good(ending.Result);
            await using var db = database.Open(); Assert.False(await db.EhsActions.AnyAsync(item => item.LicenceId == id && item.Status != EhsActionStatus.Cancelled));
        }
    }

    [EhsPostgresFact]
    public async Task Regulations_and_licences_go_the_whole_way_with_real_queries()
    {
        var officer = await ehs.Person(Officer); var type = await ehs.Choice(EhsListKind.RegulationType, "Fire"); var body = await ehs.Choice(EhsListKind.GoverningBody, "Fire service"); var site = await ehs.Site(); var name = Guid.NewGuid().ToString("N");
        UpdateEhsRegulationRequest Form(int version, params Guid[] sites) => new() { Title = "Fire act", Reference = name, TypeIds = [type], GoverningBodyId = body, SiteIds = [.. sites], ResponsibleId = officer, Version = version };
        var regulation = Good(await ehs.Regulations(officer).Add(Form(0, site), officer));
        // A site goes and comes back, which uses the same unique key again.
        Good(await ehs.Regulations(officer).Save(regulation, Form(0), officer)); Good(await ehs.Regulations(officer).Save(regulation, Form(1, site), officer));
        var check = Good(await ehs.Regulations(officer).Assess(regulation, new() { Day = Today, Result = EhsAssessmentResult.Met, NextCheck = Today.AddDays(7), Version = 2 }, officer));
        var licence = Good(await ehs.Licences(officer).Add(new() { Name = name, RegulationId = regulation, IssuedById = body, SiteIds = [site], ResponsibleId = officer }, officer));
        var term = Good(await ehs.Licences(officer).AddTerm(licence, new() { DocumentNumber = name, FirstDay = Today.AddDays(-30), LastDay = Today.AddDays(-1) }, officer));
        foreach (var (owner, record) in new[] { (EhsFileOwner.Regulation, regulation), (EhsFileOwner.Assessment, check), (EhsFileOwner.LicenceTerm, term) }) Assert.True((await ehs.Files(officer).Open(Good(await ehs.Files(officer).Add(owner, record, EhsFixture.File(), false, officer)).Id, officer)).IsSuccess);
        foreach (var form in new[] { new CreateEhsActionRequest { RegulationId = regulation }, new CreateEhsActionRequest { LicenceId = licence } })
        {
            (form.Title, form.ResponsibleId, form.DueDate) = ("Papers", officer, Today); var action = Good(await ehs.Actions(officer).Give(form, officer));
            Assert.Equal("Example site", Good(await ehs.ActionViews(officer).Get(action, officer)).Site); Good(await ehs.Actions(officer).Start(action, 0, officer));
        }
        Assert.Equal(2, Good(await ehs.ActionViews(officer).List(new() { SiteId = site, Search = name }, officer)).Data.Count()); Assert.Equal(2, Good(await ehs.ActionViews(officer).Own(false, 1, 20, officer)).Data.Count());
        Assert.Single(Good(await ehs.ActionViews(officer).OfRegulation(regulation, officer))); Assert.Single(Good(await ehs.ActionViews(officer).OfLicence(licence, officer)));

        var line = Assert.Single(Good(await ehs.Compliance(officer).Regulations(new() { Search = name, TypeId = type, GoverningBodyId = body, SiteId = site, ResponsibleId = officer, Ended = false, Status = EhsRegulationStatus.LicenceExpired }, officer)).Data);
        Assert.Equal((regulation, Today.AddDays(7), false), (line.Id, line.NextCheck.Value, line.CheckDue));
        Assert.Single(Good(await ehs.Compliance(officer).Licences(new() { Search = name, RegulationId = regulation, IssuedById = body, SiteId = site, ResponsibleId = officer, Ended = false, Status = EhsLicenceStatus.Expired }, officer)).Data);
        var shown = Good(await ehs.Compliance(officer).Regulation(regulation, officer)); Assert.Equal((1, 1, true), (shown.Files.Count, shown.Assessments.Single().Files.Count, shown.Used)); Assert.Equal([name], shown.ExpiredLicences);
        Assert.Single(Good(await ehs.Compliance(officer).Licence(licence, officer)).Terms.Single().Files);
        Assert.Contains(Good(await ehs.Compliance(officer).LicenceHistory(licence, officer)), item => item.Part == name); Assert.NotEmpty(Good(await ehs.Compliance(officer).RegulationHistory(regulation, officer)));
        Assert.NotEmpty(Good(await ehs.Compliance(officer).RegulationOptions()).Types); Assert.Contains(Good(await ehs.Compliance(officer).LicenceOptions()).Regulations, item => item.Id == regulation);

        // Two servers looking at the same moment send each warning once.
        await Task.WhenAll(Enumerable.Range(0, 3).SelectMany(_ => new[] { ehs.Reminders().RemindLicences(DateTime.UtcNow), ehs.Reminders().RemindChecks(DateTime.UtcNow), ehs.Reminders().RemindActions(DateTime.UtcNow.AddDays(2)) }));
        await using var db = database.Open();
        foreach (var (record, kind) in new[] { (licence, NotificationType.EhsLicenceEnding), (regulation, NotificationType.EhsRegulationCheckDue) }) Assert.Equal(1, await db.Set<AlertDispatchRequest>().CountAsync(item => item.RelatedEntityId == record && item.Type == kind));
        Good(await ehs.Regulations(officer).End(regulation, new() { Reason = "Replaced", Version = 3 }, officer)); Good(await ehs.Licences(officer).Withdraw(licence, term, new() { Reason = "Wrong", Version = 1 }, officer));
        Assert.True(Good(await ehs.Compliance(officer).Regulation(regulation, officer)).Ended);
        var free = await ehs.Licence(officer); Good(await ehs.Licences(officer).Remove(free, 0, officer)); Assert.Equal(1, await db.EhsHistory.CountAsync(item => item.LicenceId == free));
    }

    [EhsPostgresFact]
    public async Task A_record_stays_in_the_lists_after_the_account_of_who_looks_after_it_is_deleted()
    {
        var officer = await ehs.Person(Officer); var gone = await ehs.Person(Officer); var regulation = await ehs.Regulation(gone); var licence = await ehs.Licence(gone);
        await using (var db = database.Open()) await db.Users.Where(item => item.Id == gone).ExecuteUpdateAsync(set => set.SetProperty(item => item.DeletedAt, DateTime.UtcNow));
        Assert.Contains(Good(await ehs.Compliance(officer).Regulations(new() { PageSize = 100 }, officer)).Data, item => item.Id == regulation && item.Responsible is null);
        Assert.Contains(Good(await ehs.Compliance(officer).Licences(new() { PageSize = 100 }, officer)).Data, item => item.Id == licence && item.Responsible is null);
    }
}

/// <summary>The migration in a database that already holds EHS work. It has a database of its own, because it takes the tables away.</summary>
public sealed class EhsComplianceMigrationTests(EhsDatabase database) : IClassFixture<EhsDatabase>
{
    [EhsPostgresFact]
    public async Task What_was_there_stays_and_nobody_goes_back_over_a_licence()
    {
        var ehs = new EhsFixture(database.Options); var person = await ehs.Person(PermissionKeys.CanViewEhsLicences); var report = await ehs.Report(person);
        await using var db = database.Open(); var action = Guid.NewGuid();
        db.EhsActions.Add(new() { Id = action, Number = "OLD-1", Title = "Fit a handrail", ReportId = report, ResponsibleId = person, DueDate = DateTime.UtcNow });
        db.EhsHistory.Add(new() { Id = Guid.NewGuid(), ReportId = report, Change = "Reported" });
        db.EhsFiles.Add(new() { Id = Guid.NewGuid(), Name = "photo.jpg", ReportId = report });
        await db.SaveChangesAsync(); db.ChangeTracker.Clear();
        await EhsDatabase.Migrate(db, up: false, "_AddEhsCompliance"); await EhsDatabase.Migrate(db, up: true, "_AddEhsCompliance");
        Assert.Equal(report, (await db.EhsActions.SingleAsync(item => item.Id == action)).ReportId); Assert.Equal(report, (await db.EhsHistory.SingleAsync(item => item.Change == "Reported")).ReportId); Assert.Equal(report, (await db.EhsFiles.SingleAsync()).ReportId);
        var rules = await db.EhsRules.SingleAsync(); Assert.Equal((90, 14), (rules.WarnLicenceDaysBefore, rules.RemindCheckDaysBefore));
        Assert.Equal(5, await db.EhsListItems.CountAsync(item => item.Kind == EhsListKind.RegulationType));
        // No role gets a new key.
        Assert.False(await db.RoleClaims.AnyAsync(item => item.RoleId == EhsDatabase.Role && (item.ClaimValue.Contains("Licence") || item.ClaimValue.Contains("Regulation"))));
        var licence = await ehs.Licence(person);
        var refused = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => EhsDatabase.Migrate(db, up: false, "_AddEhsCompliance"));
        Assert.Contains("cannot be undone", refused.MessageText); Assert.True(await db.EhsLicences.AnyAsync(item => item.Id == licence));
    }
}
