using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Zane.Api.Content;
using Zane.Domain.Content;
using Zane.Infrastructure.Persistence;

namespace Zane.Api.Controllers;

[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/v1/admin/pages")]
public sealed class AdminPagesController : ControllerBase
{
    private const string AboutKey = "about";
    private readonly AppDbContext db;
    private readonly MarkdownRenderer renderer;

    public AdminPagesController(AppDbContext db, MarkdownRenderer renderer)
    {
        this.db = db;
        this.renderer = renderer;
    }

    [HttpGet("{key}")]
    public async Task<ActionResult<AdminPageResponse>> Get(string key, CancellationToken cancellationToken)
    {
        if (!IsSupportedPage(key))
        {
            return NotFound();
        }

        var page = await GetOrCreatePage(key, cancellationToken);
        return ToAdminResponse(page);
    }

    [HttpPut("{key}")]
    public async Task<ActionResult<AdminPageResponse>> Update(string key, UpdatePageRequest request, CancellationToken cancellationToken)
    {
        if (!IsSupportedPage(key))
        {
            return NotFound();
        }

        var page = await GetOrCreatePage(key, cancellationToken);
        page.Title = string.IsNullOrWhiteSpace(request.Title) ? "关于" : request.Title.Trim();
        page.Markdown = request.Markdown.Trim();
        page.Html = renderer.Render(page.Markdown);
        page.UpdatedAt = DateTimeOffset.UtcNow;

        await db.SaveChangesAsync(cancellationToken);
        return ToAdminResponse(page);
    }

    private async Task<SitePage> GetOrCreatePage(string key, CancellationToken cancellationToken)
    {
        var page = await db.SitePages.FirstOrDefaultAsync(item => item.Key == key, cancellationToken);
        if (page is not null)
        {
            return page;
        }

        var now = DateTimeOffset.UtcNow;
        page = new SitePage
        {
            Key = key,
            Title = "关于",
            Markdown = string.Empty,
            Html = string.Empty,
            CreatedAt = now,
            UpdatedAt = now
        };
        db.SitePages.Add(page);
        await db.SaveChangesAsync(cancellationToken);
        return page;
    }

    private static bool IsSupportedPage(string key) => string.Equals(key, AboutKey, StringComparison.OrdinalIgnoreCase);

    private static AdminPageResponse ToAdminResponse(SitePage page)
    {
        return new AdminPageResponse(page.Key, page.Title, page.Markdown, page.Html, page.UpdatedAt);
    }

    public sealed record UpdatePageRequest(string Title, string Markdown);
    public sealed record AdminPageResponse(string Key, string Title, string Markdown, string Html, DateTimeOffset UpdatedAt);
}
