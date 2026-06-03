using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Zane.Domain.Content;
using Zane.Infrastructure.Persistence;

namespace Zane.Api.Controllers;

[ApiController]
[Route("api/v1/home")]
public sealed class PublicHomeController : ControllerBase
{
    private readonly AppDbContext db;

    public PublicHomeController(AppDbContext db)
    {
        this.db = db;
    }

    [HttpGet("recommendations")]
    public async Task<object> Recommendations(CancellationToken cancellationToken)
    {
        var recommendations = await db.HomeRecommendations
            .OrderBy(recommendation => recommendation.Slot)
            .ThenBy(recommendation => recommendation.SortOrder)
            .ToListAsync(cancellationToken);

        var postIds = recommendations
            .Where(recommendation => recommendation.TargetType == HomeRecommendationTargetType.Post)
            .Select(recommendation => recommendation.TargetId)
            .ToArray();
        var columnIds = recommendations
            .Where(recommendation => recommendation.TargetType == HomeRecommendationTargetType.Column)
            .Select(recommendation => recommendation.TargetId)
            .ToArray();

        var posts = await db.Posts
            .Include(post => post.Category)
            .Include(post => post.Column)
            .Include(post => post.Tags)
            .ThenInclude(postTag => postTag.Tag)
            .Where(post =>
                postIds.Contains(post.Id) &&
                post.DeletedAt == null &&
                post.Status == PostStatus.Published &&
                post.Visibility == ContentVisibility.Public &&
                (post.Column == null || post.Column.Visibility == ContentVisibility.Public))
            .ToDictionaryAsync(post => post.Id, cancellationToken);
        var columns = await db.Columns
            .Where(column =>
                columnIds.Contains(column.Id) &&
                column.DeletedAt == null &&
                column.Visibility == ContentVisibility.Public)
            .ToDictionaryAsync(column => column.Id, cancellationToken);

        var items = recommendations
            .Select(recommendation =>
            {
                if (recommendation.TargetType == HomeRecommendationTargetType.Post &&
                    posts.TryGetValue(recommendation.TargetId, out var post))
                {
                    return new PublicHomeRecommendationResponse(
                        recommendation.Id,
                        recommendation.TargetType.ToString(),
                        recommendation.Slot.ToString(),
                        recommendation.SortOrder,
                        ToPost(post),
                        null);
                }

                if (recommendation.TargetType == HomeRecommendationTargetType.Column &&
                    columns.TryGetValue(recommendation.TargetId, out var column))
                {
                    return new PublicHomeRecommendationResponse(
                        recommendation.Id,
                        recommendation.TargetType.ToString(),
                        recommendation.Slot.ToString(),
                        recommendation.SortOrder,
                        null,
                        ToColumn(column));
                }

                return null;
            })
            .Where(item => item is not null)
            .ToList();

        return new { items, nextCursor = (string?)null, hasMore = false };
    }

    private static PostSummaryResponse ToPost(Post post)
    {
        return new PostSummaryResponse(
            post.Id,
            post.Title,
            post.Slug,
            post.Summary,
            post.ReadMinutes,
            post.PublishedAt,
            post.Category == null ? null : new CategoryDto(post.Category.Id, post.Category.Name, post.Category.Slug),
            post.Column == null ? null : new ColumnDto(post.Column.Id, post.Column.Title, post.Column.Slug, post.Column.Visibility.ToString()),
            post.Tags.Select(postTag => new TagDto(postTag.Tag!.Id, postTag.Tag.Name, postTag.Tag.Slug, postTag.Tag.Kind.ToString())).ToList());
    }

    private static ColumnSummaryResponse ToColumn(Column column)
    {
        return new ColumnSummaryResponse(
            column.Id,
            column.Title,
            column.Slug,
            column.Summary,
            column.Visibility.ToString(),
            column.CoverMediaId);
    }

    public sealed record PublicHomeRecommendationResponse(
        Guid Id,
        string TargetType,
        string Slot,
        int SortOrder,
        PostSummaryResponse? Post,
        ColumnSummaryResponse? Column);

    public sealed record PostSummaryResponse(
        Guid Id,
        string Title,
        string Slug,
        string Summary,
        int ReadMinutes,
        DateTimeOffset? PublishedAt,
        CategoryDto? Category,
        ColumnDto? Column,
        IReadOnlyCollection<TagDto> Tags);

    public sealed record ColumnSummaryResponse(
        Guid Id,
        string Title,
        string Slug,
        string Summary,
        string Visibility,
        Guid? CoverMediaId);

    public sealed record CategoryDto(Guid Id, string Name, string Slug);
    public sealed record ColumnDto(Guid Id, string Title, string Slug, string Visibility);
    public sealed record TagDto(Guid Id, string Name, string Slug, string Kind);
}
