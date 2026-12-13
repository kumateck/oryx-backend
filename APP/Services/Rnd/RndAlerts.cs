using APP.Services.Authorization;
using APP.Services.NotificationService;
using DOMAIN.Entities.Notifications;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;

namespace APP.Services.Rnd;

/// <summary>
/// Tells the next person that R&amp;D work is waiting for them. Each alert is queued in the caller's own save, so it is sent only
/// if the change itself is kept.
/// </summary>
internal static class RndAlerts
{
    /// <summary>Tells everyone who holds the key for the next task, except the person who has just acted.</summary>
    internal static async Task Ask(ApplicationDbContext context, NotificationType type, string key, Guid senderId, string message)
    {
        var holders = await PermissionHolders.Query(context, [key]).IgnoreAutoIncludes().Where(user => user.Id != senderId).Select(user => user.Id).ToListAsync();
        Send(context, type, holders, message);
    }

    /// <summary>Tells one person what became of their request. Nobody is told about their own action.</summary>
    internal static void Tell(ApplicationDbContext context, Guid? personId, Guid senderId, string message)
    {
        if (personId is { } person && person != senderId) Send(context, NotificationType.RndWorkAnswered, [person], message);
    }

    private static void Send(ApplicationDbContext context, NotificationType type, List<Guid> people, string message)
    {
        if (people.Count > 0) new AlertRequestStager(context).Stage(message, type, users: people.Select(id => new User { Id = id }).ToList());
    }
}
