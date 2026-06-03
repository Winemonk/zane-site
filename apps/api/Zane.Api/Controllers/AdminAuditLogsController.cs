using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Zane.Infrastructure.Persistence;

namespace Zane.Api.Controllers;

[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/v1/admin/audit-logs")]
public sealed class AdminAuditLogsController : ControllerBase
{
    private readonly AppDbContext db;

    public AdminAuditLogsController(AppDbContext db)
    {
        this.db = db;
    }

    [HttpGet]
    public async Task<AdminAuditLogListResponse> List(
        [FromQuery] string? keyword,
        [FromQuery] Guid? actorUserId,
        [FromQuery] string? actionType,
        [FromQuery] string? objectType,
        [FromQuery] DateTimeOffset? createdFrom,
        [FromQuery] DateTimeOffset? createdTo,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = db.AuditLogs.AsNoTracking().AsQueryable();

        if (actorUserId.HasValue)
        {
            query = query.Where(log => log.ActorUserId == actorUserId.Value);
        }

        if (!string.IsNullOrWhiteSpace(actionType))
        {
            var normalizedActionType = actionType.Trim();
            query = query.Where(log => log.ActionType == normalizedActionType);
        }

        if (!string.IsNullOrWhiteSpace(objectType))
        {
            var normalizedObjectType = objectType.Trim();
            query = query.Where(log => log.ObjectType == normalizedObjectType);
        }

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var normalizedKeyword = keyword.Trim();
            query = query.Where(log =>
                log.ActorName.Contains(normalizedKeyword) ||
                log.ActionType.Contains(normalizedKeyword) ||
                log.ObjectType.Contains(normalizedKeyword) ||
                log.ObjectTitle.Contains(normalizedKeyword) ||
                log.Summary.Contains(normalizedKeyword));
        }

        if (createdFrom.HasValue)
        {
            query = query.Where(log => log.CreatedAt >= createdFrom.Value);
        }

        if (createdTo.HasValue)
        {
            query = query.Where(log => log.CreatedAt <= createdTo.Value);
        }

        var items = await query
            .OrderByDescending(log => log.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize + 1)
            .Select(log => new AdminAuditLogResponse(
                log.Id,
                log.ActorUserId,
                log.ActorName,
                log.ActionType,
                log.ObjectType,
                log.ObjectId,
                log.ObjectTitle,
                log.Summary,
                log.CreatedAt))
            .ToListAsync(cancellationToken);

        return new AdminAuditLogListResponse(items.Take(pageSize).ToList(), items.Count > pageSize);
    }

    public sealed record AdminAuditLogListResponse(
        IReadOnlyList<AdminAuditLogResponse> Items,
        bool HasMore);

    public sealed record AdminAuditLogResponse(
        Guid Id,
        Guid? ActorUserId,
        string ActorName,
        string ActionType,
        string ObjectType,
        Guid? ObjectId,
        string ObjectTitle,
        string Summary,
        DateTimeOffset CreatedAt);
}
