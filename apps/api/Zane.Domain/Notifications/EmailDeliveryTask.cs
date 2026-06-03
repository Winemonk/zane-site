using Zane.Domain.Users;

namespace Zane.Domain.Notifications;

public sealed class EmailDeliveryTask
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? NotificationEventId { get; set; }
    public NotificationEvent? NotificationEvent { get; set; }
    public Guid? RecipientUserId { get; set; }
    public User? RecipientUser { get; set; }
    public string RecipientEmail { get; set; } = string.Empty;
    public string TemplateKey { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string HtmlBody { get; set; } = string.Empty;
    public string TextBody { get; set; } = string.Empty;
    public EmailDeliveryStatus Status { get; set; } = EmailDeliveryStatus.Pending;
    public int AttemptCount { get; set; }
    public string? LastError { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? SentAt { get; set; }
    public DateTimeOffset? SkippedAt { get; set; }
}
