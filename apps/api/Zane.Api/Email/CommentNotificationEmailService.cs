using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Zane.Domain.Notifications;
using Zane.Domain.Users;
using Zane.Infrastructure.Persistence;

namespace Zane.Api.Email;

public sealed class CommentNotificationEmailService
{
    private readonly IConfiguration configuration;
    private readonly IEmailDeliveryScheduler scheduler;
    private readonly EmailDeliveryService deliveryService;
    private readonly IServiceScopeFactory scopeFactory;

    public CommentNotificationEmailService(
        IConfiguration configuration,
        IEmailDeliveryScheduler scheduler,
        EmailDeliveryService deliveryService,
        IServiceScopeFactory scopeFactory)
    {
        this.configuration = configuration;
        this.scheduler = scheduler;
        this.deliveryService = deliveryService;
        this.scopeFactory = scopeFactory;
    }

    public async Task SendAsync(NotificationEvent notification, CancellationToken cancellationToken)
    {
        var templateKey = TemplateKey(notification.Type);
        if (templateKey is null)
        {
            return;
        }

        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var recipient = await db.Users
            .Where(user => user.Id == notification.RecipientUserId && user.Status == UserStatus.Active)
            .Select(user => new
            {
                user.Id,
                user.Email
            })
            .FirstOrDefaultAsync(cancellationToken);

        var preferences = recipient is null
            ? null
            : await db.NotificationPreferences
                .AsNoTracking()
                .FirstOrDefaultAsync(preference => preference.UserId == recipient.Id, cancellationToken);

        var siteName = configuration["Site:Name"];
        if (string.IsNullOrWhiteSpace(siteName))
        {
            siteName = "Zane Site";
        }

        var template = await db.EmailTemplates
            .AsNoTracking()
            .FirstOrDefaultAsync(item => item.Key == templateKey, cancellationToken);
        template ??= EmailTemplateDefaults.Create(templateKey, DateTimeOffset.UtcNow);

        var preferencesUrl = BuildPreferencesUrl();
        var subject = Render(template.Subject, notification, siteName, preferencesUrl, encodeHtml: false);
        var html = Render(template.HtmlBody, notification, siteName, preferencesUrl, encodeHtml: true);
        var text = Render(template.TextBody, notification, siteName, preferencesUrl, encodeHtml: false);

        var now = DateTimeOffset.UtcNow;
        var shouldSend = recipient?.Email is not null && AllowsEmail(notification.Type, preferences);
        var task = new EmailDeliveryTask
        {
            NotificationEventId = notification.Id,
            RecipientUserId = recipient?.Id,
            RecipientEmail = recipient?.Email ?? string.Empty,
            TemplateKey = templateKey,
            Subject = subject,
            HtmlBody = html,
            TextBody = text,
            Status = shouldSend ? EmailDeliveryStatus.Pending : EmailDeliveryStatus.Skipped,
            LastError = shouldSend ? null : "Recipient email missing, user inactive, or notification email preference disabled.",
            CreatedAt = now,
            UpdatedAt = now,
            SkippedAt = shouldSend ? null : now
        };

        db.EmailDeliveryTasks.Add(task);
        await db.SaveChangesAsync(cancellationToken);

        if (shouldSend)
        {
            if (scheduler is NoopEmailDeliveryScheduler)
            {
                await deliveryService.SendAsync(task.Id, cancellationToken);
            }
            else
            {
                scheduler.Enqueue(task.Id);
            }
        }
    }

    private static string? TemplateKey(NotificationEventType type)
    {
        return type switch
        {
            NotificationEventType.CommentApproved => EmailTemplateDefaults.CommentApprovedKey,
            NotificationEventType.CommentReplied => EmailTemplateDefaults.CommentRepliedKey,
            NotificationEventType.ScheduledPostPublished => EmailTemplateDefaults.ScheduledPostPublishedKey,
            _ => null
        };
    }

    private static bool AllowsEmail(NotificationEventType type, NotificationPreference? preferences)
    {
        return type switch
        {
            NotificationEventType.CommentApproved => preferences?.CommentApprovedEmail ?? true,
            NotificationEventType.CommentReplied => preferences?.CommentRepliedEmail ?? true,
            NotificationEventType.ScheduledPostPublished => preferences?.ScheduledPostPublishedEmail ?? true,
            _ => false
        };
    }

    private static string Render(
        string template,
        NotificationEvent notification,
        string siteName,
        string preferencesUrl,
        bool encodeHtml)
    {
        var title = encodeHtml ? WebUtility.HtmlEncode(notification.Title) : notification.Title;
        var message = encodeHtml ? WebUtility.HtmlEncode(notification.Message) : notification.Message;
        var targetUrl = encodeHtml ? WebUtility.HtmlEncode(notification.TargetUrl) : notification.TargetUrl;
        var absoluteTargetUrl = AbsoluteUrl(notification.TargetUrl, preferencesUrl);
        var renderedAbsoluteTargetUrl = encodeHtml ? WebUtility.HtmlEncode(absoluteTargetUrl) : absoluteTargetUrl;
        var renderedPreferencesUrl = encodeHtml ? WebUtility.HtmlEncode(preferencesUrl) : preferencesUrl;
        var renderedSiteName = encodeHtml ? WebUtility.HtmlEncode(siteName) : siteName;

        return template
            .Replace("{{SiteName}}", renderedSiteName, StringComparison.Ordinal)
            .Replace("{{Title}}", title, StringComparison.Ordinal)
            .Replace("{{Message}}", message, StringComparison.Ordinal)
            .Replace("{{TargetUrl}}", targetUrl, StringComparison.Ordinal)
            .Replace("{{AbsoluteTargetUrl}}", renderedAbsoluteTargetUrl, StringComparison.Ordinal)
            .Replace("{{PreferencesUrl}}", renderedPreferencesUrl, StringComparison.Ordinal);
    }

    private static string AbsoluteUrl(string targetUrl, string preferencesUrl)
    {
        if (Uri.TryCreate(targetUrl, UriKind.Absolute, out _))
        {
            return targetUrl;
        }

        if (!Uri.TryCreate(preferencesUrl, UriKind.Absolute, out var preferencesUri))
        {
            return targetUrl;
        }

        var basePath = preferencesUri.AbsolutePath;
        var homeIndex = basePath.IndexOf("/account", StringComparison.OrdinalIgnoreCase);
        var homePath = homeIndex >= 0 ? basePath[..homeIndex] : string.Empty;
        var normalizedTarget = targetUrl.StartsWith(homePath, StringComparison.OrdinalIgnoreCase)
            ? targetUrl
            : $"{homePath.TrimEnd('/')}/{targetUrl.TrimStart('/')}";

        return $"{preferencesUri.Scheme}://{preferencesUri.Authority}{normalizedTarget}";
    }

    private string BuildPreferencesUrl()
    {
        var publicBaseUrl = configuration["Site:PublicBaseUrl"];
        if (string.IsNullOrWhiteSpace(publicBaseUrl))
        {
            return "/home/account#notifications";
        }

        return $"{publicBaseUrl.TrimEnd('/')}/account#notifications";
    }
}
