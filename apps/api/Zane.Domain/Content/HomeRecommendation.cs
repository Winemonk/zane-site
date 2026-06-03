namespace Zane.Domain.Content;

public sealed class HomeRecommendation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public HomeRecommendationTargetType TargetType { get; set; }
    public Guid TargetId { get; set; }
    public HomeRecommendationSlot Slot { get; set; }
    public int SortOrder { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public enum HomeRecommendationTargetType
{
    Post = 0,
    Column = 1
}

public enum HomeRecommendationSlot
{
    Primary = 0,
    Secondary = 1
}
