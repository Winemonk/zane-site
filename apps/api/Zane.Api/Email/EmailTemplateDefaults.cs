using Zane.Domain.Notifications;

namespace Zane.Api.Email;

public static class EmailTemplateDefaults
{
    public const string ReaderLoginCodeKey = "reader_login_code";
    public const string CommentApprovedKey = "comment_approved";
    public const string CommentRepliedKey = "comment_replied";
    public const string ScheduledPostPublishedKey = "scheduled_post_published";
    public const string AdminOperationCodeKey = "admin_operation_code";

    public static readonly string[] SupportedKeys =
    [
        ReaderLoginCodeKey,
        CommentApprovedKey,
        CommentRepliedKey,
        ScheduledPostPublishedKey,
        AdminOperationCodeKey
    ];

    public static EmailTemplate Create(string key, DateTimeOffset now)
    {
        return key switch
        {
            ReaderLoginCodeKey => CreateReaderLoginCode(now),
            CommentApprovedKey => CreateCommentApproved(now),
            CommentRepliedKey => CreateCommentReplied(now),
            ScheduledPostPublishedKey => CreateScheduledPostPublished(now),
            AdminOperationCodeKey => CreateAdminOperationCode(now),
            _ => throw new ArgumentOutOfRangeException(nameof(key), key, "Unsupported email template key.")
        };
    }

    public static EmailTemplate CreateReaderLoginCode(DateTimeOffset now)
    {
        return new EmailTemplate
        {
            Key = ReaderLoginCodeKey,
            Name = "读者登录验证码",
            Subject = "{{SiteName}} 登录验证码",
            HtmlBody = """
                <!doctype html>
                <html lang="zh-CN">
                <body style="font-family:system-ui,-apple-system,BlinkMacSystemFont,'Segoe UI',sans-serif;line-height:1.6;color:#111827;">
                  <p>你正在登录 {{SiteName}}。</p>
                  <p>验证码：</p>
                  <p style="font-size:28px;font-weight:700;letter-spacing:4px;">{{Code}}</p>
                  <p>验证码 10 分钟内有效，过期时间：{{ExpiresAt}}。</p>
                  <p>如果不是你本人操作，可以忽略这封邮件。</p>
                </body>
                </html>
                """,
            TextBody = """
                你正在登录 {{SiteName}}。
                验证码：{{Code}}

                验证码 10 分钟内有效，过期时间：{{ExpiresAt}}。
                如果不是你本人操作，可以忽略这封邮件。
                """,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    public static EmailTemplate CreateCommentApproved(DateTimeOffset now)
    {
        return new EmailTemplate
        {
            Key = CommentApprovedKey,
            Name = "评论审核通过",
            Subject = "{{SiteName}} - {{Title}}",
            HtmlBody = """
                <!doctype html>
                <html lang="zh-CN">
                <body style="font-family:system-ui,-apple-system,BlinkMacSystemFont,'Segoe UI',sans-serif;line-height:1.6;color:#111827;">
                  <h1 style="font-size:18px;">{{Title}}</h1>
                  <p>{{Message}}</p>
                  <p><a href="{{TargetUrl}}">查看详情</a></p>
                  <p style="color:#6b7280;font-size:13px;">你可以在<a href="{{PreferencesUrl}}">账号通知偏好</a>中调整评论通知邮件订阅。</p>
                </body>
                </html>
                """,
            TextBody = """
                {{Title}}

                {{Message}}

                查看详情：{{TargetUrl}}

                调整通知偏好：{{PreferencesUrl}}
                """,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    public static EmailTemplate CreateCommentReplied(DateTimeOffset now)
    {
        return new EmailTemplate
        {
            Key = CommentRepliedKey,
            Name = "评论收到回复",
            Subject = "{{SiteName}} - {{Title}}",
            HtmlBody = """
                <!doctype html>
                <html lang="zh-CN">
                <body style="font-family:system-ui,-apple-system,BlinkMacSystemFont,'Segoe UI',sans-serif;line-height:1.6;color:#111827;">
                  <h1 style="font-size:18px;">{{Title}}</h1>
                  <p>{{Message}}</p>
                  <p><a href="{{TargetUrl}}">查看详情</a></p>
                  <p style="color:#6b7280;font-size:13px;">你可以在<a href="{{PreferencesUrl}}">账号通知偏好</a>中调整评论通知邮件订阅。</p>
                </body>
                </html>
                """,
            TextBody = """
                {{Title}}

                {{Message}}

                查看详情：{{TargetUrl}}

                调整通知偏好：{{PreferencesUrl}}
                """,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    public static EmailTemplate CreateScheduledPostPublished(DateTimeOffset now)
    {
        return new EmailTemplate
        {
            Key = ScheduledPostPublishedKey,
            Name = "定时发布成功",
            Subject = "{{SiteName}} - {{Title}}",
            HtmlBody = """
                <!doctype html>
                <html lang="zh-CN">
                <body style="font-family:system-ui,-apple-system,BlinkMacSystemFont,'Segoe UI',sans-serif;line-height:1.6;color:#111827;">
                  <h1 style="font-size:18px;">{{Title}}</h1>
                  <p>{{Message}}</p>
                  <p><a href="{{AbsoluteTargetUrl}}">查看文章</a></p>
                  <p style="color:#6b7280;font-size:13px;">你可以在<a href="{{PreferencesUrl}}">账号通知偏好</a>中调整定时发布通知邮件订阅。</p>
                </body>
                </html>
                """,
            TextBody = """
                {{Title}}

                {{Message}}

                查看文章：{{AbsoluteTargetUrl}}

                调整通知偏好：{{PreferencesUrl}}
                """,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    public static EmailTemplate CreateAdminOperationCode(DateTimeOffset now)
    {
        return new EmailTemplate
        {
            Key = AdminOperationCodeKey,
            Name = "Admin operation verification code",
            Subject = "{{SiteName}} admin operation code",
            HtmlBody = """
                <!doctype html>
                <html lang="zh-CN">
                <body style="font-family:system-ui,-apple-system,BlinkMacSystemFont,'Segoe UI',sans-serif;line-height:1.6;color:#111827;">
                  <p>You are requesting elevated operations access for {{SiteName}}.</p>
                  <p>Verification code:</p>
                  <p style="font-size:28px;font-weight:700;letter-spacing:4px;">{{Code}}</p>
                  <p>This code expires at {{ExpiresAt}}.</p>
                </body>
                </html>
                """,
            TextBody = """
                You are requesting elevated operations access for {{SiteName}}.

                Verification code: {{Code}}

                This code expires at {{ExpiresAt}}.
                """,
            CreatedAt = now,
            UpdatedAt = now
        };
    }
}
