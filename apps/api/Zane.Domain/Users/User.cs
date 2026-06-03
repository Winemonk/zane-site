namespace Zane.Domain.Users;

using Zane.Domain.Content;

public sealed class User
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Nickname { get; set; }
    public string? Email { get; set; }
    public string? PasswordHash { get; set; }
    public UserRole Role { get; set; } = UserRole.Reader;
    public UserStatus Status { get; set; } = UserStatus.Active;
    public Guid? AvatarMediaId { get; set; }
    public MediaAsset? AvatarMedia { get; set; }
    public string? DeletedEmailHash { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? DeletedAt { get; set; }
    public Guid? DeletedBy { get; set; }
}
