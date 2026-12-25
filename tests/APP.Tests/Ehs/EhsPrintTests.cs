using System.Reflection;
using System.Text.Json;
using API.Controllers;
using APP.Utils;
using DOMAIN.Entities.Ehs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.EntityFrameworkCore;
using SHARED;
using Xunit;

namespace APP.Tests.Ehs;

/// <summary>Printing: who may, what is on the sheet, what is left out, and what the history says of it.</summary>
public sealed class EhsPrintTests
{
    private static readonly string[] Files = [PermissionKeys.CanAddEhsFile, PermissionKeys.CanViewEhsFile];
    private readonly EhsFixture ehs = new();

    private static string Code<T>(Result<T> result) => result.IsSuccess ? "" : result.Error.Code;
    private static (string All, string Team, string Print) KeysOf(string kind) => kind switch
    {
        "incident" => (PermissionKeys.CanViewAllIncidents, PermissionKeys.CanViewTeamIncidents, PermissionKeys.CanPrintIncident),
        "observation" => (PermissionKeys.CanViewAllObservations, PermissionKeys.CanViewTeamObservations, PermissionKeys.CanPrintObservation),
        "inspection" => (PermissionKeys.CanViewAllEhsInspections, PermissionKeys.CanViewTeamEhsInspections, PermissionKeys.CanPrintEhsInspection),
        _ => (PermissionKeys.CanViewAllEhsAudits, PermissionKeys.CanViewTeamEhsAudits, PermissionKeys.CanPrintEhsAudit),
    };
    private static readonly string[] Kinds = ["incident", "observation", "inspection", "audit"];
    private static string[] Everything => Kinds.Select(KeysOf).SelectMany(item => new[] { item.All, item.Team, item.Print }).ToArray();

    private Task<Guid> Record(string kind, Guid person) => kind switch
    {
        "incident" => ehs.Report(person, EhsReportKind.Incident, EhsReportStatus.InProgress), "observation" => ehs.Report(person, EhsReportKind.Observation, EhsReportStatus.InProgress),
        "inspection" => ehs.Inspection(person, EhsInspectionStatus.Submitted), _ => ehs.Audit(person, EhsInspectionStatus.Submitted),
    };

    private async Task<Result<EhsPrintDto>> Print(string kind, Guid id, Guid person, bool injuries = false)
    {
        PrintEhsRequest request = new() { WithInjuryDetails = injuries };
        static Result<EhsPrintDto> Plain<T>(Result<T> result) where T : EhsPrintDto => result.IsSuccess ? result.Value : result.Error;
        return kind switch
        {
            "incident" => Plain(await ehs.Prints(person).Report(EhsReportKind.Incident, id, request, person)), "observation" => Plain(await ehs.Prints(person).Report(EhsReportKind.Observation, id, request, person)),
            "inspection" => Plain(await ehs.Prints(person).Inspection(id, request, person)), _ => Plain(await ehs.Prints(person).Audit(id, request, person)),
        };
    }

    private async Task<List<EhsHistory>> Prints(Guid id)
    {
        await using var db = ehs.Db();
        return await db.EhsHistory.Where(item => (item.ReportId == id || item.InspectionId == id) && item.Change.StartsWith("Printed")).OrderBy(item => item.Change).ToListAsync();
    }

    public static TheoryData<string> Each => new(Kinds);

    [Theory, MemberData(nameof(Each))]
    public async Task Each_kind_needs_its_own_key_and_sight_of_the_record(string kind)
    {
        var (all, team, print) = KeysOf(kind); var owner = await ehs.Person(); var id = await Record(kind, owner);
        // Every other key of all four kinds, but not this one.
        Assert.Equal("Ehs.Permission", Code(await Print(kind, id, await ehs.Person(Everything.Where(key => key != print).ToArray()))));
        var none = await Print(kind, id, await ehs.Person([print, .. Everything.Where(key => key != all && key != team)])); Assert.Equal(ErrorType.NotFound, none.Error.Type);
        var manager = await ehs.Person(print, team); Assert.Equal(ErrorType.NotFound, (await Print(kind, id, manager)).Error.Type);
        // The person who reported or inspected follows it on their own page, and that is not sight of the whole record.
        Assert.Empty(await Prints(id));
        await ehs.Manages(manager, owner); Assert.Equal("", Code(await Print(kind, id, manager))); Assert.Equal("", Code(await Print(kind, id, await ehs.Person(print, all))));
        Assert.Equal(2, (await Prints(id)).Count);
    }

    [Theory, MemberData(nameof(Each))]
    public async Task The_address_of_one_kind_does_not_print_another(string kind)
    {
        var person = await ehs.Person(Everything); var id = await Record(kind, person);
        foreach (var other in Kinds.Where(item => item != kind)) Assert.Equal(ErrorType.NotFound, (await Print(other, id, person)).Error.Type);
        Assert.Empty(await Prints(id));
    }

    [Theory, MemberData(nameof(Each))]
    public async Task Injury_details_are_refused_without_their_key_and_nothing_is_recorded(string kind)
    {
        var (all, _, print) = KeysOf(kind); var person = await ehs.Person(all, print); var id = await Record(kind, person);
        var refused = await Print(kind, id, person, true);
        Assert.Equal(("Ehs.Permission", ErrorType.Forbidden), (refused.Error.Code, refused.Error.Type)); Assert.Empty(await Prints(id));
    }

    [Theory, MemberData(nameof(Each))]
    public async Task A_print_is_one_line_and_only_people_who_see_injuries_read_that_they_were_in_it(string kind)
    {
        var (all, _, print) = KeysOf(kind); var medic = await ehs.Person(all, print, PermissionKeys.CanViewInjuryDetails); var officer = await ehs.Person(all); var id = await Record(kind, officer);
        async Task<List<EhsHistoryDto>> History(Guid person) => (kind switch
        {
            "incident" => await ehs.Views(person).History(EhsReportKind.Incident, id, person), "observation" => await ehs.Views(person).History(EhsReportKind.Observation, id, person),
            _ => await ehs.InspectionViews(person).History(id, person, kind == "audit" ? EhsInspectionKind.Audit : EhsInspectionKind.Inspection),
        }).Value;
        var sheet = (await Print(kind, id, medic)).Value; Assert.False(sheet.WithInjuryDetails);
        var line = Assert.Single(await Prints(id)); Assert.Equal(("Printed", false, medic, (Guid?)null), (line.Change, line.Private, line.CreatedById, line.PartId)); Assert.InRange(line.CreatedAt, DateTime.UtcNow.AddMinutes(-1), DateTime.UtcNow.AddMinutes(1));
        Assert.True((await Print(kind, id, medic, true)).Value.WithInjuryDetails);
        Assert.Equal([("Printed", false), ("Printed", false), ("Printed with injury details", true)], (await Prints(id)).Select(item => (item.Change, item.Private)));
        Assert.Equal(["Printed", "Printed"], (await History(officer)).Select(item => item.Change)); Assert.Equal(3, (await History(medic)).Count);
    }

    [Fact]
    public async Task An_open_form_can_still_be_saved_after_a_print_and_a_closed_record_can_be_printed()
    {
        var person = await ehs.Person([.. Everything, PermissionKeys.CanEditIncident, PermissionKeys.CanCreateEhsFinding]); var id = await ehs.Report(person, status: EhsReportStatus.InProgress); var type = await ehs.Choice(EhsListKind.FindingType, "Unsafe");
        var read = (await ehs.Views(person).Get(EhsReportKind.Incident, id, person)).Value;
        await Print("incident", id, person); Assert.Equal(read.Version, (await ehs.Views(person).Get(EhsReportKind.Incident, id, person)).Value.Version);
        Assert.Equal("", Code(await ehs.Findings(person).Add(new() { ReportId = id, Title = "A", Description = "B", TypeId = type, Version = read.Version }, person)));
        foreach (var status in Enum.GetValues<EhsReportStatus>()) { await ehs.SetStatus(id, status); Assert.Equal("", Code(await Print("incident", id, person))); }
        await using var db = ehs.Db(); Assert.Equal((EhsReportStatus.Cancelled, read.Version + 1), ((await db.EhsReports.SingleAsync(item => item.Id == id)).Status, (await db.EhsReports.SingleAsync(item => item.Id == id)).Version));
    }

    /// <summary>Puts a hidden word in every place that can hold an injury, and an open word beside each.</summary>
    private async Task<(Guid Id, string[] Hidden, string[] Open)> Filled(Guid person)
    {
        var id = await ehs.Report(person, status: EhsReportStatus.InProgress); var type = await ehs.Choice(EhsListKind.FindingType, "Unsafe"); var injury = await ehs.Choice(EhsListKind.InjuryType, "SecretBurn"); var employee = await ehs.Employee("SecretFirst", "SecretLast");
        await using var db = ehs.Db(person);
        var report = await db.EhsReports.SingleAsync(item => item.Id == id); (report.SomebodyHurt, report.Details, report.RootCause) = (true, "OpenDetails", "OpenCause");
        var hurt = new EhsPerson { Id = Guid.NewGuid(), ReportId = id, EmployeeId = employee, Role = EhsPersonRole.Involved, Fatal = true }; hurt.Injuries.Add(new() { Id = Guid.NewGuid(), InjuryTypeId = injury });
        var visitor = new EhsPerson { Id = Guid.NewGuid(), ReportId = id, Name = "SecretVisitor", Company = "SecretCompany", Role = EhsPersonRole.Involved };
        var witness = new EhsPerson { Id = Guid.NewGuid(), ReportId = id, Name = "OpenWitness", Role = EhsPersonRole.Witness };
        var finding = new EhsFinding { Id = Guid.NewGuid(), ReportId = id, Title = "OpenFinding", Description = "Wet floor", TypeId = type };
        var action = new EhsAction { Id = Guid.NewGuid(), Number = "ACT-1", ReportId = id, FindingId = finding.Id, Title = "OpenAction", Description = "Dry it", ResponsibleId = person, DueDate = DateTime.UtcNow.Date.AddDays(-2) };
        var comment = new EhsComment { Id = Guid.NewGuid(), ActionId = action.Id, Text = "SecretComment" };
        db.AddRange(hurt, visitor, witness, finding, action, comment);
        EhsFile File(string name, bool hidden, Action<EhsFile> on) { var file = new EhsFile { Id = Guid.NewGuid(), Name = name, ContentType = "image/jpeg", ShowsInjury = hidden }; on(file); return file; }
        db.AddRange(File("SecretReport.jpg", true, file => file.ReportId = id), File("OpenReport.jpg", false, file => file.ReportId = id), File("SecretFinding.jpg", true, file => file.FindingId = finding.Id), File("OpenFinding.jpg", false, file => file.FindingId = finding.Id),
            File("SecretAction.jpg", true, file => file.ActionId = action.Id), File("OpenAction.jpg", false, file => { file.ActionId = action.Id; file.CommentId = comment.Id; }));
        db.EhsHistory.Add(new EhsHistory { Id = Guid.NewGuid(), ReportId = id, Change = "Person added", NewValue = "SecretHistory", Private = true });
        await db.SaveChangesAsync();
        return (id, ["SecretBurn", "SecretFirst", "SecretLast", "SecretVisitor", "SecretCompany", "SecretReport.jpg", "SecretFinding.jpg", "SecretAction.jpg", employee.ToString(), injury.ToString()],
            ["OpenDetails", "OpenCause", "OpenWitness", "OpenFinding", "OpenAction", "OpenReport.jpg", "OpenFinding.jpg", "OpenAction.jpg", "ACT-1"]);
    }

    [Fact]
    public async Task Without_asking_nothing_about_an_injury_is_in_the_answer_and_with_asking_all_of_it()
    {
        var (all, _, print) = KeysOf("incident"); var officer = await ehs.Person([all, print, .. Files]); var medic = await ehs.Person([all, print, PermissionKeys.CanViewInjuryDetails, .. Files]); var (id, hidden, open) = await Filled(officer);
        var plain = await ehs.Prints(medic).Report(EhsReportKind.Incident, id, new(), medic); var asked = await ehs.Prints(medic).Report(EhsReportKind.Incident, id, new() { WithInjuryDetails = true }, medic);
        foreach (var sheet in new[] { plain.Value, (await ehs.Prints(officer).Report(EhsReportKind.Incident, id, new(), officer)).Value })
        {
            var text = JsonSerializer.Serialize(sheet);
            Assert.DoesNotContain("Secret", text); Assert.All(hidden, word => Assert.DoesNotContain(word, text)); Assert.All(open, word => Assert.Contains(word, text));
            Assert.True(sheet.Report.InjuryDetailsHidden); Assert.Equal("OpenWitness", Assert.Single(sheet.Report.People).Name); Assert.Equal(2, sheet.Report.InvolvedCount); Assert.DoesNotContain("\"Fatal\":true", text); Assert.DoesNotContain("\"ShowsInjury\":true", text);
        }
        // The same words as the page shows to somebody without that key, no more and no less.
        Assert.Equal(JsonSerializer.Serialize((await ehs.Views(officer).Get(EhsReportKind.Incident, id, officer)).Value), JsonSerializer.Serialize(plain.Value.Report));
        Assert.Equal(JsonSerializer.Serialize((await ehs.Findings(officer).List(id, officer)).Value), JsonSerializer.Serialize(plain.Value.Findings));
        var full = JsonSerializer.Serialize(asked.Value); Assert.All([.. hidden, .. open], word => Assert.Contains(word, full)); Assert.DoesNotContain("SecretComment", full); Assert.DoesNotContain("SecretHistory", full); Assert.False(asked.Value.Report.InjuryDetailsHidden);
        var action = Assert.Single(plain.Value.Actions); Assert.Equal((plain.Value.Findings[0].Id, true, EhsActionStatus.Open), (action.FindingId!.Value, action.Overdue, action.Status)); Assert.Equal(2, asked.Value.Actions[0].Files.Count);
    }

    [Theory] [InlineData("inspection")] [InlineData("audit")]
    public async Task Pictures_of_injuries_that_answer_a_question_are_left_out_too(string kind)
    {
        var (all, _, print) = KeysOf(kind); var medic = await ehs.Person([all, print, PermissionKeys.CanViewInjuryDetails, .. Files]); var id = await Record(kind, medic);
        await using (var db = ehs.Db(medic))
        {
            var question = await db.EhsInspectionQuestions.FirstAsync(item => item.InspectionId == id);
            foreach (var (name, hurt) in new[] { ("Secret.jpg", true), ("Open.jpg", false) })
                db.AddRange(new EhsFile { Id = Guid.NewGuid(), InspectionId = id, QuestionId = question.Id, Name = "Answer" + name, ContentType = "image/jpeg", ShowsInjury = hurt }, new EhsFile { Id = Guid.NewGuid(), InspectionId = id, Name = "Record" + name, ContentType = "image/jpeg", ShowsInjury = hurt });
            await db.SaveChangesAsync();
        }
        async Task<string> Text(bool injuries) => JsonSerializer.Serialize<object>((await Print(kind, id, medic, injuries)).Value);
        var plain = await Text(false); Assert.DoesNotContain("Secret", plain); Assert.Contains("AnswerOpen.jpg", plain); Assert.Contains("RecordOpen.jpg", plain);
        var full = await Text(true); Assert.Contains("AnswerSecret.jpg", full); Assert.Contains("RecordSecret.jpg", full);
        if (kind == "audit") { Assert.Contains("ISO 14001", plain); Assert.Contains("Waste", plain); }
    }

    [Fact]
    public async Task Without_the_file_key_the_sheet_names_no_file_and_says_so()
    {
        var officer = await ehs.Person([.. Everything, .. Files]); var (id, _, _) = await Filled(officer); var person = await ehs.Person(KeysOf("incident").All, KeysOf("incident").Print);
        var sheet = (await ehs.Prints(person).Report(EhsReportKind.Incident, id, new(), person)).Value;
        Assert.True(sheet.FilesLeftOut); Assert.DoesNotContain(".jpg", JsonSerializer.Serialize(sheet)); Assert.False((await Print("incident", id, officer)).Value.FilesLeftOut);
    }

    [Theory]
    [InlineData("PrintEhsIncident", PermissionKeys.CanPrintIncident, "Incidents")] [InlineData("PrintEhsObservation", PermissionKeys.CanPrintObservation, "Observations")]
    [InlineData("PrintEhsInspection", PermissionKeys.CanPrintEhsInspection, "EHS Inspections")] [InlineData("PrintEhsAudit", PermissionKeys.CanPrintEhsAudit, "EHS Audits")]
    public void Each_address_is_a_step_with_its_own_key(string name, string key, string submodule)
    {
        var method = typeof(EhsPrintsController).GetMethod(name)!;
        Assert.Equal(key, Assert.Single(method.GetCustomAttributes<AuthorizeAttribute>()).Policy); Assert.Empty(method.GetCustomAttributes<AllowAnonymousAttribute>());
        // Never a GET: it writes, and an answer with injuries must not stay in a cache.
        Assert.Equal(["POST"], Assert.Single(method.GetCustomAttributes<HttpMethodAttribute>()).HttpMethods);
        Assert.Equal((PermissionModules.EnvironmentHealthAndSafety, submodule), Assert.Single(PermissionUtils.GeneratePermissions(), item => item.Key == key) is var item ? (item.Module, item.SubModule) : default);
        Assert.Equal(4, typeof(EhsPrintsController).GetMethods().Count(item => item.GetCustomAttributes<HttpMethodAttribute>().Any()));
    }
}
