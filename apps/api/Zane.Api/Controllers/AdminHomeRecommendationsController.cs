using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Zane.Domain.Content;
using Zane.Infrastructure.Persistence;

namespace Zane.Api.Controllers;

[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/v1/admin/home/recommendations")]
public sealed class AdminHomeRecommendationsController : ControllerBase
{
    private readonly AppDbContext db;

    public AdminHomeRecommendationsController(AppDbContext db)
    {
        this.db = db;
    }

    [HttpGet]
    public async Task<object> List(CancellationToken cancellationToken)
    {
        var recommendations = await db.HomeRecommendations
            .OrderBy(recommendation => recommendation.Slot)
            .ThenBy(recommendation => recommendation.SortOrder)
            .ToListAsync(cancellationToken);

        return new
        {
            items = recommendations.Select(ToResponse).ToList(),
            nextCursor = (string?)null,
            hasMore = false
        };
    }

    [HttpPut]
    public async Task<ActionResult<object>> Replace(ReplaceHomeRecommendationsRequest request, CancellationToken cancellationToken)
    {
        var parsedItems = new List<ParsedRecommendation>();
        foreach (var item in request.Items)
        {
            if (!Enum.TryParse<HomeRecommendationTargetType>(item.TargetType, ignoreCase: true, out var targetType) ||
                !Enum.TryParse<HomeRecommendationSlot>(item.Slot, ignoreCase: true, out var slot))
            {
                return BadRequest(new { code = "INVALID_RECOMMENDATION", message = "Invalid recommendation target type or slot.", traceId = HttpContext.TraceIdentifier });
            }

            parsedItems.Add(new ParsedRecommendation(targetType, item.TargetId, slot, item.SortOrder));
        }

        if (parsedItems.GroupBy(item => new { item.TargetType, item.TargetId }).Any(group => group.Count() > 1))
        {
            return Conflict(new { code = "DUPLICATE_TARGET", message = "The same target can only be recommended once.", traceId = HttpContext.TraceIdentifier });
        }

        if (parsedItems.Count > 6)
        {
            return BadRequest(new { code = "INVALID_RECOMMENDATION_COUNT", message = "Home recommendations can contain up to 6 items.", traceId = HttpContext.TraceIdentifier });
        }

        foreach (var item in parsedItems)
        {
            var exists = item.TargetType switch
            {
                HomeRecommendationTargetType.Post => await db.Posts.AnyAsync(post => post.Id == item.TargetId && post.DeletedAt == null, cancellationToken),
                HomeRecommendationTargetType.Column => await db.Columns.AnyAsync(column => column.Id == item.TargetId && column.DeletedAt == null, cancellationToken),
                _ => false
            };

            if (!exists)
            {
                return BadRequest(new { code = "TARGET_NOT_FOUND", message = "One or more recommendation targets do not exist.", traceId = HttpContext.TraceIdentifier });
            }
        }

        var existing = await db.HomeRecommendations.ToListAsync(cancellationToken);
        db.HomeRecommendations.RemoveRange(existing);
        var now = DateTimeOffset.UtcNow;
        db.HomeRecommendations.AddRange(parsedItems.Select(item => new HomeRecommendation
        {
            TargetType = item.TargetType,
            TargetId = item.TargetId,
            Slot = item.Slot,
            SortOrder = item.SortOrder,
            CreatedAt = now,
            UpdatedAt = now
        }));
        await db.SaveChangesAsync(cancellationToken);

        return await List(cancellationToken) as object;
    }

    private static HomeRecommendationResponse ToResponse(HomeRecommendation recommendation)
    {
        return new HomeRecommendationResponse(
            recommendation.Id,
            recommendation.TargetType.ToString(),
            recommendation.TargetId,
            recommendation.Slot.ToString(),
            recommendation.SortOrder,
            recommendation.UpdatedAt);
    }

    private sealed record ParsedRecommendation(
        HomeRecommendationTargetType TargetType,
        Guid TargetId,
        HomeRecommendationSlot Slot,
        int SortOrder);

    public sealed record ReplaceHomeRecommendationsRequest(IReadOnlyCollection<HomeRecommendationItemRequest> Items);
    public sealed record HomeRecommendationItemRequest(string TargetType, Guid TargetId, string Slot, int SortOrder);
    public sealed record HomeRecommendationResponse(Guid Id, string TargetType, Guid TargetId, string Slot, int SortOrder, DateTimeOffset UpdatedAt);
}
