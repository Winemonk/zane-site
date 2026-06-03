namespace Zane.Domain.Users;

public sealed class NotificationPreference
{
    public Guid UserId { get; set; }
    public User? User { get; set; }
    public bool CommentApprovedEmail { get; set; } = true;
    public bool CommentRepliedEmail { get; set; } = true;
    public bool ScheduledPostPublishedEmail { get; set; } = true;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}
