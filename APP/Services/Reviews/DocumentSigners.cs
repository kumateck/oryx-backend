using DOMAIN.Entities.Reviews;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;

namespace APP.Services.Reviews;

/// <summary>Somebody who acted on a document. Without a person the line stays blank.</summary>
internal sealed record SignerEntry(DocumentSignerRole Role, Guid? UserId, DateTime? At, string Name = null);

/// <summary>The people who signed a printed document, with the signature each saved in their settings.</summary>
internal static partial class DocumentSigners
{
    /// <summary>Adds names and saved signatures, and leaves out lines nobody filled. People who have left keep theirs.</summary>
    internal static async Task<List<DocumentSignerDto>> Resolve(ApplicationDbContext context, IEnumerable<SignerEntry> entries)
    {
        var rows = entries.ToList();
        return Name(await People(context, rows.Select(row => row.UserId)), rows);
    }

    private sealed record Signatory(Guid Id, string Name, string Signature);

    private static async Task<Dictionary<Guid, Signatory>> People(ApplicationDbContext context, IEnumerable<Guid?> ids)
    {
        var wanted = ids.OfType<Guid>().Distinct().ToList();
        return await context.Users.IgnoreQueryFilters().AsNoTracking().Where(user => wanted.Contains(user.Id))
            .Select(user => new Signatory(user.Id, (user.FirstName + " " + user.LastName).Trim(), user.Signature)).ToDictionaryAsync(user => user.Id);
    }

    private static List<DocumentSignerDto> Name(Dictionary<Guid, Signatory> people, IEnumerable<SignerEntry> entries) => entries.Select(row =>
    {
        var person = row.UserId is { } userId ? people.GetValueOrDefault(userId) : null;
        return new DocumentSignerDto { Role = row.Role, Name = person?.Name ?? row.Name, Signature = person?.Signature, SignedAt = row.At };
    }).Where(row => !string.IsNullOrWhiteSpace(row.Name)).ToList();

    /// <summary>The signatures these people saved, by person.</summary>
    internal static Task<Dictionary<Guid, string>> Images(ApplicationDbContext context, IReadOnlyCollection<Guid> userIds) =>
        context.Users.IgnoreQueryFilters().AsNoTracking().Where(user => userIds.Contains(user.Id) && user.Signature != null)
            .ToDictionaryAsync(user => user.Id, user => user.Signature);
}
