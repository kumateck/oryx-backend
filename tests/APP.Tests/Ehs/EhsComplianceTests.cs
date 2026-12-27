using System.Reflection;
using API.Authorization;
using API.Controllers;
using APP.Services.Ehs;
using APP.Utils;
using DOMAIN.Entities.Ehs;
using DOMAIN.Entities.Notifications;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.EntityFrameworkCore;
using SHARED;
using Xunit;

namespace APP.Tests.Ehs;

/// <summary>Regulations with their checks, and licences with their terms: who may do what, the status on each day, and the warnings.</summary>
public sealed class EhsComplianceTests
{
    private const string SeeRegulations = PermissionKeys.CanViewEhsRegulations, SeeLicences = PermissionKeys.CanViewEhsLicences;
    private static readonly string[] RegulationKeys = [SeeRegulations, PermissionKeys.CanCreateEhsRegulation, PermissionKeys.CanEditEhsRegulation, PermissionKeys.CanDeleteEhsRegulation, PermissionKeys.CanAssessEhsRegulation];
    private static readonly string[] LicenceKeys = [SeeLicences, PermissionKeys.CanCreateEhsLicence, PermissionKeys.CanEditEhsLicence, PermissionKeys.CanDeleteEhsLicence, PermissionKeys.CanRenewEhsLicence, PermissionKeys.CanWithdrawEhsLicenceTerm];
    private static readonly string[] FileKeys = [PermissionKeys.CanAddEhsFile, PermissionKeys.CanViewEhsFile, PermissionKeys.CanRemoveEhsFile];
    private static readonly string[] ActionKeys = [PermissionKeys.CanCreateEhsAction, PermissionKeys.CanEditEhsAction, PermissionKeys.CanCloseEhsAction, PermissionKeys.CanCancelEhsAction];
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);
    private readonly EhsFixture ehs = new();

    private static string Code<T>(Result<T> result) => result.IsSuccess ? "" : result.Error.Code;
    private static T Good<T>(Result<T> result) { Assert.True(result.IsSuccess, result.IsSuccess ? "" : $"{result.Error.Code}: {result.Error.Description}"); return result.Value; }
    private static void Same<T>(T[] expected, T[] actual) => Assert.Equal(expected, actual);
    private Task<Guid> Officer() => ehs.Person([.. RegulationKeys, .. LicenceKeys, .. FileKeys, .. ActionKeys, PermissionKeys.CanViewOwnEhsWork]);
    private async Task<EhsRegulationDto> Read(Guid id) => Good(await ehs.Compliance(Guid.Empty).Regulation(id, await ehs.Person(RegulationKeys)));
    private async Task<EhsLicenceDto> ReadLicence(Guid id) => Good(await ehs.Compliance(Guid.Empty).Licence(id, await ehs.Person(LicenceKeys)));
    private static CreateEhsAssessmentRequest Check(EhsAssessmentResult result = EhsAssessmentResult.Met, int day = 0, int next = 365, string comment = null, int version = 0) => new() { Day = Today.AddDays(day), Result = result, Comment = comment, NextCheck = Today.AddDays(next), Version = version };
    private static CreateEhsLicenceTermRequest Term(int first, int? last, int version = 0, string number = "DOC") => new() { DocumentNumber = number, FirstDay = Today.AddDays(first), LastDay = last is { } days ? Today.AddDays(days) : null, Version = version };

    [Theory]
    [InlineData("GetEhsRegulations", SeeRegulations)] [InlineData("GetEhsRegulation", SeeRegulations)] [InlineData("GetEhsRegulationHistory", SeeRegulations)] [InlineData("CreateEhsRegulation", PermissionKeys.CanCreateEhsRegulation)]
    [InlineData("UpdateEhsRegulation", PermissionKeys.CanEditEhsRegulation)] [InlineData("EndEhsRegulation", PermissionKeys.CanEditEhsRegulation)] [InlineData("ResumeEhsRegulation", PermissionKeys.CanEditEhsRegulation)]
    [InlineData("AssessEhsRegulation", PermissionKeys.CanAssessEhsRegulation)] [InlineData("DeleteEhsRegulation", PermissionKeys.CanDeleteEhsRegulation)]
    [InlineData("GetEhsLicences", SeeLicences)] [InlineData("GetEhsLicence", SeeLicences)] [InlineData("GetEhsLicenceHistory", SeeLicences)] [InlineData("CreateEhsLicence", PermissionKeys.CanCreateEhsLicence)]
    [InlineData("UpdateEhsLicence", PermissionKeys.CanEditEhsLicence)] [InlineData("EndEhsLicence", PermissionKeys.CanEditEhsLicence)] [InlineData("ResumeEhsLicence", PermissionKeys.CanEditEhsLicence)] [InlineData("AddEhsLicenceTerm", PermissionKeys.CanRenewEhsLicence)]
    [InlineData("SetEhsLicenceRenewalApplied", PermissionKeys.CanRenewEhsLicence)] [InlineData("WithdrawEhsLicenceTerm", PermissionKeys.CanWithdrawEhsLicenceTerm)] [InlineData("DeleteEhsLicence", PermissionKeys.CanDeleteEhsLicence)]
    [InlineData("GetEhsActionsOfRegulation", SeeRegulations)] [InlineData("GetEhsActionsOfLicence", SeeLicences)]
    public void Each_address_needs_its_own_permission(string action, string key)
    {
        var method = new[] { typeof(EhsRegulationsController), typeof(EhsLicencesController), typeof(EhsActionsController) }.Select(type => type.GetMethod(action)).Single(item => item is not null);
        Assert.Equal(key, Assert.Single(method!.GetCustomAttributes<AuthorizeAttribute>()).Policy);
        Assert.Empty(method.GetCustomAttributes<AllowAnonymousAttribute>());
        Assert.Equal("EHS Compliance", Assert.Single(PermissionUtils.GeneratePermissions(), item => item.Key == key).SubModule);
        // The list above names every address, and the two with choices take any key to view, create or edit.
        Assert.Equal(22, new[] { typeof(EhsRegulationsController), typeof(EhsLicencesController) }.Sum(type => type.GetMethods().Count(item => item.GetCustomAttributes<HttpMethodAttribute>().Any())));
        Assert.All(new[] { typeof(EhsRegulationsController).GetMethod("GetEhsRegulationOptions"), typeof(EhsLicencesController).GetMethod("GetEhsLicenceOptions") }, item => Assert.Single(item!.GetCustomAttributes<AnyPermissionAttribute>()));
    }

    [Fact]
    public async Task Each_step_on_a_regulation_is_done_with_its_own_key_and_refused_without_it()
    {
        var type = await ehs.Choice(EhsListKind.RegulationType, "Fire"); var keeper = await ehs.Person(SeeRegulations);
        Func<Task<Result<Guid>>>[] Steps(Guid person, Guid id)
        {
            UpdateEhsRegulationRequest form = new() { Title = "Fire", Reference = Guid.NewGuid().ToString(), TypeIds = [type], ResponsibleId = keeper };
            return [() => ehs.Regulations(person).Add(form, person), () => ehs.Regulations(person).Save(id, form, person), () => ehs.Regulations(person).End(id, new() { Reason = "Gone" }, person), () => ehs.Regulations(person).Assess(id, Check(), person), () => ehs.Regulations(person).Remove(id, 0, person)];
        }
        string[] keys = [PermissionKeys.CanCreateEhsRegulation, PermissionKeys.CanEditEhsRegulation, PermissionKeys.CanEditEhsRegulation, PermissionKeys.CanAssessEhsRegulation, PermissionKeys.CanDeleteEhsRegulation];
        for (var step = 0; step < keys.Length; step++)
        {
            Assert.Equal("", Code(await Steps(await ehs.Person(SeeRegulations, keys[step]), await ehs.Regulation(keeper))[step]()));
            var others = await ehs.Person(RegulationKeys.Concat(LicenceKeys).Concat(ActionKeys).Where(key => key != keys[step]).ToArray());
            Assert.Equal("Ehs.Permission", Code(await Steps(others, await ehs.Regulation(keeper))[step]()));
            // The key alone does not show a record the person may not see.
            if (step > 0) Assert.Equal("Ehs.Regulation", Code(await Steps(await ehs.Person(keys[step]), await ehs.Regulation(keeper))[step]()));
        }
        var stranger = await ehs.Person(LicenceKeys); var id = await ehs.Regulation(keeper);
        Assert.Equal("Ehs.Regulation", Code(await ehs.Compliance(stranger).Regulation(id, stranger))); Assert.Equal("Ehs.Regulation", Code(await ehs.Compliance(stranger).RegulationHistory(id, stranger)));
        Assert.Equal("Ehs.Permission", Code(await ehs.Compliance(stranger).Regulations(new(), stranger))); Assert.Equal("Ehs.Record", Code(await ehs.ActionViews(stranger).OfRegulation(id, stranger)));
        Assert.NotEmpty(Good(await ehs.Compliance(keeper).Regulations(new(), keeper)).Data);
    }

    [Fact]
    public async Task Each_step_on_a_licence_is_done_with_its_own_key_and_refused_without_it()
    {
        var keeper = await ehs.Person(SeeLicences);
        async Task<Result<Guid>> Step(int step, Guid person)
        {
            var id = await ehs.Licence(keeper, null, step == 5 ? [(-5, 5)] : []); UpdateEhsLicenceRequest form = new() { Name = "Fire", ResponsibleId = keeper }; var licences = ehs.Licences(person);
            return await (step switch
            {
                0 => licences.Add(form, person), 1 => licences.Save(id, form, person), 2 => licences.End(id, new() { Reason = "Gone" }, person), 3 => licences.AddTerm(id, Term(0, 9), person),
                4 => licences.RenewalApplied(id, new() { Day = Today }, person), 5 => licences.Withdraw(id, (await ReadLicence(id)).Terms.Single().Id, new() { Reason = "Wrong" }, person), _ => licences.Remove(id, 0, person),
            });
        }
        string[] keys = [PermissionKeys.CanCreateEhsLicence, PermissionKeys.CanEditEhsLicence, PermissionKeys.CanEditEhsLicence, PermissionKeys.CanRenewEhsLicence, PermissionKeys.CanRenewEhsLicence, PermissionKeys.CanWithdrawEhsLicenceTerm, PermissionKeys.CanDeleteEhsLicence];
        for (var step = 0; step < keys.Length; step++)
        {
            Assert.Equal("", Code(await Step(step, await ehs.Person(SeeLicences, keys[step]))));
            Assert.Equal("Ehs.Permission", Code(await Step(step, await ehs.Person(RegulationKeys.Concat(LicenceKeys).Concat(ActionKeys).Where(key => key != keys[step]).ToArray()))));
            if (step > 0) Assert.Equal("Ehs.Licence", Code(await Step(step, await ehs.Person(keys[step]))));
        }
        var stranger = await ehs.Person(RegulationKeys); var id = await ehs.Licence(keeper);
        Assert.Equal("Ehs.Licence", Code(await ehs.Compliance(stranger).Licence(id, stranger))); Assert.Equal("Ehs.Licence", Code(await ehs.Compliance(stranger).LicenceHistory(id, stranger)));
        Assert.Equal("Ehs.Permission", Code(await ehs.Compliance(stranger).Licences(new(), stranger))); Assert.Equal("Ehs.Record", Code(await ehs.ActionViews(stranger).OfLicence(id, stranger)));
        Assert.NotEmpty(Good(await ehs.Compliance(keeper).Licences(new(), keeper)).Data);
    }

    [Fact]
    public async Task A_regulation_is_kept_changed_with_a_history_and_its_reference_is_used_once()
    {
        var officer = await Officer(); var type = await ehs.Choice(EhsListKind.RegulationType, "Fire"); var off = await ehs.Choice(EhsListKind.RegulationType, "Old", active: false); var body = await ehs.Choice(EhsListKind.GoverningBody, "Fire service"); var site = await ehs.Site();
        UpdateEhsRegulationRequest Form() => new() { Title = " Fire act ", Reference = " Act 1 ", TypeIds = [type, type], GoverningBodyId = body, Requirements = "Extinguishers", SiteIds = [site], ResponsibleId = officer, Notes = "Example" };
        var id = Good(await ehs.Regulations(officer).Add(Form(), officer));
        var shown = await Read(id);
        Assert.Equal(("Fire act", "Act 1", "Extinguishers", "Example", officer, EhsRegulationStatus.NotChecked, false, false), (shown.Title, shown.Reference, shown.Requirements, shown.Notes, shown.ResponsibleId, shown.Status, shown.CheckDue, shown.Used));
        Assert.Equal((type, body, site), (Assert.Single(shown.Types).Id, shown.GoverningBody.Id, Assert.Single(shown.Sites).Id));

        async Task<string> Try(Action<UpdateEhsRegulationRequest> change) { var form = Form(); form.Reference = Guid.NewGuid().ToString(); change(form); return Code(await ehs.Regulations(officer).Add(form, officer)); }
        Assert.Equal("Ehs.ReferenceUsed", await Try(form => form.Reference = "ACT 1"));
        Assert.Equal("Ehs.Title", await Try(form => form.Title = " ")); Assert.Equal("Ehs.Reference", await Try(form => form.Reference = null)); Assert.Equal("Ehs.RegulationType", await Try(form => form.TypeIds = null)); Assert.Equal("Ehs.RegulationType", await Try(form => form.TypeIds = [off]));
        Assert.Equal("Ehs.RegulationType", await Try(form => form.TypeIds = [body])); Assert.Equal("Ehs.GoverningBody", await Try(form => form.GoverningBodyId = type)); Assert.Equal("Ehs.Site", await Try(form => form.SiteIds = [Guid.NewGuid()]));
        // Whoever looks after it gets the warnings, so they must be able to open it.
        var blind = await ehs.Person(PermissionKeys.CanViewOwnEhsWork);
        Assert.Equal("Ehs.Responsible", await Try(form => form.ResponsibleId = blind)); Assert.Equal("Ehs.Responsible", await Try(form => form.ResponsibleId = Guid.Empty)); Assert.Equal("", await Try(_ => { }));

        var next = await ehs.Person(SeeRegulations); var changed = Form(); changed.SiteIds = []; changed.ResponsibleId = next; changed.GoverningBodyId = null;
        Good(await ehs.Regulations(officer).Save(id, changed, officer)); Assert.Equal("Ehs.Changed", Code(await ehs.Regulations(officer).Save(id, changed, officer)));
        Assert.Empty((await Read(id)).Sites);
        // Both people have the same name, and the change of person is still a line.
        Assert.Equal(["Governing body", "Looked after by", "Regulation added", "Sites"], Good(await ehs.Compliance(officer).RegulationHistory(id, officer)).Select(item => item.Change).Order());
    }

    [Fact]
    public async Task A_check_is_recorded_never_changed_and_a_newer_one_follows_it()
    {
        var officer = await Officer(); var id = await ehs.Regulation(officer);
        async Task<string> Try(CreateEhsAssessmentRequest check) => Code(await ehs.Regulations(officer).Assess(id, check, officer));
        Assert.Equal("Ehs.NeedsComment", await Try(Check(EhsAssessmentResult.Partly))); Assert.Equal("Ehs.NeedsComment", await Try(Check(EhsAssessmentResult.NotMet, comment: " "))); Assert.Equal("Ehs.Day", await Try(Check(day: 1)));
        Assert.Equal("Ehs.NextCheck", await Try(Check(next: 0))); Assert.Equal("Ehs.Result", await Try(Check((EhsAssessmentResult)9)));
        Assert.Equal("", await Try(Check(day: -3))); Assert.Equal(EhsRegulationStatus.Compliant, (await Read(id)).Status);
        Assert.Equal("Ehs.Changed", await Try(Check())); Assert.Equal("Ehs.Day", await Try(Check(day: -4, version: 1)));
        Assert.Equal("", await Try(Check(EhsAssessmentResult.Partly, comment: "Two are missing", version: 1))); Assert.Equal(EhsRegulationStatus.Partly, (await Read(id)).Status);
        Assert.Equal("", await Try(Check(EhsAssessmentResult.NotMet, comment: "All are missing", version: 2)));
        var shown = await Read(id);
        Assert.Equal((EhsRegulationStatus.NotCompliant, Today, true), (shown.Status, shown.LastChecked, shown.Used));
        Assert.Equal(["All are missing", "Two are missing", null], shown.Assessments.Select(item => item.Comment));
        Assert.DoesNotContain(typeof(EhsRegulationsController).GetMethods(), item => item.Name.Contains("Assessment") && item.GetCustomAttributes<HttpPutAttribute>().Any());
    }

    [Theory]
    [InlineData(1, false)] [InlineData(0, true)] [InlineData(-1, true)]
    public async Task A_check_is_due_from_the_day_of_the_next_one(int next, bool due)
    {
        var id = await ehs.Regulation(await Officer(), EhsAssessmentResult.Met, next); var reader = await ehs.Person(SeeRegulations);
        Assert.Equal((due, EhsRegulationStatus.Compliant), ((await Read(id)).CheckDue, (await Read(id)).Status));
        Assert.Equal(due ? 1 : 0, Good(await ehs.Compliance(reader).Regulations(new() { CheckDue = true }, reader)).Data.Count());
    }

    public static TheoryData<int, int?, int, EhsLicenceStatus> Days => new()
    {
        // The day looked at is today; each term is given by its first and last day from there.
        { 0, 200, 90, EhsLicenceStatus.Valid }, { -200, 0, 90, EhsLicenceStatus.EndsSoon }, { -200, -1, 90, EhsLicenceStatus.Expired }, { 1, 200, 90, EhsLicenceStatus.NotValidYet },
        { -200, 90, 90, EhsLicenceStatus.EndsSoon }, { -200, 91, 90, EhsLicenceStatus.Valid }, { -200, null, 90, EhsLicenceStatus.Valid }, { 0, 0, 0, EhsLicenceStatus.EndsSoon }, { 0, 1, 0, EhsLicenceStatus.Valid },
    };

    [Theory] [MemberData(nameof(Days))]
    public void The_status_is_right_on_the_first_day_the_last_day_and_the_day_after(int first, int? last, int warn, EhsLicenceStatus status)
    {
        var today = DateTime.UtcNow.Date;
        var read = EhsTerms.Read([new() { FirstDay = today.AddDays(first), LastDay = last is { } days ? today.AddDays(days) : null }], today, warn);
        Assert.Equal(status, read.Status);
        Assert.Equal(status == EhsLicenceStatus.NotValidYet || last is null ? null : today.AddDays(last.Value), read.EndsOn);
    }

    [Fact]
    public async Task Terms_that_continue_each_other_count_as_one_and_a_gap_does_not()
    {
        var officer = await Officer();
        async Task<EhsLicenceDto> Of(params (int, int?)[] terms) => await ReadLicence(await ehs.Licence(officer, null, terms));
        Assert.Equal((EhsLicenceStatus.None, null), ((await Of()).Status, (await Of()).EndsOn));
        var renewed = await Of((-300, 10), (11, 400));
        Assert.Equal((EhsLicenceStatus.Valid, Today.AddDays(400), "DOC-1"), (renewed.Status, renewed.EndsOn.Value, renewed.DocumentNumber)); Assert.Equal([0, 0], renewed.Terms.Select(item => item.GapDaysBefore));
        // The next one starts two days late: the company would be without a licence, so it still warns.
        var late = await Of((-300, 10), (13, 400));
        Assert.Equal((EhsLicenceStatus.EndsSoon, Today.AddDays(10)), (late.Status, late.EndsOn.Value)); Assert.Equal([2, 0], late.Terms.Select(item => item.GapDaysBefore));
        // Between the two it does not count.
        Assert.Equal(EhsLicenceStatus.Expired, (await Of((-300, -1), (1, 400))).Status);
        Assert.Null((await Of((-300, 10), (11, null))).EndsOn);
        Assert.Equal([true, false], (await Of((-300, -1), (0, 400))).Terms.Select(item => item.Current));
    }

    [Fact]
    public async Task Terms_never_overlap_and_a_withdrawn_one_frees_its_days_and_stays_visible()
    {
        var officer = await Officer(); var id = await ehs.Licence(officer); var version = 0;
        async Task<string> Try(int first, int? last) { var code = Code(await ehs.Licences(officer).AddTerm(id, Term(first, last, version), officer)); if (code == "") version++; return code; }
        Assert.Equal("Ehs.LastDay", await Try(5, 4)); Assert.Equal("Ehs.DocumentNumber", Code(await ehs.Licences(officer).AddTerm(id, Term(0, 9, number: " "), officer)));
        Assert.Equal("", await Try(0, 10));
        foreach (var (first, last) in new (int, int?)[] { (10, 20), (-5, 0), (3, 4), (-5, 20), (-5, null), (10, null) }) Assert.Equal("Ehs.TermOverlap", await Try(first, last));
        Assert.Equal("", await Try(11, null)); Assert.Equal("Ehs.TermOverlap", await Try(500, 600)); Assert.Equal("", await Try(-5, -1));

        var open = (await ReadLicence(id)).Terms.Single(item => item.LastDay is null);
        Assert.Equal("Ehs.Reason", Code(await ehs.Licences(officer).Withdraw(id, open.Id, new() { Version = version }, officer)));
        Assert.Equal("Ehs.Term", Code(await ehs.Licences(officer).Withdraw(id, Guid.NewGuid(), new() { Reason = "Wrong", Version = version }, officer)));
        Good(await ehs.Licences(officer).Withdraw(id, open.Id, new() { Reason = "Wrong date", Version = version++ }, officer));
        Assert.Equal("Ehs.Withdrawn", Code(await ehs.Licences(officer).Withdraw(id, open.Id, new() { Reason = "Wrong date", Version = version }, officer)));
        Assert.Equal("", await Try(12, 30));
        var shown = await ReadLicence(id);
        Assert.Equal((4, "Wrong date", EhsLicenceStatus.EndsSoon), (shown.Terms.Count, shown.Terms.Single(item => item.WithdrawnAt is not null).WithdrawReason, shown.Status));
        Assert.Equal(["Term added", "Term added", "Term added", "Term added", "Term withdrawn"], Good(await ehs.Compliance(officer).LicenceHistory(id, officer)).Select(item => item.Change).Order());
        Assert.Equal("Ehs.LicenceUsed", Code(await ehs.Licences(officer).Remove(id, version, officer)));
    }

    [Fact]
    public async Task The_next_term_clears_the_renewal_that_was_applied_for()
    {
        var officer = await Officer(); var id = await ehs.Licence(officer, null, (-300, 10));
        Assert.Equal("Ehs.Day", Code(await ehs.Licences(officer).RenewalApplied(id, new() { Day = Today.AddDays(1) }, officer)));
        Good(await ehs.Licences(officer).RenewalApplied(id, new() { Day = Today, Note = " By post " }, officer));
        var shown = await ReadLicence(id);
        Assert.Equal((Today, "By post", EhsLicenceStatus.EndsSoon), (shown.RenewalAppliedOn.Value, shown.RenewalNote, shown.Status));
        Good(await ehs.Licences(officer).AddTerm(id, Term(11, 300, 1), officer));
        shown = await ReadLicence(id); Assert.Equal((null, null, EhsLicenceStatus.Valid), (shown.RenewalAppliedOn, shown.RenewalNote, shown.Status));
        Good(await ehs.Licences(officer).RenewalApplied(id, new() { Day = Today, Version = 2 }, officer)); Good(await ehs.Licences(officer).RenewalApplied(id, new() { Version = 3 }, officer));
        Assert.Null((await ReadLicence(id)).RenewalAppliedOn);
    }

    [Fact]
    public async Task An_expired_licence_that_is_still_needed_makes_its_regulation_not_compliant()
    {
        var officer = await Officer(); var id = await ehs.Regulation(officer, EhsAssessmentResult.Met); await ehs.Licence(officer, id, (-300, 0));
        Assert.Equal(EhsRegulationStatus.Compliant, (await Read(id)).Status);
        var over = await ehs.Licence(officer, id, (-300, -1));
        Assert.Equal(EhsRegulationStatus.LicenceExpired, (await Read(id)).Status); Assert.Empty((await Read(id)).ExpiredLicences);
        // Only people who may see licences read which one.
        Assert.StartsWith("Fire certificate", Assert.Single(Good(await ehs.Compliance(officer).Regulation(id, officer)).ExpiredLicences));
        Assert.Equal(id, Assert.Single(Good(await ehs.Compliance(officer).Regulations(new() { Status = EhsRegulationStatus.LicenceExpired }, officer)).Data).Id);
        Good(await ehs.Licences(officer).End(over, new() { Reason = "Sold" }, officer));
        Assert.Equal(EhsRegulationStatus.Compliant, (await Read(id)).Status);
        // Not checked yet and a licence ran out: the licence decides.
        var unchecked_ = await ehs.Regulation(officer); await ehs.Licence(officer, unchecked_, (-300, -1)); Assert.Equal(EhsRegulationStatus.LicenceExpired, (await Read(unchecked_)).Status);
    }

    [Fact]
    public async Task What_is_in_use_is_ended_and_not_deleted_and_an_ended_record_is_locked()
    {
        var officer = await Officer(); var worker = await ehs.Person(PermissionKeys.CanViewOwnEhsWork);
        var regulation = await ehs.Regulation(officer); var licence = await ehs.Licence(officer, regulation); var free = await ehs.Regulation(officer);
        Assert.Equal("Ehs.RegulationUsed", Code(await ehs.Regulations(officer).Remove(regulation, 0, officer)));
        Good(await ehs.Regulations(officer).Remove(free, 0, officer)); Assert.Equal("Ehs.Regulation", Code(await ehs.Compliance(officer).Regulation(free, officer)));
        var first = await ehs.ComplianceAction(regulation, null, worker); var closed = await ehs.ComplianceAction(regulation, null, worker, EhsActionStatus.Closed); var second = await ehs.ComplianceAction(null, licence, worker, EhsActionStatus.Done);
        Assert.Equal("Ehs.LicenceUsed", Code(await ehs.Licences(officer).Remove(licence, 0, officer)));

        Assert.Equal("Ehs.Reason", Code(await ehs.Regulations(officer).End(regulation, new(), officer))); Assert.Equal("Ehs.NotEnded", Code(await ehs.Regulations(officer).Resume(regulation, new() { Reason = "Back" }, officer)));
        Good(await ehs.Regulations(officer).End(regulation, new() { Reason = "Replaced" }, officer)); Good(await ehs.Licences(officer).End(licence, new() { Reason = "Sold" }, officer));
        await using (var db = ehs.Db()) Assert.Equal([EhsActionStatus.Cancelled, EhsActionStatus.Closed, EhsActionStatus.Cancelled], new[] { first, closed, second }.Select(id => db.EhsActions.Single(item => item.Id == id).Status));

        Assert.Equal("Ehs.Ended", Code(await ehs.Regulations(officer).Assess(regulation, Check(version: 1), officer))); Assert.Equal("Ehs.Ended", Code(await ehs.Regulations(officer).Save(regulation, new() { Version = 1 }, officer)));
        Assert.Equal("Ehs.Ended", Code(await ehs.Licences(officer).AddTerm(licence, Term(0, 9, 1), officer))); Assert.Equal("Ehs.Locked", Code(await ehs.Actions(officer).Give(new() { LicenceId = licence, Title = "Late", ResponsibleId = worker, DueDate = Today }, officer)));
        Assert.Equal("Ehs.Regulation", Code(await ehs.Licences(officer).Add(new() { Name = "Late", RegulationId = regulation, ResponsibleId = officer }, officer)));
        Assert.Equal("Ehs.Locked", Code(await ehs.Files(officer).Add(EhsFileOwner.Regulation, regulation, EhsFixture.File(), false, officer)));
        Assert.Empty(Good(await ehs.Compliance(officer).Licences(new() { Ended = false }, officer)).Data); Assert.Single(Good(await ehs.Compliance(officer).Licences(new() { Ended = true }, officer)).Data);
        Good(await ehs.Regulations(officer).Resume(regulation, new() { Reason = "Back", Version = 1 }, officer)); Assert.Equal("", Code(await ehs.Regulations(officer).Assess(regulation, Check(version: 2), officer)));
        Good(await ehs.Licences(officer).Resume(licence, new() { Reason = "Back", Version = 1 }, officer)); Assert.False((await ReadLicence(licence)).Ended);
    }

    [Fact]
    public async Task Actions_of_a_regulation_or_licence_go_the_usual_way_and_only_the_right_people_see_them()
    {
        var officer = await Officer(); var worker = await ehs.Person(PermissionKeys.CanViewOwnEhsWork); var manager = await ehs.Person(PermissionKeys.CanViewTeamEhsActions); await ehs.Manages(manager, worker);
        var regulation = await ehs.Regulation(officer); var licence = await ehs.Licence(officer);
        CreateEhsActionRequest Form(Guid? ofRegulation, Guid? ofLicence) => new() { RegulationId = ofRegulation, LicenceId = ofLicence, Title = "Collect the papers", ResponsibleId = worker, DueDate = Today.AddDays(3) };
        Assert.Equal("Ehs.Record", Code(await ehs.Actions(officer).Give(Form(null, null), officer))); Assert.Equal("Ehs.Record", Code(await ehs.Actions(officer).Give(Form(regulation, licence), officer)));
        var blind = await ehs.Person([.. ActionKeys, SeeRegulations]); Assert.Equal("Ehs.Record", Code(await ehs.Actions(blind).Give(Form(null, licence), blind)));
        var ofRegulation = Good(await ehs.Actions(officer).Give(Form(regulation, null), officer)); var ofLicence = Good(await ehs.Actions(officer).Give(Form(null, licence), officer));

        async Task<bool[]> Sees(params string[] keys) { var person = await ehs.Person(keys); return [(await ehs.ActionViews(person).Get(ofRegulation, person)).IsSuccess, (await ehs.ActionViews(person).Get(ofLicence, person)).IsSuccess]; }
        Same([true, false], await Sees(SeeRegulations)); Same([false, true], await Sees(SeeLicences)); Same([true, true], await Sees(PermissionKeys.CanViewAllEhsActions));
        Same([false, false], await Sees(PermissionKeys.CanViewOwnEhsWork, PermissionKeys.CanViewAllIncidents, PermissionKeys.CanViewAllObservations, PermissionKeys.CanViewAllEhsInspections, PermissionKeys.CanViewAllEhsAudits));
        Assert.True((await ehs.ActionViews(manager).Get(ofLicence, manager)).IsSuccess);
        Assert.Equal(ofRegulation, Assert.Single(Good(await ehs.ActionViews(officer).OfRegulation(regulation, officer))).Id); Assert.Equal(ofLicence, Assert.Single(Good(await ehs.ActionViews(officer).OfLicence(licence, officer))).Id);

        // The responsible person sees which record it is, and nothing more of it.
        var own = Good(await ehs.ActionViews(worker).Get(ofLicence, worker));
        Assert.Equal((licence, "all sites", false, true, false), (own.LicenceId.Value, own.Site, own.SeesRecord, own.IsMine, own.RecordEnded)); Assert.StartsWith("Fire certificate", own.LicenceName);
        Assert.Equal("Ehs.Licence", Code(await ehs.Compliance(worker).Licence(licence, worker)));
        Assert.Equal(2, Good(await ehs.ActionViews(worker).Own(false, 1, 20, worker)).Data.Count());
        Good(await ehs.Actions(worker).Finish(ofLicence, new() { Comment = "Sent" }, worker)); Good(await ehs.Actions(officer).Close(ofLicence, 1, officer));
        Assert.Equal(["Action closed", "Action done", "Action given", "Comment added"], Good(await ehs.Compliance(officer).LicenceHistory(licence, officer)).Select(item => item.Change).Order());
        await using var db = ehs.Db();
        var told = await db.Set<AlertDispatchRequest>().Where(item => item.Type == NotificationType.EhsActionAssigned).ToListAsync();
        Assert.Equal(2, told.Count); Assert.All(told, item => Assert.Contains("all sites", item.Message));
    }

    [Fact]
    public async Task A_warning_goes_out_once_and_afresh_after_a_renewal()
    {
        var officer = await Officer(); var manager = await ehs.Person(); await ehs.Manages(manager, officer); var id = await ehs.Licence(officer, null, (-300, 100));
        Task<int> Run(int day) => ehs.Reminders().RemindLicences(DateTime.UtcNow.Date.AddDays(day).AddHours(1));
        Assert.Equal(0, await Run(9)); Assert.Equal(1, await Run(10)); Assert.Equal(0, await Run(10)); Assert.Equal(0, await Run(100));
        Assert.Equal(1, await Run(101)); Assert.Equal(0, await Run(107)); Assert.Equal(1, await Run(108));
        // A renewal with a gap is warned about at once, because the old days still end; one without starts afresh for its own last day.
        Good(await ehs.Licences(officer).AddTerm(id, Term(101, 200), officer));
        Assert.Equal(0, await Run(109)); Assert.Equal(1, await Run(110)); Assert.Equal(0, await Run(111));
        await using var db = ehs.Db();
        var told = await db.Set<AlertDispatchRequest>().Where(item => item.Type == NotificationType.EhsLicenceEnding).OrderBy(item => item.CreatedAt).ToListAsync();
        Assert.Equal(["Ends soon", "Expired", "Expired", "Ends soon"], told.Select(item => item.RelatedEntityStatus));
        Assert.Equal([officer], told[0].AssignedUserIds); Assert.Equal([officer, manager], told[1].AssignedUserIds);
        Assert.All(told, item => { Assert.Equal(("EhsLicence", id), (item.RelatedEntityType, item.RelatedEntityId.Value)); Assert.StartsWith("Licence Fire certificate", item.Message); Assert.DoesNotContain("Test Person", item.Message); });
    }

    [Fact]
    public async Task The_company_decides_how_early_and_a_new_person_is_told_too()
    {
        var officer = await ehs.Person([.. LicenceKeys, PermissionKeys.CanEditEhsRules]); var next = await ehs.Person(SeeLicences); var id = await ehs.Licence(officer, null, (-300, 30));
        Assert.True((await ehs.Setup(officer).UpdateRules(new() { RepeatOverdueDays = 7, WarnLicenceDaysBefore = 29 }, officer)).IsSuccess);
        Assert.Equal(0, await ehs.Reminders().RemindLicences(DateTime.UtcNow)); Assert.Equal(1, await ehs.Reminders().RemindLicences(DateTime.UtcNow.AddDays(1))); Assert.Equal(EhsLicenceStatus.Valid, (await ReadLicence(id)).Status);
        Good(await ehs.Licences(officer).Save(id, new() { Name = "Fire", ResponsibleId = next }, officer));
        Assert.Equal(1, await ehs.Reminders().RemindLicences(DateTime.UtcNow.AddDays(1)));
    }

    [Fact]
    public async Task A_check_is_reminded_before_and_after_its_day_and_a_new_check_starts_afresh()
    {
        var officer = await Officer(); var id = await ehs.Regulation(officer, EhsAssessmentResult.Met, 20); await ehs.Regulation(officer);
        Task<int> Run(int day) => ehs.Reminders().RemindChecks(DateTime.UtcNow.Date.AddDays(day).AddHours(1));
        Assert.Equal(0, await Run(5)); Assert.Equal(1, await Run(6)); Assert.Equal(0, await Run(20)); Assert.Equal(1, await Run(21)); Assert.Equal(0, await Run(22));
        Good(await ehs.Regulations(officer).Assess(id, Check(next: 60), officer)); Assert.Equal(0, await Run(45)); Assert.Equal(1, await Run(46));
        await using var db = ehs.Db();
        Assert.Equal(["Due", "Overdue", "Due"], (await db.Set<AlertDispatchRequest>().Where(item => item.Type == NotificationType.EhsRegulationCheckDue).OrderBy(item => item.CreatedAt).ToListAsync()).Select(item => item.RelatedEntityStatus));
    }

    [Fact]
    public async Task What_ended_is_not_reminded_and_neither_are_its_actions()
    {
        var officer = await Officer(); var regulation = await ehs.Regulation(officer, EhsAssessmentResult.Met, -5); var licence = await ehs.Licence(officer, null, (-300, -5));
        await ehs.ComplianceAction(regulation, null, officer, days: -5); await ehs.ComplianceAction(null, licence, officer, days: -5);
        await using (var db = ehs.Db()) { await db.EhsActions.ForEachAsync(item => item.CreatedAt = DateTime.UtcNow.AddDays(-30)); await db.SaveChangesAsync(); }
        async Task<int[]> Run(int day) => [await ehs.Reminders().RemindChecks(DateTime.UtcNow.AddDays(day)), await ehs.Reminders().RemindLicences(DateTime.UtcNow.AddDays(day)), await ehs.Reminders().RemindActions(DateTime.UtcNow.AddDays(day))];
        Same([1, 1, 2], await Run(0));
        Good(await ehs.Regulations(officer).End(regulation, new() { Reason = "Gone" }, officer)); Good(await ehs.Licences(officer).End(licence, new() { Reason = "Gone" }, officer));
        Same([0, 0, 0], await Run(30));
    }

    [Fact]
    public async Task Files_open_only_for_people_who_see_the_record_and_those_of_checks_and_terms_are_kept()
    {
        var officer = await Officer(); var regulation = await ehs.Regulation(officer); var licence = await ehs.Licence(officer);
        var check = Good(await ehs.Regulations(officer).Assess(regulation, Check(), officer)); var term = Good(await ehs.Licences(officer).AddTerm(licence, Term(0, 9), officer));
        async Task<Guid> Add(EhsFileOwner owner, Guid record) => Good(await ehs.Files(officer).Add(owner, record, EhsFixture.File(), false, officer)).Id;
        var files = new[] { await Add(EhsFileOwner.Regulation, regulation), await Add(EhsFileOwner.Assessment, check), await Add(EhsFileOwner.LicenceTerm, term) };
        async Task<bool[]> Opens(params string[] keys) { var person = await ehs.Person(keys); var opened = new List<bool>(); foreach (var file in files) opened.Add((await ehs.Files(person).Open(file, person)).IsSuccess); return [.. opened]; }
        Same([true, true, false], await Opens([.. FileKeys, SeeRegulations])); Same([false, false, true], await Opens([.. FileKeys, SeeLicences]));
        Same([false, false, false], await Opens(FileKeys)); Same([false, false, false], await Opens(SeeRegulations, SeeLicences));
        // Without a sign-in there is no person, and the address itself asks for one.
        Assert.False((await ehs.Files(Guid.Empty).Open(files[0], Guid.Empty)).IsSuccess); Assert.NotNull(typeof(EhsController).GetMethod("GetEhsFile")!.GetCustomAttribute<AuthorizeAttribute>());

        var shown = Good(await ehs.Compliance(officer).Regulation(regulation, officer));
        Assert.Equal((files[0], files[1], true), (Assert.Single(shown.Files).Id, Assert.Single(shown.Assessments.Single().Files).Id, shown.Assessments.Single().MayAddFiles));
        Assert.Empty((await Read(regulation)).Files); Assert.Equal(files[2], Assert.Single(Good(await ehs.Compliance(officer).Licence(licence, officer)).Terms.Single().Files).Id);

        async Task<string> Try(Guid person, EhsFileOwner owner, Guid record) => Code(await ehs.Files(person).Add(owner, record, EhsFixture.File(), false, person));
        var reader = await ehs.Person([.. FileKeys, SeeRegulations, SeeLicences]); var stranger = await ehs.Person([.. FileKeys, .. ActionKeys]); var colleague = await Officer();
        foreach (var (owner, record) in new[] { (EhsFileOwner.Regulation, regulation), (EhsFileOwner.Assessment, check), (EhsFileOwner.LicenceTerm, term) }) { Assert.Equal("Ehs.Permission", await Try(reader, owner, record)); Assert.Equal("Ehs.Record", await Try(stranger, owner, record)); }
        Assert.Equal("Ehs.Locked", await Try(colleague, EhsFileOwner.Assessment, check)); Assert.Equal("", await Try(colleague, EhsFileOwner.LicenceTerm, term));

        Assert.Equal("Ehs.Kept", Code(await ehs.Files(officer).Remove(files[1], officer))); Assert.Equal("Ehs.Kept", Code(await ehs.Files(officer).Remove(files[2], officer))); Good(await ehs.Files(officer).Remove(files[0], officer));
        Good(await ehs.Regulations(officer).Assess(regulation, Check(version: 1), officer)); Assert.Equal("Ehs.Locked", await Try(officer, EhsFileOwner.Assessment, check));
        Good(await ehs.Licences(officer).Withdraw(licence, term, new() { Reason = "Wrong", Version = 1 }, officer)); Assert.Equal("Ehs.Locked", await Try(officer, EhsFileOwner.LicenceTerm, term));
    }

    [Fact]
    public async Task Lists_are_filtered_and_the_licence_that_ends_first_comes_first()
    {
        var officer = await Officer(); var site = await ehs.Site(); var regulation = await ehs.Regulation(officer);
        var late = await ehs.Licence(officer, regulation, (-5, 300)); var over = await ehs.Licence(officer, null, (-300, -5)); var soon = await ehs.Licence(officer, null, (-300, 20)); var none = await ehs.Licence(officer);
        async Task<Guid[]> Of(EhsLicenceQuery query) => Good(await ehs.Compliance(officer).Licences(query, officer)).Data.Select(item => item.Id).ToArray();
        Assert.Equal([over, soon, late, none], await Of(new())); Assert.Equal([soon], await Of(new() { Status = EhsLicenceStatus.EndsSoon })); Assert.Equal([late], await Of(new() { RegulationId = regulation }));
        Assert.Equal([soon], await Of(new() { Page = 2, PageSize = 1 })); Assert.Equal(3, (await Of(new() { Search = "doc-1" })).Length);
        await using (var db = ehs.Db()) { db.EhsLicenceSites.Add(new() { Id = Guid.NewGuid(), LicenceId = soon, SiteId = site }); await db.SaveChangesAsync(); }
        // One without a site counts everywhere.
        Assert.Equal([over, soon, late, none], await Of(new() { SiteId = site })); Assert.Equal([over, late, none], await Of(new() { SiteId = await ehs.Site() }));
        var options = Good(await ehs.Compliance(officer).LicenceOptions()); Assert.Equal(regulation, Assert.Single(options.Regulations).Id); Assert.Equal(officer, Assert.Single(options.People).Id);
    }
}
