using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Zane.Domain.Notifications;
using Zane.Infrastructure.Persistence;

namespace Zane.Api.Hubs;

public sealed class NotificationPushService
{
    private readonly IHubContext<NotificationHub> hubContext;
    private readonly IServiceScopeFactory scopeFactory;

    public NotificationPushService(IHubContext<NotificationHub> hubContext, IServiceScopeFactory scopeFactory)
    {
        this.hubContext = hubContext;
        this.scopeFactory = scopeFactory;
    }

    public async Task PushNotificationAsync(NotificationEvent notification, CancellationToken cancellationToken)
    {
        var recipient = notification.RecipientUserId.ToString();
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var unreadCount = await db.NotificationEvents.CountAsync(
            item => item.RecipientUserId == notification.RecipientUserId &&
                    item.DeletedAt == null &&
                    item.ReadAt == null,
            cancellationToken);

        await hubContext.Clients.User(recipient).SendAsync(
            "notificationReceived",
            new NotificationPushPayload(
                notification.Id,
                notification.Type.ToString(),
                notification.Title,
                notification.Message,
                notification.TargetType,
                notification.TargetId,
                notification.TargetUrl,
                IsRead: false,
                notification.CreatedAt,
                unreadCount),
            cancellationToken);

        await hubContext.Clients.User(recipient).SendAsync(
            "notificationUnreadCountChanged",
            new { unreadCount },
            cancellationToken);
    }

    public async Task PushUnreadCountAsync(Guid userId, CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var unreadCount = await db.NotificationEvents.CountAsync(
            item => item.RecipientUserId == userId &&
                    item.DeletedAt == null &&
                    item.ReadAt == null,
            cancellationToken);

        await hubContext.Clients.User(userId.ToString()).SendAsync(
            "notificationUnreadCountChanged",
            new { unreadCount },
            cancellationToken);
    }

    public sealed record NotificationPushPayload(
        Guid Id,
        string Type,
        string Title,
        string Message,
        string TargetType,
        Guid? TargetId,
        string TargetUrl,
        bool IsRead,
        DateTimeOffset CreatedAt,
        int UnreadCount);
}
