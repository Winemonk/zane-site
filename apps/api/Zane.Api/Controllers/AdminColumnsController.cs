using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Zane.Domain.Content;
using Zane.Infrastructure.Persistence;

namespace Zane.Api.Controllers;

[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/v1/admin/columns")]
public sealed class AdminColumnsController : ControllerBase
{
    private readonly AppDbContext db;

    public AdminColumnsController(AppDbContext db)
    {
        this.db = db;
    }

    [HttpGet]
    public async Task<object> List(CancellationToken cancellationToken)
    {
        var items = await db.Columns
            .Where(column => column.DeletedAt == null)
            .OrderBy(column => column.SortOrder)
            .ThenByDescending(column => column.CreatedAt)
            .Select(column => ToResponse(column))
            .ToListAsync(cancellationToken);

        return new { items, nextCursor = (string?)null, hasMore = false };
    }

    [HttpPost]
    public async Task<ActionResult<ColumnResponse>> Create(CreateColumnRequest request, CancellationToken cancellationToken)
    {
        if (await db.Columns.AnyAsync(column => column.DeletedAt == null && column.Slug == request.Slug, cancellationToken))
        {
            return Conflict(new { code = "SLUG_EXISTS", message = "Slug already exists.", traceId = HttpContext.TraceIdentifier });
        }

        if (!await CoverMediaExists(request.CoverMediaId, cancellationToken))
        {
            return BadRequest(new { code = "INVALID_COVER_MEDIA", message = "Cover media does not exist.", traceId = HttpContext.TraceIdentifier });
        }

        var now = DateTimeOffset.UtcNow;
        var column = new Column
        {
            Title = request.Title.Trim(),
            Slug = request.Slug.Trim(),
            Summary = request.Summary.Trim(),
            Visibility = ParseVisibility(request.Visibility),
            CoverMediaId = request.CoverMediaId,
            SortOrder = request.SortOrder,
            CreatedAt = now,
            UpdatedAt = now
        };

        db.Columns.Add(column);
        await db.SaveChangesAsync(cancellationToken);
        return ToResponse(column);
    }

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<ColumnResponse>> Update(Guid id, CreateColumnRequest request, CancellationToken cancellationToken)
    {
        var column = await db.Columns.FirstOrDefaultAsync(item => item.Id == id && item.DeletedAt == null, cancellationToken);
        if (column is null)
        {
            return NotFound();
        }

        if (await db.Columns.AnyAsync(item => item.Id != id && item.DeletedAt == null && item.Slug == request.Slug, cancellationToken))
        {
            return Conflict(new { code = "SLUG_EXISTS", message = "Slug already exists.", traceId = HttpContext.TraceIdentifier });
        }

        if (!await CoverMediaExists(request.CoverMediaId, cancellationToken))
        {
            return BadRequest(new { code = "INVALID_COVER_MEDIA", message = "Cover media does not exist.", traceId = HttpContext.TraceIdentifier });
        }

        column.Title = request.Title.Trim();
        column.Slug = request.Slug.Trim();
        column.Summary = request.Summary.Trim();
        column.Visibility = ParseVisibility(request.Visibility);
        column.CoverMediaId = request.CoverMediaId;
        column.SortOrder = request.SortOrder;
        column.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return ToResponse(column);
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var column = await db.Columns.FirstOrDefaultAsync(item => item.Id == id && item.DeletedAt == null, cancellationToken);
        if (column is null)
        {
            return NotFound();
        }

        column.DeletedAt = DateTimeOffset.UtcNow;
        column.UpdatedAt = column.DeletedAt.Value;
        await db.SaveChangesAsync(cancellationToken);
        return Ok(new { deleted = true });
    }

    private async Task<bool> CoverMediaExists(Guid? coverMediaId, CancellationToken cancellationToken)
    {
        return coverMediaId is null ||
            await db.MediaAssets.AnyAsync(media => media.Id == coverMediaId && media.DeletedAt == null, cancellationToken);
    }

    private static ContentVisibility ParseVisibility(string? visibility)
    {
        return Enum.TryParse<ContentVisibility>(visibility, ignoreCase: true, out var parsed)
            ? parsed
            : ContentVisibility.Public;
    }

    private static ColumnResponse ToResponse(Column column)
    {
        return new ColumnResponse(
            column.Id,
            column.Title,
            column.Slug,
            column.Summary,
            column.Visibility.ToString(),
            column.CoverMediaId,
            column.SortOrder,
            column.CreatedAt,
            column.UpdatedAt);
    }

    public sealed record CreateColumnRequest(
        string Title,
        string Slug,
        string Summary,
        string? Visibility,
        Guid? CoverMediaId,
        int SortOrder);

    public sealed record ColumnResponse(
        Guid Id,
        string Title,
        string Slug,
        string Summary,
        string Visibility,
        Guid? CoverMediaId,
        int SortOrder,
        DateTimeOffset CreatedAt,
        DateTimeOffset UpdatedAt);
}
