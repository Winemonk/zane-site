namespace Zane.Domain.Content;

public sealed class Moment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Markdown { get; set; } = string.Empty;
    public string Html { get; set; } = string.Empty;
    public bool IsPinned { get; set; }
    public Guid? ImageMediaId { get; set; }
    public MediaAsset? ImageMedia { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset PublishedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? DeletedAt { get; set; }
    public Guid? DeletedBy { get; set; }
}
