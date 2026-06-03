using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Zane.Domain.Content;
using Zane.Infrastructure.Persistence;

namespace Zane.Api.Controllers;

[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/v1/admin/categories")]
public sealed class AdminCategoriesController : ControllerBase
{
    private readonly AppDbContext db;

    public AdminCategoriesController(AppDbContext db)
    {
        this.db = db;
    }

    [HttpGet]
    public async Task<object> List(CancellationToken cancellationToken)
    {
        var items = await db.Categories
            .Where(category => category.DeletedAt == null)
            .OrderBy(category => category.SortOrder)
            .ThenBy(category => category.Name)
            .Select(category => new CategoryResponse(category.Id, category.Name, category.Slug, category.SortOrder))
            .ToListAsync(cancellationToken);

        return new { items, nextCursor = (string?)null, hasMore = false };
    }

    [HttpPost]
    public async Task<ActionResult<CategoryResponse>> Create(CreateCategoryRequest request, CancellationToken cancellationToken)
    {
        if (await db.Categories.AnyAsync(category => category.DeletedAt == null && category.Slug == request.Slug, cancellationToken))
        {
            return Conflict(new { code = "SLUG_EXISTS", message = "Slug already exists.", traceId = HttpContext.TraceIdentifier });
        }

        var now = DateTimeOffset.UtcNow;
        var category = new Category
        {
            Name = request.Name.Trim(),
            Slug = request.Slug.Trim(),
            SortOrder = request.SortOrder,
            CreatedAt = now,
            UpdatedAt = now
        };

        db.Categories.Add(category);
        await db.SaveChangesAsync(cancellationToken);
        return new CategoryResponse(category.Id, category.Name, category.Slug, category.SortOrder);
    }

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<CategoryResponse>> Update(Guid id, CreateCategoryRequest request, CancellationToken cancellationToken)
    {
        var category = await db.Categories.FirstOrDefaultAsync(item => item.Id == id && item.DeletedAt == null, cancellationToken);
        if (category is null)
        {
            return NotFound();
        }

        if (await db.Categories.AnyAsync(item => item.Id != id && item.DeletedAt == null && item.Slug == request.Slug, cancellationToken))
        {
            return Conflict(new { code = "SLUG_EXISTS", message = "Slug already exists.", traceId = HttpContext.TraceIdentifier });
        }

        category.Name = request.Name.Trim();
        category.Slug = request.Slug.Trim();
        category.SortOrder = request.SortOrder;
        category.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return new CategoryResponse(category.Id, category.Name, category.Slug, category.SortOrder);
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var category = await db.Categories.FirstOrDefaultAsync(item => item.Id == id && item.DeletedAt == null, cancellationToken);
        if (category is null)
        {
            return NotFound();
        }

        if (await db.Posts.AnyAsync(post => post.DeletedAt == null && post.CategoryId == id, cancellationToken))
        {
            return Conflict(new { code = "CATEGORY_IN_USE", message = "Category has related posts.", traceId = HttpContext.TraceIdentifier });
        }

        category.DeletedAt = DateTimeOffset.UtcNow;
        category.UpdatedAt = category.DeletedAt.Value;
        await db.SaveChangesAsync(cancellationToken);
        return Ok(new { deleted = true });
    }

    public sealed record CreateCategoryRequest(string Name, string Slug, int SortOrder);
    public sealed record CategoryResponse(Guid Id, string Name, string Slug, int SortOrder);
}
