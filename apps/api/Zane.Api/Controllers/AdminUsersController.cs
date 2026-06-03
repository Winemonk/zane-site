using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Zane.Api.Auditing;
using Zane.Domain.Users;
using Zane.Infrastructure.Persistence;

namespace Zane.Api.Controllers;

[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/v1/admin/users")]
public sealed class AdminUsersController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<object> List(
        [FromQuery] string? keyword,
        [FromQuery] string? status,
        CancellationToken cancellationToken)
    {
        var query = db.Users
            .Where(user => user.Role == UserRole.Reader)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var normalizedKeyword = keyword.Trim().ToLowerInvariant();
            query = query.Where(user =>
                user.Nickname.ToLower().Contains(normalizedKeyword) ||
                (user.Email != null && user.Email.ToLower().Contains(normalizedKeyword)));
        }

        if (Enum.TryParse<UserStatus>(status, ignoreCase: true, out var parsedStatus))
        {
            query = query.Where(user => user.Status == parsedStatus);
        }

        var users = await query
            .OrderByDescending(user => user.CreatedAt)
            .Take(100)
            .Select(user => new AdminUserListItemResponse(
                user.Id,
                user.Nickname,
                user.Email ?? string.Empty,
                user.Status.ToString(),
                db.Comments.Count(comment => comment.AuthorUserId == user.Id),
                db.PostFavorites.Count(favorite => favorite.UserId == user.Id),
                user.CreatedAt,
                user.UpdatedAt))
            .ToListAsync(cancellationToken);

        return new { items = users, nextCursor = (string?)null, hasMore = false };
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<AdminUserDetailResponse>> Detail(Guid id, CancellationToken cancellationToken)
    {
        var user = await db.Users.FirstOrDefaultAsync(
            item => item.Id == id && item.Role == UserRole.Reader,
            cancellationToken);
        if (user is null)
        {
            return NotFound();
        }

        var comments = await db.Comments
            .Include(comment => comment.Post)
            .Where(comment => comment.AuthorUserId == id)
            .OrderByDescending(comment => comment.CreatedAt)
            .Take(20)
            .Select(comment => new AdminUserCommentResponse(
                comment.Id,
                comment.PostId,
                comment.Post != null ? comment.Post.Title : "内容已不可用",
                comment.Status.ToString(),
                comment.DeletedAt != null,
                comment.CreatedAt))
            .ToListAsync(cancellationToken);

        var favorites = await db.PostFavorites
            .Include(favorite => favorite.Post)
            .Where(favorite => favorite.UserId == id)
            .OrderByDescending(favorite => favorite.CreatedAt)
            .Take(20)
            .Select(favorite => new AdminUserFavoriteResponse(
                favorite.PostId,
                favorite.Post != null ? favorite.Post.Title : "内容已不可用",
                favorite.CreatedAt))
            .ToListAsync(cancellationToken);

        var commentCount = await db.Comments.CountAsync(comment => comment.AuthorUserId == id, cancellationToken);
        var favoriteCount = await db.PostFavorites.CountAsync(favorite => favorite.UserId == id, cancellationToken);

        return new AdminUserDetailResponse(
            user.Id,
            user.Nickname,
            user.Email ?? string.Empty,
            user.Status.ToString(),
            commentCount,
            favoriteCount,
            user.CreatedAt,
            user.UpdatedAt,
            comments,
            favorites);
    }

    [HttpPost("{id:guid}/ban")]
    public Task<ActionResult<AdminUserStatusResponse>> Ban(Guid id, CancellationToken cancellationToken)
    {
        return SetStatus(id, UserStatus.Banned, cancellationToken);
    }

    [HttpPost("{id:guid}/unban")]
    public Task<ActionResult<AdminUserStatusResponse>> Unban(Guid id, CancellationToken cancellationToken)
    {
        return SetStatus(id, UserStatus.Active, cancellationToken);
    }

    private async Task<ActionResult<AdminUserStatusResponse>> SetStatus(
        Guid id,
        UserStatus status,
        CancellationToken cancellationToken)
    {
        var user = await db.Users.FirstOrDefaultAsync(
            item => item.Id == id && item.Role == UserRole.Reader,
            cancellationToken);
        if (user is null)
        {
            return NotFound();
        }

        user.Status = status;
        user.UpdatedAt = DateTimeOffset.UtcNow;
        db.AuditLogs.Add(AdminAudit.FromClaims(
            User,
            status == UserStatus.Banned ? "UserBanned" : "UserUnbanned",
            "User",
            user.Id,
            $"{user.Nickname} ({user.Email ?? "no email"})",
            status == UserStatus.Banned ? "Reader user was banned." : "Reader user was unbanned."));
        await db.SaveChangesAsync(cancellationToken);
        return new AdminUserStatusResponse(user.Id, user.Status.ToString(), user.UpdatedAt);
    }

    public sealed record AdminUserListItemResponse(
        Guid Id,
        string Nickname,
        string Email,
        string Status,
        int CommentCount,
        int FavoriteCount,
        DateTimeOffset CreatedAt,
        DateTimeOffset UpdatedAt);

    public sealed record AdminUserDetailResponse(
        Guid Id,
        string Nickname,
        string Email,
        string Status,
        int CommentCount,
        int FavoriteCount,
        DateTimeOffset CreatedAt,
        DateTimeOffset UpdatedAt,
        IReadOnlyList<AdminUserCommentResponse> Comments,
        IReadOnlyList<AdminUserFavoriteResponse> Favorites);

    public sealed record AdminUserCommentResponse(
        Guid Id,
        Guid PostId,
        string PostTitle,
        string Status,
        bool IsDeleted,
        DateTimeOffset CreatedAt);

    public sealed record AdminUserFavoriteResponse(
        Guid PostId,
        string PostTitle,
        DateTimeOffset CreatedAt);

    public sealed record AdminUserStatusResponse(Guid Id, string Status, DateTimeOffset UpdatedAt);
}
