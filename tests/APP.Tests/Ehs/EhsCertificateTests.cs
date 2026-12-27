using System.Reflection;
using API.Authorization;
using API.Controllers;
using APP.Repository;
using APP.Services.Hr;
using APP.Services.NotificationService;
using APP.Tests.ApprovedVendorLists;
using APP.Utils;
using DOMAIN.Entities.Ehs;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.Notifications;
using DOMAIN.Entities.StaffTraining;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.EntityFrameworkCore;
using SHARED;
using Xunit;

namespace APP.Tests.Ehs;

/// <summary>Safety certificates: HR's training records, of which EHS only ever sees and changes those of marked skills.</summary>
public sealed class EhsCertificateTests
{
    private static readonly string[] Files = [PermissionKeys.CanAddEhsFile, PermissionKeys.CanViewEhsFile, PermissionKeys.CanRemoveEhsFile];
    private static readonly string[] Everything = [PermissionKeys.CanViewSafetyCertificates, PermissionKeys.CanRecordSafetyCertificate, PermissionKeys.CanWithdrawSafetyCertificate, PermissionKeys.CanViewOwnEhsWork, .. Files];
    private static readonly string[] Hr = [PermissionKeys.CanViewTrainingRecords, PermissionKeys.CanCreateTrainingRecord, PermissionKeys.CanWithdrawTrainingRecord];
    private static DateTime Today => DateTime.SpecifyKind(DateTime.UtcNow.Date, DateTimeKind.Utc);
    private readonly EhsFixture ehs = new();

    private static string Code(Result result) => result.IsSuccess ? "" : result.Error.Code;
    private TrainingRepository Training(Guid person) => new(ehs.Db(person), new AvlActor { Current = person });
    private static CreateTrainingRecordsRequest Form(Guid skill, params Guid[] people) => new() { SkillId = skill, EmployeeIds = [.. people], CompletedOn = Today };

    private async Task<Guid> Skill(bool safety = true, int? months = null, string issuedBy = null)
    {
        var made = await Training(Guid.NewGuid()).CreateSkill(new() { Name = $"Skill {Guid.NewGuid():N}", ValidMonths = months, IsSafetyCertificate = safety, UsuallyIssuedBy = issuedBy });
        Assert.True(made.IsSuccess);
        return made.Value;
    }

    private async Task<Guid> Employee(string name, Guid? user = null)
    {
        var id = await ehs.Employee(name);
        await using var db = ehs.Db();
        (await db.Employees.SingleAsync(item => item.Id == id)).UserId = user;
        await db.SaveChangesAsync();
        return id;
    }

    /// <summary>One record, made by HR.</summary>
    private async Task<Guid> Record(Guid skill, Guid employee, int days = 0, int? until = null)
    {
        var form = Form(skill, employee); form.CompletedOn = Today.AddDays(days); form.ExpiresOn = until is { } day ? Today.AddDays(day) : null;
        var made = await Training(Guid.NewGuid()).CreateRecords(form);
        Assert.True(made.IsSuccess, Code(made));
        return Assert.Single(made.Value);
    }

    private async Task<List<EhsCertificateDto>> Listed(Guid person, EhsCertificateQuery query = null)
    {
        var list = await ehs.Certificates(person).List(query ?? new(), person);
        Assert.True(list.IsSuccess, Code(list));
        return list.Value.Data.ToList();
    }

    private async Task Mark(Guid skill, bool safety)
    {
        await using var db = ehs.Db(); var stored = await db.Skills.AsNoTracking().SingleAsync(item => item.Id == skill);
        Assert.Equal("", Code(await Training(Guid.NewGuid()).UpdateSkill(skill, new() { Name = stored.Name, ValidMonths = stored.ValidMonths, IsSafetyCertificate = safety })));
    }

    [Fact]
    public async Task Each_key_allows_its_own_step_and_nothing_else()
    {
        var skill = await Skill(); var ama = await Employee("Ama"); var record = await Record(skill, ama, -10);
        async Task<string[]> Try(params string[] keys)
        {
            var person = await ehs.Person([.. keys, .. Files]); var service = ehs.Certificates(person);
            return [Code(await service.List(new(), person)), Code(await ehs.Certificates(person).Record(Form(skill, await Employee("New")), person)), Code(await ehs.Certificates(person).Withdraw(record, new() { Reason = "Wrong" }, person))];
        }
        const string refused = "Ehs.Permission", unknown = "TrainingRecord.NotFound";
        // HR's keys open nothing here, and neither does any other key.
        Assert.Equal([refused, refused, refused], await Try([.. Hr, PermissionKeys.CanViewOwnEhsWork, PermissionKeys.CanViewAllIncidents]));
        Assert.Equal(["", refused, refused], await Try(PermissionKeys.CanViewSafetyCertificates));
        Assert.Equal([refused, "", refused], await Try(PermissionKeys.CanRecordSafetyCertificate));
        // Somebody who may not see the certificate cannot withdraw it either.
        Assert.Equal([refused, refused, unknown], await Try(PermissionKeys.CanWithdrawSafetyCertificate));
        Assert.Equal(["", refused, ""], await Try(PermissionKeys.CanViewSafetyCertificates, PermissionKeys.CanWithdrawSafetyCertificate));
    }

    [Fact]
    public async Task No_EHS_key_reaches_training_that_is_not_a_safety_certificate()
    {
        var self = await ehs.Person(Everything); var hr = await ehs.Person(Hr); var skill = await Skill(safety: false); var me = await Employee("Me", self); var record = await Record(skill, me);
        var file = await ehs.Files(hr).Add(EhsFileOwner.TrainingRecord, record, EhsFixture.File(), false, hr, key: PermissionKeys.CanCreateTrainingRecord);
        Assert.Equal("", Code(file));
        async Task Hidden()
        {
            Assert.Empty(await Listed(self)); Assert.Empty(await Listed(self, new() { SkillId = skill })); Assert.Empty((await ehs.Certificates(self).Own(self)).Value);
            Assert.DoesNotContain((await ehs.Certificates(self).Options()).Value.Certificates, item => item.Id == skill);
            Assert.Equal("Skill.NotFound", Code(await ehs.Certificates(self).Record(Form(skill, await Employee("Other")), self)));
            Assert.Equal("TrainingRecord.NotFound", Code(await ehs.Certificates(self).Withdraw(record, new() { Reason = "Wrong" }, self)));
            Assert.Equal("Ehs.File", Code(await ehs.Files(self).Open(file.Value.Id, self))); Assert.Equal("Ehs.File", Code(await ehs.Files(self).Remove(file.Value.Id, self)));
            Assert.Equal("Ehs.Record", Code(await ehs.Files(self).Add(EhsFileOwner.TrainingRecord, record, EhsFixture.File(), false, self)));
        }
        await Hidden();
        await Mark(skill, true);
        Assert.Equal(record, Assert.Single(await Listed(self)).Id); Assert.Single((await ehs.Certificates(self).Own(self)).Value); Assert.Equal("", Code(await ehs.Files(self).Open(file.Value.Id, self)));
        await Mark(skill, false);
        await Hidden();
        // HR keeps all of it.
        Assert.Equal(record, Assert.Single((await Training(hr).GetRecords(1, 20, null, null, null, null)).Value.Data).Id);
        Assert.Equal("", Code(await ehs.Files(hr).Open(file.Value.Id, hr, PermissionKeys.CanViewTrainingRecords)));
    }

    [Fact]
    public async Task One_certificate_is_recorded_for_several_people_with_its_document()
    {
        var officer = await ehs.Person(Everything); var skill = await Skill(months: 12, issuedBy: " Example Academy "); var ama = await Employee("Ama"); var kofi = await Employee("Kofi");
        var kind = Assert.Single((await ehs.Certificates(officer).Options()).Value.Certificates);
        Assert.Equal((skill, 12, "Example Academy"), (kind.Id, kind.ValidMonths, kind.UsuallyIssuedBy));
        var form = Form(skill, ama, kofi, ama); form.DocumentNumber = " FA-1 "; form.IssuedBy = " Example Academy ";
        var made = await ehs.Certificates(officer).Record(form, officer);
        Assert.Equal(2, made.Value.Count);
        var listed = await Listed(officer);
        Assert.All(listed, item => Assert.Equal(("FA-1", "Example Academy", Today.AddMonths(12), TrainingState.Current, "Test Person"), (item.DocumentNumber, item.IssuedBy, item.ExpiresOn, item.State, item.RecordedBy)));
        // The same rules as for HR: nobody twice on one day, and nobody at all when one of them cannot be recorded.
        Assert.Equal("TrainingRecord.Exists", Code(await ehs.Certificates(officer).Record(Form(skill, ama, await Employee("Esi")), officer)));
        Assert.Equal(2, (await Listed(officer)).Count);
        Assert.Equal("TrainingRecord.People", Code(await ehs.Certificates(officer).Record(Form(skill), officer)));
        Assert.Equal("TrainingRecord.People", Code(await ehs.Certificates(officer).Record(Form(skill, await ehs.Employee("Gone", status: EmployeeStatus.Inactive)), officer)));
        foreach (var (change, code) in new (Action<CreateTrainingRecordsRequest>, string)[]
                 {
                     (item => item.CompletedOn = Today.AddDays(1), "TrainingRecord.CompletedOn"), (item => item.ExpiresOn = Today.AddDays(-1), "TrainingRecord.ExpiresOn"),
                     (item => item.DocumentNumber = new string('x', 101), "TrainingRecord.DocumentNumber"), (item => item.IssuedBy = new string('x', 201), "TrainingRecord.IssuedBy"),
                 })
        {
            var wrong = Form(skill, await Employee("Abena")); change(wrong);
            Assert.Equal(code, Code(await ehs.Certificates(officer).Record(wrong, officer))); Assert.Equal(code, Code(await Training(officer).CreateRecords(wrong)));
        }
    }

    [Fact]
    public async Task A_renewal_replaces_the_older_one_and_a_withdrawn_one_stays_in_the_list()
    {
        var officer = await ehs.Person(Everything); var skill = await Skill(); var worker = await ehs.Person(Everything[3..]); var ama = await Employee("Ama", worker);
        var old = await Record(skill, ama, -400, -35); var renewal = Assert.Single((await ehs.Certificates(officer).Record(Form(skill, ama), officer)).Value);
        async Task<Dictionary<Guid, TrainingState>> States() => (await Listed(officer)).ToDictionary(item => item.Id, item => item.State);
        Assert.Equal((TrainingState.Replaced, TrainingState.Current), ((await States())[old], (await States())[renewal]));
        Assert.Equal("TrainingRecord.Reason", Code(await ehs.Certificates(officer).Withdraw(renewal, new(), officer)));
        Assert.Equal("", Code(await ehs.Certificates(officer).Withdraw(renewal, new() { Reason = " Wrong person " }, officer)));
        Assert.Equal((TrainingState.Expired, TrainingState.Withdrawn), ((await States())[old], (await States())[renewal]));
        Assert.Equal("Wrong person", (await Listed(officer)).Single(item => item.Id == renewal).WithdrawnReason);
        Assert.Equal("TrainingRecord.Withdrawn", Code(await ehs.Certificates(officer).Withdraw(renewal, new() { Reason = "Again" }, officer)));
        await using var db = ehs.Db(); Assert.Equal(officer, (await db.TrainingRecords.SingleAsync(item => item.Id == renewal)).WithdrawnById);
        // The person sees only what still says something about them.
        Assert.Equal(old, Assert.Single((await ehs.Certificates(worker).Own(worker)).Value).Id);
    }

    [Fact]
    public async Task It_counts_on_its_last_day_and_not_the_day_after_and_what_ends_soon_comes_first()
    {
        var officer = await ehs.Person(Everything); var skill = await Skill();
        foreach (var (name, until) in new (string, int?)[] { ("Never", null), ("Later", 31), ("Soon", 30), ("Last day", 0), ("Over", -1) }) await Record(skill, await Employee(name), -50, until);
        var left = await Employee("Left"); await Record(skill, left, -50, 5);
        await using (var db = ehs.Db()) { (await db.Employees.SingleAsync(item => item.Id == left)).Status = EmployeeStatus.Inactive; await db.SaveChangesAsync(); }
        var listed = await Listed(officer);
        Assert.Equal([("Last day Example", TrainingState.EndingSoon, false), ("Soon Example", TrainingState.EndingSoon, false), ("Over Example", TrainingState.Expired, false), ("Later Example", TrainingState.Current, false), ("Never Example", TrainingState.Current, false),
            ("Left Example", TrainingState.EndingSoon, true)], listed.Select(item => (item.Name, item.State, item.Left)));
        Assert.Equal(["Over Example"], (await Listed(officer, new() { State = TrainingState.Expired })).Select(item => item.Name));
        Assert.Equal(["Soon Example"], (await Listed(officer, new() { SearchQuery = " soon " })).Select(item => item.Name));
        Assert.Equal(2, (await Listed(officer, new() { PageSize = 2 })).Count); Assert.Empty(await Listed(officer, new() { DepartmentId = Guid.NewGuid() }));
    }

    [Fact]
    public async Task A_certificate_file_opens_for_HR_the_EHS_team_and_the_person_only()
    {
        var officer = await ehs.Person(Everything); var worker = await ehs.Person([PermissionKeys.CanViewOwnEhsWork, .. Files]); var colleague = await ehs.Person([PermissionKeys.CanViewOwnEhsWork, .. Files]); await Employee("Colleague", colleague);
        // HR needs no key of EHS, and other EHS keys do not help.
        var hr = await ehs.Person(Hr); var incidents = await ehs.Person([PermissionKeys.CanViewAllIncidents, PermissionKeys.CanViewInjuryDetails, .. Files]);
        var skill = await Skill(); var record = Assert.Single((await ehs.Certificates(officer).Record(Form(skill, await Employee("Ama", worker)), officer)).Value);
        var added = await ehs.Files(officer).Add(EhsFileOwner.TrainingRecord, record, EhsFixture.File(name: "first aid.jpg"), true, officer);
        Assert.Equal("", Code(added)); Assert.False(added.Value.ShowsInjury);
        var byHr = await ehs.Files(hr).Add(EhsFileOwner.TrainingRecord, record, EhsFixture.File(), false, hr, key: PermissionKeys.CanCreateTrainingRecord);
        Assert.Equal("", Code(byHr));
        async Task<bool> Opens(Guid person, string key = PermissionKeys.CanViewEhsFile) { var opened = await ehs.Files(person).Open(added.Value.Id, person, key); if (opened.IsFailure) Assert.Equal(ErrorType.NotFound, opened.Error.Type); return opened.IsSuccess; }
        Assert.True(await Opens(officer)); Assert.True(await Opens(worker)); Assert.True(await Opens(hr, PermissionKeys.CanViewTrainingRecords));
        Assert.False(await Opens(colleague)); Assert.False(await Opens(incidents)); Assert.False(await Opens(Guid.Empty)); Assert.False(await Opens(officer, PermissionKeys.CanViewTrainingRecords));
        Assert.Equal(["first aid.jpg", "photo.jpg"], Assert.Single(await Listed(officer)).Files.Select(item => item.Name)); Assert.Equal(2, Assert.Single((await ehs.Certificates(worker).Own(worker)).Value).Files.Count);
        Assert.Equal(2, Assert.Single((await Training(hr).GetRecords(1, 20, null, null, null, null)).Value.Data).Files.Count);

        // It stays with the record, whoever asks; the person cannot add to it.
        foreach (var person in new[] { officer, worker }) Assert.Equal("Ehs.Certificate", Code(await ehs.Files(person).Remove(added.Value.Id, person)));
        Assert.Equal("Ehs.File", Code(await ehs.Files(colleague).Remove(added.Value.Id, colleague)));
        Assert.Equal("Ehs.Record", Code(await ehs.Files(worker).Add(EhsFileOwner.TrainingRecord, record, EhsFixture.File(), false, worker)));
        Assert.Equal("Ehs.Permission", Code(await ehs.Files(incidents).Add(EhsFileOwner.TrainingRecord, record, EhsFixture.File(), false, incidents, key: PermissionKeys.CanCreateTrainingRecord)));

        Assert.Equal("", Code(await ehs.Certificates(officer).Withdraw(record, new() { Reason = "Wrong person" }, officer)));
        Assert.False(await Opens(worker)); Assert.True(await Opens(officer)); Assert.True(await Opens(hr, PermissionKeys.CanViewTrainingRecords));
        Assert.Equal("Ehs.Locked", Code(await ehs.Files(officer).Add(EhsFileOwner.TrainingRecord, record, EhsFixture.File(), false, officer)));
        Assert.Equal("Ehs.Locked", Code(await ehs.Files(hr).Add(EhsFileOwner.TrainingRecord, record, EhsFixture.File(), false, hr, key: PermissionKeys.CanCreateTrainingRecord)));
    }

    [Fact]
    public async Task HRs_file_key_opens_nothing_but_training_and_who_recorded_it_may_add_its_document()
    {
        var hr = await ehs.Person([.. Hr, .. Files]); var reporter = await ehs.Person(Files); var report = await ehs.Report(reporter);
        var photo = (await ehs.Files(reporter).Add(EhsFileOwner.Report, report, EhsFixture.File(), false, reporter)).Value.Id;
        Assert.Equal("Ehs.File", Code(await ehs.Files(hr).Open(photo, hr, PermissionKeys.CanViewTrainingRecords)));
        Assert.Equal("Ehs.Record", Code(await ehs.Files(hr).Add(EhsFileOwner.Report, report, EhsFixture.File(), false, hr, key: PermissionKeys.CanCreateTrainingRecord)));
        var recorder = await ehs.Person([PermissionKeys.CanRecordSafetyCertificate, .. Files]); var skill = await Skill();
        var own = Assert.Single((await ehs.Certificates(recorder).Record(Form(skill, await Employee("Ama")), recorder)).Value); var others = await Record(skill, await Employee("Kofi"));
        Assert.Equal("", Code(await ehs.Files(recorder).Add(EhsFileOwner.TrainingRecord, own, EhsFixture.File(), false, recorder)));
        Assert.Equal("Ehs.Record", Code(await ehs.Files(recorder).Add(EhsFileOwner.TrainingRecord, others, EhsFixture.File(), false, recorder)));
        var viewer = await ehs.Person([PermissionKeys.CanViewSafetyCertificates, .. Files]);
        Assert.Equal("Ehs.Permission", Code(await ehs.Files(viewer).Add(EhsFileOwner.TrainingRecord, own, EhsFixture.File(), false, viewer)));
    }

    [Fact]
    public async Task HR_saves_a_skill_and_records_training_without_the_new_fields_as_before()
    {
        var hr = await ehs.Person(Hr); var skill = await Skill(issuedBy: "Example Academy");
        await using var db = ehs.Db(); var name = (await db.Skills.AsNoTracking().SingleAsync(item => item.Id == skill)).Name;
        // What an older desktop sends does not take the mark away.
        Assert.Equal("", Code(await Training(hr).UpdateSkill(skill, new() { Name = name, ValidMonths = 6 })));
        var kept = (await Training(hr).GetSkills()).Value.Single(item => item.Id == skill); Assert.Equal((true, "Example Academy", 6), (kept.IsSafetyCertificate, kept.UsuallyIssuedBy, kept.ValidMonths));
        Assert.Equal("", Code(await Training(hr).UpdateSkill(skill, new() { Name = name, IsSafetyCertificate = false, UsuallyIssuedBy = "" })));
        var option = (await Training(hr).GetSkillOptions()).Value.Single(item => item.Id == skill); Assert.Equal((false, null), (option.IsSafetyCertificate, option.UsuallyIssuedBy));
        Assert.Equal("Skill.UsuallyIssuedBy", Code(await Training(hr).UpdateSkill(skill, new() { Name = name, UsuallyIssuedBy = new string('x', 201) })));
        await Record(skill, await Employee("Ama"));
        var record = Assert.Single((await Training(hr).GetRecords(1, 20, "ama", skill, null, TrainingState.Current)).Value.Data);
        Assert.Equal((null, null, false), (record.DocumentNumber, record.IssuedBy, record.IsSafetyCertificate)); Assert.Empty(record.Files);
        Assert.Equal("", Code(await Training(hr).WithdrawRecord(record.Id, new() { Reason = "Wrong" }))); Assert.Equal("TrainingRecord.NotFound", Code(await Training(hr).WithdrawRecord(Guid.NewGuid(), new() { Reason = "Wrong" })));
    }

    [Fact]
    public async Task The_warning_goes_to_everybody_once_and_to_EHS_only_for_safety_certificates()
    {
        // Two of them have more than one reason to be told.
        var hr = await ehs.Person(Hr); var both = await ehs.Person([.. Hr, .. Everything]); var officer = await ehs.Person(Everything); var viewer = await ehs.Person(PermissionKeys.CanViewSafetyCertificates); var worker = await ehs.Person();
        await Record(await Skill(), await Employee("Officer", officer), -50, 30); await Record(await Skill(safety: false), await Employee("Worker", worker), -50, 10); await Record(await Skill(), await Employee("Later"), -50, 31);
        async Task<int> Run(int days) { await using var db = ehs.Db(); return await new HrDailyJobs(db, new AlertRequestStager(db)).RemindEndingTraining(DateTime.UtcNow.AddDays(days)); }
        Assert.Equal(2, await Run(0)); Assert.Equal(0, await Run(0));
        await using var db = ehs.Db(); var sent = await db.Set<AlertDispatchRequest>().ToListAsync();
        var certificate = Assert.Single(sent, item => item.RelatedEntityStatus == "EndingCertificate"); var training = Assert.Single(sent, item => item.RelatedEntityStatus == "Ending");
        Assert.Equal(new[] { hr, both, officer }.Order(), certificate.AssignedUserIds.Order()); Assert.Equal(new[] { hr, both, worker }.Order(), training.AssignedUserIds.Order());
        Assert.DoesNotContain(viewer, sent.SelectMany(item => item.AssignedUserIds)); Assert.All(sent, item => Assert.Equal(NotificationType.StaffTraining, item.Type));
        // The next one is told when its time comes, and the others not again.
        Assert.Equal(1, await Run(1)); Assert.Equal(0, await Run(2));
    }

    [Theory]
    [InlineData(typeof(EhsCertificatesController), "GetSafetyCertificates", PermissionKeys.CanViewSafetyCertificates)]
    [InlineData(typeof(EhsCertificatesController), "GetSafetyCertificatePeople", PermissionKeys.CanRecordSafetyCertificate)]
    [InlineData(typeof(EhsCertificatesController), "RecordSafetyCertificate", PermissionKeys.CanRecordSafetyCertificate)]
    [InlineData(typeof(EhsCertificatesController), "WithdrawSafetyCertificate", PermissionKeys.CanWithdrawSafetyCertificate)]
    [InlineData(typeof(EhsCertificatesController), "GetOwnSafetyCertificates", PermissionKeys.CanViewOwnEhsWork)]
    [InlineData(typeof(TrainingController), "AddTrainingRecordFile", PermissionKeys.CanCreateTrainingRecord)]
    [InlineData(typeof(TrainingController), "GetTrainingRecordFile", PermissionKeys.CanViewTrainingRecords)]
    public void Every_address_asks_for_its_key(Type controller, string name, string key)
    {
        var method = controller.GetMethod(name)!;
        Assert.Equal(key, method.GetCustomAttributes<AuthorizeAttribute>().Single().Policy); Assert.Empty(method.GetCustomAttributes<AllowAnonymousAttribute>());
    }

    [Fact]
    public void The_keys_are_registered_once_and_no_address_is_forgotten()
    {
        var registered = PermissionUtils.GeneratePermissions().ToList();
        foreach (var key in Everything[..3]) Assert.Equal("Safety Certificates", Assert.Single(registered, item => item.Key == key).SubModule);
        Assert.Equal([PermissionKeys.CanViewSafetyCertificates, PermissionKeys.CanRecordSafetyCertificate], typeof(EhsCertificatesController).GetMethod("GetSafetyCertificateOptions")!.GetCustomAttribute<AnyPermissionAttribute>()!.Keys);
        Assert.Equal(6, typeof(EhsCertificatesController).GetMethods().Count(item => item.GetCustomAttributes<HttpMethodAttribute>().Any()));
    }
}
