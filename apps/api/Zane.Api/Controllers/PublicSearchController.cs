using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Zane.Domain.Content;
using Zane.Infrastructure.Persistence;

namespace Zane.Api.Controllers;

[ApiController]
[Route("api/v1/search")]
public sealed partial class PublicSearchController : ControllerBase
{
    private readonly AppDbContext db;

    public PublicSearchController(AppDbContext db)
    {
        this.db = db;
    }

    [HttpGet]
    public async Task<object> Search(
        [FromQuery] string? keyword,
        [FromQuery] string? sort,
        CancellationToken cancellationToken)
    {
        var normalizedKeyword = keyword?.Trim();
        if (string.IsNullOrWhiteSpace(normalizedKeyword))
        {
            return new { items = Array.Empty<SearchResultResponse>(), nextCursor = (string?)null, hasMore = false };
        }

        var posts = await db.Posts
            .Include(post => post.Category)
            .Include(post => post.Column)
            .Include(post => post.Tags)
            .ThenInclude(postTag => postTag.Tag)
            .Where(post =>
                post.DeletedAt == null &&
                post.Status == PostStatus.Published &&
                post.Visibility == ContentVisibility.Public &&
                (post.Column == null || post.Column.Visibility == ContentVisibility.Public))
            .ToListAsync(cancellationToken);
        var columns = await db.Columns
            .Where(column => column.DeletedAt == null && column.Visibility == ContentVisibility.Public)
            .ToListAsync(cancellationToken);
        var moments = await db.Moments
            .Where(moment => moment.DeletedAt == null)
            .ToListAsync(cancellationToken);

        var results = posts
            .Select(post => MatchPost(post, normalizedKeyword))
            .Concat(columns.Select(column => MatchColumn(column, normalizedKeyword)))
            .Concat(moments.Select(moment => MatchMoment(moment, normalizedKeyword)))
            .Where(result => result.Score > 0)
            .ToList();

        var ordered = string.Equals(sort, "latest", StringComparison.OrdinalIgnoreCase)
            ? results.OrderByDescending(result => result.PublishedAt ?? DateTimeOffset.MinValue).ThenByDescending(result => result.Score)
            : results.OrderByDescending(result => result.Score).ThenByDescending(result => result.PublishedAt ?? DateTimeOffset.MinValue);

        return new
        {
            items = ordered.Select(result => result.Response).ToList(),
            nextCursor = (string?)null,
            hasMore = false
        };
    }

    private static ScoredSearchResult MatchPost(Post post, string keyword)
    {
        var techStacks = post.Tags
            .Where(postTag => postTag.Tag?.Kind == TagKind.TechStack)
            .Select(postTag => postTag.Tag!.Name)
            .ToList();
        var score =
            Score(post.Title, keyword, 20) +
            Score(post.Summary, keyword, 6) +
            Score(post.Category?.Name, keyword, 3) +
            post.Tags.Sum(postTag => Score(postTag.Tag?.Name, keyword, 4)) +
            Score(post.Markdown, keyword, 1);

        return new ScoredSearchResult(
            score,
            post.PublishedAt,
            new SearchResultResponse(
                post.Id,
                "Post",
                post.Title,
                post.Summary,
                $"/blog/{post.Slug}",
                post.PublishedAt,
                post.ReadMinutes,
                techStacks,
                false));
    }

    private static ScoredSearchResult MatchColumn(Column column, string keyword)
    {
        var score =
            Score(column.Title, keyword, 9) +
            Score(column.Summary, keyword, 5) +
            Score(column.Slug, keyword, 2);

        return new ScoredSearchResult(
            score,
            column.UpdatedAt,
            new SearchResultResponse(
                column.Id,
                "Column",
                column.Title,
                column.Summary,
                $"/columns/{column.Slug}",
                column.UpdatedAt,
                null,
                [],
                false));
    }

    private static ScoredSearchResult MatchMoment(Moment moment, string keyword)
    {
        var summary = StripHtml(moment.Html);
        var score = Score(summary, keyword, 4) + Score(moment.Markdown, keyword, 3);

        return new ScoredSearchResult(
            score,
            moment.PublishedAt,
            new SearchResultResponse(
                moment.Id,
                "Moment",
                "动态",
                summary.Length <= 200 ? summary : summary[..200],
                "/moments",
                moment.PublishedAt,
                null,
                [],
                false));
    }

    private static int Score(string? text, string keyword, int weight)
    {
        return !string.IsNullOrWhiteSpace(text) && text.Contains(keyword, StringComparison.OrdinalIgnoreCase) ? weight : 0;
    }

    private static string StripHtml(string html)
    {
        return HtmlTag().Replace(html, " ").ReplaceLineEndings(" ").Trim();
    }

    private sealed record ScoredSearchResult(int Score, DateTimeOffset? PublishedAt, SearchResultResponse Response);

    public sealed record SearchResultResponse(
        Guid Id,
        string Type,
        string Title,
        string Summary,
        string Url,
        DateTimeOffset? PublishedAt,
        int? ReadMinutes,
        IReadOnlyCollection<string> TechStacks,
        bool RequiresLogin);

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex HtmlTag();
}
