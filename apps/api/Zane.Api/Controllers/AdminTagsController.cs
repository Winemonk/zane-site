using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Zane.Domain.Content;
using Zane.Infrastructure.Persistence;

namespace Zane.Api.Controllers;

[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/v1/admin/tags")]
public sealed class AdminTagsController : ControllerBase
{
    private readonly AppDbContext db;

    public AdminTagsController(AppDbContext db)
    {
        this.db = db;
    }

    [HttpGet]
    public async Task<object> List(CancellationToken cancellationToken)
    {
        var items = await db.Tags
            .Where(tag => tag.DeletedAt == null)
            .OrderBy(tag => tag.Kind)
            .ThenBy(tag => tag.Name)
            .Select(tag => new TagResponse(tag.Id, tag.Name, tag.Slug, tag.Kind.ToString()))
            .ToListAsync(cancellationToken);

        return new { items, nextCursor = (string?)null, hasMore = false };
    }

    [HttpPost]
    public async Task<ActionResult<TagResponse>> Create(CreateTagRequest request, CancellationToken cancellationToken)
    {
        if (await db.Tags.AnyAsync(tag => tag.DeletedAt == null && tag.Slug == request.Slug, cancellationToken))
        {
            return Conflict(new { code = "SLUG_EXISTS", message = "Slug already exists.", traceId = HttpContext.TraceIdentifier });
        }

        if (!Enum.TryParse<TagKind>(request.Kind, ignoreCase: true, out var kind))
        {
            return BadRequest(new { code = "INVALID_TAG_KIND", message = "Unsupported tag kind.", traceId = HttpContext.TraceIdentifier });
        }

        var now = DateTimeOffset.UtcNow;
        var tag = new Tag
        {
            Name = request.Name.Trim(),
            Slug = request.Slug.Trim(),
            Kind = kind,
            CreatedAt = now,
            UpdatedAt = now
        };

        db.Tags.Add(tag);
        await db.SaveChangesAsync(cancellationToken);
        return new TagResponse(tag.Id, tag.Name, tag.Slug, tag.Kind.ToString());
    }

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<TagResponse>> Update(Guid id, CreateTagRequest request, CancellationToken cancellationToken)
    {
        var tag = await db.Tags.FirstOrDefaultAsync(item => item.Id == id && item.DeletedAt == null, cancellationToken);
        if (tag is null)
        {
            return NotFound();
        }

        if (await db.Tags.AnyAsync(item => item.Id != id && item.DeletedAt == null && item.Slug == request.Slug, cancellationToken))
        {
            return Conflict(new { code = "SLUG_EXISTS", message = "Slug already exists.", traceId = HttpContext.TraceIdentifier });
        }

        if (!Enum.TryParse<TagKind>(request.Kind, ignoreCase: true, out var kind))
        {
            return BadRequest(new { code = "INVALID_TAG_KIND", message = "Unsupported tag kind.", traceId = HttpContext.TraceIdentifier });
        }

        tag.Name = request.Name.Trim();
        tag.Slug = request.Slug.Trim();
        tag.Kind = kind;
        tag.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return new TagResponse(tag.Id, tag.Name, tag.Slug, tag.Kind.ToString());
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var tag = await db.Tags.FirstOrDefaultAsync(item => item.Id == id && item.DeletedAt == null, cancellationToken);
        if (tag is null)
        {
            return NotFound();
        }

        var relations = await db.PostTags.Where(postTag => postTag.TagId == id).ToListAsync(cancellationToken);
        db.PostTags.RemoveRange(relations);
        tag.DeletedAt = DateTimeOffset.UtcNow;
        tag.UpdatedAt = tag.DeletedAt.Value;
        await db.SaveChangesAsync(cancellationToken);
        return Ok(new { deleted = true, detachedPosts = relations.Count });
    }

    public sealed record CreateTagRequest(string Name, string Slug, string Kind);
    public sealed record TagResponse(Guid Id, string Name, string Slug, string Kind);
}
