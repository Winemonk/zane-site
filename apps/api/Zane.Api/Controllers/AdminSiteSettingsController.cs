using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Zane.Api.Auditing;
using Zane.Domain.Content;
using Zane.Infrastructure.Persistence;

namespace Zane.Api.Controllers;

[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/v1/admin/site-settings")]
public sealed class AdminSiteSettingsController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<SiteSettingsResponse>> Get(CancellationToken cancellationToken)
    {
        var settings = await GetOrCreateSettings(cancellationToken);
        return SiteSettingsDtoMapper.ToResponse(settings);
    }

    [HttpPut]
    public async Task<ActionResult<SiteSettingsResponse>> Update(
        UpdateSiteSettingsRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.SiteName) || string.IsNullOrWhiteSpace(request.SiteDescription))
        {
            return BadRequest(new
            {
                code = "INVALID_SITE_SETTINGS",
                message = "Site name and description are required.",
                traceId = HttpContext.TraceIdentifier
            });
        }

        if (request.LogoMediaId is not null &&
            !await db.MediaAssets.AnyAsync(media => media.Id == request.LogoMediaId && media.DeletedAt == null, cancellationToken))
        {
            return BadRequest(new
            {
                code = "INVALID_LOGO_MEDIA",
                message = "Logo media does not exist.",
                traceId = HttpContext.TraceIdentifier
            });
        }

        if (request.DefaultOgMediaId is not null &&
            !await db.MediaAssets.AnyAsync(media => media.Id == request.DefaultOgMediaId && media.DeletedAt == null, cancellationToken))
        {
            return BadRequest(new
            {
                code = "INVALID_OG_MEDIA",
                message = "Default OG media does not exist.",
                traceId = HttpContext.TraceIdentifier
            });
        }

        var settings = await GetOrCreateSettings(cancellationToken);
        settings.SiteName = request.SiteName.Trim()[..Math.Min(request.SiteName.Trim().Length, 120)];
        settings.SiteDescription = request.SiteDescription.Trim()[..Math.Min(request.SiteDescription.Trim().Length, 300)];
        settings.LogoMediaId = request.LogoMediaId;
        settings.DefaultOgMediaId = request.DefaultOgMediaId;
        settings.FooterText = (request.FooterText ?? string.Empty).Trim()[..Math.Min((request.FooterText ?? string.Empty).Trim().Length, 500)];
        settings.CopyrightText = (request.CopyrightText ?? string.Empty).Trim()[..Math.Min((request.CopyrightText ?? string.Empty).Trim().Length, 300)];
        settings.SocialLinksJson = SiteSettingsDtoMapper.SerializeSocialLinks(request.SocialLinks);
        settings.UpdatedAt = DateTimeOffset.UtcNow;
        db.AuditLogs.Add(AdminAudit.FromClaims(
            User,
            "SiteSettingsUpdated",
            "SiteSettings",
            settings.Id,
            settings.SiteName,
            "Site settings were updated."));

        await db.SaveChangesAsync(cancellationToken);

        settings = await LoadSettingsQuery().SingleAsync(item => item.Id == settings.Id, cancellationToken);
        return SiteSettingsDtoMapper.ToResponse(settings);
    }

    private async Task<SiteSettings> GetOrCreateSettings(CancellationToken cancellationToken)
    {
        var settings = await LoadSettingsQuery().FirstOrDefaultAsync(cancellationToken);
        if (settings is not null)
        {
            return settings;
        }

        settings = new SiteSettings
        {
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        };
        db.SiteSettings.Add(settings);
        await db.SaveChangesAsync(cancellationToken);
        return await LoadSettingsQuery().SingleAsync(item => item.Id == settings.Id, cancellationToken);
    }

    private IQueryable<SiteSettings> LoadSettingsQuery()
    {
        return db.SiteSettings
            .Include(settings => settings.LogoMedia)
            .Include(settings => settings.DefaultOgMedia)
            .OrderBy(settings => settings.CreatedAt);
    }

    public sealed record UpdateSiteSettingsRequest(
        string SiteName,
        string SiteDescription,
        Guid? LogoMediaId,
        Guid? DefaultOgMediaId,
        string? FooterText,
        string? CopyrightText,
        IReadOnlyList<SocialLinkResponse>? SocialLinks);
}
