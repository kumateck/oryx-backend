using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using APP.Services.Authorization;
using DOMAIN.Entities.RndProjects;
using DOMAIN.Entities.RndTrialBatches;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Rnd;

/// <summary>JSON as it is stored and signed. Enums are written as words so that an inspector can read it.</summary>
internal static class RndJson
{
    private static readonly JsonSerializerOptions Options = new()
    {
        Converters = { new JsonStringEnumConverter() }, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    internal static string Write<T>(T value) => JsonSerializer.Serialize(value, Options);
    internal static T Read<T>(string json) => string.IsNullOrEmpty(json) ? default : JsonSerializer.Deserialize<T>(json, Options);
    internal static string Hash(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}

/// <summary>Adds the event and signature rows every R&amp;D change leaves behind.</summary>
internal static class RndLedger
{
    internal static RndEvent Event(Guid projectId, User actor, DateTime now, RndAction action, string detail, string reason) => new()
    {
        Id = Guid.NewGuid(), RndProjectId = projectId, Action = action, Detail = detail.Clip(), Reason = reason,
        ActorId = actor.Id, ActorName = RndPeople.Name(actor), OccurredAt = now,
    };

    /// <summary>The caller has already proved the password. Keeps a copy of what was signed, with its fingerprint.</summary>
    internal static RndSignature Signature(Guid projectId, User actor, DateTime now, string record, RndSignatureMeaning meaning, object content)
    {
        var signed = RndJson.Write(new { Record = record, Meaning = meaning, Signer = RndPeople.Name(actor), SignerId = actor.Id, SignedAt = now, Content = content });
        return new RndSignature
        {
            Id = Guid.NewGuid(), RndProjectId = projectId, Meaning = meaning, SignedById = actor.Id, SignerName = RndPeople.Name(actor),
            SignedAt = now, SignedContent = signed, ContentHash = RndJson.Hash(signed),
        };
    }

    internal static async Task<List<RndSignatureDto>> Read(ApplicationDbContext context, IReadOnlyCollection<RndSignature> rows)
    {
        var images = await APP.Services.Reviews.DocumentSigners.Images(context, rows.Select(item => item.SignedById).Distinct().ToList());
        return rows.OrderBy(item => item.SignedAt).Select(item => new RndSignatureDto
        {
            Id = item.Id, RndTestRequestId = item.RndTestRequestId, Meaning = item.Meaning, SignerName = item.SignerName,
            Signature = images.GetValueOrDefault(item.SignedById), SignedAt = item.SignedAt,
        }).ToList();
    }

    internal static List<RndEventDto> Read(IEnumerable<RndEvent> rows) => rows.OrderBy(item => item.OccurredAt).Select(item => new RndEventDto
    {
        Id = item.Id, RndTrialStageId = item.RndTrialStageId, RndTestRequestId = item.RndTestRequestId, Action = item.Action, Detail = item.Detail,
        Reason = item.Reason, ActorName = item.ActorName, OccurredAt = item.OccurredAt,
    }).ToList();

    internal static async Task<(List<RndSignatureDto> Signatures, List<RndEventDto> Events)> For(ApplicationDbContext context, RndSubject subject, Guid id) =>
        (await Read(context, await context.RndSignatures.AsNoTracking().Where(item => item.Subject == subject && item.SubjectId == id).ToListAsync()),
            Read(await context.RndEvents.AsNoTracking().Where(item => item.Subject == subject && item.SubjectId == id).ToListAsync()));
}

/// <summary>
/// One change to a project or to a record below it, other than a running trial. The project row is locked first, then the
/// permission is read, so changes to one project are taken in turn. Everything is saved together or not at all.
/// </summary>
internal sealed class RndWork(ApplicationDbContext context, RndProject project, User actor)
{
    internal RndProject Project { get; } = project;
    internal User Actor { get; } = actor;
    internal DateTime Now { get; } = DateTime.UtcNow;

    internal static async Task<Result<T>> Run<T>(ApplicationDbContext context, Guid? projectId, Guid userId, string permission, Func<RndWork, Task<Result<T>>> change)
    {
        await using var transaction = context.Database.IsRelational() && context.Database.CurrentTransaction is null ? await context.Database.BeginTransactionAsync() : null;
        var locked = context.Database.IsRelational()
            ? context.RndProjects.FromSqlInterpolated($"""SELECT * FROM "RndProjects" WHERE "Id" = {projectId} FOR UPDATE""")
            : context.RndProjects.AsQueryable();
        var project = await locked.SingleOrDefaultAsync(item => item.Id == projectId && item.DeletedAt == null);
        if (!(await CurrentPermissionSet.Load(context, userId)).Contains(permission)) return RndErrors.NotAllowed;
        if (project is null) return RndErrors.NotFound;

        var result = await change(new RndWork(context, project, await context.Users.SingleAsync(item => item.Id == userId)));
        if (result.IsFailure)
        {
            // Nothing half-done may be saved by a later call on the same context.
            context.ChangeTracker.Clear();
            return result;
        }
        await context.SaveChangesAsync();
        if (transaction is not null) await transaction.CommitAsync();
        return result;
    }

    internal static async Task<Result> Run(ApplicationDbContext context, Guid? projectId, Guid userId, string permission, Func<RndWork, Task<Error>> change)
    {
        var result = await Run(context, projectId, userId, permission, async work =>
            await change(work) is { } refused ? Result.Failure<bool>(refused) : Result.Success(true));
        return result.IsFailure ? Result.Failure(result.Errors) : Result.Success();
    }

    internal void Log(RndAction action, RndSubject subject, Guid? subjectId, string detail, string reason = null, Guid? trialId = null)
    {
        var row = RndLedger.Event(Project.Id, Actor, Now, action, detail, reason);
        (row.Subject, row.SubjectId, row.RndTrialBatchId) = (subject, subjectId, trialId);
        context.RndEvents.Add(row);
    }

    internal void Sign(RndSignatureMeaning meaning, RndSubject subject, Guid subjectId, string record, object content, Guid? trialId = null)
    {
        var row = RndLedger.Signature(Project.Id, Actor, Now, record, meaning, content);
        (row.Subject, row.SubjectId, row.RndTrialBatchId) = (subject, subjectId, trialId);
        context.RndSignatures.Add(row);
    }

    internal bool IsActive => Project.Approved && Project.Status is RndProjectStatus.InDevelopment or RndProjectStatus.TechnologyTransfer;

    internal Error Inactive() => IsActive ? null : RndErrors.State("Project", "The project must be approved and in development or transfer.");
}

internal static class RndErrors
{
    internal static readonly Error NotFound = Error.NotFound("Rnd.NotFound", "This R&D record was not found.");
    internal static readonly Error NotAllowed = RndTrialErrors.NotAllowed;
    internal static Error Invalid(string code, string message) => Error.Validation($"Rnd.{code}", message);
    internal static Error State(string code, string message) => Error.Conflict($"Rnd.{code}", message);
}
