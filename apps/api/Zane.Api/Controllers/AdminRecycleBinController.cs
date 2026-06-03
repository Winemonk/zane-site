using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Zane.Api.Auditing;
using Zane.Api.Content;
using Zane.Infrastructure.Persistence;

namespace Zane.Api.Controllers;

[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/v1/admin/recycle-bin")]
public sealed class AdminRecycleBinController : ControllerBase
{
    private readonly AppDbContext db;
    private readonly LocalMediaStore mediaStore;

    public AdminRecycleBinController(AppDbContext db, LocalMediaStore mediaStore)
    {
        this.db = db;
        this.mediaStore = mediaStore;
    }

    [HttpGet]
    public async Task<object> List([FromQuery] string? type, CancellationToken cancellationToken)
    {
        var items = new List<RecycleBinItemResponse>();

        if (string.IsNullOrWhiteSpace(type) || type.Equals("Post", StringComparison.OrdinalIgnoreCase))
        {
            var posts = await db.Posts
                .Where(post => post.DeletedAt != null)
                .OrderByDescending(post => post.DeletedAt)
                .Select(post => new RecycleBinItemResponse(
                    post.Id,
                    "Post",
                    post.Title,
                    post.Summary,
                    post.DeletedAt!.Value,
                    post.DeletedBy))
                .ToListAsync(cancellationToken);
            items.AddRange(posts);
        }

        if (string.IsNullOrWhiteSpace(type) || type.Equals("Category", StringComparison.OrdinalIgnoreCase))
        {
            var categories = await db.Categories
                .Where(category => category.DeletedAt != null)
                .OrderByDescending(category => category.DeletedAt)
                .Select(category => new RecycleBinItemResponse(
                    category.Id,
                    "Category",
                    category.Name,
                    category.Slug,
                    category.DeletedAt!.Value,
                    category.DeletedBy))
                .ToListAsync(cancellationToken);
            items.AddRange(categories);
        }

        if (string.IsNullOrWhiteSpace(type) || type.Equals("Tag", StringComparison.OrdinalIgnoreCase))
        {
            var tags = await db.Tags
                .Where(tag => tag.DeletedAt != null)
                .OrderByDescending(tag => tag.DeletedAt)
                .Select(tag => new RecycleBinItemResponse(
                    tag.Id,
                    "Tag",
                    tag.Name,
                    tag.Slug,
                    tag.DeletedAt!.Value,
                    tag.DeletedBy))
                .ToListAsync(cancellationToken);
            items.AddRange(tags);
        }

        if (string.IsNullOrWhiteSpace(type) || type.Equals("Media", StringComparison.OrdinalIgnoreCase))
        {
            var mediaAssets = await db.MediaAssets
                .Where(media => media.DeletedAt != null)
                .OrderByDescending(media => media.DeletedAt)
                .ToListAsync(cancellationToken);

            foreach (var media in mediaAssets)
            {
                var referenceCount = await CountMediaReferences(media.Id, media.ObjectKey, cancellationToken);
                items.Add(new RecycleBinItemResponse(
                    media.Id,
                    "Media",
                    media.FileName,
                    media.ObjectKey,
                    media.DeletedAt!.Value,
                    media.DeletedBy,
                    referenceCount > 0,
                    referenceCount));
            }
        }

        if (string.IsNullOrWhiteSpace(type) || type.Equals("Column", StringComparison.OrdinalIgnoreCase))
        {
            var columns = await db.Columns
                .Where(column => column.DeletedAt != null)
                .OrderByDescending(column => column.DeletedAt)
                .Select(column => new RecycleBinItemResponse(
                    column.Id,
                    "Column",
                    column.Title,
                    column.Summary,
                    column.DeletedAt!.Value,
                    column.DeletedBy))
                .ToListAsync(cancellationToken);
            items.AddRange(columns);
        }

        if (string.IsNullOrWhiteSpace(type) || type.Equals("Moment", StringComparison.OrdinalIgnoreCase))
        {
            var moments = await db.Moments
                .Where(moment => moment.DeletedAt != null)
                .OrderByDescending(moment => moment.DeletedAt)
                .Select(moment => new RecycleBinItemResponse(
                    moment.Id,
                    "Moment",
                    "Moment",
                    moment.Markdown.Length > 100 ? moment.Markdown.Substring(0, 100) : moment.Markdown,
                    moment.DeletedAt!.Value,
                    moment.DeletedBy))
                .ToListAsync(cancellationToken);
            items.AddRange(moments);
        }

        items = items.OrderByDescending(item => item.DeletedAt).ToList();
        return new { items, nextCursor = (string?)null, hasMore = false };
    }

    [HttpPost("posts/{id:guid}/restore")]
    public async Task<IActionResult> RestorePost(Guid id, CancellationToken cancellationToken)
    {
        var post = await db.Posts.FirstOrDefaultAsync(item => item.Id == id && item.DeletedAt != null, cancellationToken);
        if (post is null)
        {
            return NotFound();
        }

        if (await db.Posts.AnyAsync(item => item.Id != id && item.DeletedAt == null && item.Slug == post.Slug, cancellationToken))
        {
            return Conflict(new { code = "SLUG_EXISTS", message = "Current post slug already exists.", traceId = HttpContext.TraceIdentifier });
        }

        post.DeletedAt = null;
        post.DeletedBy = null;
        post.UpdatedAt = DateTimeOffset.UtcNow;
        db.AuditLogs.Add(AdminAudit.FromClaims(
            User,
            "PostRestored",
            "Post",
            post.Id,
            post.Title,
            "Post was restored from recycle bin."));
        await db.SaveChangesAsync(cancellationToken);
        return Ok(new { restored = true });
    }

    [HttpDelete("posts/{id:guid}")]
    public async Task<IActionResult> PermanentlyDeletePost(Guid id, CancellationToken cancellationToken)
    {
        var post = await db.Posts.FirstOrDefaultAsync(item => item.Id == id && item.DeletedAt != null, cancellationToken);
        if (post is null)
        {
            return NotFound();
        }

        var relations = await db.PostTags.Where(item => item.PostId == id).ToListAsync(cancellationToken);
        db.AuditLogs.Add(AdminAudit.FromClaims(
            User,
            "PostPermanentlyDeleted",
            "Post",
            post.Id,
            post.Title,
            "Post was permanently deleted."));
        db.PostTags.RemoveRange(relations);
        db.Posts.Remove(post);
        await db.SaveChangesAsync(cancellationToken);
        return Ok(new { deleted = true });
    }

    [HttpPost("categories/{id:guid}/restore")]
    public async Task<IActionResult> RestoreCategory(Guid id, CancellationToken cancellationToken)
    {
        var category = await db.Categories.FirstOrDefaultAsync(item => item.Id == id && item.DeletedAt != null, cancellationToken);
        if (category is null)
        {
            return NotFound();
        }

        if (await db.Categories.AnyAsync(item => item.Id != id && item.DeletedAt == null && item.Slug == category.Slug, cancellationToken))
        {
            return Conflict(new { code = "SLUG_EXISTS", message = "Current category slug already exists.", traceId = HttpContext.TraceIdentifier });
        }

        category.DeletedAt = null;
        category.DeletedBy = null;
        category.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return Ok(new { restored = true });
    }

    [HttpDelete("categories/{id:guid}")]
    public async Task<IActionResult> PermanentlyDeleteCategory(Guid id, CancellationToken cancellationToken)
    {
        var category = await db.Categories.FirstOrDefaultAsync(item => item.Id == id && item.DeletedAt != null, cancellationToken);
        if (category is null)
        {
            return NotFound();
        }

        if (await db.Posts.AnyAsync(post => post.CategoryId == id, cancellationToken))
        {
            return Conflict(new { code = "CATEGORY_IN_USE", message = "Category has related posts.", traceId = HttpContext.TraceIdentifier });
        }

        db.Categories.Remove(category);
        await db.SaveChangesAsync(cancellationToken);
        return Ok(new { deleted = true });
    }

    [HttpPost("tags/{id:guid}/restore")]
    public async Task<IActionResult> RestoreTag(Guid id, CancellationToken cancellationToken)
    {
        var tag = await db.Tags.FirstOrDefaultAsync(item => item.Id == id && item.DeletedAt != null, cancellationToken);
        if (tag is null)
        {
            return NotFound();
        }

        if (await db.Tags.AnyAsync(item => item.Id != id && item.DeletedAt == null && item.Slug == tag.Slug, cancellationToken))
        {
            return Conflict(new { code = "SLUG_EXISTS", message = "Current tag slug already exists.", traceId = HttpContext.TraceIdentifier });
        }

        tag.DeletedAt = null;
        tag.DeletedBy = null;
        tag.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return Ok(new { restored = true });
    }

    [HttpDelete("tags/{id:guid}")]
    public async Task<IActionResult> PermanentlyDeleteTag(Guid id, CancellationToken cancellationToken)
    {
        var tag = await db.Tags.FirstOrDefaultAsync(item => item.Id == id && item.DeletedAt != null, cancellationToken);
        if (tag is null)
        {
            return NotFound();
        }

        if (await db.PostTags.AnyAsync(postTag => postTag.TagId == id, cancellationToken))
        {
            return Conflict(new { code = "TAG_IN_USE", message = "Tag has related posts.", traceId = HttpContext.TraceIdentifier });
        }

        db.Tags.Remove(tag);
        await db.SaveChangesAsync(cancellationToken);
        return Ok(new { deleted = true });
    }

    [HttpPost("media/{id:guid}/restore")]
    public async Task<IActionResult> RestoreMedia(Guid id, CancellationToken cancellationToken)
    {
        var media = await db.MediaAssets.FirstOrDefaultAsync(item => item.Id == id && item.DeletedAt != null, cancellationToken);
        if (media is null)
        {
            return NotFound();
        }

        if (await db.MediaAssets.AnyAsync(item => item.Id != id && item.DeletedAt == null && item.ObjectKey == media.ObjectKey, cancellationToken))
        {
            return Conflict(new { code = "OBJECT_KEY_EXISTS", message = "Current media object key already exists.", traceId = HttpContext.TraceIdentifier });
        }

        media.DeletedAt = null;
        media.DeletedBy = null;
        await db.SaveChangesAsync(cancellationToken);
        return Ok(new { restored = true });
    }

    [HttpPost("media/batch/restore")]
    public async Task<IActionResult> RestoreMediaBatch(BatchIdsRequest request, CancellationToken cancellationToken)
    {
        var ids = request.Ids.Distinct().ToArray();
        var mediaAssets = await db.MediaAssets
            .Where(item => ids.Contains(item.Id) && item.DeletedAt != null)
            .ToListAsync(cancellationToken);

        foreach (var media in mediaAssets)
        {
            if (await db.MediaAssets.AnyAsync(item =>
                    item.Id != media.Id &&
                    item.DeletedAt == null &&
                    item.ObjectKey == media.ObjectKey,
                    cancellationToken))
            {
                return Conflict(new { code = "OBJECT_KEY_EXISTS", message = "Current media object key already exists.", traceId = HttpContext.TraceIdentifier });
            }

            media.DeletedAt = null;
            media.DeletedBy = null;
        }

        await db.SaveChangesAsync(cancellationToken);
        return Ok(new { affected = mediaAssets.Count });
    }

    [HttpPost("columns/{id:guid}/restore")]
    public async Task<IActionResult> RestoreColumn(Guid id, CancellationToken cancellationToken)
    {
        var column = await db.Columns.FirstOrDefaultAsync(item => item.Id == id && item.DeletedAt != null, cancellationToken);
        if (column is null)
        {
            return NotFound();
        }

        if (await db.Columns.AnyAsync(item => item.Id != id && item.DeletedAt == null && item.Slug == column.Slug, cancellationToken))
        {
            return Conflict(new { code = "SLUG_EXISTS", message = "Current column slug already exists.", traceId = HttpContext.TraceIdentifier });
        }

        column.DeletedAt = null;
        column.DeletedBy = null;
        column.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return Ok(new { restored = true });
    }

    [HttpDelete("media/{id:guid}")]
    public async Task<IActionResult> PermanentlyDeleteMedia(Guid id, CancellationToken cancellationToken)
    {
        var media = await db.MediaAssets.FirstOrDefaultAsync(item => item.Id == id && item.DeletedAt != null, cancellationToken);
        if (media is null)
        {
            return NotFound();
        }

        if (await IsMediaReferenced(media.Id, media.ObjectKey, cancellationToken))
        {
            return Conflict(new { code = "MEDIA_IN_USE", message = "Media is referenced by content.", traceId = HttpContext.TraceIdentifier });
        }

        mediaStore.DeleteIfExists(media.ObjectKey);
        mediaStore.DeleteIfExists(media.ThumbnailObjectKey);
        db.MediaAssets.Remove(media);
        await db.SaveChangesAsync(cancellationToken);
        return Ok(new { deleted = true });
    }

    [HttpPost("media/batch/delete")]
    public async Task<IActionResult> PermanentlyDeleteMediaBatch(BatchIdsRequest request, CancellationToken cancellationToken)
    {
        var ids = request.Ids.Distinct().ToArray();
        var mediaAssets = await db.MediaAssets
            .Where(item => ids.Contains(item.Id) && item.DeletedAt != null)
            .ToListAsync(cancellationToken);

        foreach (var media in mediaAssets)
        {
            if (await IsMediaReferenced(media.Id, media.ObjectKey, cancellationToken))
            {
                return Conflict(new { code = "MEDIA_IN_USE", message = "Media is referenced by content.", traceId = HttpContext.TraceIdentifier });
            }
        }

        foreach (var media in mediaAssets)
        {
            mediaStore.DeleteIfExists(media.ObjectKey);
            mediaStore.DeleteIfExists(media.ThumbnailObjectKey);
        }

        db.MediaAssets.RemoveRange(mediaAssets);
        await db.SaveChangesAsync(cancellationToken);
        return Ok(new { affected = mediaAssets.Count });
    }

    [HttpDelete("columns/{id:guid}")]
    public async Task<IActionResult> PermanentlyDeleteColumn(Guid id, CancellationToken cancellationToken)
    {
        var column = await db.Columns.FirstOrDefaultAsync(item => item.Id == id && item.DeletedAt != null, cancellationToken);
        if (column is null)
        {
            return NotFound();
        }

        db.Columns.Remove(column);
        await db.SaveChangesAsync(cancellationToken);
        return Ok(new { deleted = true });
    }

    [HttpPost("moments/{id:guid}/restore")]
    public async Task<IActionResult> RestoreMoment(Guid id, CancellationToken cancellationToken)
    {
        var moment = await db.Moments.FirstOrDefaultAsync(item => item.Id == id && item.DeletedAt != null, cancellationToken);
        if (moment is null)
        {
            return NotFound();
        }

        moment.DeletedAt = null;
        moment.DeletedBy = null;
        moment.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return Ok(new { restored = true });
    }

    [HttpDelete("moments/{id:guid}")]
    public async Task<IActionResult> PermanentlyDeleteMoment(Guid id, CancellationToken cancellationToken)
    {
        var moment = await db.Moments.FirstOrDefaultAsync(item => item.Id == id && item.DeletedAt != null, cancellationToken);
        if (moment is null)
        {
            return NotFound();
        }

        db.Moments.Remove(moment);
        await db.SaveChangesAsync(cancellationToken);
        return Ok(new { deleted = true });
    }

    public sealed record RecycleBinItemResponse(
        Guid Id,
        string Type,
        string Title,
        string Summary,
        DateTimeOffset DeletedAt,
        Guid? DeletedBy,
        bool? IsReferenced = null,
        int? ReferenceCount = null);

    public sealed record BatchIdsRequest(IReadOnlyCollection<Guid> Ids);

    private async Task<bool> IsMediaReferenced(Guid id, string objectKey, CancellationToken cancellationToken)
    {
        return await CountMediaReferences(id, objectKey, cancellationToken) > 0;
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
}
