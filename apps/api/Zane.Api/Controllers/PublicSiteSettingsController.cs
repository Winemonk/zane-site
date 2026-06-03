using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Zane.Domain.Content;
using Zane.Infrastructure.Persistence;

namespace Zane.Api.Controllers;

[ApiController]
[Route("api/v1/site/settings")]
public sealed class PublicSiteSettingsController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<SiteSettingsResponse>> Get(CancellationToken cancellationToken)
    {
        var settings = await db.SiteSettings
            .AsNoTracking()
            .Include(item => item.LogoMedia)
            .Include(item => item.DefaultOgMedia)
            .OrderBy(item => item.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

        settings ??= new SiteSettings();
        return SiteSettingsDtoMapper.ToResponse(settings);
    }
}
