using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Zane.Api.Email;
using Zane.Domain.Notifications;
using Zane.Infrastructure.Persistence;

namespace Zane.Api.Controllers;

[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/v1/admin/email-templates")]
public sealed class AdminEmailTemplatesController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<EmailTemplateListResponse>> List(CancellationToken cancellationToken)
    {
        var templates = new List<EmailTemplateResponse>();
        foreach (var key in EmailTemplateDefaults.SupportedKeys)
        {
            var template = await GetOrCreateTemplate(key, cancellationToken);
            templates.Add(ToResponse(template));
        }

        return new EmailTemplateListResponse(templates);
    }

    [HttpGet("{key}")]
    public async Task<ActionResult<EmailTemplateResponse>> Get(string key, CancellationToken cancellationToken)
    {
        if (!IsSupportedKey(key))
        {
            return NotFound();
        }

        var template = await GetOrCreateTemplate(key, cancellationToken);
        return ToResponse(template);
    }

    [HttpPut("{key}")]
    public async Task<ActionResult<EmailTemplateResponse>> Update(
        string key,
        UpdateEmailTemplateRequest request,
        CancellationToken cancellationToken)
    {
        if (!IsSupportedKey(key))
        {
            return NotFound();
        }

        if (string.IsNullOrWhiteSpace(request.Subject) ||
            string.IsNullOrWhiteSpace(request.HtmlBody) ||
            string.IsNullOrWhiteSpace(request.TextBody))
        {
            return BadRequest(new
            {
                code = "INVALID_EMAIL_TEMPLATE",
                message = "Subject, HTML body and text body are required.",
                traceId = HttpContext.TraceIdentifier
            });
        }

        var template = await GetOrCreateTemplate(key, cancellationToken);
        template.Subject = request.Subject.Trim();
        template.HtmlBody = request.HtmlBody.Trim();
        template.TextBody = request.TextBody.Trim();
        template.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);

        return ToResponse(template);
    }

    private async Task<EmailTemplate> GetOrCreateTemplate(string key, CancellationToken cancellationToken)
    {
        var template = await db.EmailTemplates.FirstOrDefaultAsync(item => item.Key == key, cancellationToken);
        if (template is not null)
        {
            return template;
        }

        template = EmailTemplateDefaults.Create(key, DateTimeOffset.UtcNow);
        db.EmailTemplates.Add(template);
        await db.SaveChangesAsync(cancellationToken);
        return template;
    }

    private static bool IsSupportedKey(string key)
    {
        return EmailTemplateDefaults.SupportedKeys.Contains(key, StringComparer.OrdinalIgnoreCase);
    }

    private static EmailTemplateResponse ToResponse(EmailTemplate template)
    {
        return new EmailTemplateResponse(
            template.Id,
            template.Key,
            template.Name,
            template.Subject,
            template.HtmlBody,
            template.TextBody,
            template.UpdatedAt);
    }

    public sealed record UpdateEmailTemplateRequest(string Subject, string HtmlBody, string TextBody);
    public sealed record EmailTemplateResponse(
        Guid Id,
        string Key,
        string Name,
        string Subject,
        string HtmlBody,
        string TextBody,
        DateTimeOffset UpdatedAt);

    public sealed record EmailTemplateListResponse(IReadOnlyList<EmailTemplateResponse> Items);
}
