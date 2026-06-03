using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Zane.Api.Auditing;
using Zane.Api.Content;
using Zane.Domain.Content;
using Zane.Infrastructure.Persistence;

namespace Zane.Api.Controllers;

[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/v1/admin/posts")]
public sealed class AdminPostsController : ControllerBase
{
    private readonly AppDbContext db;
    private readonly MarkdownRenderer renderer;

    public AdminPostsController(AppDbContext db, MarkdownRenderer renderer)
    {
        this.db = db;
        this.renderer = renderer;
    }

    [HttpGet]
    public async Task<object> List(
        [FromQuery] string? keyword,
        [FromQuery] string? status,
        [FromQuery] string? visibility,
        [FromQuery] Guid? categoryId,
        [FromQuery] Guid? columnId,
        CancellationToken cancellationToken)
    {
        var query = db.Posts
            .Include(post => post.Category)
            .Include(post => post.Column)
            .Include(post => post.Tags)
            .ThenInclude(postTag => postTag.Tag)
            .Where(post => post.DeletedAt == null)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var normalizedKeyword = keyword.Trim();
            query = query.Where(post => post.Title.Contains(normalizedKeyword) || post.Summary.Contains(normalizedKeyword));
        }

        if (Enum.TryParse<PostStatus>(status, ignoreCase: true, out var parsedStatus))
        {
            query = query.Where(post => post.Status == parsedStatus);
        }

        if (Enum.TryParse<ContentVisibility>(visibility, ignoreCase: true, out var parsedVisibility))
        {
            query = query.Where(post => post.Visibility == parsedVisibility);
        }

        if (categoryId is not null)
        {
            query = query.Where(post => post.CategoryId == categoryId);
        }

        if (columnId is not null)
        {
            query = query.Where(post => post.ColumnId == columnId);
        }

        var posts = await query
            .OrderByDescending(post => post.UpdatedAt)
            .ToListAsync(cancellationToken);

        var items = posts.Select(ToAdminResponse).ToList();

        return new { items, nextCursor = (string?)null, hasMore = false };
    }

    [HttpPost]
    public async Task<ActionResult<AdminPostResponse>> Create(CreatePostRequest request, CancellationToken cancellationToken)
    {
        if (await db.Posts.AnyAsync(post => post.DeletedAt == null && post.Slug == request.Slug, cancellationToken))
        {
            return Conflict(new { code = "SLUG_EXISTS", message = "Slug already exists.", traceId = HttpContext.TraceIdentifier });
        }

        if (request.CategoryId is not null &&
            !await db.Categories.AnyAsync(category => category.Id == request.CategoryId && category.DeletedAt == null, cancellationToken))
        {
            return BadRequest(new { code = "CATEGORY_NOT_FOUND", message = "Category does not exist.", traceId = HttpContext.TraceIdentifier });
        }

        if (request.ColumnId is not null &&
            !await db.Columns.AnyAsync(column => column.Id == request.ColumnId && column.DeletedAt == null, cancellationToken))
        {
            return BadRequest(new { code = "COLUMN_NOT_FOUND", message = "Column does not exist.", traceId = HttpContext.TraceIdentifier });
        }

        if (request.CoverMediaId is not null &&
            !await db.MediaAssets.AnyAsync(media => media.Id == request.CoverMediaId && media.DeletedAt == null, cancellationToken))
        {
            return BadRequest(new { code = "COVER_MEDIA_NOT_FOUND", message = "Cover media does not exist.", traceId = HttpContext.TraceIdentifier });
        }

        var tags = await db.Tags
            .Where(tag => request.TagIds.Contains(tag.Id) && tag.DeletedAt == null)
            .ToListAsync(cancellationToken);

        if (tags.Count != request.TagIds.Distinct().Count())
        {
            return BadRequest(new { code = "TAG_NOT_FOUND", message = "One or more tags do not exist.", traceId = HttpContext.TraceIdentifier });
        }

        var now = DateTimeOffset.UtcNow;
        var post = new Post
        {
            Title = request.Title.Trim(),
            Slug = request.Slug.Trim(),
            Summary = request.Summary.Trim(),
            Markdown = request.Markdown,
            Html = renderer.Render(request.Markdown),
            CategoryId = request.CategoryId,
            ColumnId = request.ColumnId,
            CoverMediaId = request.CoverMediaId,
            Visibility = ParseVisibility(request.Visibility),
            ReadMinutes = ReadTime.FromMarkdown(request.Markdown),
            CreatedAt = now,
            UpdatedAt = now,
            ContentUpdatedAt = null,
            Tags = tags.Select(tag => new PostTag { TagId = tag.Id }).ToList()
        };

        db.Posts.Add(post);
        await db.SaveChangesAsync(cancellationToken);
        await LoadPostGraph(post, cancellationToken);
        return ToAdminResponse(post);
    }

    [HttpPost("batch/publish")]
    public async Task<object> BatchPublish(BatchPostActionRequest request, CancellationToken cancellationToken)
    {
        var ids = request.Ids.Distinct().ToArray();
        var posts = await db.Posts
            .Where(post => ids.Contains(post.Id) && post.DeletedAt == null)
            .ToListAsync(cancellationToken);
        var now = DateTimeOffset.UtcNow;

        foreach (var post in posts)
        {
            post.Status = PostStatus.Published;
            post.PublishedAt ??= now;
            post.ContentUpdatedAt = now;
            post.ScheduledPublishAt = null;
            post.UpdatedAt = now;
            db.AuditLogs.Add(PostAuditLog(post, "PostPublished", "Post was published."));
        }

        await db.SaveChangesAsync(cancellationToken);
        return new { affected = posts.Count };
    }

    [HttpPost("batch/draft")]
    public async Task<object> BatchDraft(BatchPostActionRequest request, CancellationToken cancellationToken)
    {
        var ids = request.Ids.Distinct().ToArray();
        var posts = await db.Posts
            .Where(post => ids.Contains(post.Id) && post.DeletedAt == null)
            .ToListAsync(cancellationToken);
        var now = DateTimeOffset.UtcNow;

        foreach (var post in posts)
        {
            post.Status = PostStatus.Draft;
            post.ScheduledPublishAt = null;
            post.UpdatedAt = now;
            db.AuditLogs.Add(PostAuditLog(post, "PostDrafted", "Post was set to draft."));
        }

        await db.SaveChangesAsync(cancellationToken);
        return new { affected = posts.Count };
    }

    [HttpPost("batch/delete")]
    public async Task<object> BatchDelete(BatchPostActionRequest request, CancellationToken cancellationToken)
    {
        var ids = request.Ids.Distinct().ToArray();
        var posts = await db.Posts
            .Where(post => ids.Contains(post.Id) && post.DeletedAt == null)
            .ToListAsync(cancellationToken);
        var now = DateTimeOffset.UtcNow;

        foreach (var post in posts)
        {
            post.DeletedAt = now;
            post.UpdatedAt = now;
            db.AuditLogs.Add(PostAuditLog(post, "PostDeleted", "Post was moved to recycle bin."));
        }

        await db.SaveChangesAsync(cancellationToken);
        return new { affected = posts.Count };
    }

    [HttpPost("{id:guid}/publish")]
    public async Task<ActionResult<AdminPostResponse>> Publish(Guid id, CancellationToken cancellationToken)
    {
        var post = await db.Posts
            .Include(item => item.Category)
            .Include(item => item.Column)
            .Include(item => item.Tags)
            .ThenInclude(postTag => postTag.Tag)
            .FirstOrDefaultAsync(item => item.Id == id && item.DeletedAt == null, cancellationToken);

        if (post is null)
        {
            return NotFound();
        }

        var now = DateTimeOffset.UtcNow;
        post.Status = PostStatus.Published;
        post.PublishedAt ??= now;
        post.ContentUpdatedAt = now;
        post.ScheduledPublishAt = null;
        post.UpdatedAt = now;
        db.AuditLogs.Add(PostAuditLog(post, "PostPublished", "Post was published."));
        await db.SaveChangesAsync(cancellationToken);
        return ToAdminResponse(post);
    }

    [HttpPost("{id:guid}/schedule")]
    public async Task<ActionResult<AdminPostResponse>> Schedule(Guid id, SchedulePostRequest request, CancellationToken cancellationToken)
    {
        var post = await db.Posts
            .Include(item => item.Category)
            .Include(item => item.Column)
            .Include(item => item.Tags)
            .ThenInclude(postTag => postTag.Tag)
            .FirstOrDefaultAsync(item => item.Id == id && item.DeletedAt == null, cancellationToken);

        if (post is null)
        {
            return NotFound();
        }

        if (request.PublishAt <= DateTimeOffset.UtcNow)
        {
            return BadRequest(new { code = "INVALID_SCHEDULE_TIME", message = "Schedule time must be in the future.", traceId = HttpContext.TraceIdentifier });
        }

        post.Status = PostStatus.Draft;
        post.ScheduledPublishAt = request.PublishAt.ToUniversalTime();
        post.UpdatedAt = DateTimeOffset.UtcNow;
        db.AuditLogs.Add(PostAuditLog(
            post,
            "PostScheduled",
            $"Post was scheduled for {post.ScheduledPublishAt:O}."));
        await db.SaveChangesAsync(cancellationToken);
        return ToAdminResponse(post);
    }

    [HttpPost("{id:guid}/draft")]
    public async Task<ActionResult<AdminPostResponse>> SetDraft(Guid id, CancellationToken cancellationToken)
    {
        var post = await db.Posts
            .Include(item => item.Category)
            .Include(item => item.Column)
            .Include(item => item.Tags)
            .ThenInclude(postTag => postTag.Tag)
            .FirstOrDefaultAsync(item => item.Id == id && item.DeletedAt == null, cancellationToken);

        if (post is null)
        {
            return NotFound();
        }

        post.Status = PostStatus.Draft;
        post.ScheduledPublishAt = null;
        post.UpdatedAt = DateTimeOffset.UtcNow;
        db.AuditLogs.Add(PostAuditLog(post, "PostDrafted", "Post was set to draft."));
        await db.SaveChangesAsync(cancellationToken);
        return ToAdminResponse(post);
    }

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<AdminPostResponse>> Update(Guid id, CreatePostRequest request, CancellationToken cancellationToken)
    {
        var post = await db.Posts
            .Include(item => item.Category)
            .Include(item => item.Column)
            .Include(item => item.Tags)
            .ThenInclude(postTag => postTag.Tag)
            .FirstOrDefaultAsync(item => item.Id == id && item.DeletedAt == null, cancellationToken);

        if (post is null)
        {
            return NotFound();
        }

        if (await db.Posts.AnyAsync(item => item.Id != id && item.DeletedAt == null && item.Slug == request.Slug, cancellationToken))
        {
            return Conflict(new { code = "SLUG_EXISTS", message = "Slug already exists.", traceId = HttpContext.TraceIdentifier });
        }

        if (request.CategoryId is not null &&
            !await db.Categories.AnyAsync(category => category.Id == request.CategoryId && category.DeletedAt == null, cancellationToken))
        {
            return BadRequest(new { code = "CATEGORY_NOT_FOUND", message = "Category does not exist.", traceId = HttpContext.TraceIdentifier });
        }

        if (request.ColumnId is not null &&
            !await db.Columns.AnyAsync(column => column.Id == request.ColumnId && column.DeletedAt == null, cancellationToken))
        {
            return BadRequest(new { code = "COLUMN_NOT_FOUND", message = "Column does not exist.", traceId = HttpContext.TraceIdentifier });
        }

        if (request.CoverMediaId is not null &&
            !await db.MediaAssets.AnyAsync(media => media.Id == request.CoverMediaId && media.DeletedAt == null, cancellationToken))
        {
            return BadRequest(new { code = "COVER_MEDIA_NOT_FOUND", message = "Cover media does not exist.", traceId = HttpContext.TraceIdentifier });
        }

        var requestedTagIds = request.TagIds.Distinct().ToArray();
        var tags = await db.Tags
            .Where(tag => requestedTagIds.Contains(tag.Id) && tag.DeletedAt == null)
            .ToListAsync(cancellationToken);

        if (tags.Count != requestedTagIds.Length)
        {
            return BadRequest(new { code = "TAG_NOT_FOUND", message = "One or more tags do not exist.", traceId = HttpContext.TraceIdentifier });
        }

        post.Title = request.Title.Trim();
        post.Slug = request.Slug.Trim();
        post.Summary = request.Summary.Trim();
        post.Markdown = request.Markdown;
        post.Html = renderer.Render(request.Markdown);
        post.CategoryId = request.CategoryId;
        post.ColumnId = request.ColumnId;
        post.CoverMediaId = request.CoverMediaId;
        post.Visibility = ParseVisibility(request.Visibility);
        post.ReadMinutes = ReadTime.FromMarkdown(request.Markdown);
        post.UpdatedAt = DateTimeOffset.UtcNow;
        if (post.Status == PostStatus.Published)
        {
            post.ContentUpdatedAt = post.UpdatedAt;
        }

        db.PostTags.RemoveRange(post.Tags);
        post.Tags = tags.Select(tag => new PostTag { PostId = post.Id, TagId = tag.Id, Tag = tag }).ToList();
        await db.SaveChangesAsync(cancellationToken);
        await LoadPostGraph(post, cancellationToken);
        return ToAdminResponse(post);
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var post = await db.Posts.FirstOrDefaultAsync(item => item.Id == id && item.DeletedAt == null, cancellationToken);
        if (post is null)
        {
            return NotFound();
        }

        post.DeletedAt = DateTimeOffset.UtcNow;
        post.UpdatedAt = post.DeletedAt.Value;
        db.AuditLogs.Add(PostAuditLog(post, "PostDeleted", "Post was moved to recycle bin."));
        await db.SaveChangesAsync(cancellationToken);
        return Ok(new { deleted = true });
    }

    private Zane.Domain.Auditing.AuditLog PostAuditLog(Post post, string actionType, string summary)
    {
        return AdminAudit.FromClaims(User, actionType, "Post", post.Id, post.Title, summary);
    }

    private static ContentVisibility ParseVisibility(string? visibility)
    {
        return Enum.TryParse<ContentVisibility>(visibility, ignoreCase: true, out var parsed)
            ? parsed
            : ContentVisibility.Public;
    }

    private async Task LoadPostGraph(Post post, CancellationToken cancellationToken)
    {
        await db.Entry(post).Reference(item => item.Category).LoadAsync(cancellationToken);
        await db.Entry(post).Reference(item => item.Column).LoadAsync(cancellationToken);
        await db.Entry(post).Collection(item => item.Tags).LoadAsync(cancellationToken);

        foreach (var postTag in post.Tags)
        {
            await db.Entry(postTag).Reference(item => item.Tag).LoadAsync(cancellationToken);
        }
    }

    private static AdminPostResponse ToAdminResponse(Post post)
    {
        return new AdminPostResponse(
            post.Id,
            post.Title,
            post.Slug,
            post.Summary,
            post.Markdown,
            post.Html,
            post.Status.ToString(),
            post.Visibility.ToString(),
            post.Category is null ? null : new CategoryDto(post.Category.Id, post.Category.Name, post.Category.Slug),
            post.Column is null ? null : new ColumnDto(post.Column.Id, post.Column.Title, post.Column.Slug, post.Column.Visibility.ToString()),
            post.CoverMediaId,
            post.Tags.Select(postTag => new TagDto(postTag.Tag!.Id, postTag.Tag.Name, postTag.Tag.Slug, postTag.Tag.Kind.ToString())).ToList(),
            post.ReadMinutes,
            post.PublishedAt,
            post.ScheduledPublishAt,
            post.UpdatedAt);
    }

    public sealed record CreatePostRequest(
        string Title,
        string Slug,
        string Summary,
        string Markdown,
        string? Visibility,
        Guid? CategoryId,
        Guid? ColumnId,
        Guid? CoverMediaId,
        IReadOnlyCollection<Guid> TagIds);

    public sealed record BatchPostActionRequest(IReadOnlyCollection<Guid> Ids);

    public sealed record SchedulePostRequest(DateTimeOffset PublishAt);

    public sealed record AdminPostResponse(
        Guid Id,
        string Title,
        string Slug,
        string Summary,
        string Markdown,
        string Html,
        string Status,
        string Visibility,
        CategoryDto? Category,
        ColumnDto? Column,
        Guid? CoverMediaId,
        IReadOnlyCollection<TagDto> Tags,
        int ReadMinutes,
        DateTimeOffset? PublishedAt,
        DateTimeOffset? ScheduledPublishAt,
        DateTimeOffset UpdatedAt);

    public sealed record CategoryDto(Guid Id, string Name, string Slug);
    public sealed record ColumnDto(Guid Id, string Title, string Slug, string Visibility);
    public sealed record TagDto(Guid Id, string Name, string Slug, string Kind);
}
