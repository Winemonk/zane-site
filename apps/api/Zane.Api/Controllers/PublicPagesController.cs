using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Zane.Infrastructure.Persistence;

namespace Zane.Api.Controllers;

[ApiController]
[Route("api/v1/pages")]
public sealed class PublicPagesController : ControllerBase
{
    private const string AboutKey = "about";
    private readonly AppDbContext db;

    public PublicPagesController(AppDbContext db)
    {
        this.db = db;
    }

    [HttpGet("{key}")]
    public async Task<ActionResult<PublicPageResponse>> Get(string key, CancellationToken cancellationToken)
    {
        if (!string.Equals(key, AboutKey, StringComparison.OrdinalIgnoreCase))
        {
            return NotFound();
        }

        var page = await db.SitePages.FirstOrDefaultAsync(item => item.Key == key, cancellationToken);
        if (page is null)
        {
            return new PublicPageResponse(AboutKey, "关于", string.Empty, null);
        }

        return new PublicPageResponse(page.Key, page.Title, page.Html, page.UpdatedAt);
    }

    public sealed record PublicPageResponse(string Key, string Title, string Html, DateTimeOffset? UpdatedAt);
}
