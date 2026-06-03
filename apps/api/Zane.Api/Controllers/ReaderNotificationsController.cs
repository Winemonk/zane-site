using System.IdentityModel.Tokens.Jwt;
using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Zane.Api.Hubs;
using Zane.Domain.Users;
using Zane.Infrastructure.Persistence;

namespace Zane.Api.Controllers;

[ApiController]
[Authorize(Roles = "Reader,Admin")]
[Route("api/v1/me/notifications")]
public sealed class ReaderNotificationsController(
    AppDbContext db,
    NotificationPushService notificationPushService) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(
        [FromQuery] string? cursor,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var userId = await CurrentActiveUserId(cancellationToken);
        if (userId is null)
        {
            return Unauthorized();
        }

        pageSize = Math.Clamp(pageSize, 1, 50);
        var query = db.NotificationEvents
            .Where(notification => notification.RecipientUserId == userId && notification.DeletedAt == null)
            .AsQueryable();

        if (long.TryParse(cursor, NumberStyles.Integer, CultureInfo.InvariantCulture, out var cursorTicks))
        {
            var cursorCreatedAt = new DateTimeOffset(new DateTime(cursorTicks, DateTimeKind.Utc));
            query = query.Where(notification => notification.CreatedAt < cursorCreatedAt);
        }

        var items = await query
            .OrderByDescending(notification => notification.CreatedAt)
            .Take(pageSize + 1)
            .Select(notification => new NotificationResponse(
                notification.Id,
                notification.Type.ToString(),
                notification.Title,
                notification.Message,
                notification.TargetType,
                notification.TargetId,
                notification.TargetUrl,
                notification.ReadAt != null,
                notification.CreatedAt))
            .ToListAsync(cancellationToken);

        var hasMore = items.Count > pageSize;
        var pageItems = items.Take(pageSize).ToList();
        var nextCursor = hasMore
            ? pageItems[^1].CreatedAt.UtcDateTime.Ticks.ToString(CultureInfo.InvariantCulture)
            : null;

        return Ok(new { items = pageItems, nextCursor, hasMore });
    }

    [HttpGet("unread-count")]
    public async Task<IActionResult> UnreadCount(CancellationToken cancellationToken)
    {
        var userId = await CurrentActiveUserId(cancellationToken);
        if (userId is null)
        {
            return Unauthorized();
        }

        var unreadCount = await db.NotificationEvents.CountAsync(
            notification => notification.RecipientUserId == userId && notification.DeletedAt == null && notification.ReadAt == null,
            cancellationToken);

        return Ok(new { unreadCount });
    }

    [HttpPost("{id:guid}/read")]
    public async Task<IActionResult> MarkRead(Guid id, CancellationToken cancellationToken)
    {
        var userId = await CurrentActiveUserId(cancellationToken);
        if (userId is null)
        {
            return Unauthorized();
        }

        var notification = await db.NotificationEvents.FirstOrDefaultAsync(
            item => item.Id == id && item.RecipientUserId == userId && item.DeletedAt == null,
            cancellationToken);
        if (notification is null)
        {
            return NotFound();
        }

        notification.ReadAt ??= DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        await notificationPushService.PushUnreadCountAsync(userId.Value, cancellationToken);
        return Ok(new { read = true });
    }

    [HttpPost("read-all")]
    public async Task<IActionResult> MarkAllRead(CancellationToken cancellationToken)
    {
        var userId = await CurrentActiveUserId(cancellationToken);
        if (userId is null)
        {
            return Unauthorized();
        }

        var now = DateTimeOffset.UtcNow;
        var notifications = await db.NotificationEvents
            .Where(item => item.RecipientUserId == userId && item.DeletedAt == null && item.ReadAt == null)
            .ToListAsync(cancellationToken);

        foreach (var notification in notifications)
        {
            notification.ReadAt = now;
        }

        await db.SaveChangesAsync(cancellationToken);
        await notificationPushService.PushUnreadCountAsync(userId.Value, cancellationToken);
        return Ok(new { read = notifications.Count, unreadCount = 0 });
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var userId = await CurrentActiveUserId(cancellationToken);
        if (userId is null)
        {
            return Unauthorized();
        }

        var notification = await db.NotificationEvents.FirstOrDefaultAsync(
            item => item.Id == id && item.RecipientUserId == userId && item.DeletedAt == null,
            cancellationToken);
        if (notification is null)
        {
            return NotFound();
        }

        notification.DeletedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        await notificationPushService.PushUnreadCountAsync(userId.Value, cancellationToken);
        return Ok(new { deleted = true });
    }

    [HttpDelete("read")]
    public async Task<IActionResult> DeleteRead(CancellationToken cancellationToken)
    {
        var userId = await CurrentActiveUserId(cancellationToken);
        if (userId is null)
        {
            return Unauthorized();
        }

        var now = DateTimeOffset.UtcNow;
        var notifications = await db.NotificationEvents
            .Where(item => item.RecipientUserId == userId && item.DeletedAt == null && item.ReadAt != null)
            .ToListAsync(cancellationToken);

        foreach (var notification in notifications)
        {
            notification.DeletedAt = now;
        }

        await db.SaveChangesAsync(cancellationToken);
        await notificationPushService.PushUnreadCountAsync(userId.Value, cancellationToken);
        return Ok(new { deleted = notifications.Count });
    }

    private async Task<Guid?> CurrentActiveUserId(CancellationToken cancellationToken)
    {
        var raw = User.FindFirstValue(JwtRegisteredClaimNames.Sub)
            ?? User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (!Guid.TryParse(raw, out var userId))
        {
            return null;
        }

        return await db.Users
            .Where(user => user.Id == userId && user.Status == UserStatus.Active)
            .Select(user => (Guid?)user.Id)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public sealed record NotificationResponse(
        Guid Id,
        string Type,
        string Title,
        string Message,
        string TargetType,
        Guid? TargetId,
        string TargetUrl,
        bool IsRead,
        DateTimeOffset CreatedAt);
}
