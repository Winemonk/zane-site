using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Zane.Api.Auditing;
using Zane.Api.Email;
using Zane.Api.Auth;
using Zane.Api.Operations;
using Zane.Domain.Notifications;
using Zane.Infrastructure.Persistence;

namespace Zane.Api.Controllers;

[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/v1/admin/operations")]
public sealed class AdminOperationsController : ControllerBase
{
    private readonly JwtTokenService _jwtTokens;
    private readonly IBackgroundJobOperations _jobs;
    private readonly AppDbContext _db;
    private readonly IEmailDeliveryScheduler _emailDeliveryScheduler;
    private readonly EmailDeliveryCleanupService _emailDeliveryCleanup;

    public AdminOperationsController(
        JwtTokenService jwtTokens,
        IBackgroundJobOperations jobs,
        AppDbContext db,
        IEmailDeliveryScheduler emailDeliveryScheduler,
        EmailDeliveryCleanupService emailDeliveryCleanup)
    {
        _jwtTokens = jwtTokens;
        _jobs = jobs;
        _db = db;
        _emailDeliveryScheduler = emailDeliveryScheduler;
        _emailDeliveryCleanup = emailDeliveryCleanup;
    }

    [HttpGet("summary")]
    public async Task<ActionResult<AdminOperationsSummaryResponse>> Summary(CancellationToken cancellationToken)
    {
        if (!TryValidateOperationAccess())
        {
            return Forbid();
        }

        var summary = _jobs.GetSummary();
        var emailFailedCount = await _db.EmailDeliveryTasks
            .LongCountAsync(task => task.Status == EmailDeliveryStatus.Failed, cancellationToken);
        var emailPendingCount = await _db.EmailDeliveryTasks
            .LongCountAsync(task => task.Status == EmailDeliveryStatus.Pending, cancellationToken);
        var emailSendingCount = await _db.EmailDeliveryTasks
            .LongCountAsync(task => task.Status == EmailDeliveryStatus.Sending, cancellationToken);
        return new AdminOperationsSummaryResponse(
            true,
            summary.HangfireConfigured,
            summary.RecurringJobs,
            summary.FailedCount,
            summary.EnqueuedCount,
            summary.ProcessingCount,
            summary.SucceededCount,
            emailFailedCount,
            emailPendingCount,
            emailSendingCount);
    }

    [HttpGet("jobs/failed")]
    public ActionResult<AdminBackgroundJobListResponse> FailedJobs(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20)
    {
        if (!TryValidateOperationAccess())
        {
            return Forbid();
        }

        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var result = _jobs.GetFailedJobs(page, pageSize);
        return new AdminBackgroundJobListResponse(result.Items, result.HasMore);
    }

    [HttpPost("jobs/{jobId}/retry")]
    public ActionResult<AdminBackgroundJobRetryResponse> Retry(string jobId)
    {
        if (!TryValidateOperationAccess())
        {
            return Forbid();
        }

        var retried = _jobs.Retry(jobId);
        _db.AuditLogs.Add(AdminAudit.FromClaims(
            User,
            "BackgroundJobRetried",
            "BackgroundJob",
            null,
            jobId,
            retried ? "Background job retry was requested." : "Background job retry request was not queued."));
        _db.SaveChanges();
        return new AdminBackgroundJobRetryResponse(retried);
    }

    [HttpGet("email-tasks")]
    public async Task<ActionResult<AdminEmailDeliveryTaskListResponse>> EmailTasks(
        [FromQuery] string? status,
        [FromQuery] string? keyword,
        [FromQuery] string? templateKey,
        [FromQuery] string? notificationType,
        [FromQuery] DateTimeOffset? createdFrom,
        [FromQuery] DateTimeOffset? createdTo,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        if (!TryValidateOperationAccess())
        {
            return Forbid();
        }

        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = _db.EmailDeliveryTasks
            .Include(task => task.NotificationEvent)
            .AsNoTracking()
            .AsQueryable();

        if (Enum.TryParse<EmailDeliveryStatus>(status, ignoreCase: true, out var parsedStatus))
        {
            query = query.Where(task => task.Status == parsedStatus);
        }

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var normalizedKeyword = keyword.Trim();
            query = query.Where(task =>
                task.RecipientEmail.Contains(normalizedKeyword) ||
                task.Subject.Contains(normalizedKeyword) ||
                (task.LastError != null && task.LastError.Contains(normalizedKeyword)) ||
                (task.NotificationEvent != null && task.NotificationEvent.Title.Contains(normalizedKeyword)));
        }

        if (!string.IsNullOrWhiteSpace(templateKey))
        {
            var normalizedTemplateKey = templateKey.Trim();
            query = query.Where(task => task.TemplateKey == normalizedTemplateKey);
        }

        if (Enum.TryParse<NotificationEventType>(notificationType, ignoreCase: true, out var parsedType))
        {
            query = query.Where(task => task.NotificationEvent != null && task.NotificationEvent.Type == parsedType);
        }

        if (createdFrom.HasValue)
        {
            query = query.Where(task => task.CreatedAt >= createdFrom.Value);
        }

        if (createdTo.HasValue)
        {
            query = query.Where(task => task.CreatedAt <= createdTo.Value);
        }

        var items = await query
            .OrderByDescending(task => task.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize + 1)
            .Select(task => new AdminEmailDeliveryTaskResponse(
                task.Id,
                task.NotificationEventId,
                task.NotificationEvent == null ? string.Empty : task.NotificationEvent.Title,
                task.NotificationEvent == null ? string.Empty : task.NotificationEvent.Type.ToString(),
                task.RecipientEmail,
                task.TemplateKey,
                task.Status.ToString(),
                task.AttemptCount,
                task.LastError,
                task.CreatedAt,
                task.UpdatedAt,
                task.SentAt,
                task.SkippedAt))
            .ToListAsync(cancellationToken);

        return new AdminEmailDeliveryTaskListResponse(items.Take(pageSize).ToList(), items.Count > pageSize);
    }

    [HttpPost("email-tasks/cleanup")]
    public async Task<ActionResult<AdminEmailDeliveryCleanupResponse>> CleanupEmailTasks(
        CancellationToken cancellationToken)
    {
        if (!TryValidateOperationAccess())
        {
            return Forbid();
        }

        var result = await _emailDeliveryCleanup.CleanupAsync(DateTimeOffset.UtcNow, cancellationToken);
        _db.AuditLogs.Add(AdminAudit.FromClaims(
            User,
            "EmailDeliveryTasksCleaned",
            "EmailDeliveryTask",
            null,
            "Email delivery cleanup",
            $"Cleaned {result.Deleted} expired email delivery task(s)."));
        await _db.SaveChangesAsync(cancellationToken);
        return new AdminEmailDeliveryCleanupResponse(result.Deleted, result.Cutoff);
    }

    [HttpGet("email-tasks/{id:guid}")]
    public async Task<ActionResult<AdminEmailDeliveryTaskDetailResponse>> EmailTaskDetail(
        Guid id,
        CancellationToken cancellationToken)
    {
        if (!TryValidateOperationAccess())
        {
            return Forbid();
        }

        var task = await _db.EmailDeliveryTasks
            .Include(item => item.NotificationEvent)
            .AsNoTracking()
            .FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (task is null)
        {
            return NotFound();
        }

        return new AdminEmailDeliveryTaskDetailResponse(
            task.Id,
            task.NotificationEventId,
            task.NotificationEvent?.Title ?? string.Empty,
            task.NotificationEvent?.Message ?? string.Empty,
            task.NotificationEvent?.Type.ToString() ?? string.Empty,
            task.NotificationEvent?.TargetType ?? string.Empty,
            task.NotificationEvent?.TargetId,
            task.NotificationEvent?.TargetUrl ?? string.Empty,
            task.RecipientEmail,
            task.TemplateKey,
            task.Subject,
            task.Status.ToString(),
            task.AttemptCount,
            task.LastError,
            task.CreatedAt,
            task.UpdatedAt,
            task.SentAt,
            task.SkippedAt);
    }

    [HttpPost("email-tasks/{id:guid}/retry")]
    public async Task<ActionResult<AdminEmailDeliveryTaskRetryResponse>> RetryEmailTask(
        Guid id,
        CancellationToken cancellationToken)
    {
        if (!TryValidateOperationAccess())
        {
            return Forbid();
        }

        var task = await _db.EmailDeliveryTasks
            .FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (task is null)
        {
            return NotFound();
        }

        if (task.Status is EmailDeliveryStatus.Succeeded or EmailDeliveryStatus.Skipped)
        {
            return Conflict(new { code = "email_task_not_retryable", message = "Email task cannot be retried." });
        }

        task.Status = EmailDeliveryStatus.Pending;
        task.LastError = null;
        task.UpdatedAt = DateTimeOffset.UtcNow;
        _db.AuditLogs.Add(AdminAudit.FromClaims(
            User,
            "EmailDeliveryTaskRetried",
            "EmailDeliveryTask",
            task.Id,
            task.Subject,
            "Email delivery task retry was queued."));
        await _db.SaveChangesAsync(cancellationToken);
        _emailDeliveryScheduler.Enqueue(task.Id);

        return new AdminEmailDeliveryTaskRetryResponse(true);
    }

    private bool TryValidateOperationAccess()
    {
        var token = Request.Headers["X-Admin-Operation-Token"].ToString();
        if (string.IsNullOrWhiteSpace(token))
        {
            return false;
        }

        var rawUserId = User.FindFirstValue(JwtRegisteredClaimNames.Sub) ??
            User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(rawUserId, out var userId) &&
            _jwtTokens.ValidateOperationAccessToken(token, userId);
    }

    public sealed record AdminOperationsSummaryResponse(
        bool Verified,
        bool HangfireConfigured,
        IReadOnlyList<string> RecurringJobs,
        long FailedCount,
        long EnqueuedCount,
        long ProcessingCount,
        long SucceededCount,
        long EmailFailedCount,
        long EmailPendingCount,
        long EmailSendingCount);

    public sealed record AdminBackgroundJobListResponse(
        IReadOnlyList<BackgroundJobListItem> Items,
        bool HasMore);

    public sealed record AdminBackgroundJobRetryResponse(bool Retried);

    public sealed record AdminEmailDeliveryTaskListResponse(
        IReadOnlyList<AdminEmailDeliveryTaskResponse> Items,
        bool HasMore);

    public sealed record AdminEmailDeliveryTaskResponse(
        Guid Id,
        Guid? NotificationEventId,
        string NotificationTitle,
        string NotificationType,
        string RecipientEmail,
        string TemplateKey,
        string Status,
        int AttemptCount,
        string? LastError,
        DateTimeOffset CreatedAt,
        DateTimeOffset UpdatedAt,
        DateTimeOffset? SentAt,
        DateTimeOffset? SkippedAt);

    public sealed record AdminEmailDeliveryTaskDetailResponse(
        Guid Id,
        Guid? NotificationEventId,
        string NotificationTitle,
        string NotificationMessage,
        string NotificationType,
        string TargetType,
        Guid? TargetId,
        string TargetUrl,
        string RecipientEmail,
        string TemplateKey,
        string Subject,
        string Status,
        int AttemptCount,
        string? LastError,
        DateTimeOffset CreatedAt,
        DateTimeOffset UpdatedAt,
        DateTimeOffset? SentAt,
        DateTimeOffset? SkippedAt);

    public sealed record AdminEmailDeliveryTaskRetryResponse(bool Enqueued);

    public sealed record AdminEmailDeliveryCleanupResponse(int Deleted, DateTimeOffset Cutoff);
}
