using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Zane.Domain.Content;
using Zane.Infrastructure.Persistence;

namespace Zane.Api.Controllers;

[ApiController]
[Route("api/v1/columns")]
public sealed class PublicColumnsController : ControllerBase
{
    private readonly AppDbContext db;

    public PublicColumnsController(AppDbContext db)
    {
        this.db = db;
    }

    [HttpGet]
    public async Task<object> List(CancellationToken cancellationToken)
    {
        var items = await db.Columns
            .Include(column => column.CoverMedia)
            .Where(column => column.DeletedAt == null && column.Visibility == ContentVisibility.Public)
            .OrderBy(column => column.SortOrder)
            .ThenByDescending(column => column.CreatedAt)
            .Select(column => new PublicColumnResponse(
                column.Id,
                column.Title,
                column.Slug,
                column.Summary,
                column.Visibility.ToString(),
                column.CoverMediaId,
                ToMedia(column.CoverMedia),
                column.CreatedAt,
                column.UpdatedAt))
            .ToListAsync(cancellationToken);

        return new { items, nextCursor = (string?)null, hasMore = false };
    }

    [HttpGet("{slug}")]
    public async Task<IActionResult> Detail(string slug, CancellationToken cancellationToken)
    {
        var column = await db.Columns
            .Include(item => item.CoverMedia)
            .FirstOrDefaultAsync(item => item.DeletedAt == null && item.Slug == slug, cancellationToken);

        if (column is null)
        {
            return NotFound();
        }

        if (column.Visibility == ContentVisibility.LoginRequired)
        {
            return Ok(new PublicColumnPreviewResponse(
                column.Id,
                column.Title,
                column.Slug,
                column.Summary,
                column.Visibility.ToString(),
                column.CoverMediaId,
                ToMedia(column.CoverMedia),
                true));
        }

        var posts = await db.Posts
            .Include(post => post.Category)
            .Include(post => post.Column)
            .Include(post => post.CoverMedia)
            .Include(post => post.Tags)
            .ThenInclude(postTag => postTag.Tag)
            .Where(post =>
                post.DeletedAt == null &&
                post.Status == PostStatus.Published &&
                post.Visibility == ContentVisibility.Public &&
                post.ColumnId == column.Id)
            .OrderByDescending(post => post.PublishedAt)
            .Select(post => new PublicColumnPostResponse(
                post.Id,
                post.Title,
                post.Slug,
                post.Summary,
                post.ReadMinutes,
                post.PublishedAt,
                post.Category == null ? null : new CategoryDto(post.Category.Id, post.Category.Name, post.Category.Slug),
                post.Column == null ? null : new ColumnDto(post.Column.Id, post.Column.Title, post.Column.Slug, post.Column.Visibility.ToString()),
                ToMedia(post.CoverMedia),
                post.Tags.Select(postTag => new TagDto(postTag.Tag!.Id, postTag.Tag.Name, postTag.Tag.Slug, postTag.Tag.Kind.ToString())).ToList()))
            .ToListAsync(cancellationToken);

        return Ok(new PublicColumnDetailResponse(
            column.Id,
            column.Title,
            column.Slug,
            column.Summary,
            column.Visibility.ToString(),
            column.CoverMediaId,
            ToMedia(column.CoverMedia),
            false,
            posts));
    }

    public sealed record PublicColumnResponse(
        Guid Id,
        string Title,
        string Slug,
        string Summary,
        string Visibility,
        Guid? CoverMediaId,
        MediaReferenceResponse? Cover,
        DateTimeOffset CreatedAt,
        DateTimeOffset UpdatedAt);

    public sealed record PublicColumnPreviewResponse(
        Guid Id,
        string Title,
        string Slug,
        string Summary,
        string Visibility,
        Guid? CoverMediaId,
        MediaReferenceResponse? Cover,
        bool RequiresLogin);

    public sealed record PublicColumnDetailResponse(
        Guid Id,
        string Title,
        string Slug,
        string Summary,
        string Visibility,
        Guid? CoverMediaId,
        MediaReferenceResponse? Cover,
        bool RequiresLogin,
        IReadOnlyCollection<PublicColumnPostResponse> Posts);

    public sealed record PublicColumnPostResponse(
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
}
