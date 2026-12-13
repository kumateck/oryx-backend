using DOMAIN.Entities.Alerts;
using DOMAIN.Entities.Notifications;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace APP.Services.NotificationService;

/// <summary>Every active rule contributes recipients; overlapping rules do not tell a person twice on one channel.</summary>
public class AlertProcessor(ApplicationDbContext context, UserManager<User> users, INotificationService notifications)
{
    public async Task Process(string message, NotificationType type, Guid? departmentId, List<User> assignedUsers, Guid? shipmentDocumentId, string relatedEntityType, Guid? relatedEntityId, string relatedEntityCode, string relatedEntityName, string relatedEntityStatus, string relatedEntityPriority)
    {
        var rules = await context.Alerts.AsSplitQuery().Include(alert => alert.Roles).ThenInclude(item => item.Role)
            .Include(alert => alert.Users).ThenInclude(item => item.User)
            .Where(alert => alert.NotificationType == type).ToListAsync();
        // Nobody has set this alert up, so the people it names are still told in the app. A disabled rule silences it.
        if (rules.Count == 0 && assignedUsers is { Count: > 0 }) rules = [new Alert { AlertTypes = [AlertType.InApp] }];

        var mayReceive = await new AlertDepartments(context).Audience(departmentId, relatedEntityType, relatedEntityId);
        // Each person is told once per channel, at the earliest time any of their rules allows.
        var channels = new Dictionary<AlertType, Dictionary<Guid, TimeSpan>>();
        foreach (var rule in rules.Where(rule => !rule.IsDisabled))
        {
            var recipients = new List<User>();
            foreach (var role in rule.Roles)
            {
                if (string.IsNullOrWhiteSpace(role.Role?.Name)) continue;
                recipients.AddRange(await users.GetUsersInRoleAsync(role.Role.Name));
            }
            recipients.AddRange(rule.Users.Select(item => item.User).Where(user => user != null));
            recipients = recipients.Where(mayReceive).ToList();
            // Explicit assignees are a separate, trusted business audience, preserved from the producer.
            recipients.AddRange(assignedUsers ?? []);
            foreach (var channel in rule.AlertTypes.Distinct())
            {
                if (!channels.TryGetValue(channel, out var audience)) channels[channel] = audience = [];
                foreach (var recipient in recipients.Where(user => !user.IsDisabled && user.DeletedAt == null))
                    if (!audience.TryGetValue(recipient.Id, out var delay) || rule.TimeFrame < delay) audience[recipient.Id] = rule.TimeFrame;
            }
        }
        var now = DateTime.UtcNow;
        foreach (var (channel, audience) in channels)
        foreach (var group in audience.GroupBy(item => item.Value, item => item.Key))
        {
            await notifications.SendNotification(new NotificationDto {
                Message = message, Type = type, SentAt = now + group.Key, ShipmentDocumentId = shipmentDocumentId, RelatedEntityType = relatedEntityType, RelatedEntityId = relatedEntityId, RelatedEntityCode = relatedEntityCode, RelatedEntityName = relatedEntityName, RelatedEntityStatus = relatedEntityStatus, RelatedEntityPriority = relatedEntityPriority,
                Recipients = group.Select(id => new UserDto { Id = id }).ToList(),
            }, [channel]);
        }
    }
}
