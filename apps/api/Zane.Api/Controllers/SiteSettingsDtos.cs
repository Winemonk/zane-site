using System.Text.Json;
using Zane.Domain.Content;

namespace Zane.Api.Controllers;

public sealed record SiteSettingsResponse(
    string SiteName,
    string SiteDescription,
    MediaReferenceResponse? Logo,
    MediaReferenceResponse? DefaultOgImage,
    string FooterText,
    string CopyrightText,
    IReadOnlyList<SocialLinkResponse> SocialLinks,
    DateTimeOffset UpdatedAt);

public sealed record MediaReferenceResponse(
    Guid Id,
    string FileName,
    string ObjectKey,
    string ContentType,
    DateTimeOffset UpdatedAt,
    string PublicUrl,
    string ThumbnailUrl);

public sealed record SocialLinkResponse(
    string Name,
    string IconType,
    string Url,
    int SortOrder);

public static class SiteSettingsDtoMapper
{
    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static SiteSettingsResponse ToResponse(SiteSettings settings)
    {
        return new SiteSettingsResponse(
            settings.SiteName,
            settings.SiteDescription,
            ToMedia(settings.LogoMedia),
            ToMedia(settings.DefaultOgMedia),
            settings.FooterText,
            settings.CopyrightText,
            DeserializeSocialLinks(settings.SocialLinksJson),
            settings.UpdatedAt);
    }

    public static string SerializeSocialLinks(IReadOnlyList<SocialLinkResponse>? socialLinks)
    {
        var normalized = (socialLinks ?? [])
            .Where(link =>
                !string.IsNullOrWhiteSpace(link.Name) &&
                !string.IsNullOrWhiteSpace(link.IconType) &&
                Uri.TryCreate(link.Url, UriKind.Absolute, out var uri) &&
                (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
            .Select(link => new SocialLinkResponse(
                link.Name.Trim()[..Math.Min(link.Name.Trim().Length, 60)],
                link.IconType.Trim()[..Math.Min(link.IconType.Trim().Length, 40)],
                link.Url.Trim()[..Math.Min(link.Url.Trim().Length, 500)],
                link.SortOrder))
            .OrderBy(link => link.SortOrder)
            .ToList();

        return JsonSerializer.Serialize(normalized, JsonOptions);
    }

    private static IReadOnlyList<SocialLinkResponse> DeserializeSocialLinks(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<List<SocialLinkResponse>>(json, JsonOptions) ?? [];
        }
        catch
        {
            return [];
        }
    }

    private static MediaReferenceResponse? ToMedia(MediaAsset? media)
    {
        return media is null
            ? null
            : new MediaReferenceResponse(
                media.Id,
                media.FileName,
                media.ObjectKey,
                media.ContentType,
                media.UpdatedAt,
                BuildMediaUrl(media.ObjectKey, media.UpdatedAt),
                BuildMediaUrl(media.ThumbnailObjectKey ?? media.ObjectKey, media.UpdatedAt));
    }

    private static string BuildMediaUrl(string objectKey, DateTimeOffset version)
    {
        return $"/media/{objectKey}?v={version.ToUnixTimeMilliseconds()}";
    }
}
