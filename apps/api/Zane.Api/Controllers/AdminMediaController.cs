using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Zane.Api.Content;
using Zane.Domain.Content;
using Zane.Infrastructure.Persistence;

namespace Zane.Api.Controllers;

[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/v1/admin/media")]
public sealed class AdminMediaController : ControllerBase
{
    private static readonly Dictionary<string, string> SupportedContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".png"] = "image/png",
        [".webp"] = "image/webp",
        [".gif"] = "image/gif"
    };

    private const long MaxFileSize = 10 * 1024 * 1024;
    private readonly AppDbContext db;
    private readonly LocalMediaStore mediaStore;

    public AdminMediaController(AppDbContext db, LocalMediaStore mediaStore)
    {
        this.db = db;
        this.mediaStore = mediaStore;
    }

    [HttpGet]
    public async Task<object> List(
        [FromQuery] string? keyword,
        [FromQuery] string? contentType,
        [FromQuery] string? referenceState,
        [FromQuery] DateTimeOffset? uploadedFrom,
        [FromQuery] DateTimeOffset? uploadedTo,
        CancellationToken cancellationToken)
    {
        var query = db.MediaAssets
            .Where(media => media.DeletedAt == null)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var normalizedKeyword = keyword.Trim();
            query = query.Where(media => media.FileName.Contains(normalizedKeyword) || media.ObjectKey.Contains(normalizedKeyword));
        }

        if (!string.IsNullOrWhiteSpace(contentType))
        {
            query = query.Where(media => media.ContentType == contentType.Trim());
        }

        if (uploadedFrom is not null)
        {
            query = query.Where(media => media.CreatedAt >= uploadedFrom.Value.ToUniversalTime());
        }

        if (uploadedTo is not null)
        {
            query = query.Where(media => media.CreatedAt <= uploadedTo.Value.ToUniversalTime());
        }

        var mediaAssets = await query
            .OrderByDescending(media => media.CreatedAt)
            .ToListAsync(cancellationToken);

        var items = new List<MediaResponse>(mediaAssets.Count);
        foreach (var media in mediaAssets)
        {
            var referenceCount = await CountMediaReferences(media.Id, media.ObjectKey, cancellationToken);
            var isReferenced = referenceCount > 0;

            if (string.Equals(referenceState, "Referenced", StringComparison.OrdinalIgnoreCase) && !isReferenced)
            {
                continue;
            }

            if (string.Equals(referenceState, "Unreferenced", StringComparison.OrdinalIgnoreCase) && isReferenced)
            {
                continue;
            }

            items.Add(ToResponse(media, referenceCount));
        }

        return new { items, nextCursor = (string?)null, hasMore = false };
    }

    [HttpPost]
    [RequestSizeLimit(MaxFileSize + 1024)]
    public async Task<ActionResult<MediaResponse>> Upload(IFormFile file, CancellationToken cancellationToken)
    {
        var validation = ValidateFile(file);
        if (validation is not null)
        {
            return BadRequest(new { validation.Code, validation.Message, traceId = HttpContext.TraceIdentifier });
        }

        var asset = CreateMediaAsset(file);
        await mediaStore.SaveOriginalAndThumbnailAsync(file, asset.ObjectKey, asset.ThumbnailObjectKey!, cancellationToken);
        db.MediaAssets.Add(asset);
        await db.SaveChangesAsync(cancellationToken);
        return ToResponse(asset, referenceCount: 0);
    }

    [HttpPut("{id:guid}/file")]
    [RequestSizeLimit(MaxFileSize + 1024)]
    public async Task<ActionResult<MediaResponse>> Replace(Guid id, IFormFile file, CancellationToken cancellationToken)
    {
        var media = await db.MediaAssets.FirstOrDefaultAsync(item => item.Id == id && item.DeletedAt == null, cancellationToken);
        if (media is null)
        {
            return NotFound();
        }

        var validation = ValidateFile(file);
        if (validation is not null)
        {
            return BadRequest(new { validation.Code, validation.Message, traceId = HttpContext.TraceIdentifier });
        }

        media.ThumbnailObjectKey ??= CreateThumbnailObjectKey();
        await mediaStore.SaveOriginalAndThumbnailAsync(file, media.ObjectKey, media.ThumbnailObjectKey, cancellationToken);

        var extension = Path.GetExtension(file.FileName);
        media.FileName = Path.GetFileName(file.FileName);
        media.ContentType = SupportedContentTypes[extension];
        media.SizeBytes = file.Length;
        media.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);

        var referenceCount = await CountMediaReferences(media.Id, media.ObjectKey, cancellationToken);
        return ToResponse(media, referenceCount);
    }

    [HttpPost("batch")]
    [RequestSizeLimit((MaxFileSize + 1024) * 20)]
    public async Task<object> BatchUpload(IReadOnlyCollection<IFormFile> files, CancellationToken cancellationToken)
    {
        var results = new List<MediaUploadResult>(files.Count);

        foreach (var file in files)
        {
            var validation = ValidateFile(file);
            if (validation is not null)
            {
                results.Add(MediaUploadResult.Failed(Path.GetFileName(file.FileName), validation.Code, validation.Message));
                continue;
            }

            var asset = CreateMediaAsset(file);
            await mediaStore.SaveOriginalAndThumbnailAsync(file, asset.ObjectKey, asset.ThumbnailObjectKey!, cancellationToken);
            db.MediaAssets.Add(asset);
            results.Add(MediaUploadResult.Uploaded(asset.FileName, ToResponse(asset, referenceCount: 0)));
        }

        await db.SaveChangesAsync(cancellationToken);
        return new { items = results };
    }

    [HttpPost("batch/delete")]
    public async Task<IActionResult> BatchDelete(BatchIdsRequest request, CancellationToken cancellationToken)
    {
        var ids = request.Ids.Distinct().ToArray();
        var mediaAssets = await db.MediaAssets
            .Where(item => ids.Contains(item.Id) && item.DeletedAt == null)
            .ToListAsync(cancellationToken);

        foreach (var media in mediaAssets)
        {
            if (await CountMediaReferences(media.Id, media.ObjectKey, cancellationToken) > 0)
            {
                return Conflict(new { code = "MEDIA_IN_USE", message = "One or more media assets are referenced by content.", traceId = HttpContext.TraceIdentifier });
            }
        }

        var now = DateTimeOffset.UtcNow;
        foreach (var media in mediaAssets)
        {
            media.DeletedAt = now;
        }

        await db.SaveChangesAsync(cancellationToken);
        return Ok(new { affected = mediaAssets.Count });
    }

    [HttpGet("{id:guid}/references")]
    public async Task<IActionResult> References(Guid id, CancellationToken cancellationToken)
    {
        var media = await db.MediaAssets.FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (media is null)
        {
            return NotFound();
        }

        var items = new List<MediaReferenceSourceResponse>();

        var postReferences = await db.Posts
            .Where(post =>
                post.DeletedAt == null &&
                (post.CoverMediaId == id || post.Markdown.Contains(media.ObjectKey)))
            .OrderByDescending(post => post.UpdatedAt)
            .Select(post => new
            {
                post.Id,
                post.Title,
                post.Markdown,
                IsCover = post.CoverMediaId == id
            })
            .ToListAsync(cancellationToken);
        items.AddRange(postReferences.Select(post => new MediaReferenceSourceResponse(
            "Post",
            post.Id,
            post.Title,
            post.IsCover ? "Cover" : "Markdown",
            post.IsCover ? "Cover image" : ExtractMarkdownReferenceSnippet(post.Markdown, media.ObjectKey))));

        var columns = await db.Columns
            .Where(column => column.DeletedAt == null && column.CoverMediaId == id)
            .OrderByDescending(column => column.UpdatedAt)
            .Select(column => new MediaReferenceSourceResponse(
                "Column",
                column.Id,
                column.Title,
                "Cover",
                "Cover image"))
            .ToListAsync(cancellationToken);
        items.AddRange(columns);

        var moments = await db.Moments
            .Where(moment => moment.DeletedAt == null && moment.ImageMediaId == id)
            .OrderByDescending(moment => moment.UpdatedAt)
            .Select(moment => new MediaReferenceSourceResponse(
                "Moment",
                moment.Id,
                "Moment",
                "Image",
                moment.Markdown.Length > 100 ? moment.Markdown.Substring(0, 100) : moment.Markdown))
            .ToListAsync(cancellationToken);
        items.AddRange(moments);

        var settings = await db.SiteSettings
            .Where(settings => settings.LogoMediaId == id || settings.DefaultOgMediaId == id)
            .ToListAsync(cancellationToken);
        foreach (var setting in settings)
        {
            if (setting.LogoMediaId == id)
            {
                items.Add(new MediaReferenceSourceResponse("SiteSettings", setting.Id, "Logo", "Logo", setting.SiteName));
            }

            if (setting.DefaultOgMediaId == id)
            {
                items.Add(new MediaReferenceSourceResponse("SiteSettings", setting.Id, "Default OG Image", "DefaultOgImage", setting.SiteName));
            }
        }

        return Ok(new { items, nextCursor = (string?)null, hasMore = false });
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var media = await db.MediaAssets.FirstOrDefaultAsync(item => item.Id == id && item.DeletedAt == null, cancellationToken);
        if (media is null)
        {
            return NotFound();
        }

        if (await CountMediaReferences(media.Id, media.ObjectKey, cancellationToken) > 0)
        {
            return Conflict(new { code = "MEDIA_IN_USE", message = "Media is referenced by content.", traceId = HttpContext.TraceIdentifier });
        }

        media.DeletedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return Ok(new { deleted = true });
    }

    private async Task<int> CountMediaReferences(Guid id, string objectKey, CancellationToken cancellationToken)
    {
        var postCount = await db.Posts.CountAsync(post =>
                post.DeletedAt == null &&
                (post.CoverMediaId == id || post.Markdown.Contains(objectKey)),
                cancellationToken);
        var columnCount = await db.Columns.CountAsync(column => column.DeletedAt == null && column.CoverMediaId == id, cancellationToken);
        var momentCount = await db.Moments.CountAsync(moment => moment.DeletedAt == null && moment.ImageMediaId == id, cancellationToken);
        var logoCount = await db.SiteSettings.CountAsync(settings => settings.LogoMediaId == id, cancellationToken);
        var defaultOgCount = await db.SiteSettings.CountAsync(settings => settings.DefaultOgMediaId == id, cancellationToken);

        return postCount + columnCount + momentCount + logoCount + defaultOgCount;
    }

    private static string ExtractMarkdownReferenceSnippet(string markdown, string objectKey)
    {
        var index = markdown.IndexOf(objectKey, StringComparison.OrdinalIgnoreCase);
        if (index < 0)
        {
            return "Markdown image";
        }

        const int radius = 90;
        var start = Math.Max(0, index - radius);
        var length = Math.Min(markdown.Length - start, objectKey.Length + radius * 2);
        var snippet = markdown.Substring(start, length)
            .Replace("\r", " ", StringComparison.Ordinal)
            .Replace("\n", " ", StringComparison.Ordinal)
            .Trim();

        if (start > 0)
        {
            snippet = $"...{snippet}";
        }

        if (start + length < markdown.Length)
        {
            snippet = $"{snippet}...";
        }

        return snippet;
    }

    private static MediaResponse ToResponse(MediaAsset media, int referenceCount)
    {
        return new MediaResponse(
            media.Id,
            media.FileName,
            media.ObjectKey,
            media.ContentType,
            media.SizeBytes,
            media.CreatedAt,
            media.UpdatedAt,
            BuildMediaUrl(media.ObjectKey, media.UpdatedAt),
            BuildMediaUrl(media.ThumbnailObjectKey ?? media.ObjectKey, media.UpdatedAt),
            referenceCount > 0,
            referenceCount);
    }

    private static MediaAsset CreateMediaAsset(IFormFile file)
    {
        var extension = Path.GetExtension(file.FileName);
        var now = DateTimeOffset.UtcNow;
        var token = Guid.NewGuid().ToString("N");

        return new MediaAsset
        {
            FileName = Path.GetFileName(file.FileName),
            ObjectKey = $"media/{now:yyyy/MM}/{token}{extension.ToLowerInvariant()}",
            ThumbnailObjectKey = $"media/thumbs/{now:yyyy/MM}/{token}.webp",
            ContentType = SupportedContentTypes[extension],
            SizeBytes = file.Length,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    private static string CreateThumbnailObjectKey()
    {
        var now = DateTimeOffset.UtcNow;
        var token = Guid.NewGuid().ToString("N");
        return $"media/thumbs/{now:yyyy/MM}/{token}.webp";
    }

    private static string BuildMediaUrl(string objectKey, DateTimeOffset version)
    {
        return $"/media/{objectKey}?v={version.ToUnixTimeMilliseconds()}";
    }

    private static MediaValidationError? ValidateFile(IFormFile file)
    {
        if (file.Length <= 0)
        {
            return new MediaValidationError("EMPTY_FILE", "File is empty.");
        }

        if (file.Length > MaxFileSize)
        {
            return new MediaValidationError("FILE_TOO_LARGE", "Image must be 10MB or smaller.");
        }

        var extension = Path.GetExtension(file.FileName);
        if (!SupportedContentTypes.ContainsKey(extension))
        {
            return new MediaValidationError("UNSUPPORTED_MEDIA_TYPE", "Only JPEG, PNG, WebP and GIF images are supported.");
        }

        return null;
    }

    public sealed record MediaResponse(
        Guid Id,
        string FileName,
        string ObjectKey,
        string ContentType,
        long SizeBytes,
        DateTimeOffset CreatedAt,
        DateTimeOffset UpdatedAt,
        string PublicUrl,
        string ThumbnailUrl,
        bool IsReferenced,
        int ReferenceCount);

    public sealed record MediaUploadResult(
        string FileName,
        bool Success,
        MediaResponse? Media,
        string? Code,
        string? Message)
    {
        public static MediaUploadResult Uploaded(string fileName, MediaResponse media)
        {
            return new MediaUploadResult(fileName, true, media, null, null);
        }

        public static MediaUploadResult Failed(string fileName, string code, string message)
        {
            return new MediaUploadResult(fileName, false, null, code, message);
        }
    }

    private sealed record MediaValidationError(string Code, string Message);

    public sealed record BatchIdsRequest(IReadOnlyCollection<Guid> Ids);

    public sealed record MediaReferenceSourceResponse(
        string Type,
        Guid TargetId,
        string Title,
        string Location,
        string Summary);
}
