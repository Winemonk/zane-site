using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Zane.Infrastructure.Persistence;

namespace Zane.Api.Controllers;

[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/v1/admin/cleanup")]
public sealed class AdminCleanupController(AppDbContext db) : ControllerBase
{
    [HttpGet("test-content")]
    public async Task<ActionResult<CleanupPreviewResponse>> Preview([FromQuery] string? keyword, CancellationToken cancellationToken)
    {
        var normalizedKeyword = NormalizeKeyword(keyword);
        if (normalizedKeyword is null)
        {
            return BadRequest(new { code = "INVALID_KEYWORD", message = "Keyword is required.", traceId = HttpContext.TraceIdentifier });
        }

        var items = await FindMatches(normalizedKeyword, cancellationToken);
        return new CleanupPreviewResponse(items.Count, items);
    }

    [HttpPost("test-content")]
    public async Task<ActionResult<CleanupResultResponse>> Cleanup(CleanupRequest request, CancellationToken cancellationToken)
    {
        var normalizedKeyword = NormalizeKeyword(request.Keyword);
        if (normalizedKeyword is null)
        {
            return BadRequest(new { code = "INVALID_KEYWORD", message = "Keyword is required.", traceId = HttpContext.TraceIdentifier });
        }

        var now = DateTimeOffset.UtcNow;
        var posts = await db.Posts
            .Where(post => post.DeletedAt == null)
            .Where(post => Matches(post.Title, normalizedKeyword) ||
                Matches(post.Slug, normalizedKeyword) ||
                Matches(post.Summary, normalizedKeyword) ||
                Matches(post.Markdown, normalizedKeyword))
            .ToListAsync(cancellationToken);
        var columns = await db.Columns
            .Where(column => column.DeletedAt == null)
            .Where(column => Matches(column.Title, normalizedKeyword) ||
                Matches(column.Slug, normalizedKeyword) ||
                Matches(column.Summary, normalizedKeyword))
            .ToListAsync(cancellationToken);
        var moments = await db.Moments
            .Where(moment => moment.DeletedAt == null)
            .Where(moment => Matches(moment.Markdown, normalizedKeyword) ||
                Matches(moment.Html, normalizedKeyword))
            .ToListAsync(cancellationToken);

        foreach (var post in posts)
        {
            post.DeletedAt = now;
            post.UpdatedAt = now;
        }

        foreach (var column in columns)
        {
            column.DeletedAt = now;
            column.UpdatedAt = now;
        }

        foreach (var moment in moments)
        {
            moment.DeletedAt = now;
            moment.UpdatedAt = now;
        }

        await db.SaveChangesAsync(cancellationToken);

        return new CleanupResultResponse(
            posts.Count + columns.Count + moments.Count,
            new CleanupDeletedCounts(posts.Count, columns.Count, moments.Count));
    }

    private async Task<IReadOnlyList<CleanupPreviewItem>> FindMatches(string normalizedKeyword, CancellationToken cancellationToken)
    {
        var posts = await db.Posts
            .Where(post => post.DeletedAt == null)
            .Where(post => Matches(post.Title, normalizedKeyword) ||
                Matches(post.Slug, normalizedKeyword) ||
                Matches(post.Summary, normalizedKeyword) ||
                Matches(post.Markdown, normalizedKeyword))
            .OrderByDescending(post => post.UpdatedAt)
            .Take(50)
            .Select(post => new CleanupPreviewItem(post.Id, "Post", post.Title, post.Slug, post.UpdatedAt))
            .ToListAsync(cancellationToken);
        var columns = await db.Columns
            .Where(column => column.DeletedAt == null)
            .Where(column => Matches(column.Title, normalizedKeyword) ||
                Matches(column.Slug, normalizedKeyword) ||
                Matches(column.Summary, normalizedKeyword))
            .OrderByDescending(column => column.UpdatedAt)
            .Take(50)
            .Select(column => new CleanupPreviewItem(column.Id, "Column", column.Title, column.Slug, column.UpdatedAt))
            .ToListAsync(cancellationToken);
        var moments = await db.Moments
            .Where(moment => moment.DeletedAt == null)
            .Where(moment => Matches(moment.Markdown, normalizedKeyword) ||
                Matches(moment.Html, normalizedKeyword))
            .OrderByDescending(moment => moment.UpdatedAt)
            .Take(50)
            .Select(moment => new CleanupPreviewItem(moment.Id, "Moment", "动态", moment.Markdown, moment.UpdatedAt))
            .ToListAsync(cancellationToken);

        return posts
            .Concat(columns)
            .Concat(moments)
            .OrderByDescending(item => item.UpdatedAt)
            .ToList();
    }

    private static string? NormalizeKeyword(string? keyword)
    {
        var trimmed = keyword?.Trim();
        return string.IsNullOrWhiteSpace(trimmed) || trimmed.Length < 3
            ? null
            : trimmed.ToLowerInvariant();
    }

    private static bool Matches(string value, string normalizedKeyword)
    {
        return value.ToLower().Contains(normalizedKeyword);
    }

    public sealed record CleanupRequest(string? Keyword);

    public sealed record CleanupPreviewResponse(int Total, IReadOnlyList<CleanupPreviewItem> Items);

    public sealed record CleanupPreviewItem(Guid Id, string Type, string Title, string Summary, DateTimeOffset UpdatedAt);

    public sealed record CleanupResultResponse(int Total, CleanupDeletedCounts Deleted);

    public sealed record CleanupDeletedCounts(int Posts, int Columns, int Moments);
}
