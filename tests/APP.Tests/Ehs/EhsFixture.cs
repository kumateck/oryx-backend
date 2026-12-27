using APP.Services.Ehs;
using APP.Services.Storage;
using APP.Tests.ApprovedVendorLists;
using APP.Utils;
using DOMAIN.Entities.Ehs;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.Permissions;
using DOMAIN.Entities.Roles;
using DOMAIN.Entities.Sites;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Tests.Ehs;

/// <summary>People with permissions, a site and records to try the EHS rules on.</summary>
internal sealed class EhsFixture
{
    internal static readonly byte[] Photo = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3];
    private readonly DbContextOptions<ApplicationDbContext> options;
    private readonly EhsStore storage = new();
    private int claim = Random.Shared.Next(1_000_000, 900_000_000);
    private int number;

    internal EhsFixture(DbContextOptions<ApplicationDbContext> options = null)
    {
        this.options = options ?? new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
    }

    internal int StoredFiles => storage.Files.Count;

    /// <summary>A new context for the person, as each request has.</summary>
    internal ApplicationDbContext Db(Guid? person = null) => new(options, new AvlActor { Current = person });
    internal EhsSetup Setup(Guid person) => new(Db(person));
    internal EhsFiles Files(Guid person) => new(Db(person), storage);
    internal EhsReports Reports(Guid person) => new(Db(person));
    internal EhsReportViews Views(Guid person) => new(Db(person));
    internal EhsFindings Findings(Guid person) => new(Db(person));
    internal EhsActions Actions(Guid person) => new(Db(person));
    internal EhsActionViews ActionViews(Guid person) => new(Db(person));
    internal EhsReminders Reminders() => new(Db());
    internal EhsChecklists Checklists(Guid person) => new(Db(person));
    internal EhsInspections Inspections(Guid person) => new(Db(person));
    internal EhsInspectionViews InspectionViews(Guid person) => new(Db(person));
    internal EhsRegulations Regulations(Guid person) => new(Db(person));
    internal EhsLicences Licences(Guid person) => new(Db(person));
    internal EhsComplianceViews Compliance(Guid person) => new(Db(person));
    internal EhsCertificates Certificates(Guid person) => new(Db(person));
    internal EhsOverview Overview(Guid person) => new(Db(person));
    internal EhsPrints Prints(Guid person) { var db = Db(person); return new(db, new(db), new(db), new(db)); }

    internal async Task<Guid> Person(params string[] keys)
    {
        await using var db = Db();
        var id = Guid.NewGuid(); var role = Guid.NewGuid();
        db.Users.Add(new User { Id = id, UserName = id.ToString(), FirstName = "Test", LastName = "Person" });
        db.Roles.Add(new Role { Id = role, Name = role.ToString(), NormalizedName = role.ToString() });
        db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = id, RoleId = role });
        await db.SaveChangesAsync();
        foreach (var key in keys)
        {
            var line = Interlocked.Increment(ref claim);
            db.RoleClaims.Add(new IdentityRoleClaim<Guid> { Id = line, RoleId = role, ClaimType = AppConstants.Permission, ClaimValue = key });
            db.PermissionTypes.Add(new PermissionType { Id = Guid.NewGuid(), RoleClaimId = line, Key = key, Type = "Access" });
        }
        await db.SaveChangesAsync();
        return id;
    }

    internal async Task Manages(Guid manager, Guid person)
    {
        await using var db = Db();
        db.Employees.Add(new Employee { Id = Guid.NewGuid(), FirstName = "Test", LastName = "Person", UserId = person, ReportingManagerId = manager });
        await db.SaveChangesAsync();
    }

    internal async Task<Guid> Site(string name = "Example site")
    {
        await using var db = Db();
        var site = new Site { Id = Guid.NewGuid(), Name = name };
        db.Sites.Add(site);
        await db.SaveChangesAsync();
        return site.Id;
    }

    internal async Task<Guid> Choice(EhsListKind kind, string name, bool active = true)
    {
        await using var db = Db();
        name = $"{name} {++number}-{Guid.NewGuid().ToString("N")[..12]}";
        var item = new EhsListItem { Id = Guid.NewGuid(), Kind = kind, Name = name, NameKey = name.ToUpperInvariant(), Order = number, Active = active };
        db.EhsListItems.Add(item);
        await db.SaveChangesAsync();
        return item.Id;
    }

    internal async Task<Guid> Employee(string first, string last = "Example", EmployeeStatus status = EmployeeStatus.Active)
    {
        await using var db = Db();
        var employee = new Employee { Id = Guid.NewGuid(), FirstName = first, LastName = last, Status = status };
        db.Employees.Add(employee);
        await db.SaveChangesAsync();
        return employee.Id;
    }

    internal async Task<Guid> Report(Guid reporter, EhsReportKind kind = EhsReportKind.Incident, EhsReportStatus status = EhsReportStatus.Reported)
    {
        await using var db = Db();
        var site = new Site { Id = Guid.NewGuid(), Name = "Example site" };
        var report = new EhsReport { Id = Guid.NewGuid(), Kind = kind, Number = $"T-{Guid.NewGuid():N}"[..20] + ++number, Title = "Example", HappenedAt = DateTime.UtcNow, SiteId = site.Id, ReportedById = reporter, Status = status };
        db.AddRange(site, report);
        await db.SaveChangesAsync();
        return report.Id;
    }

    /// <summary>A finding with everything an incident asks for.</summary>
    internal async Task<CreateEhsFindingRequest> Finding(Guid report, int version = 0) => new()
    {
        ReportId = report, Title = " No handrail ", Description = "The stairs have no handrail.", TypeId = await Choice(EhsListKind.FindingType, "Unsafe"), SiteIds = [await Site()], Criteria = "Building rules",
        Cause = "Never fitted", CauseTypeIds = [await Choice(EhsListKind.CauseType, "Equipment")], Effect = "A fall", EffectTypeIds = [await Choice(EhsListKind.EffectType, "Injury")], Version = version,
    };

    internal async Task<Guid> Currency(string name = "Cedi", string symbol = "GHS")
    {
        await using var db = Db();
        var currency = new DOMAIN.Entities.Currencies.Currency { Id = Guid.NewGuid(), Name = name, Symbol = symbol };
        db.Currencies.Add(currency);
        await db.SaveChangesAsync();
        return currency.Id;
    }

    internal async Task<Guid> Action(Guid report, Guid responsible, EhsActionStatus status = EhsActionStatus.Open)
    {
        await using var db = Db();
        var action = new EhsAction { Id = Guid.NewGuid(), Number = $"A-{Guid.NewGuid():N}"[..20], ReportId = report, Title = "Put it right", ResponsibleId = responsible, DueDate = DateTime.UtcNow, Status = status };
        db.EhsActions.Add(action);
        await db.SaveChangesAsync();
        return action.Id;
    }

    /// <summary>A checklist with one question of every kind, the first of each required.</summary>
    internal async Task<Guid> Checklist(params EhsQuestionType[] types)
    {
        await using var db = Db();
        var name = $"Checklist {Guid.NewGuid():N}";
        var checklist = new EhsChecklist { Id = Guid.NewGuid(), Name = name, NameKey = name.ToUpperInvariant() };
        if (types.Length == 0) types = [EhsQuestionType.Compliance, EhsQuestionType.ShortAnswer];
        checklist.Questions = types.Select((type, place) => new EhsChecklistQuestion
        {
            Id = Guid.NewGuid(), ChecklistId = checklist.Id, Section = "Yard", Text = $"Question {place + 1}", Type = type, Required = place == 0, Order = place + 1,
            Options = type is EhsQuestionType.SingleChoice or EhsQuestionType.Dropdown or EhsQuestionType.Checkbox ? ["Red", "Green", "Blue"] : [],
        }).ToList();
        db.EhsChecklists.Add(checklist);
        await db.SaveChangesAsync();
        return checklist.Id;
    }

    internal async Task<Guid> Inspection(Guid inspector, EhsInspectionStatus status = EhsInspectionStatus.Assigned, int days = 5, params EhsQuestionType[] types)
    {
        var checklist = await Checklist(types); var site = await Site();
        await using var db = Db();
        var questions = await db.EhsChecklistQuestions.AsNoTracking().Where(item => item.ChecklistId == checklist).ToListAsync();
        var inspection = new EhsInspection { Id = Guid.NewGuid(), Number = $"I-{Guid.NewGuid():N}"[..20], Title = "Monthly round", ChecklistId = checklist, ChecklistName = "Yard", InspectorId = inspector, DueDate = DateTime.UtcNow.Date.AddDays(days), Status = status };
        inspection.Sites.Add(new() { Id = Guid.NewGuid(), InspectionId = inspection.Id, SiteId = site });
        inspection.Questions = questions.Select(item => new EhsInspectionQuestion { Id = Guid.NewGuid(), InspectionId = inspection.Id, Section = item.Section, Text = item.Text, Type = item.Type, Options = item.Options, Required = item.Required, Order = item.Order }).ToList();
        db.EhsInspections.Add(inspection);
        await db.SaveChangesAsync();
        return inspection.Id;
    }

    /// <summary>An audit: an inspection of the other kind, with what only audits have.</summary>
    internal async Task<Guid> Audit(Guid lead, EhsInspectionStatus status = EhsInspectionStatus.Assigned, int days = 5, Guid[] team = null, EhsAuditType type = EhsAuditType.Internal, params EhsQuestionType[] types)
    {
        var id = await Inspection(lead, status, days, types);
        await using var db = Db();
        var audit = new EhsAudit { Id = Guid.NewGuid(), InspectionId = id, Type = type, Scope = "Waste", Standard = "ISO 14001", PlannedFrom = DateTime.UtcNow.Date.AddDays(Math.Min(days, 0)) };
        (await db.EhsInspections.SingleAsync(item => item.Id == id)).Kind = EhsInspectionKind.Audit;
        db.EhsAudits.Add(audit);
        db.EhsAuditMembers.AddRange((team ?? []).Select(person => new EhsAuditMember { Id = Guid.NewGuid(), AuditId = audit.Id, UserId = person }));
        await db.SaveChangesAsync();
        return id;
    }

    /// <summary>An action that follows from an inspection or audit.</summary>
    internal async Task<Guid> InspectionAction(Guid inspection, Guid responsible, EhsActionStatus status = EhsActionStatus.Open, int days = 0)
    {
        await using var db = Db();
        var action = new EhsAction { Id = Guid.NewGuid(), Number = $"A-{Guid.NewGuid():N}"[..20], InspectionId = inspection, Title = "Put it right", ResponsibleId = responsible, DueDate = DateTime.UtcNow.Date.AddDays(days), Status = status };
        db.EhsActions.Add(action);
        await db.SaveChangesAsync();
        return action.Id;
    }

    /// <summary>A regulation in force, with one check when a result is given.</summary>
    internal async Task<Guid> Regulation(Guid responsible, EhsAssessmentResult? result = null, int nextCheck = 100)
    {
        await using var db = Db();
        var reference = $"R-{Guid.NewGuid():N}"[..20].ToUpperInvariant();
        var regulation = new EhsRegulation { Id = Guid.NewGuid(), Reference = reference, ReferenceKey = reference, Title = "Fire safety act", ResponsibleId = responsible };
        if (result is { } found) regulation.Assessments.Add(new() { Id = Guid.NewGuid(), Day = DateTime.UtcNow.Date.AddDays(-200), NextCheck = DateTime.UtcNow.Date.AddDays(nextCheck), Result = found, Comment = "Example" });
        db.EhsRegulations.Add(regulation);
        await db.SaveChangesAsync();
        return regulation.Id;
    }

    /// <summary>A licence with terms, each given by its first and last day counted from today.</summary>
    internal async Task<Guid> Licence(Guid responsible, Guid? regulation = null, params (int First, int? Last)[] terms)
    {
        await using var db = Db(); var today = DateTime.UtcNow.Date;
        var licence = new EhsLicence { Id = Guid.NewGuid(), Name = $"Fire certificate {++number}", RegulationId = regulation, ResponsibleId = responsible };
        licence.Terms = terms.Select((term, place) => new EhsLicenceTerm { Id = Guid.NewGuid(), LicenceId = licence.Id, DocumentNumber = $"DOC-{place + 1}", FirstDay = today.AddDays(term.First), LastDay = term.Last is { } last ? today.AddDays(last) : null }).ToList();
        db.EhsLicences.Add(licence);
        await db.SaveChangesAsync();
        return licence.Id;
    }

    /// <summary>An action that follows from a regulation or a licence.</summary>
    internal async Task<Guid> ComplianceAction(Guid? regulation, Guid? licence, Guid responsible, EhsActionStatus status = EhsActionStatus.Open, int days = 0)
    {
        await using var db = Db();
        var action = new EhsAction { Id = Guid.NewGuid(), Number = $"A-{Guid.NewGuid():N}"[..20], RegulationId = regulation, LicenceId = licence, Title = "Collect the papers", ResponsibleId = responsible, DueDate = DateTime.UtcNow.Date.AddDays(days), Status = status };
        db.EhsActions.Add(action);
        await db.SaveChangesAsync();
        return action.Id;
    }

    internal async Task SetInspectionStatus(Guid inspection, EhsInspectionStatus status)
    {
        await using var db = Db();
        (await db.EhsInspections.SingleAsync(item => item.Id == inspection)).Status = status;
        await db.SaveChangesAsync();
    }

    internal async Task SetStatus(Guid report, EhsReportStatus status)
    {
        await using var db = Db();
        (await db.EhsReports.SingleAsync(item => item.Id == report)).Status = status;
        await db.SaveChangesAsync();
    }

    internal static IFormFile File(byte[] content = null, string name = "photo.jpg")
    {
        content ??= Photo;
        return new FormFile(new MemoryStream(content), 0, content.Length, "file", name) { Headers = new HeaderDictionary(), ContentType = "application/octet-stream" };
    }
}

/// <summary>Keeps files in memory. Every member the EHS files do not use fails the test.</summary>
internal sealed class EhsStore : IBlobStorageService
{
    internal Dictionary<string, byte[]> Files { get; } = [];

    public async Task<Result> UploadBlobAsync(string bucketName, IFormFile file, string objectName, string previousObjectName = null)
    {
        Xunit.Assert.Equal(EhsFile.Bucket, bucketName);
        using var copy = new MemoryStream(); await file.CopyToAsync(copy); Files[objectName] = copy.ToArray();
        return Result.Success();
    }

    public Task<Result<(Stream Stream, string ContentType, string Name)>> GetBlobAsync(string bucketName, string objectName) =>
        Task.FromResult(Result.Success<(Stream Stream, string ContentType, string Name)>((new MemoryStream(Files[objectName]), "", "")));

    public Result UploadBlob(string bucketName, IFormFile file, string objectName, string previousObjectName = null) => throw new NotSupportedException();
    public Task<Result<bool>> BlobExistsAsync(string bucketName, string objectName) => throw new NotSupportedException();
    public Task<Result<(Stream Stream, string ContentType, string Name)>> GetBlobAsync(string bucketName, string modelId, string reference) => throw new NotSupportedException();
    public Task<Result> UploadChunkAsync(string bucketName, IFormFile chunk, string objectName, int chunkIndex) => throw new NotSupportedException();
    public Task<Result> CombineChunksAsync(string bucketName, string objectName, int totalChunks) => throw new NotSupportedException();
}
