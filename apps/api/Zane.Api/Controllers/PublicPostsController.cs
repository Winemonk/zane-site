using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Zane.Domain.Content;
using Zane.Domain.Users;
using Zane.Infrastructure.Persistence;

namespace Zane.Api.Controllers;

[ApiController]
[Route("api/v1/posts")]
public sealed class PublicPostsController : ControllerBase
{
    private readonly AppDbContext db;

    public PublicPostsController(AppDbContext db)
    {
        this.db = db;
    }

    [HttpGet]
    public async Task<object> List(CancellationToken cancellationToken)
    {
        var items = await db.Posts
            .Include(post => post.Category)
            .Include(post => post.Column)
            .Include(post => post.CoverMedia)
            .Include(post => post.Tags)
            .ThenInclude(postTag => postTag.Tag)
            .Where(post =>
                post.DeletedAt == null &&
                post.Status == PostStatus.Published &&
                post.Visibility == ContentVisibility.Public &&
                (post.Column == null || post.Column.Visibility == ContentVisibility.Public))
            .OrderByDescending(post => post.PublishedAt)
            .ToListAsync(cancellationToken);

        return new { items = items.Select(ToSummary).ToList(), nextCursor = (string?)null, hasMore = false };
    }

    [HttpGet("{slug}")]
    public async Task<IActionResult> Detail(string slug, CancellationToken cancellationToken)
    {
        var userId = await CurrentActiveUserId(cancellationToken);
        var post = await db.Posts
            .Include(item => item.Category)
            .Include(item => item.Column)
            .Include(item => item.CoverMedia)
            .Include(item => item.Tags)
            .ThenInclude(postTag => postTag.Tag)
            .FirstOrDefaultAsync(
                item => item.DeletedAt == null && item.Status == PostStatus.Published && item.Slug == slug,
                cancellationToken);

        if (post is null)
        {
            return NotFound();
        }

        var tags = post.Tags.Select(postTag => new TagDto(
            postTag.Tag!.Id,
            postTag.Tag.Name,
            postTag.Tag.Slug,
            postTag.Tag.Kind.ToString())).ToList();
        var category = post.Category == null ? null : new CategoryDto(post.Category.Id, post.Category.Name, post.Category.Slug);
        var column = post.Column == null ? null : new ColumnDto(post.Column.Id, post.Column.Title, post.Column.Slug, post.Column.Visibility.ToString());
        var liked = await IsLiked(userId, post.Id, cancellationToken);
        var favorited = await IsFavorited(userId, post.Id, cancellationToken);

        if ((post.Visibility == ContentVisibility.LoginRequired || post.Column?.Visibility == ContentVisibility.LoginRequired) && userId is null)
        {
            return Ok(new PublicPostPreviewResponse(
                post.Id,
                post.Title,
                post.Slug,
                post.Summary,
                post.ReadMinutes,
                post.PublishedAt,
                category,
                column,
                ToMedia(post.CoverMedia),
                tags,
                true,
                liked,
                post.LikeCount,
                favorited,
                post.FavoriteCount));
        }

        var publicPosts = await db.Posts
            .Include(item => item.Category)
            .Include(item => item.Column)
            .Include(item => item.CoverMedia)
            .Include(item => item.Tags)
            .ThenInclude(postTag => postTag.Tag)
            .Where(item =>
                item.DeletedAt == null &&
                item.Status == PostStatus.Published &&
                item.Visibility == ContentVisibility.Public &&
                (item.Column == null || item.Column.Visibility == ContentVisibility.Public))
            .ToListAsync(cancellationToken);

        var previous = publicPosts
            .Where(item => item.Id != post.Id && item.PublishedAt < post.PublishedAt)
            .OrderByDescending(item => item.PublishedAt)
            .Select(ToSummary)
            .FirstOrDefault();
        var next = publicPosts
            .Where(item => item.Id != post.Id && item.PublishedAt > post.PublishedAt)
            .OrderBy(item => item.PublishedAt)
            .Select(ToSummary)
            .FirstOrDefault();
        var tagIds = post.Tags.Select(postTag => postTag.TagId).ToHashSet();
        var related = publicPosts
            .Where(item => item.Id != post.Id)
            .Select(item => new
            {
                Post = item,
                Score =
                    (item.CategoryId == post.CategoryId && post.CategoryId != null ? 2 : 0) +
                    item.Tags.Count(postTag => tagIds.Contains(postTag.TagId))
            })
            .Where(item => item.Score > 0)
            .OrderByDescending(item => item.Score)
            .ThenByDescending(item => item.Post.PublishedAt)
            .Take(3)
            .Select(item => ToSummary(item.Post))
            .ToList();

        return Ok(new PublicPostDetailResponse(
            post.Id,
            post.Title,
            post.Slug,
            post.Summary,
            post.Html,
            post.ReadMinutes,
            post.PublishedAt,
            post.ContentUpdatedAt,
            category,
            column,
            ToMedia(post.CoverMedia),
            tags,
            post.Visibility == ContentVisibility.LoginRequired || post.Column?.Visibility == ContentVisibility.LoginRequired,
            liked,
            post.LikeCount,
            favorited,
            post.FavoriteCount,
            previous,
            next,
            related));
    }

    [Authorize(Roles = "Reader,Admin")]
    [HttpPost("{postId:guid}/like")]
    public async Task<IActionResult> Like(Guid postId, CancellationToken cancellationToken)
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

        var post = await FindReadablePost(postId, cancellationToken);
        if (post is null)
        {
            return NotFound();
        }

        var exists = await db.PostLikes.AnyAsync(
            like => like.UserId == user.Id && like.PostId == postId,
            cancellationToken);
        if (!exists)
        {
            db.PostLikes.Add(new PostLike
            {
                UserId = user.Id,
                PostId = postId,
                CreatedAt = DateTimeOffset.UtcNow
            });
            post.LikeCount++;
            await db.SaveChangesAsync(cancellationToken);
        }

        return Ok(new LikeStateResponse(true, post.LikeCount));
    }

    [Authorize(Roles = "Reader,Admin")]
    [HttpDelete("{postId:guid}/like")]
    public async Task<IActionResult> Unlike(Guid postId, CancellationToken cancellationToken)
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

        var post = await FindReadablePost(postId, cancellationToken);
        if (post is null)
        {
            return NotFound();
        }

        var like = await db.PostLikes.FirstOrDefaultAsync(
            item => item.UserId == user.Id && item.PostId == postId,
            cancellationToken);
        if (like is not null)
        {
            db.PostLikes.Remove(like);
            post.LikeCount = Math.Max(0, post.LikeCount - 1);
            await db.SaveChangesAsync(cancellationToken);
        }

        return Ok(new LikeStateResponse(false, post.LikeCount));
    }

    [Authorize(Roles = "Reader,Admin")]
    [HttpPost("{postId:guid}/favorite")]
    public async Task<IActionResult> Favorite(Guid postId, CancellationToken cancellationToken)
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

        var post = await FindReadablePost(postId, cancellationToken);
        if (post is null)
        {
            return NotFound();
        }

        var exists = await db.PostFavorites.AnyAsync(
            favorite => favorite.UserId == user.Id && favorite.PostId == postId,
            cancellationToken);
        if (!exists)
        {
            db.PostFavorites.Add(new PostFavorite
            {
                UserId = user.Id,
                PostId = postId,
                CreatedAt = DateTimeOffset.UtcNow
            });
            post.FavoriteCount++;
            await db.SaveChangesAsync(cancellationToken);
        }

        return Ok(new FavoriteStateResponse(true, post.FavoriteCount));
    }

    [Authorize(Roles = "Reader,Admin")]
    [HttpDelete("{postId:guid}/favorite")]
    public async Task<IActionResult> Unfavorite(Guid postId, CancellationToken cancellationToken)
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

        var post = await FindReadablePost(postId, cancellationToken);
        if (post is null)
        {
            return NotFound();
        }

        var favorite = await db.PostFavorites.FirstOrDefaultAsync(
            item => item.UserId == user.Id && item.PostId == postId,
            cancellationToken);
        if (favorite is not null)
        {
            db.PostFavorites.Remove(favorite);
            post.FavoriteCount = Math.Max(0, post.FavoriteCount - 1);
            await db.SaveChangesAsync(cancellationToken);
        }

        return Ok(new FavoriteStateResponse(false, post.FavoriteCount));
    }

    private static PublicPostSummaryResponse ToSummary(Post post)
    {
        return new PublicPostSummaryResponse(
            post.Id,
            post.Title,
            post.Slug,
            post.Summary,
            post.ReadMinutes,
            post.PublishedAt,
            post.Category == null ? null : new CategoryDto(post.Category.Id, post.Category.Name, post.Category.Slug),
            post.Column == null ? null : new ColumnDto(post.Column.Id, post.Column.Title, post.Column.Slug, post.Column.Visibility.ToString()),
            ToMedia(post.CoverMedia),
            post.Tags.Select(postTag => new TagDto(
                postTag.Tag!.Id,
                postTag.Tag.Name,
                postTag.Tag.Slug,
                postTag.Tag.Kind.ToString())).ToList());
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

    private async Task<Post?> FindReadablePost(Guid postId, CancellationToken cancellationToken)
    {
        return await db.Posts
            .Include(post => post.Column)
            .FirstOrDefaultAsync(
                post =>
                    post.Id == postId &&
                    post.DeletedAt == null &&
                    post.Status == PostStatus.Published &&
                    (post.Visibility == ContentVisibility.Public || post.Visibility == ContentVisibility.LoginRequired) &&
                    (post.Column == null || post.Column.Visibility == ContentVisibility.Public || post.Column.Visibility == ContentVisibility.LoginRequired),
                cancellationToken);
    }

    private async Task<bool> IsFavorited(Guid? userId, Guid postId, CancellationToken cancellationToken)
    {
        if (userId is null)
        {
            return false;
        }

        return await db.PostFavorites.AnyAsync(
            favorite => favorite.UserId == userId && favorite.PostId == postId,
            cancellationToken);
    }

    private async Task<bool> IsLiked(Guid? userId, Guid postId, CancellationToken cancellationToken)
    {
        if (userId is null)
        {
            return false;
        }

        return await db.PostLikes.AnyAsync(
            like => like.UserId == userId && like.PostId == postId,
            cancellationToken);
    }

    private async Task<Guid?> CurrentActiveUserId(CancellationToken cancellationToken)
    {
        var user = await CurrentUser(cancellationToken);
        return user?.Status == UserStatus.Active ? user.Id : null;
    }

    private async Task<User?> CurrentUser(CancellationToken cancellationToken)
    {
        var raw = User.FindFirstValue(JwtRegisteredClaimNames.Sub)
            ?? User.FindFirstValue(ClaimTypes.NameIdentifier);

        return Guid.TryParse(raw, out var userId)
            ? await db.Users.FirstOrDefaultAsync(user => user.Id == userId, cancellationToken)
            : null;
    }

    public sealed record PublicPostPreviewResponse(
        Guid Id,
        string Title,
        string Slug,
        string Summary,
        int ReadMinutes,
        DateTimeOffset? PublishedAt,
        CategoryDto? Category,
        ColumnDto? Column,
        MediaReferenceResponse? Cover,
        IReadOnlyCollection<TagDto> Tags,
        bool RequiresLogin,
        bool Liked,
        int LikeCount,
        bool Favorited,
        int FavoriteCount);

    public sealed record PublicPostDetailResponse(
        Guid Id,
        string Title,
        string Slug,
        string Summary,
        string Html,
        int ReadMinutes,
        DateTimeOffset? PublishedAt,
        DateTimeOffset? ContentUpdatedAt,
        CategoryDto? Category,
        ColumnDto? Column,
        MediaReferenceResponse? Cover,
        IReadOnlyCollection<TagDto> Tags,
        bool RequiresLogin,
        bool Liked,
        int LikeCount,
        bool Favorited,
        int FavoriteCount,
        PublicPostSummaryResponse? Previous,
        PublicPostSummaryResponse? Next,
        IReadOnlyCollection<PublicPostSummaryResponse> Related);

    public sealed record PublicPostSummaryResponse(
        Guid Id,
        string Title,
        string Slug,
        string Summary,
        int ReadMinutes,
        DateTimeOffset? PublishedAt,
        CategoryDto? Category,
        ColumnDto? Column,
        MediaReferenceResponse? Cover,
        IReadOnlyCollection<TagDto> Tags);

    public sealed record CategoryDto(Guid Id, string Name, string Slug);
    public sealed record ColumnDto(Guid Id, string Title, string Slug, string Visibility);
    public sealed record TagDto(Guid Id, string Name, string Slug, string Kind);
    public sealed record LikeStateResponse(bool Liked, int LikeCount);
    public sealed record FavoriteStateResponse(bool Favorited, int FavoriteCount);
}
