using Zane.Domain.Users;

namespace Zane.Domain.Content;

public sealed class PostFavorite
{
    public Guid UserId { get; set; }
    public User? User { get; set; }
    public Guid PostId { get; set; }
    public Post? Post { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
