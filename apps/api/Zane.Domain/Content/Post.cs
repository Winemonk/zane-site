namespace Zane.Domain.Content;

public sealed class Post
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Title { get; set; } = string.Empty;
    public string Slug { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public string Markdown { get; set; } = string.Empty;
    public string Html { get; set; } = string.Empty;
    public PostStatus Status { get; set; } = PostStatus.Draft;
    public ContentVisibility Visibility { get; set; } = ContentVisibility.Public;
    public Guid? CategoryId { get; set; }
    public Category? Category { get; set; }
    public Guid? ColumnId { get; set; }
    public Column? Column { get; set; }
    public Guid? CoverMediaId { get; set; }
    public MediaAsset? CoverMedia { get; set; }
    public int ReadMinutes { get; set; } = 1;
    public int LikeCount { get; set; }
    public int FavoriteCount { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? PublishedAt { get; set; }
    public DateTimeOffset? ScheduledPublishAt { get; set; }
    public DateTimeOffset? ContentUpdatedAt { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public Guid? DeletedBy { get; set; }
    public List<PostTag> Tags { get; set; } = [];
    public List<Comment> Comments { get; set; } = [];
}
