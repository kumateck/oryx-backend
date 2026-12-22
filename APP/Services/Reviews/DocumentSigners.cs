using DOMAIN.Entities.Reviews;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;

namespace APP.Services.Reviews;

/// <summary>Somebody who acted on a document. Without a person the line stays blank.</summary>
internal sealed record SignerEntry(DocumentSignerRole Role, Guid? UserId, DateTime? At, string Name = null);

/// <summary>The people who signed a printed document, with the signature each saved in their settings.</summary>
internal static class DocumentSigners
{
    /// <summary>Adds names and saved signatures, and leaves out lines nobody filled. People who have left keep theirs.</summary>
    internal static async Task<List<DocumentSignerDto>> Resolve(ApplicationDbContext context, IEnumerable<SignerEntry> entries)
    {
        var rows = entries.ToList();
        var wanted = rows.Select(row => row.UserId).OfType<Guid>().Distinct().ToList();
        var people = await context.Users.IgnoreQueryFilters().AsNoTracking().Where(user => wanted.Contains(user.Id))
            .Select(user => new { user.Id, Name = (user.FirstName + " " + user.LastName).Trim(), user.Signature }).ToDictionaryAsync(user => user.Id);
        return rows.Select(row =>
        {
            var person = row.UserId is { } userId ? people.GetValueOrDefault(userId) : null;
            return new DocumentSignerDto { Role = row.Role, Name = person?.Name ?? row.Name, Signature = person?.Signature, SignedAt = row.At };
        }).Where(row => !string.IsNullOrWhiteSpace(row.Name)).ToList();
    }

    /// <summary>The signatures these people saved, by person.</summary>
    internal static Task<Dictionary<Guid, string>> Images(ApplicationDbContext context, IReadOnlyCollection<Guid> userIds) =>
        context.Users.IgnoreQueryFilters().AsNoTracking().Where(user => userIds.Contains(user.Id) && user.Signature != null)
            .ToDictionaryAsync(user => user.Id, user => user.Signature);
}
