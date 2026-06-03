using Microsoft.EntityFrameworkCore;
using Zane.Api.Email;
using Zane.Api.Hubs;
using Zane.Domain.Content;
using Zane.Domain.Notifications;
using Zane.Domain.Users;
using Zane.Infrastructure.Persistence;

namespace Zane.Api.Content;

public sealed class ScheduledPostPublisher(
    IServiceProvider services,
    NotificationPushService notificationPushService,
    CommentNotificationEmailService notificationEmailService)
{
    public Task<ScheduledPostPublishResult> PublishDueAsync()
    {
        return PublishDueAsync(DateTimeOffset.UtcNow, CancellationToken.None);
    }

    public async Task<ScheduledPostPublishResult> PublishDueAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var db = services.GetRequiredService<AppDbContext>();
        var posts = await db.Posts
            .Where(post =>
                post.DeletedAt == null &&
                post.Status == PostStatus.Draft &&
                post.ScheduledPublishAt != null &&
                post.ScheduledPublishAt <= now)
            .OrderBy(post => post.ScheduledPublishAt)
            .ToListAsync(cancellationToken);

        if (posts.Count == 0)
        {
            return new ScheduledPostPublishResult(0, 0);
        }

        var readers = await db.Users
            .Where(user => user.Role == UserRole.Reader && user.Status == UserStatus.Active)
            .Select(user => new { user.Id })
            .ToListAsync(cancellationToken);

        var notifications = new List<NotificationEvent>();
        foreach (var post in posts)
        {
            var publishedAt = post.ScheduledPublishAt ?? now;
            post.Status = PostStatus.Published;
            post.PublishedAt ??= publishedAt;
            post.ContentUpdatedAt = publishedAt;
            post.ScheduledPublishAt = null;
            post.UpdatedAt = now;

            notifications.AddRange(readers.Select(reader => new NotificationEvent
            {
                RecipientUserId = reader.Id,
                Type = NotificationEventType.ScheduledPostPublished,
                Title = "定时发布成功",
                Message = $"《{post.Title}》已发布。",
                TargetType = "Post",
                TargetId = post.Id,
                TargetUrl = $"/home/blog/{post.Slug}",
                CreatedAt = now
            }));
        }

        db.NotificationEvents.AddRange(notifications);
        await db.SaveChangesAsync(cancellationToken);

        foreach (var notification in notifications)
        {
            await notificationPushService.PushNotificationAsync(notification, cancellationToken);
            await notificationEmailService.SendAsync(notification, cancellationToken);
        }

        return new ScheduledPostPublishResult(posts.Count, notifications.Count);
    }

    public sealed record ScheduledPostPublishResult(int Published, int Notifications);
}
