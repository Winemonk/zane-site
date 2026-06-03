using System.Net;
using System.Net.Mail;

namespace Zane.Api.Email;

public sealed class SmtpEmailSender(IConfiguration configuration, ILogger<SmtpEmailSender> logger) : IEmailSender
{
    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        var host = configuration["Smtp:Host"];
        if (string.IsNullOrWhiteSpace(host))
        {
            logger.LogWarning("SMTP host is not configured; email to {EmailTo} was not sent.", message.To);
            return;
        }

        var from = configuration["Smtp:From"];
        if (string.IsNullOrWhiteSpace(from))
        {
            throw new InvalidOperationException("Smtp:From is required when SMTP is enabled.");
        }

        using var mail = new MailMessage
        {
            From = new MailAddress(from, configuration["Smtp:FromName"] ?? "Zane Site"),
            Subject = message.Subject,
            Body = message.HtmlBody,
            IsBodyHtml = true
        };
        mail.To.Add(message.To);
        mail.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(message.TextBody, null, "text/plain"));

        using var client = new SmtpClient(host)
        {
            Port = ReadInt("Smtp:Port", 587),
            EnableSsl = ReadBool("Smtp:EnableSsl", true)
        };

        var username = configuration["Smtp:Username"];
        var password = configuration["Smtp:Password"];
        if (!string.IsNullOrWhiteSpace(username))
        {
            client.Credentials = new NetworkCredential(username, password);
        }

        await client.SendMailAsync(mail, cancellationToken);
    }

    private int ReadInt(string key, int fallback)
    {
        return int.TryParse(configuration[key], out var value) ? value : fallback;
    }

    private bool ReadBool(string key, bool fallback)
    {
        return bool.TryParse(configuration[key], out var value) ? value : fallback;
    }
}
