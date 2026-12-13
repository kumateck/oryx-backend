using APP.Repository;
using APP.Services.NotificationService;
using DOMAIN.Entities.Alerts;
using DOMAIN.Entities.Notifications;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SHARED.Services.Identity;
using Xunit;

namespace APP.Tests.Notifications;
public class NotificationStateTests
{
    private sealed class Actor : ICurrentUserService
    {
        public Guid? UserId => null;
        public Guid? DepartmentId => null;
        public string DepartmentType => "";
    }
    private static ApplicationDbContext Context() => new(new DbContextOptionsBuilder<ApplicationDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, new Actor());
    [Fact]
    public async Task List_excludes_email_and_other_users_and_preserves_sent_time()
    {
        await using var context = Context(); var user = Guid.NewGuid();
        var at = DateTime.UtcNow.AddDays(-2);
        context.Notifications.AddRange(
            new Notification { Id = Guid.NewGuid(), Message = "Mine", Recipients = [user], SentAt = at, AlertType = AlertType.InApp },
            new Notification { Id = Guid.NewGuid(), Message = "Email", Recipients = [user], AlertType = AlertType.Email },
            new Notification { Id = Guid.NewGuid(), Message = "Other user", Recipients = [Guid.NewGuid()], AlertType = AlertType.InApp });
        await context.SaveChangesAsync();
        var result = await new AlertRepository(context, null!, null!, null!).GetNotificationsForUser(user, true);
        Assert.True(result.IsSuccess); Assert.Equal(at, Assert.Single(result.Value).SentAt);
    }
    [Fact]
    public async Task Read_and_targeted_sync_are_saved_together_and_another_user_is_refused()
    {
        await using var context = Context(); var user = Guid.NewGuid();
        var item = new Notification { Id = Guid.NewGuid(), Message = "Mine", Recipients = [user], AlertType = AlertType.InApp };
        context.Notifications.Add(item); await context.SaveChangesAsync();
        var repository = new AlertRepository(context, null!, null!, null!);
        Assert.False((await repository.MarkNotificationAsRead(item.Id, Guid.NewGuid())).IsSuccess);
        Assert.Empty(context.NotificationReads); Assert.Empty(context.Set<NotificationDelivery>());
        Assert.True((await repository.MarkNotificationAsRead(item.Id, user)).IsSuccess);
        var read = Assert.Single(context.NotificationReads); var delivery = Assert.Single(context.Set<NotificationDelivery>());
        Assert.Equal(read.Id, delivery.Id); Assert.Equal(user, delivery.RecipientId);
        Assert.Equal(item.Id, delivery.NotificationId); Assert.Equal(NotificationDeliveryKind.Read, delivery.Kind);
        Assert.Empty((await repository.GetNotificationsForUser(user, true)).Value);
    }
    [Fact]
    public async Task Missing_alert_configuration_is_retained_for_retry()
    {
        await using var context = Context();
        new AlertRequestStager(context).Stage("Expiry requires review", NotificationType.ExpiredMaterial);
        var dispatcher = new AlertRequestDispatcher(context, null!, NullLogger<AlertRequestDispatcher>.Instance);
        Assert.True(await dispatcher.DispatchOne(DateTime.UtcNow, CancellationToken.None));
        var intent = Assert.Single(context.Set<AlertDispatchRequest>());
        Assert.Null(intent.CompletedAt); Assert.NotNull(intent.LastErrorCode); Assert.Equal(1, intent.Attempts);
        Assert.Empty(context.Notifications);
    }
    [Theory]
    [InlineData("InvalidOperationException")] // How these were marked before this version.
    [InlineData(AlertRequestDispatcher.NoRule)]
    [InlineData(AlertRequestDispatcher.NoRecipients)]
    public async Task An_old_alert_nobody_was_set_up_to_receive_is_closed_and_never_sent(string code)
    {
        await using var context = Context(); var now = DateTime.UtcNow;
        context.Set<AlertDispatchRequest>().Add(new AlertDispatchRequest { Message = "Old", Type = NotificationType.TicketCreated, Attempts = 9, LastErrorCode = code, CreatedAt = now.AddDays(-3), NextAttemptAt = now.AddMinutes(-1) });
        // Adding the rule now must not send three days of old alerts.
        context.Alerts.Add(new Alert { Title = "Tickets", NotificationType = NotificationType.TicketCreated, AlertTypes = [AlertType.InApp] });
        await context.SaveChangesAsync();
        var dispatcher = new AlertRequestDispatcher(context, null!, NullLogger<AlertRequestDispatcher>.Instance);
        Assert.True(await dispatcher.DispatchOne(now, CancellationToken.None));
        Assert.NotNull(Assert.Single(context.Set<AlertDispatchRequest>()).CompletedAt);
        Assert.Empty(context.Notifications);
        Assert.False(await dispatcher.DispatchOne(now, CancellationToken.None));
    }
    [Fact]
    public async Task An_old_alert_held_up_by_an_outage_is_still_sent()
    {
        await using var context = Context(); var now = DateTime.UtcNow;
        var user = new DOMAIN.Entities.Users.User { Id = Guid.NewGuid(), UserName = "ada", FirstName = "Ada", LastName = "Mensah" };
        context.Users.Add(user);
        // No rule exists: the person it names is told anyway.
        context.Set<AlertDispatchRequest>().Add(new AlertDispatchRequest { Message = "Ticket assigned", Type = NotificationType.TicketAssigned, AssignedUserIds = [user.Id], Attempts = 2, LastErrorCode = "NpgsqlException", CreatedAt = now.AddDays(-3), NextAttemptAt = now.AddMinutes(-1) });
        await context.SaveChangesAsync();
        var alerts = new AlertRepository(context, null!, null!, new NotificationService(context));
        Assert.True(await new AlertRequestDispatcher(context, alerts, NullLogger<AlertRequestDispatcher>.Instance).DispatchOne(now, CancellationToken.None));
        Assert.Equal([user.Id], Assert.Single(context.Notifications).Recipients);
        Assert.Null(Assert.Single(context.Set<AlertDispatchRequest>()).LastErrorCode);
    }
    [Fact]
    public async Task A_delayed_alert_is_neither_listed_nor_sent_before_it_is_due()
    {
        await using var context = Context(); var user = Guid.NewGuid(); var due = DateTime.UtcNow.AddHours(2);
        await new NotificationService(context).SendNotification(new NotificationDto { Message = "Later", SentAt = due, Recipients = [new DOMAIN.Entities.Users.UserDto { Id = user }] }, [AlertType.InApp]);
        Assert.Empty((await new AlertRepository(context, null!, null!, null!).GetNotificationsForUser(user, true)).Value);
        Assert.Equal(due, Assert.Single(context.Notifications).SentAt);
        Assert.Equal(due, Assert.Single(context.Set<NotificationDelivery>()).NextAttemptAt);
    }
    [Fact]
    public async Task A_rule_a_person_creates_can_be_edited_and_removed()
    {
        await using var context = Context();
        var mapper = new AutoMapper.MapperConfiguration(config => config.CreateMap<CreateAlertRequest, Alert>()
            .ForMember(item => item.Roles, option => option.Ignore()).ForMember(item => item.Users, option => option.Ignore())).CreateMapper();
        var repository = new AlertRepository(context, mapper, null!, null!);
        var request = new CreateAlertRequest { Title = "Tickets", NotificationType = NotificationType.TicketCreated, AlertTypes = [AlertType.InApp] };
        var id = (await repository.CreateAlert(request)).Value;
        request.Title = "New tickets";
        Assert.True((await repository.UpdateAlert(request, Guid.NewGuid(), id)).IsSuccess);
        Assert.Equal("New tickets", Assert.Single(context.Alerts).Title);
        Assert.True((await repository.DeleteAlert(id, Guid.NewGuid())).IsSuccess);
        Assert.Empty(context.Alerts);
    }
}
