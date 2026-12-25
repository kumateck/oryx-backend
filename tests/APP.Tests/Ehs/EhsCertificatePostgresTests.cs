using APP.Repository;
using APP.Tests.ApprovedVendorLists;
using APP.Utils;
using DOMAIN.Entities.Ehs;
using DOMAIN.Entities.StaffTraining;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace APP.Tests.Ehs;

/// <summary>Certificates on a real database: the lists as SQL, HR and EHS at the same moment, and the migration with records that were there before.</summary>
public sealed class EhsCertificatePostgresTests(EhsDatabase database) : IClassFixture<EhsDatabase>
{
    private static readonly string[] Officer = [PermissionKeys.CanViewSafetyCertificates, PermissionKeys.CanRecordSafetyCertificate, PermissionKeys.CanWithdrawSafetyCertificate, PermissionKeys.CanViewOwnEhsWork, PermissionKeys.CanAddEhsFile, PermissionKeys.CanViewEhsFile];
    private static DateTime Today => DateTime.SpecifyKind(DateTime.UtcNow.Date, DateTimeKind.Utc);
    private readonly EhsFixture ehs = new(database.Options);
    private TrainingRepository Training(Guid person) => new(ehs.Db(person), new AvlActor { Current = person });
    private async Task<Guid> Skill(bool safety = true) => (await Training(await ehs.Person([PermissionKeys.CanCreateSkill])).CreateSkill(new() { Name = $"Skill {Guid.NewGuid():N}", IsSafetyCertificate = safety })).Value;
    private static CreateTrainingRecordsRequest Form(Guid skill, Guid person, int days = 0, int? until = null) => new() { SkillId = skill, EmployeeIds = [person], CompletedOn = Today.AddDays(days), ExpiresOn = until is { } day ? Today.AddDays(day) : null };

    [EhsPostgresFact]
    public async Task The_lists_run_with_their_files_order_and_filters()
    {
        var officer = await ehs.Person(Officer); var skill = await Skill(); var ama = await ehs.Employee("Ama"); var kofi = await ehs.Employee("Kofi"); var esi = await ehs.Employee("Esi");
        await using (var db = ehs.Db()) { (await db.Employees.SingleAsync(item => item.Id == ama)).UserId = officer; await db.SaveChangesAsync(); }
        foreach (var form in new[] { Form(skill, kofi), Form(skill, ama, -50, 3), Form(skill, ama, -90, -10), Form(skill, esi, -50, -1) }) Assert.True((await ehs.Certificates(officer).Record(form, officer)).IsSuccess);
        var listed = (await ehs.Certificates(officer).List(new() { SkillId = skill }, officer)).Value.Data.ToList();
        Assert.Equal([TrainingState.EndingSoon, TrainingState.Expired, TrainingState.Current, TrainingState.Replaced], listed.Select(item => item.State));
        Assert.True((await ehs.Files(officer).Add(EhsFileOwner.TrainingRecord, listed[0].Id, EhsFixture.File(), false, officer)).IsSuccess);
        var first = Assert.Single((await ehs.Certificates(officer).List(new() { SkillId = skill, State = TrainingState.EndingSoon, SearchQuery = "ama" }, officer)).Value.Data);
        Assert.Equal("photo.jpg", Assert.Single(first.Files).Name); Assert.Equal(2, (await ehs.Certificates(officer).Own(officer)).Value.Count(item => item.SkillId == skill));
        Assert.Equal(4, (await Training(officer).GetRecords(1, 20, null, skill, null, null)).Value.TotalRecordCount);
        Assert.True((await ehs.Certificates(officer).Options()).IsSuccess);
    }

    [EhsPostgresFact]
    public async Task HR_and_EHS_recording_the_same_certificate_at_once_make_one()
    {
        var officer = await ehs.Person(Officer); var skill = await Skill(); var ama = await ehs.Employee("Ama");
        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(place => place % 2 == 0 ? ehs.Certificates(officer).Record(Form(skill, ama), officer) : Training(officer).CreateRecords(Form(skill, ama))));
        var made = Assert.Single(results, item => item.IsSuccess); Assert.All(results.Where(item => item.IsFailure), item => Assert.Equal("TrainingRecord.Exists", item.Error.Code));
        var record = Assert.Single(made.Value);
        var withdrawn = await Task.WhenAll(Enumerable.Range(0, 6).Select(async place => place % 2 == 0 ? (await ehs.Certificates(officer).Withdraw(record, new() { Reason = "Wrong" }, officer)).IsSuccess : (await Training(officer).WithdrawRecord(record, new() { Reason = "Wrong" })).IsSuccess));
        Assert.Single(withdrawn, item => item);
    }

    [EhsPostgresFact]
    public async Task Nothing_is_recorded_as_a_certificate_once_the_mark_is_gone()
    {
        var officer = await ehs.Person(Officer); var skill = await Skill(); await using var db = ehs.Db(); var name = (await db.Skills.SingleAsync(item => item.Id == skill)).Name;
        // HR holds the lock with an unfinished change; the EHS team waits for it and then finds no such certificate.
        await using var hr = ehs.Db(); await using var transaction = await hr.Database.BeginTransactionAsync();
        await APP.Services.Ehs.EhsWork.Lock(hr, APP.Services.Training.TrainingRecords.LockOf(skill));
        await hr.Skills.Where(item => item.Id == skill).ExecuteUpdateAsync(set => set.SetProperty(item => item.IsSafetyCertificate, false));
        var recording = ehs.Certificates(officer).Record(Form(skill, await ehs.Employee("Ama")), officer);
        await Task.Delay(500); Assert.False(recording.IsCompleted);
        await transaction.CommitAsync();
        Assert.Equal("Skill.NotFound", (await recording).Error.Code); Assert.NotEmpty(name);
    }

    [EhsPostgresFact]
    public async Task The_database_refuses_a_file_with_two_owners()
    {
        var officer = await ehs.Person(Officer); var skill = await Skill(); var record = Assert.Single((await ehs.Certificates(officer).Record(Form(skill, await ehs.Employee("Ama")), officer)).Value); var report = await ehs.Report(officer);
        await using var db = ehs.Db(); db.EhsFiles.Add(new() { Id = Guid.NewGuid(), Name = "x.jpg", ReportId = report, TrainingRecordId = record });
        Assert.Equal("23514", ((Npgsql.PostgresException)(await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync())).InnerException!).SqlState);
    }
}

/// <summary>The certificate migration on a database where skills, training records and EHS files are in use.</summary>
public sealed class EhsCertificateMigrationTests(EhsDatabase database) : IClassFixture<EhsDatabase>
{
    [EhsPostgresFact]
    public async Task Training_that_was_there_stays_valid_and_belongs_to_HR_alone()
    {
        var ehs = new EhsFixture(database.Options); var officer = await ehs.Person(PermissionKeys.CanViewSafetyCertificates, PermissionKeys.CanAddEhsFile, PermissionKeys.CanViewEhsFile); var ama = await ehs.Employee("Ama"); var report = await ehs.Report(officer);
        await using var db = database.Open(); var skill = new Skill { Id = Guid.NewGuid(), Name = "Dispensing", ValidMonths = 12 };
        db.AddRange(skill, new TrainingRecord { Id = Guid.NewGuid(), EmployeeId = ama, SkillId = skill.Id, CompletedOn = DateTime.UtcNow.Date.ToUniversalTime(), Trainer = "Kofi" }, new EhsFile { Id = Guid.NewGuid(), Name = "photo.jpg", ReportId = report });
        await db.SaveChangesAsync(); db.ChangeTracker.Clear();
        await EhsDatabase.Migrate(db, up: false, "_AddEhsCertificates"); await EhsDatabase.Migrate(db, up: true, "_AddEhsCertificates");
        var stored = await db.Skills.SingleAsync(); Assert.Equal((false, null, 12), (stored.IsSafetyCertificate, stored.UsuallyIssuedBy, stored.ValidMonths));
        var record = await db.TrainingRecords.SingleAsync(); Assert.Equal(("Kofi", null, null), (record.Trainer, record.DocumentNumber, record.IssuedBy)); Assert.Equal(report, (await db.EhsFiles.SingleAsync()).ReportId);
        Assert.Empty((await ehs.Certificates(officer).List(new(), officer)).Value.Data);
        // No role gets a new key.
        Assert.False(await db.RoleClaims.AnyAsync(item => item.RoleId == EhsDatabase.Role && item.ClaimValue.Contains("Certificate")));
    }
}
