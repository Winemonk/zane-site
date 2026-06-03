namespace Zane.Domain.Content;

public sealed class SiteSettings
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string SiteName { get; set; } = "wangcaixiaoqiang.com";
    public string SiteDescription { get; set; } = "High quality technical tutorials and essays.";
    public Guid? LogoMediaId { get; set; }
    public MediaAsset? LogoMedia { get; set; }
    public Guid? DefaultOgMediaId { get; set; }
    public MediaAsset? DefaultOgMedia { get; set; }
    public string FooterText { get; set; } = "System fonts, focused reading.";
    public string CopyrightText { get; set; } = "wangcaixiaoqiang.com";
    public string SocialLinksJson { get; set; } = "[]";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}
