using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Zane.Api.Auth;
using Zane.Api.Content;
using Zane.Domain.Content;
using Zane.Domain.Users;
using Zane.Infrastructure.Persistence;

namespace Zane.Api.Controllers;

[ApiController]
[Authorize(Roles = "Reader,Admin")]
[Route("api/v1/me")]
public sealed class ReaderMeController(
    AppDbContext db,
    MarkdownRenderer renderer,
    LocalMediaStore mediaStore,
    IConfiguration configuration) : ControllerBase
{
    private static readonly Regex NicknamePattern = new("^[\\p{L}\\p{N}_]{2,20}$", RegexOptions.Compiled);

    private static readonly Dictionary<string, string> SupportedAvatarContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".png"] = "image/png",
        [".webp"] = "image/webp",
        [".gif"] = "image/gif"
    };

    private const long MaxAvatarFileSize = 10 * 1024 * 1024;

    [HttpGet]
    public async Task<ActionResult<MeResponse>> Get(CancellationToken cancellationToken)
    {
        var user = await CurrentActiveUser(cancellationToken);
        if (user is null)
        {
            return Unauthorized();
        }

        var preferences = await GetOrCreatePreferences(user.Id, cancellationToken);
        var commentCount = await db.Comments.CountAsync(
            comment => comment.AuthorUserId == user.Id && comment.DeletedAt == null,
            cancellationToken);
        var favoriteCount = await db.PostFavorites.CountAsync(
            favorite =>
                favorite.UserId == user.Id &&
                favorite.Post != null &&
                favorite.Post.DeletedAt == null &&
                favorite.Post.Status == PostStatus.Published,
            cancellationToken);

        return new MeResponse(
            ToProfileResponse(user),
            ToPreferenceResponse(preferences),
            new MeStatsResponse(commentCount, favoriteCount));
    }

    [HttpPut("profile")]
    public async Task<ActionResult<ProfileResponse>> UpdateProfile(
        UpdateProfileRequest request,
        CancellationToken cancellationToken)
    {
        var user = await CurrentUser(cancellationToken);
        if (user is null)
        {
            return Unauthorized();
        }

        if (user.Status != UserStatus.Active)
        {
            return Forbid();
        }

        var nickname = request.Nickname?.Trim() ?? string.Empty;
        if (!NicknamePattern.IsMatch(nickname))
        {
            return BadRequest(new
            {
                code = "INVALID_NICKNAME",
                message = "Nickname must be 2-20 characters and only contain letters, numbers, Chinese characters, or underscore.",
                details = new { fields = new { nickname = "2-20 characters; Chinese, letters, numbers, and underscore only." } },
                traceId = HttpContext.TraceIdentifier
            });
        }

        var isTaken = await db.Users.AnyAsync(
            item => item.Id != user.Id && item.Nickname == nickname,
            cancellationToken);
        if (isTaken)
        {
            return Conflict(new
            {
                code = "NICKNAME_TAKEN",
                message = "Nickname is already taken.",
                traceId = HttpContext.TraceIdentifier
            });
        }

        user.Nickname = nickname;
        user.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);

        return ToProfileResponse(user);
    }

    [HttpPost("avatar")]
    [RequestSizeLimit(MaxAvatarFileSize + 1024)]
    public async Task<ActionResult<MediaReferenceResponse>> UploadAvatar(IFormFile file, CancellationToken cancellationToken)
    {
        var user = await CurrentActiveUser(cancellationToken);
        if (user is null)
        {
            return Unauthorized();
        }

        var validation = ValidateAvatar(file);
        if (validation is not null)
        {
            return BadRequest(new { validation.Code, validation.Message, traceId = HttpContext.TraceIdentifier });
        }

        var asset = CreateAvatarMediaAsset(file);
        await mediaStore.SaveOriginalAndThumbnailAsync(file, asset.ObjectKey, asset.ThumbnailObjectKey!, cancellationToken);
        db.MediaAssets.Add(asset);
        user.AvatarMediaId = asset.Id;
        user.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);

        return ToMedia(asset)!;
    }

    [HttpDelete("account")]
    public async Task<IActionResult> DeleteAccount(DeleteAccountRequest request, CancellationToken cancellationToken)
    {
        if (!string.Equals(request.Confirm, "DELETE", StringComparison.Ordinal))
        {
            return BadRequest(new
            {
                code = "INVALID_CONFIRMATION",
                message = "Account deletion requires confirmation.",
                details = new { fields = new { confirm = "Type DELETE to confirm account deletion." } },
                traceId = HttpContext.TraceIdentifier
            });
        }

        var user = await CurrentUser(cancellationToken);
        if (user is null)
        {
            return Unauthorized();
        }

        if (user.Status != UserStatus.Active)
        {
            return Forbid();
        }

        var now = DateTimeOffset.UtcNow;
        var userId = user.Id;
        var likes = await db.PostLikes
            .Where(like => like.UserId == userId)
            .ToListAsync(cancellationToken);
        var favorites = await db.PostFavorites
            .Where(favorite => favorite.UserId == userId)
            .ToListAsync(cancellationToken);
        var likedPostIds = likes.Select(like => like.PostId).ToList();
        var favoritedPostIds = favorites.Select(favorite => favorite.PostId).ToList();

        db.PostLikes.RemoveRange(likes);
        db.PostFavorites.RemoveRange(favorites);

        if (likedPostIds.Count > 0)
        {
            var likedPosts = await db.Posts
                .Where(post => likedPostIds.Contains(post.Id))
                .ToListAsync(cancellationToken);
            foreach (var post in likedPosts)
            {
                post.LikeCount = Math.Max(0, post.LikeCount - 1);
            }
        }

        if (favoritedPostIds.Count > 0)
        {
            var favoritedPosts = await db.Posts
                .Where(post => favoritedPostIds.Contains(post.Id))
                .ToListAsync(cancellationToken);
            foreach (var post in favoritedPosts)
            {
                post.FavoriteCount = Math.Max(0, post.FavoriteCount - 1);
            }
        }

        var notifications = await db.NotificationEvents
            .Where(notification => notification.RecipientUserId == userId)
            .ToListAsync(cancellationToken);
        db.NotificationEvents.RemoveRange(notifications);

        var comments = await db.Comments
            .Where(comment => comment.AuthorUserId == userId)
            .ToListAsync(cancellationToken);
        foreach (var comment in comments)
        {
            comment.AuthorDisplayName = "已注销用户";
            comment.UpdatedAt = now;
        }

        var refreshTokens = await db.RefreshTokens
            .Where(token => token.UserId == userId && token.RevokedAt == null)
            .ToListAsync(cancellationToken);
        foreach (var token in refreshTokens)
        {
            token.RevokedAt = now;
        }

        if (!string.IsNullOrWhiteSpace(user.Email))
        {
            user.DeletedEmailHash = HashDeletedEmail(user.Email);
        }

        user.Status = UserStatus.Deleted;
        user.Email = null;
        user.PasswordHash = null;
        user.AvatarMediaId = null;
        user.DeletedAt = now;
        user.DeletedBy = user.Id;
        user.UpdatedAt = now;

        await db.SaveChangesAsync(cancellationToken);

        Response.Cookies.Delete(
            RefreshTokenService.CookieName,
            new CookieOptions
            {
                Path = "/api/v1/auth",
                SameSite = SameSiteMode.Strict
            });

        return Ok(new { deleted = true });
    }

    [HttpGet("comments")]
    public async Task<object> Comments(CancellationToken cancellationToken)
    {
        var user = await CurrentActiveUser(cancellationToken);
        if (user is null)
        {
            return Unauthorized();
        }

        var comments = await db.Comments
            .Include(comment => comment.Post)
            .Where(comment => comment.AuthorUserId == user.Id)
            .OrderByDescending(comment => comment.CreatedAt)
            .Take(50)
            .Select(comment => new MyCommentResponse(
                comment.Id,
                comment.PostId,
                comment.Post != null ? comment.Post.Title : "内容已不可用",
                comment.Status.ToString(),
                comment.PendingStatus == null ? null : comment.PendingStatus.ToString(),
                comment.DeletedAt != null,
                comment.DeleteSource == null ? null : comment.DeleteSource.ToString(),
                comment.DeletedAt == null ? comment.Html : string.Empty,
                comment.DeletedAt == null ? comment.Markdown : string.Empty,
                comment.DeletedAt == null ? comment.PendingHtml ?? string.Empty : string.Empty,
                comment.DeletedAt == null ? comment.PendingMarkdown ?? string.Empty : string.Empty,
                comment.CreatedAt,
                comment.UpdatedAt))
            .ToListAsync(cancellationToken);

        return new { items = comments, nextCursor = (string?)null, hasMore = false };
    }

    [HttpPut("comments/{id:guid}")]
    public async Task<ActionResult<MyCommentResponse>> UpdateComment(
        Guid id,
        UpdateMyCommentRequest request,
        CancellationToken cancellationToken)
    {
        var user = await CurrentActiveUser(cancellationToken);
        if (user is null)
        {
            return Unauthorized();
        }

        if (string.IsNullOrWhiteSpace(request.Markdown) || request.Markdown.Length > 1000)
        {
            return BadRequest(new
            {
                code = "INVALID_COMMENT",
                message = "Comment markdown must be 1-1000 characters.",
                details = new { fields = new { markdown = "1-1000 characters" } },
                traceId = HttpContext.TraceIdentifier
            });
        }

        var comment = await db.Comments
            .Include(item => item.Post)
            .FirstOrDefaultAsync(
                item => item.Id == id && item.AuthorUserId == user.Id && item.DeletedAt == null,
                cancellationToken);
        if (comment is null)
        {
            return NotFound();
        }

        var markdown = request.Markdown.Trim();
        if (comment.Status == CommentStatus.Approved)
        {
            comment.PendingMarkdown = markdown;
            comment.PendingHtml = renderer.Render(markdown);
            comment.PendingStatus = CommentStatus.Pending;
        }
        else
        {
            comment.Markdown = markdown;
            comment.Html = renderer.Render(markdown);
            comment.Status = CommentStatus.Pending;
            comment.PendingMarkdown = null;
            comment.PendingHtml = null;
            comment.PendingStatus = null;
        }

        comment.UpdatedAt = DateTimeOffset.UtcNow;

        await db.SaveChangesAsync(cancellationToken);

        return ToMyCommentResponse(comment);
    }

    [HttpDelete("comments/{id:guid}")]
    public async Task<IActionResult> DeleteComment(Guid id, CancellationToken cancellationToken)
    {
        var user = await CurrentActiveUser(cancellationToken);
        if (user is null)
        {
            return Unauthorized();
        }

        var root = await db.Comments.FirstOrDefaultAsync(
            comment => comment.Id == id && comment.AuthorUserId == user.Id && comment.DeletedAt == null,
            cancellationToken);
        if (root is null)
        {
            return NotFound();
        }

        var comments = await db.Comments
            .Where(comment => comment.PostId == root.PostId)
            .ToListAsync(cancellationToken);
        var now = DateTimeOffset.UtcNow;
        var tree = CommentTree(comments, id).Where(comment => comment.DeletedAt == null).ToList();
        foreach (var comment in tree)
        {
            comment.DeletedAt = now;
            comment.DeletedBy = user.Id;
            comment.DeleteSource = CommentDeleteSource.User;
            comment.UpdatedAt = now;
        }

        await db.SaveChangesAsync(cancellationToken);
        return Ok(new { deleted = tree.Count });
    }

    [HttpGet("favorites")]
    public async Task<object> Favorites(CancellationToken cancellationToken)
    {
        var user = await CurrentActiveUser(cancellationToken);
        if (user is null)
        {
            return Unauthorized();
        }

        var favorites = await db.PostFavorites
            .Include(favorite => favorite.Post)
            .ThenInclude(post => post!.Category)
            .Where(favorite =>
                favorite.UserId == user.Id &&
                favorite.Post != null &&
                favorite.Post.DeletedAt == null &&
                favorite.Post.Status == PostStatus.Published)
            .OrderByDescending(favorite => favorite.CreatedAt)
            .Take(50)
            .Select(favorite => new MyFavoriteResponse(
                favorite.PostId,
                favorite.Post!.Title,
                favorite.Post.Slug,
                favorite.Post.Summary,
                favorite.Post.ReadMinutes,
                favorite.Post.PublishedAt,
                favorite.Post.Category == null ? null : new FavoriteCategoryResponse(
                    favorite.Post.Category.Id,
                    favorite.Post.Category.Name,
                    favorite.Post.Category.Slug),
                favorite.CreatedAt))
            .ToListAsync(cancellationToken);

        return new { items = favorites, nextCursor = (string?)null, hasMore = false };
    }

    [HttpPut("notification-preferences")]
    public async Task<ActionResult<NotificationPreferenceResponse>> UpdateNotificationPreferences(
        UpdateNotificationPreferenceRequest request,
        CancellationToken cancellationToken)
    {
        var user = await CurrentActiveUser(cancellationToken);
        if (user is null)
        {
            return Unauthorized();
        }

        var preferences = await GetOrCreatePreferences(user.Id, cancellationToken);
        preferences.CommentApprovedEmail = request.CommentApprovedEmail;
        preferences.CommentRepliedEmail = request.CommentRepliedEmail;
        preferences.ScheduledPostPublishedEmail = request.ScheduledPostPublishedEmail;
        preferences.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);

        return ToPreferenceResponse(preferences);
    }

    private async Task<User?> CurrentActiveUser(CancellationToken cancellationToken)
    {
        var user = await CurrentUser(cancellationToken);
        return user?.Status == UserStatus.Active ? user : null;
    }

    private async Task<User?> CurrentUser(CancellationToken cancellationToken)
    {
        var raw = User.FindFirstValue(JwtRegisteredClaimNames.Sub)
            ?? User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (!Guid.TryParse(raw, out var userId))
        {
            return null;
        }

        return await db.Users
            .Include(user => user.AvatarMedia)
            .FirstOrDefaultAsync(user => user.Id == userId, cancellationToken);
    }

    private static ProfileResponse ToProfileResponse(User user)
    {
        return new ProfileResponse(
            user.Id,
            user.Email ?? string.Empty,
            user.Nickname,
            user.Role.ToString(),
            user.Status.ToString(),
            ToMedia(user.AvatarMedia),
            user.CreatedAt);
    }

    private static MediaReferenceResponse? ToMedia(MediaAsset? media)
    {
        return media is null
            ? null
            : new MediaReferenceResponse(
                media.Id,
                media.FileName,
                media.ObjectKey,
                media.ContentType,
                media.UpdatedAt,
                BuildMediaUrl(media.ObjectKey, media.UpdatedAt),
                BuildMediaUrl(media.ThumbnailObjectKey ?? media.ObjectKey, media.UpdatedAt));
    }

    private static string BuildMediaUrl(string objectKey, DateTimeOffset version)
    {
        return $"/media/{objectKey}?v={version.ToUnixTimeMilliseconds()}";
    }

    private string HashDeletedEmail(string email)
    {
        var salt = configuration["Security:DeletedEmailSalt"];
        if (string.IsNullOrWhiteSpace(salt))
        {
            salt = "zane-site-development-deleted-email-salt";
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{salt}|{email.Trim().ToLowerInvariant()}")));
    }

    private static MediaAsset CreateAvatarMediaAsset(IFormFile file)
    {
        var now = DateTimeOffset.UtcNow;
        var token = Guid.NewGuid().ToString("N");
        var extension = Path.GetExtension(file.FileName);
        return new MediaAsset
        {
            FileName = Path.GetFileName(file.FileName),
            ObjectKey = $"media/avatars/{now:yyyy/MM}/{token}{extension.ToLowerInvariant()}",
            ThumbnailObjectKey = $"media/avatars/thumbs/{now:yyyy/MM}/{token}.webp",
            ContentType = SupportedAvatarContentTypes[extension],
            SizeBytes = file.Length,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    private static MediaValidationError? ValidateAvatar(IFormFile file)
    {
        if (file.Length <= 0)
        {
            return new MediaValidationError("EMPTY_FILE", "Avatar image is required.");
        }

        if (file.Length > MaxAvatarFileSize)
        {
            return new MediaValidationError("FILE_TOO_LARGE", "Avatar image must be 10MB or smaller.");
        }

        var extension = Path.GetExtension(file.FileName);
        return SupportedAvatarContentTypes.ContainsKey(extension)
            ? null
            : new MediaValidationError("UNSUPPORTED_FILE_TYPE", "Avatar image must be JPEG, PNG, WebP, or GIF.");
    }

    private async Task<NotificationPreference> GetOrCreatePreferences(Guid userId, CancellationToken cancellationToken)
    {
        var preferences = await db.NotificationPreferences.FirstOrDefaultAsync(
            item => item.UserId == userId,
            cancellationToken);
        if (preferences is not null)
        {
            return preferences;
        }

        preferences = new NotificationPreference
        {
            UserId = userId,
            UpdatedAt = DateTimeOffset.UtcNow
        };
        db.NotificationPreferences.Add(preferences);
        await db.SaveChangesAsync(cancellationToken);
        return preferences;
    }

    private static NotificationPreferenceResponse ToPreferenceResponse(NotificationPreference preferences)
    {
        return new NotificationPreferenceResponse(
            preferences.CommentApprovedEmail,
            preferences.CommentRepliedEmail,
            preferences.ScheduledPostPublishedEmail,
            preferences.UpdatedAt);
    }

    private static MyCommentResponse ToMyCommentResponse(Comment comment)
    {
        var isDeleted = comment.DeletedAt != null;
        return new MyCommentResponse(
            comment.Id,
            comment.PostId,
            comment.Post != null ? comment.Post.Title : "内容已不可用",
            comment.Status.ToString(),
            comment.PendingStatus == null ? null : comment.PendingStatus.ToString(),
            isDeleted,
            comment.DeleteSource == null ? null : comment.DeleteSource.ToString(),
            isDeleted ? string.Empty : comment.Html,
            isDeleted ? string.Empty : comment.Markdown,
            isDeleted ? string.Empty : comment.PendingHtml ?? string.Empty,
            isDeleted ? string.Empty : comment.PendingMarkdown ?? string.Empty,
            comment.CreatedAt,
            comment.UpdatedAt);
    }

    private static IReadOnlyList<Comment> CommentTree(IReadOnlyCollection<Comment> comments, Guid rootId)
    {
        var result = new List<Comment>();
        var queue = new Queue<Guid>();
        queue.Enqueue(rootId);
        while (queue.Count > 0)
        {
            var currentId = queue.Dequeue();
            var current = comments.FirstOrDefault(comment => comment.Id == currentId);
            if (current is null || result.Any(comment => comment.Id == current.Id))
            {
                continue;
            }

            result.Add(current);
            foreach (var child in comments.Where(comment => comment.ParentId == current.Id))
            {
                queue.Enqueue(child.Id);
            }
        }

        return result;
    }

    public sealed record MeResponse(
        ProfileResponse Profile,
        NotificationPreferenceResponse NotificationPreferences,
        MeStatsResponse Stats);

    public sealed record ProfileResponse(
        Guid Id,
        string Email,
        string Nickname,
        string Role,
        string Status,
        MediaReferenceResponse? Avatar,
        DateTimeOffset CreatedAt);

    public sealed record NotificationPreferenceResponse(
        bool CommentApprovedEmail,
        bool CommentRepliedEmail,
        bool ScheduledPostPublishedEmail,
        DateTimeOffset UpdatedAt);

    public sealed record MeStatsResponse(int CommentCount, int FavoriteCount);

    public sealed record MyCommentResponse(
        Guid Id,
        Guid PostId,
        string PostTitle,
        string Status,
        string? PendingStatus,
        bool IsDeleted,
        string? DeleteSource,
        string Html,
        string Markdown,
        string PendingHtml,
        string PendingMarkdown,
        DateTimeOffset CreatedAt,
        DateTimeOffset UpdatedAt);

    public sealed record MyFavoriteResponse(
        Guid PostId,
        string Title,
        string Slug,
        string Summary,
        int ReadMinutes,
        DateTimeOffset? PublishedAt,
        FavoriteCategoryResponse? Category,
        DateTimeOffset CreatedAt);

    public sealed record FavoriteCategoryResponse(Guid Id, string Name, string Slug);

    public sealed record UpdateNotificationPreferenceRequest(
        bool CommentApprovedEmail,
        bool CommentRepliedEmail,
        bool ScheduledPostPublishedEmail);

    public sealed record UpdateProfileRequest(string Nickname);

    public sealed record UpdateMyCommentRequest(string Markdown);

    public sealed record DeleteAccountRequest(string Confirm);

    private sealed record MediaValidationError(string Code, string Message);
}
