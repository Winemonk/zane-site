using Zane.Domain.Users;

namespace Zane.Domain.Notifications;

public sealed class NotificationEvent
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid RecipientUserId { get; set; }
    public User? RecipientUser { get; set; }
    public Guid? ActorUserId { get; set; }
    public User? ActorUser { get; set; }
    public NotificationEventType Type { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string TargetType { get; set; } = string.Empty;
    public Guid? TargetId { get; set; }
    public string TargetUrl { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ReadAt { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
}
