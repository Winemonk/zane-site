using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Zane.Api.Content;
using Zane.Domain.Content;
using Zane.Domain.Users;
using Zane.Infrastructure.Persistence;

namespace Zane.Api.Controllers;

[ApiController]
[Route("api/v1/posts/{postId:guid}/comments")]
public sealed class PublicCommentsController : ControllerBase
{
    private readonly AppDbContext db;
    private readonly MarkdownRenderer renderer;

    public PublicCommentsController(AppDbContext db, MarkdownRenderer renderer)
    {
        this.db = db;
        this.renderer = renderer;
    }

    [HttpGet]
    public async Task<object> List(Guid postId, CancellationToken cancellationToken)
    {
        if (!await CanReadPost(postId, cancellationToken))
        {
            return NotFound();
        }

        var currentUserId = CurrentUserId();
        var comments = await db.Comments
            .Include(comment => comment.AuthorUser)
            .Where(comment =>
                comment.PostId == postId &&
                comment.DeletedAt == null &&
                comment.AuthorUser != null &&
                comment.AuthorUser.Status != UserStatus.Banned &&
                (comment.Status == CommentStatus.Approved ||
                    (currentUserId != null && comment.AuthorUserId == currentUserId && comment.Status == CommentStatus.Pending)))
            .OrderBy(comment => comment.CreatedAt)
            .ToListAsync(cancellationToken);

        var topLevel = comments
            .Where(comment => comment.ParentId == null)
            .Select(comment => ToResponse(comment, comments))
            .ToList();

        return new { items = topLevel, nextCursor = (string?)null, hasMore = false };
    }

    [Authorize]
    [HttpPost]
    public async Task<ActionResult<CommentResponse>> Create(
        Guid postId,
        CreateCommentRequest request,
        CancellationToken cancellationToken)
    {
        var userId = CurrentUserId();
        if (userId is null)
        {
            return Unauthorized();
        }

        var user = await db.Users.FirstOrDefaultAsync(
            item => item.Id == userId && item.Status == UserStatus.Active,
            cancellationToken);

        if (user is null)
        {
            return Forbid();
        }

        if (!await CanReadPost(postId, cancellationToken))
        {
            return NotFound();
        }

        if (string.IsNullOrWhiteSpace(request.Markdown) || request.Markdown.Length > 1000)
        {
            return BadRequest(new
            {
                code = "INVALID_COMMENT",
                message = "Comment markdown must be 1-1000 characters.",
                details = new { fields = new { markdown = "1-1000 characters" } },
                traceId = HttpContext.TraceIdentifier
            });
        }

        if (request.ParentId is not null &&
            !await db.Comments.AnyAsync(
                comment =>
                    comment.Id == request.ParentId &&
                    comment.PostId == postId &&
                    comment.DeletedAt == null &&
                    comment.Status == CommentStatus.Approved,
                cancellationToken))
        {
            return BadRequest(new
            {
                code = "PARENT_COMMENT_NOT_FOUND",
                message = "Parent comment does not exist.",
                traceId = HttpContext.TraceIdentifier
            });
        }

        var now = DateTimeOffset.UtcNow;
        var comment = new Comment
        {
            PostId = postId,
            ParentId = request.ParentId,
            AuthorUserId = user.Id,
            AuthorDisplayName = user.Nickname,
            Markdown = request.Markdown.Trim(),
            Html = renderer.Render(request.Markdown.Trim()),
            Status = CommentStatus.Pending,
            CreatedAt = now,
            UpdatedAt = now
        };

        db.Comments.Add(comment);
        await db.SaveChangesAsync(cancellationToken);

        return ToResponse(comment, []);
    }

    private async Task<bool> CanReadPost(Guid postId, CancellationToken cancellationToken)
    {
        return await db.Posts.AnyAsync(
            post =>
                post.Id == postId &&
                post.DeletedAt == null &&
                post.Status == PostStatus.Published &&
                post.Visibility == ContentVisibility.Public &&
                (post.Column == null || post.Column.Visibility == ContentVisibility.Public),
            cancellationToken);
    }

    private Guid? CurrentUserId()
    {
        var raw = User.FindFirstValue(JwtRegisteredClaimNames.Sub)
            ?? User.FindFirstValue(ClaimTypes.NameIdentifier);

        return Guid.TryParse(raw, out var userId) ? userId : null;
    }

    private static CommentResponse ToResponse(Comment comment, IReadOnlyCollection<Comment> allComments)
    {
        var replies = allComments
            .Where(reply => reply.ParentId == comment.Id)
            .OrderBy(reply => reply.CreatedAt)
            .Select(reply => ToResponse(reply, allComments))
            .ToList();

        return new CommentResponse(
            comment.Id,
            comment.ParentId,
            comment.AuthorDisplayName,
            comment.Html,
            comment.Status.ToString(),
            comment.CreatedAt,
            replies);
    }

    public sealed record CreateCommentRequest(string Markdown, Guid? ParentId);

    public sealed record CommentResponse(
        Guid Id,
        Guid? ParentId,
        string AuthorName,
        string Html,
        string Status,
        DateTimeOffset CreatedAt,
        IReadOnlyCollection<CommentResponse> Replies);
}
