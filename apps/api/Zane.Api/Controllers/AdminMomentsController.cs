using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Zane.Api.Content;
using Zane.Domain.Content;
using Zane.Infrastructure.Persistence;

namespace Zane.Api.Controllers;

[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/v1/admin/moments")]
public sealed class AdminMomentsController : ControllerBase
{
    private readonly AppDbContext db;
    private readonly MarkdownRenderer renderer;

    public AdminMomentsController(AppDbContext db, MarkdownRenderer renderer)
    {
        this.db = db;
        this.renderer = renderer;
    }

    [HttpGet]
    public async Task<object> List(CancellationToken cancellationToken)
    {
        var moments = await db.Moments
            .Where(moment => moment.DeletedAt == null)
            .OrderByDescending(moment => moment.IsPinned)
            .ThenByDescending(moment => moment.PublishedAt)
            .ToListAsync(cancellationToken);

        return new { items = moments.Select(ToResponse).ToList(), nextCursor = (string?)null, hasMore = false };
    }

    [HttpPost]
    public async Task<ActionResult<MomentResponse>> Create(CreateMomentRequest request, CancellationToken cancellationToken)
    {
        if (!await ImageMediaExists(request.ImageMediaId, cancellationToken))
        {
            return BadRequest(new { code = "INVALID_IMAGE_MEDIA", message = "Image media does not exist.", traceId = HttpContext.TraceIdentifier });
        }

        var markdown = TrimMarkdown(request.Markdown);
        var now = DateTimeOffset.UtcNow;
        var moment = new Moment
        {
            Markdown = markdown,
            Html = renderer.Render(markdown),
            IsPinned = request.IsPinned,
            ImageMediaId = request.ImageMediaId,
            CreatedAt = now,
            UpdatedAt = now,
            PublishedAt = now
        };

        db.Moments.Add(moment);
        await db.SaveChangesAsync(cancellationToken);
        return ToResponse(moment);
    }

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<MomentResponse>> Update(Guid id, CreateMomentRequest request, CancellationToken cancellationToken)
    {
        var moment = await db.Moments.FirstOrDefaultAsync(item => item.Id == id && item.DeletedAt == null, cancellationToken);
        if (moment is null)
        {
            return NotFound();
        }

        if (!await ImageMediaExists(request.ImageMediaId, cancellationToken))
        {
            return BadRequest(new { code = "INVALID_IMAGE_MEDIA", message = "Image media does not exist.", traceId = HttpContext.TraceIdentifier });
        }

        moment.Markdown = TrimMarkdown(request.Markdown);
        moment.Html = renderer.Render(moment.Markdown);
        moment.IsPinned = request.IsPinned;
        moment.ImageMediaId = request.ImageMediaId;
        moment.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return ToResponse(moment);
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var moment = await db.Moments.FirstOrDefaultAsync(item => item.Id == id && item.DeletedAt == null, cancellationToken);
        if (moment is null)
        {
            return NotFound();
        }

        moment.DeletedAt = DateTimeOffset.UtcNow;
        moment.UpdatedAt = moment.DeletedAt.Value;
        await db.SaveChangesAsync(cancellationToken);
        return Ok(new { deleted = true });
    }

    private async Task<bool> ImageMediaExists(Guid? imageMediaId, CancellationToken cancellationToken)
    {
        return imageMediaId is null ||
            await db.MediaAssets.AnyAsync(media => media.Id == imageMediaId && media.DeletedAt == null, cancellationToken);
    }

    private static string TrimMarkdown(string markdown)
    {
        return markdown.Trim().Length <= 1000
            ? markdown.Trim()
            : markdown.Trim()[..1000];
    }

    private static MomentResponse ToResponse(Moment moment)
    {
        return new MomentResponse(
            moment.Id,
            moment.Markdown,
            moment.Html,
            moment.IsPinned,
            moment.ImageMediaId,
            moment.PublishedAt,
            moment.UpdatedAt);
    }

    public sealed record CreateMomentRequest(string Markdown, bool IsPinned, Guid? ImageMediaId);

    public sealed record MomentResponse(
        Guid Id,
        string Markdown,
        string Html,
        bool IsPinned,
        Guid? ImageMediaId,
        DateTimeOffset PublishedAt,
        DateTimeOffset UpdatedAt);
}
