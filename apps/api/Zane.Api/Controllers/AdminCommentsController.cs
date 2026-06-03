using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Zane.Api.Email;
using Zane.Api.Hubs;
using Zane.Domain.Auditing;
using Zane.Domain.Content;
using Zane.Domain.Notifications;
using Zane.Infrastructure.Persistence;

namespace Zane.Api.Controllers;

[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/v1/admin/comments")]
public sealed class AdminCommentsController : ControllerBase
{
    private readonly AppDbContext db;
    private readonly CommentNotificationEmailService commentNotificationEmails;
    private readonly NotificationPushService notificationPushService;

    public AdminCommentsController(
        AppDbContext db,
        CommentNotificationEmailService commentNotificationEmails,
        NotificationPushService notificationPushService)
    {
        this.db = db;
        this.commentNotificationEmails = commentNotificationEmails;
        this.notificationPushService = notificationPushService;
    }

    [HttpGet]
    public async Task<object> List(
        [FromQuery] string? status,
        [FromQuery] string? keyword,
        CancellationToken cancellationToken)
    {
        var query = db.Comments
            .Include(comment => comment.Post)
            .AsQueryable();

        if (string.Equals(status, "Deleted", StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(comment => comment.DeletedAt != null);
        }
        else
        {
            query = query.Where(comment => comment.DeletedAt == null);
        }

        if (Enum.TryParse<CommentStatus>(status, ignoreCase: true, out var parsedStatus))
        {
            query = query.Where(comment => comment.Status == parsedStatus || comment.PendingStatus == parsedStatus);
        }
        else if (!string.Equals(status, "All", StringComparison.OrdinalIgnoreCase) &&
                 !string.Equals(status, "Deleted", StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(comment => comment.Status == CommentStatus.Pending || comment.PendingStatus == CommentStatus.Pending);
        }

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var normalizedKeyword = keyword.Trim();
            query = query.Where(comment =>
                comment.AuthorDisplayName.Contains(normalizedKeyword) ||
                comment.Html.Contains(normalizedKeyword) ||
                (comment.Post != null && comment.Post.Title.Contains(normalizedKeyword)));
        }

        var items = await query
            .OrderBy(comment => comment.CreatedAt)
            .Select(comment => new AdminCommentResponse(
                comment.Id,
                comment.PostId,
                comment.Post == null ? string.Empty : comment.Post.Title,
                comment.ParentId,
                comment.AuthorDisplayName,
                comment.PendingHtml ?? comment.Html,
                comment.DeletedAt == null
                    ? comment.PendingStatus.HasValue ? comment.PendingStatus.Value.ToString() : comment.Status.ToString()
                    : "Deleted",
                comment.DeletedAt != null,
                comment.DeleteSource == null ? null : comment.DeleteSource.ToString(),
                comment.DeletedAt,
                comment.CreatedAt,
                comment.UpdatedAt))
            .ToListAsync(cancellationToken);

        return new { items, nextCursor = (string?)null, hasMore = false };
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<AdminCommentDetailResponse>> Detail(Guid id, CancellationToken cancellationToken)
    {
        var comment = await db.Comments
            .Include(item => item.Post)
            .Include(item => item.Parent)
            .Include(item => item.AuthorUser)
            .FirstOrDefaultAsync(item => item.Id == id, cancellationToken);

        if (comment is null)
        {
            return NotFound();
        }

        var recentComments = await db.Comments
            .Include(item => item.Post)
            .Where(item => item.AuthorUserId == comment.AuthorUserId)
            .OrderByDescending(item => item.CreatedAt)
            .Take(5)
            .Select(item => new AdminCommentRecentResponse(
                item.Id,
                item.PostId,
                item.Post == null ? string.Empty : item.Post.Title,
                item.ParentId,
                item.DeletedAt == null ? item.PendingStatus.HasValue ? item.PendingStatus.Value.ToString() : item.Status.ToString() : "Deleted",
                item.DeletedAt != null,
                item.DeleteSource == null ? null : item.DeleteSource.ToString(),
                item.PendingHtml ?? item.Html,
                item.CreatedAt))
            .ToListAsync(cancellationToken);

        return new AdminCommentDetailResponse(
            comment.Id,
            comment.PostId,
            comment.Post == null ? string.Empty : comment.Post.Title,
            comment.ParentId,
            comment.AuthorDisplayName,
            comment.Markdown,
            comment.Html,
            comment.PendingMarkdown,
            comment.PendingHtml,
            comment.DeletedAt == null ? comment.PendingStatus?.ToString() ?? comment.Status.ToString() : "Deleted",
            comment.PendingStatus?.ToString(),
            comment.DeletedAt != null,
            comment.DeleteSource?.ToString(),
            comment.DeletedAt,
            comment.CreatedAt,
            comment.UpdatedAt,
            comment.AuthorUser is null
                ? null
                : new AdminCommentAuthorResponse(
                    comment.AuthorUser.Id,
                    comment.AuthorUser.Nickname,
                    comment.AuthorUser.Email,
                    comment.AuthorUser.Status.ToString()),
            comment.Parent is null
                ? null
                : new AdminCommentParentResponse(
                    comment.Parent.Id,
                    comment.Parent.AuthorDisplayName,
                    comment.Parent.DeletedAt == null
                        ? comment.Parent.PendingStatus?.ToString() ?? comment.Parent.Status.ToString()
                        : "Deleted",
                    comment.Parent.DeletedAt != null,
                    comment.Parent.Html,
                    comment.Parent.CreatedAt),
            recentComments);
    }

    [HttpPost("{id:guid}/approve")]
    public async Task<ActionResult<AdminCommentResponse>> Approve(Guid id, CancellationToken cancellationToken)
    {
        return await SetStatus(id, CommentStatus.Approved, cancellationToken);
    }

    [HttpPost("{id:guid}/reject")]
    public async Task<ActionResult<AdminCommentResponse>> Reject(Guid id, CancellationToken cancellationToken)
    {
        return await SetStatus(id, CommentStatus.Rejected, cancellationToken);
    }

    [HttpPost("batch/approve")]
    public async Task<IActionResult> BatchApprove([FromBody] BatchCommentRequest request, CancellationToken cancellationToken)
    {
        var affected = await SetBatchStatus(request.Ids, CommentStatus.Approved, cancellationToken);
        return Ok(new { affected });
    }

    [HttpPost("batch/reject")]
    public async Task<IActionResult> BatchReject([FromBody] BatchCommentRequest request, CancellationToken cancellationToken)
    {
        var affected = await SetBatchStatus(request.Ids, CommentStatus.Rejected, cancellationToken);
        return Ok(new { affected });
    }

    [HttpPost("batch/delete")]
    public async Task<IActionResult> BatchDelete([FromBody] BatchCommentRequest request, CancellationToken cancellationToken)
    {
        var ids = request.Ids.Distinct().ToHashSet();
        if (ids.Count == 0)
        {
            return Ok(new { affected = 0 });
        }

        var comments = await db.Comments
            .Include(comment => comment.Post)
            .ToListAsync(cancellationToken);
        var now = DateTimeOffset.UtcNow;
        var actor = CurrentActor();
        var affectedIds = new HashSet<Guid>();
        foreach (var id in ids)
        {
            var tree = CommentTree(comments, id).Where(comment => comment.DeletedAt == null).ToList();
            if (tree.Count > 0)
            {
                db.AuditLogs.Add(CreateCommentAuditLog(
                    tree[0],
                    "CommentDeleted",
                    actor,
                    $"Deleted comment tree with {tree.Count} comment(s)."));
            }

            foreach (var comment in tree)
            {
                if (!affectedIds.Add(comment.Id))
                {
                    continue;
                }

                comment.DeletedAt = now;
                comment.DeletedBy = actor.Id;
                comment.DeleteSource = CommentDeleteSource.Admin;
                comment.UpdatedAt = now;
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        return Ok(new { affected = affectedIds.Count });
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var comments = await db.Comments
            .Include(item => item.Post)
            .ToListAsync(cancellationToken);
        var comment = comments.FirstOrDefault(item => item.Id == id && item.DeletedAt == null);

        if (comment is null)
        {
            return NotFound();
        }

        var now = DateTimeOffset.UtcNow;
        var actor = CurrentActor();
        var tree = CommentTree(comments, id).Where(item => item.DeletedAt == null).ToList();
        db.AuditLogs.Add(CreateCommentAuditLog(
            comment,
            "CommentDeleted",
            actor,
            $"Deleted comment tree with {tree.Count} comment(s)."));

        foreach (var item in tree)
        {
            item.DeletedAt = now;
            item.DeletedBy = actor.Id;
            item.DeleteSource = CommentDeleteSource.Admin;
            item.UpdatedAt = now;
        }

        await db.SaveChangesAsync(cancellationToken);
        return Ok(new { deleted = tree.Count });
    }

    [HttpPost("{id:guid}/restore")]
    public async Task<IActionResult> Restore(Guid id, CancellationToken cancellationToken)
    {
        var comments = await db.Comments
            .Include(item => item.Post)
            .ToListAsync(cancellationToken);
        var comment = comments.FirstOrDefault(item => item.Id == id);
        if (comment is null)
        {
            return NotFound();
        }

        var tree = CommentTree(comments, id)
            .Where(item => item.DeletedAt != null)
            .ToList();
        if (tree.Count == 0)
        {
            return Ok(new { restored = 0 });
        }

        if (tree.Any(item => item.DeleteSource != CommentDeleteSource.Admin))
        {
            return Conflict(new
            {
                code = "COMMENT_NOT_RESTORABLE",
                message = "Only admin-deleted comments can be restored.",
                traceId = HttpContext.TraceIdentifier
            });
        }

        var now = DateTimeOffset.UtcNow;
        var actor = CurrentActor();
        db.AuditLogs.Add(CreateCommentAuditLog(
            comment,
            "CommentRestored",
            actor,
            $"Restored admin-deleted comment tree with {tree.Count} comment(s)."));

        foreach (var item in tree)
        {
            item.DeletedAt = null;
            item.DeletedBy = null;
            item.DeleteSource = null;
            item.UpdatedAt = now;
        }

        await db.SaveChangesAsync(cancellationToken);
        return Ok(new { restored = tree.Count });
    }

    private async Task<ActionResult<AdminCommentResponse>> SetStatus(
        Guid id,
        CommentStatus status,
        CancellationToken cancellationToken)
    {
        var comment = await db.Comments
            .Include(item => item.Post)
            .Include(item => item.Parent)
            .FirstOrDefaultAsync(item => item.Id == id && item.DeletedAt == null, cancellationToken);

        if (comment is null)
        {
            return NotFound();
        }

        var previousStatus = comment.Status;
        var previousPendingStatus = comment.PendingStatus;
        if (comment.PendingStatus is not null)
        {
            comment.PendingStatus = status;
            if (status == CommentStatus.Approved)
            {
                comment.Markdown = comment.PendingMarkdown ?? comment.Markdown;
                comment.Html = comment.PendingHtml ?? comment.Html;
                comment.Status = CommentStatus.Approved;
                comment.PendingMarkdown = null;
                comment.PendingHtml = null;
                comment.PendingStatus = null;
            }
        }
        else
        {
            comment.Status = status;
        }

        comment.UpdatedAt = DateTimeOffset.UtcNow;
        db.AuditLogs.Add(CreateCommentAuditLog(
            comment,
            status == CommentStatus.Approved ? "CommentApproved" : "CommentRejected",
            CurrentActor(),
            status == CommentStatus.Approved ? "Approved comment." : "Rejected comment."));

        var notifications = new List<NotificationEvent>();

        if (status == CommentStatus.Approved &&
            (previousStatus != CommentStatus.Approved || previousPendingStatus == CommentStatus.Pending))
        {
            AddNotification(notifications, CreateApprovalNotification(comment));
            if (previousStatus != CommentStatus.Approved)
            {
                AddNotification(notifications, CreateReplyNotification(comment));
            }
        }

        await db.SaveChangesAsync(cancellationToken);

        foreach (var notification in notifications)
        {
            await notificationPushService.PushNotificationAsync(notification, cancellationToken);
            await commentNotificationEmails.SendAsync(notification, cancellationToken);
        }

        return ToResponse(comment);
    }

    private async Task<int> SetBatchStatus(
        IReadOnlyCollection<Guid> ids,
        CommentStatus status,
        CancellationToken cancellationToken)
    {
        var uniqueIds = ids.Distinct().ToArray();
        if (uniqueIds.Length == 0)
        {
            return 0;
        }

        var comments = await db.Comments
            .Include(comment => comment.Post)
            .Include(comment => comment.Parent)
            .Where(comment => uniqueIds.Contains(comment.Id) && comment.DeletedAt == null)
            .ToListAsync(cancellationToken);

        var now = DateTimeOffset.UtcNow;
        var notifications = new List<NotificationEvent>();
        foreach (var comment in comments)
        {
            var previousStatus = comment.Status;
            var previousPendingStatus = comment.PendingStatus;
            if (comment.PendingStatus is not null)
            {
                comment.PendingStatus = status;
                if (status == CommentStatus.Approved)
                {
                    comment.Markdown = comment.PendingMarkdown ?? comment.Markdown;
                    comment.Html = comment.PendingHtml ?? comment.Html;
                    comment.Status = CommentStatus.Approved;
                    comment.PendingMarkdown = null;
                    comment.PendingHtml = null;
                    comment.PendingStatus = null;
                }
            }
            else
            {
                comment.Status = status;
            }

            comment.UpdatedAt = now;
            db.AuditLogs.Add(CreateCommentAuditLog(
                comment,
                status == CommentStatus.Approved ? "CommentApproved" : "CommentRejected",
                CurrentActor(),
                status == CommentStatus.Approved ? "Approved comment." : "Rejected comment."));

            if (status == CommentStatus.Approved &&
                (previousStatus != CommentStatus.Approved || previousPendingStatus == CommentStatus.Pending))
            {
                AddNotification(notifications, CreateApprovalNotification(comment));
                if (previousStatus != CommentStatus.Approved)
                {
                    AddNotification(notifications, CreateReplyNotification(comment));
                }
            }
        }

        await db.SaveChangesAsync(cancellationToken);

        foreach (var notification in notifications)
        {
            await notificationPushService.PushNotificationAsync(notification, cancellationToken);
            await commentNotificationEmails.SendAsync(notification, cancellationToken);
        }

        return comments.Count;
    }

    private static NotificationEvent CreateApprovalNotification(Comment comment)
    {
        return new NotificationEvent
        {
            RecipientUserId = comment.AuthorUserId,
            Type = NotificationEventType.CommentApproved,
            Title = "评论审核通过",
            Message = $"你在《{comment.Post?.Title ?? "内容已不可用"}》下的评论已通过审核。",
            TargetType = "Comment",
            TargetId = comment.Id,
            TargetUrl = CommentTargetUrl(comment)
        };
    }

    private static NotificationEvent? CreateReplyNotification(Comment comment)
    {
        if (comment.Parent is null || comment.Parent.AuthorUserId == comment.AuthorUserId)
        {
            return null;
        }

        return new NotificationEvent
        {
            RecipientUserId = comment.Parent.AuthorUserId,
            ActorUserId = comment.AuthorUserId,
            Type = NotificationEventType.CommentReplied,
            Title = "评论收到回复",
            Message = $"{comment.AuthorDisplayName} 回复了你在《{comment.Post?.Title ?? "内容已不可用"}》下的评论。",
            TargetType = "Comment",
            TargetId = comment.Id,
            TargetUrl = CommentTargetUrl(comment)
        };
    }

    private void AddNotification(List<NotificationEvent> notifications, NotificationEvent? notification)
    {
        if (notification is null)
        {
            return;
        }

        db.NotificationEvents.Add(notification);
        notifications.Add(notification);
    }

    private ActorSnapshot CurrentActor()
    {
        var rawUserId = User.FindFirstValue(JwtRegisteredClaimNames.Sub) ??
            User.FindFirstValue(ClaimTypes.NameIdentifier);
        var actorId = Guid.TryParse(rawUserId, out var parsedId) ? parsedId : (Guid?)null;
        var actorName = User.FindFirstValue(ClaimTypes.Name) ??
            User.FindFirstValue(JwtRegisteredClaimNames.Email) ??
            "admin";
        return new ActorSnapshot(actorId, actorName);
    }

    private static AuditLog CreateCommentAuditLog(
        Comment comment,
        string actionType,
        ActorSnapshot actor,
        string summary)
    {
        return new AuditLog
        {
            ActorUserId = actor.Id,
            ActorName = actor.Name,
            ActionType = actionType,
            ObjectType = "Comment",
            ObjectId = comment.Id,
            ObjectTitle = comment.Post?.Title ?? "Content unavailable",
            Summary = summary,
            CreatedAt = DateTimeOffset.UtcNow
        };
    }

    private static string CommentTargetUrl(Comment comment)
    {
        return comment.Post is null
            ? "/home"
            : $"/home/blog/{comment.Post.Slug}#comments";
    }

    private static IReadOnlyList<Comment> CommentTree(IReadOnlyCollection<Comment> comments, Guid rootId)
    {
        var result = new List<Comment>();
        var queue = new Queue<Guid>();
        queue.Enqueue(rootId);
        while (queue.Count > 0)
        {
            var currentId = queue.Dequeue();
            var current = comments.FirstOrDefault(comment => comment.Id == currentId);
            if (current is null || result.Any(comment => comment.Id == current.Id))
            {
                continue;
            }

            result.Add(current);
            foreach (var child in comments.Where(comment => comment.ParentId == current.Id))
            {
                queue.Enqueue(child.Id);
            }
        }

        return result;
    }

    private static AdminCommentResponse ToResponse(Comment comment)
    {
        return new AdminCommentResponse(
            comment.Id,
            comment.PostId,
            comment.Post == null ? string.Empty : comment.Post.Title,
            comment.ParentId,
            comment.AuthorDisplayName,
            comment.PendingHtml ?? comment.Html,
            comment.DeletedAt == null ? comment.PendingStatus?.ToString() ?? comment.Status.ToString() : "Deleted",
            comment.DeletedAt != null,
            comment.DeleteSource?.ToString(),
            comment.DeletedAt,
            comment.CreatedAt,
            comment.UpdatedAt);
    }

    public sealed record AdminCommentResponse(
        Guid Id,
        Guid PostId,
        string PostTitle,
        Guid? ParentId,
        string AuthorName,
        string Html,
        string Status,
        bool IsDeleted,
        string? DeleteSource,
        DateTimeOffset? DeletedAt,
        DateTimeOffset CreatedAt,
        DateTimeOffset UpdatedAt);

    public sealed record AdminCommentDetailResponse(
        Guid Id,
        Guid PostId,
        string PostTitle,
        Guid? ParentId,
        string AuthorName,
        string Markdown,
        string Html,
        string? PendingMarkdown,
        string? PendingHtml,
        string Status,
        string? PendingStatus,
        bool IsDeleted,
        string? DeleteSource,
        DateTimeOffset? DeletedAt,
        DateTimeOffset CreatedAt,
        DateTimeOffset UpdatedAt,
        AdminCommentAuthorResponse? Author,
        AdminCommentParentResponse? Parent,
        IReadOnlyList<AdminCommentRecentResponse> AuthorRecentComments);

    public sealed record AdminCommentAuthorResponse(
        Guid Id,
        string Nickname,
        string? Email,
        string Status);

    public sealed record AdminCommentParentResponse(
        Guid Id,
        string AuthorName,
        string Status,
        bool IsDeleted,
        string Html,
        DateTimeOffset CreatedAt);

    public sealed record AdminCommentRecentResponse(
        Guid Id,
        Guid PostId,
        string PostTitle,
        Guid? ParentId,
        string Status,
        bool IsDeleted,
        string? DeleteSource,
        string Html,
        DateTimeOffset CreatedAt);

    public sealed record BatchCommentRequest(IReadOnlyCollection<Guid> Ids);

    private sealed record ActorSnapshot(Guid? Id, string Name);
}
