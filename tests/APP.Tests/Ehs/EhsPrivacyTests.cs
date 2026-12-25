using System.IO.Compression;
using System.Text;
using API.Controllers;
using APP.Services.Ehs;
using APP.Services.ErrorLogging;
using APP.Utils;
using DOMAIN.Entities.Ehs;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using SHARED;
using Xunit;

namespace APP.Tests.Ehs;

/// <summary>Who may open and add EHS files, and that neither log keeps what an EHS record says.</summary>
public sealed class EhsPrivacyTests
{
    private static readonly string[] Own = [PermissionKeys.CanAddEhsFile, PermissionKeys.CanViewEhsFile, PermissionKeys.CanRemoveEhsFile];
    private readonly EhsFixture ehs = new();

    private Task<Guid> Person(params string[] keys) => ehs.Person([.. Own, .. keys]);

    private async Task<Guid> Added(Guid person, Guid report, bool injury = false)
    {
        var added = await ehs.Files(person).Add(EhsFileOwner.Report, report, EhsFixture.File(), injury, person);
        Assert.True(added.IsSuccess, added.IsSuccess ? "" : added.Error.Description);
        return added.Value.Id;
    }

    private async Task<bool> Opens(Guid person, Guid file)
    {
        var opened = await ehs.Files(person).Open(file, person);
        // Never "forbidden": that would say the file exists.
        if (opened.IsFailure) Assert.Equal(ErrorType.NotFound, opened.Error.Type);
        return opened.IsSuccess;
    }

    [Fact]
    public async Task A_file_opens_only_for_the_reporter_and_people_who_see_the_record()
    {
        var reporter = await Person(); var stranger = await Person(); var officer = await Person(PermissionKeys.CanViewAllIncidents);
        var otherKind = await Person(PermissionKeys.CanViewAllObservations); var noFileKey = await ehs.Person(PermissionKeys.CanViewAllIncidents);
        var file = await Added(reporter, await ehs.Report(reporter));
        Assert.True(await Opens(reporter, file));
        Assert.True(await Opens(officer, file));
        Assert.False(await Opens(stranger, file));
        Assert.False(await Opens(otherKind, file));
        Assert.False(await Opens(noFileKey, file));
    }

    [Fact]
    public async Task A_photo_of_an_injury_also_needs_the_injury_permission()
    {
        var reporter = await Person(); var officer = await Person(PermissionKeys.CanViewAllIncidents); var medic = await Person(PermissionKeys.CanViewAllIncidents, PermissionKeys.CanViewInjuryDetails);
        var onlyInjuries = await Person(PermissionKeys.CanViewInjuryDetails);
        var file = await Added(reporter, await ehs.Report(reporter), injury: true);
        Assert.False(await Opens(officer, file));
        Assert.False(await Opens(onlyInjuries, file));
        Assert.True(await Opens(medic, file));
    }

    [Fact]
    public async Task The_reporter_does_not_see_files_the_EHS_team_added()
    {
        var reporter = await Person(); var officer = await Person(PermissionKeys.CanViewAllIncidents, PermissionKeys.CanEditIncident);
        var file = await Added(officer, await ehs.Report(reporter, status: EhsReportStatus.InProgress));
        Assert.False(await Opens(reporter, file));
    }

    [Fact]
    public async Task A_manager_sees_the_team_at_any_depth_and_nobody_else()
    {
        var director = await Person(PermissionKeys.CanViewTeamIncidents); var supervisor = await Person(PermissionKeys.CanViewTeamIncidents); var worker = await Person();
        await ehs.Manages(director, supervisor); await ehs.Manages(supervisor, worker);
        // Entered the wrong way round as well: this must not run for ever, nor make the worker's manager part of the worker's team.
        await ehs.Manages(worker, director);
        var ofWorker = await Added(worker, await ehs.Report(worker)); var ofDirector = await Added(director, await ehs.Report(director));
        Assert.True(await Opens(director, ofWorker));
        Assert.True(await Opens(supervisor, ofWorker));
        Assert.False(await Opens(worker, ofDirector));
        await using var db = ehs.Db();
        Assert.DoesNotContain(director, await EhsAccess.Below(db, director));
    }

    [Fact]
    public async Task Files_are_added_only_while_the_person_may_work_on_the_record()
    {
        var reporter = await Person(); var stranger = await Person(); var reader = await Person(PermissionKeys.CanViewAllIncidents);
        var officer = await Person(PermissionKeys.CanViewAllIncidents, PermissionKeys.CanEditIncident);
        var report = await ehs.Report(reporter);
        async Task<ErrorType?> Try(Guid person) { var added = await ehs.Files(person).Add(EhsFileOwner.Report, report, EhsFixture.File(), false, person); return added.IsSuccess ? null : added.Error.Type; }

        Assert.Equal(ErrorType.NotFound, await Try(stranger));
        Assert.Equal(ErrorType.Forbidden, await Try(reader));
        Assert.Equal(0, ehs.StoredFiles);
        Assert.Null(await Try(reporter));
        await ehs.SetStatus(report, EhsReportStatus.InProgress);
        Assert.Equal(ErrorType.Conflict, await Try(reporter));
        Assert.Null(await Try(officer));
        foreach (var status in new[] { EhsReportStatus.AwaitingClosure, EhsReportStatus.Closed, EhsReportStatus.Cancelled })
        {
            await ehs.SetStatus(report, status);
            Assert.Equal(ErrorType.Conflict, await Try(officer));
        }
    }

    [Fact]
    public async Task The_responsible_person_adds_files_to_their_action_but_does_not_see_those_of_the_incident()
    {
        var reporter = await Person(); var worker = await Person(); var colleague = await Person();
        var report = await ehs.Report(reporter); var ofReport = await Added(reporter, report);
        var action = await ehs.Action(report, worker);
        var added = await ehs.Files(worker).Add(EhsFileOwner.Action, action, EhsFixture.File(), false, worker);
        Assert.True(await Opens(worker, added.Value.Id));
        Assert.False(await Opens(worker, ofReport));
        Assert.False(await Opens(colleague, added.Value.Id));
        Assert.Equal(ErrorType.NotFound, (await ehs.Files(colleague).Add(EhsFileOwner.Action, action, EhsFixture.File(), false, colleague)).Error.Type);
        var done = await ehs.Action(report, worker, EhsActionStatus.Done);
        Assert.Equal(ErrorType.Conflict, (await ehs.Files(worker).Add(EhsFileOwner.Action, done, EhsFixture.File(), false, worker)).Error.Type);
    }

    [Fact]
    public async Task A_file_is_removed_by_who_added_it_or_by_an_editor()
    {
        var reporter = await Person(); var stranger = await Person(); var reader = await Person(PermissionKeys.CanViewAllIncidents);
        var officer = await Person(PermissionKeys.CanViewAllIncidents, PermissionKeys.CanEditIncident);
        var report = await ehs.Report(reporter); var first = await Added(reporter, report); var second = await Added(reporter, report);
        async Task<ErrorType?> Remove(Guid person, Guid file) { var removed = await ehs.Files(person).Remove(file, person); return removed.IsSuccess ? null : removed.Error.Type; }

        Assert.Equal(ErrorType.NotFound, await Remove(stranger, first));
        Assert.Equal(ErrorType.Forbidden, await Remove(reader, first));
        Assert.Null(await Remove(reporter, first));
        Assert.False(await Opens(officer, first));
        Assert.Null(await Remove(officer, second));
        Assert.Equal(ErrorType.NotFound, await Remove(officer, Guid.NewGuid()));
    }

    [Fact]
    public async Task Only_known_kinds_of_file_are_taken_and_the_name_is_cleaned()
    {
        var reporter = await Person(); var report = await ehs.Report(reporter);
        Task<Result<EhsFileDto>> Send(byte[] content, string name) => ehs.Files(reporter).Add(EhsFileOwner.Report, report, EhsFixture.File(content, name), false, reporter);

        Assert.Equal(ErrorType.Validation, (await Send(Encoding.UTF8.GetBytes("<script>"), "photo.jpg")).Error.Type);
        Assert.Equal(ErrorType.Validation, (await Send([], "photo.jpg")).Error.Type);
        Assert.Equal(ErrorType.Validation, (await Send(new byte[EhsFiles.Largest + 1], "photo.jpg")).Error.Type);
        Assert.Equal(ErrorType.Validation, (await Send(Office("word/document.xml", "word/vbaProject.bin"), "letter.docx")).Error.Type);
        Assert.Equal(ErrorType.Validation, (await Send(Office("other.txt"), "letter.docx")).Error.Type);
        Assert.Equal(ErrorType.Validation, (await Send([.. "PK\u0003\u0004"u8, 1, 2], "letter.docx")).Error.Type);
        Assert.Equal("letter.docx", (await Send(Office("word/document.xml"), "letter.docx")).Value.Name);
        Assert.Equal("list.xlsx", (await Send(Office("xl/workbook.xml"), "list.exe")).Value.Name);
        Assert.Equal("photo.jpg", (await Send(EhsFixture.Photo, "C:\\secret\\photo.html")).Value.Name);
    }

    [Fact]
    public async Task The_general_file_addresses_refuse_EHS_files()
    {
        // No storage behind it: the refusal comes before anything is read.
        var files = new FileController(null!, null!);
        foreach (var bucket in new[] { EhsFile.Bucket, EhsFile.Bucket.ToUpperInvariant() })
        {
            Assert.IsType<ForbidHttpResult>(await files.GetImage(bucket, Guid.NewGuid(), "x"));
            Assert.IsType<ForbidHttpResult>(await files.GetImage(bucket, "x"));
            Assert.IsType<ForbidHttpResult>(await files.UploadFile(bucket, Guid.NewGuid(), [EhsFixture.File()]));
        }
    }

    [Theory]
    [InlineData("/api/v1/ehs/reports", true)]
    [InlineData("/api/v1/EHS/reports/1/people", true)]
    [InlineData("/api/v1/ehs/files/Report/1", true)]
    [InlineData("/api/v1/ehs", true)]
    [InlineData("/api/v1/ehs/actions/lists", true)]
    [InlineData("/api/v1/ehs/lists/items/1", false)]
    [InlineData("/api/v1/ehs/rules", false)]
    [InlineData("/api/v1/supplier", false)]
    public async Task Neither_log_keeps_what_an_EHS_record_says(string path, bool hidden)
    {
        const string body = """{"details":"Somebody broke an arm"}""";
        var kept = hidden ? ActivityLogContent.EhsBody : body;
        Assert.Equal(kept, ActivityLogContent.Body(path, "application/json", body));
        var context = new DefaultHttpContext();
        context.Request.Path = path; context.Request.ContentType = "application/json"; context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));
        Assert.Equal(kept, await ErrorLogRequestSnapshot.ReadBodyAsync(context.Request, 4000));
    }

    private static byte[] Office(params string[] parts)
    {
        using var file = new MemoryStream();
        using (var zip = new ZipArchive(file, ZipArchiveMode.Create, true))
            foreach (var part in parts.Append("[Content_Types].xml")) zip.CreateEntry(part);
        return file.ToArray();
    }
}
