using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Zane.Domain.Content;
using Zane.Infrastructure.Persistence;

namespace Zane.Api.Controllers;

[ApiController]
[Route("api/v1/moments")]
public sealed class PublicMomentsController : ControllerBase
{
    private readonly AppDbContext db;

    public PublicMomentsController(AppDbContext db)
    {
        this.db = db;
    }

    [HttpGet]
    public async Task<object> List(CancellationToken cancellationToken)
    {
        var items = await db.Moments
            .Include(moment => moment.ImageMedia)
            .Where(moment => moment.DeletedAt == null)
            .OrderByDescending(moment => moment.IsPinned)
            .ThenByDescending(moment => moment.PublishedAt)
            .Select(moment => new PublicMomentResponse(
                moment.Id,
                moment.Html,
                moment.IsPinned,
                moment.ImageMediaId,
                ToMedia(moment.ImageMedia),
                moment.PublishedAt,
                moment.UpdatedAt))
            .ToListAsync(cancellationToken);

        return new { items, nextCursor = (string?)null, hasMore = false };
    }

    public sealed record PublicMomentResponse(
        Guid Id,
        string Html,
        bool IsPinned,
        Guid? ImageMediaId,
        MediaReferenceResponse? Image,
        DateTimeOffset PublishedAt,
        DateTimeOffset UpdatedAt);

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
