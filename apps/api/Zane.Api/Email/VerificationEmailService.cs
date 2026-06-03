using System.Net;
using Microsoft.EntityFrameworkCore;
using Zane.Infrastructure.Persistence;

namespace Zane.Api.Email;

public sealed class VerificationEmailService(IEmailSender sender, IConfiguration configuration, IServiceProvider services)
{
    public Task SendLoginCodeAsync(string email, string code, DateTimeOffset expiresAt, CancellationToken cancellationToken)
    {
        return SendCodeAsync(email, code, expiresAt, EmailTemplateDefaults.ReaderLoginCodeKey, cancellationToken);
    }

    public Task SendAdminOperationCodeAsync(string email, string code, DateTimeOffset expiresAt, CancellationToken cancellationToken)
    {
        return SendCodeAsync(email, code, expiresAt, EmailTemplateDefaults.AdminOperationCodeKey, cancellationToken);
    }

    private Task SendCodeAsync(
        string email,
        string code,
        DateTimeOffset expiresAt,
        string templateKey,
        CancellationToken cancellationToken)
    {
        var siteName = configuration["Site:Name"];
        if (string.IsNullOrWhiteSpace(siteName))
        {
            siteName = "Zane Site";
        }

        var localExpiresAt = expiresAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
        return SendLoginCodeCoreAsync(email, code, localExpiresAt, siteName, templateKey, cancellationToken);
    }

    private async Task SendLoginCodeCoreAsync(
        string email,
        string code,
        string expiresAt,
        string siteName,
        string templateKey,
        CancellationToken cancellationToken)
    {
        var db = services.GetRequiredService<AppDbContext>();
        var template = await db.EmailTemplates
            .AsNoTracking()
            .FirstOrDefaultAsync(item => item.Key == templateKey, cancellationToken);
        template ??= EmailTemplateDefaults.Create(templateKey, DateTimeOffset.UtcNow);

        var subject = Render(template.Subject, code, expiresAt, siteName, encodeHtml: false);
        var html = Render(template.HtmlBody, code, expiresAt, siteName, encodeHtml: true);
        var text = Render(template.TextBody, code, expiresAt, siteName, encodeHtml: false);

        await sender.SendAsync(new EmailMessage(email, subject, html, text), cancellationToken);
    }

    private static string Render(string template, string code, string expiresAt, string siteName, bool encodeHtml)
    {
        var renderedSiteName = encodeHtml ? WebUtility.HtmlEncode(siteName) : siteName;
        var renderedCode = encodeHtml ? WebUtility.HtmlEncode(code) : code;
        var renderedExpiresAt = encodeHtml ? WebUtility.HtmlEncode(expiresAt) : expiresAt;

        return template
            .Replace("{{SiteName}}", renderedSiteName, StringComparison.Ordinal)
            .Replace("{{Code}}", renderedCode, StringComparison.Ordinal)
            .Replace("{{ExpiresAt}}", renderedExpiresAt, StringComparison.Ordinal);
    }
}
