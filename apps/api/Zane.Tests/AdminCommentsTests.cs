using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Zane.Domain.Content;
using Zane.Infrastructure.Persistence;
using Zane.Infrastructure.Seeding;

namespace Zane.Tests;

public sealed class AdminCommentsTests
{
    [Fact]
    public async Task AdminComments_DefaultListReturnsPendingCommentsWithPostAndAuthorContext()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        var post = await CreatePublishedPost(client, "Moderation target", "moderation-target");
        var comment = await CreatePendingComment(client, post.GetProperty("id").GetGuid(), "Please **review** me");

        var response = await client.GetAsync("/api/v1/admin/comments");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
        var items = payload.GetProperty("items").EnumerateArray().ToArray();
        items.Should().ContainSingle();
        items[0].GetProperty("id").GetGuid().Should().Be(comment.GetProperty("id").GetGuid());
        items[0].GetProperty("postTitle").GetString().Should().Be("Moderation target");
        items[0].GetProperty("authorName").GetString().Should().Be("admin");
        items[0].GetProperty("status").GetString().Should().Be("Pending");
        items[0].GetProperty("html").GetString().Should().Contain("<strong>review</strong>");
        items[0].TryGetProperty("markdown", out _).Should().BeFalse();
    }

    [Fact]
    public async Task AdminComments_ApproveAndRejectControlPublicVisibility()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        var post = await CreatePublishedPost(client, "Visibility target", "visibility-target");
        var postId = post.GetProperty("id").GetGuid();
        var approvedCandidate = await CreatePendingComment(client, postId, "Approved body");
        var rejectedCandidate = await CreatePendingComment(client, postId, "Rejected body");

        var approve = await client.PostAsync($"/api/v1/admin/comments/{approvedCandidate.GetProperty("id").GetGuid()}/approve", null);
        var reject = await client.PostAsync($"/api/v1/admin/comments/{rejectedCandidate.GetProperty("id").GetGuid()}/reject", null);

        approve.StatusCode.Should().Be(HttpStatusCode.OK);
        reject.StatusCode.Should().Be(HttpStatusCode.OK);
        (await approve.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString().Should().Be("Approved");
        (await reject.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString().Should().Be("Rejected");

        var anonymous = factory.CreateClient();
        var publicPayload = await anonymous.GetFromJsonAsync<JsonElement>($"/api/v1/posts/{postId}/comments");
        var publicItems = publicPayload.GetProperty("items").EnumerateArray().ToArray();
        publicItems.Should().ContainSingle();
        publicItems[0].GetProperty("html").GetString().Should().Contain("Approved body");
        publicItems[0].GetProperty("html").GetString().Should().NotContain("Rejected body");
    }

    [Fact]
    public async Task ReaderComments_ReturnsRejectedCommentBodyToAuthor()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        var post = await CreatePublishedPost(client, "Rejected account target", "rejected-account-target");
        var rejectedCandidate = await CreatePendingComment(client, post.GetProperty("id").GetGuid(), "Rejected **body**");

        var reject = await client.PostAsync($"/api/v1/admin/comments/{rejectedCandidate.GetProperty("id").GetGuid()}/reject", null);
        reject.StatusCode.Should().Be(HttpStatusCode.OK);

        var response = await client.GetAsync("/api/v1/me/comments");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
        var item = payload.GetProperty("items").EnumerateArray()
            .Single(comment => comment.GetProperty("id").GetGuid() == rejectedCandidate.GetProperty("id").GetGuid());
        item.GetProperty("status").GetString().Should().Be("Rejected");
        item.GetProperty("isDeleted").GetBoolean().Should().BeFalse();
        item.GetProperty("html").GetString().Should().Contain("<strong>body</strong>");
    }

    [Fact]
    public async Task ReaderCanEditApprovedCommentCreatingPendingVersionAndKeepingPublicVersion()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        var post = await CreatePublishedPost(client, "Editable account target", "editable-account-target");
        var comment = await CreatePendingComment(client, post.GetProperty("id").GetGuid(), "Original **body**");
        var approve = await client.PostAsync($"/api/v1/admin/comments/{comment.GetProperty("id").GetGuid()}/approve", null);
        approve.StatusCode.Should().Be(HttpStatusCode.OK);

        var update = await client.PutAsJsonAsync($"/api/v1/me/comments/{comment.GetProperty("id").GetGuid()}", new
        {
            markdown = "Edited **body**"
        });

        update.StatusCode.Should().Be(HttpStatusCode.OK);
        var updated = await update.Content.ReadFromJsonAsync<JsonElement>();
        updated.GetProperty("status").GetString().Should().Be("Approved");
        updated.GetProperty("pendingStatus").GetString().Should().Be("Pending");
        updated.GetProperty("markdown").GetString().Should().Be("Original **body**");
        updated.GetProperty("pendingMarkdown").GetString().Should().Be("Edited **body**");
        updated.GetProperty("html").GetString().Should().Contain("<strong>body</strong>");

        var anonymous = factory.CreateClient();
        var publicPayload = await anonymous.GetFromJsonAsync<JsonElement>($"/api/v1/posts/{post.GetProperty("id").GetGuid()}/comments");
        var publicComment = publicPayload.GetProperty("items").EnumerateArray().Single();
        publicComment.GetProperty("html").GetString().Should().Contain("Original");
    }

    [Fact]
    public async Task ReaderDeleteOwnCommentHidesTreeAndCannotBeRestoredByAdmin()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        var post = await CreatePublishedPost(client, "Reader delete target", "reader-delete-target");
        var postId = post.GetProperty("id").GetGuid();
        var parent = await CreatePendingComment(client, postId, "Parent body");
        var parentId = parent.GetProperty("id").GetGuid();
        var approveParent = await client.PostAsync($"/api/v1/admin/comments/{parentId}/approve", null);
        approveParent.StatusCode.Should().Be(HttpStatusCode.OK);
        var reply = await CreatePendingComment(client, postId, "Reply body", parentId);
        var replyId = reply.GetProperty("id").GetGuid();
        var approveReply = await client.PostAsync($"/api/v1/admin/comments/{replyId}/approve", null);
        approveReply.StatusCode.Should().Be(HttpStatusCode.OK);

        var delete = await client.DeleteAsync($"/api/v1/me/comments/{parentId}");

        delete.StatusCode.Should().Be(HttpStatusCode.OK);
        var payload = await delete.Content.ReadFromJsonAsync<JsonElement>();
        payload.GetProperty("deleted").GetInt32().Should().Be(2);

        var anonymous = factory.CreateClient();
        var publicPayload = await anonymous.GetFromJsonAsync<JsonElement>($"/api/v1/posts/{postId}/comments");
        publicPayload.GetProperty("items").EnumerateArray().Should().BeEmpty();

        var restore = await client.PostAsync($"/api/v1/admin/comments/{parentId}/restore", null);
        restore.StatusCode.Should().Be(HttpStatusCode.Conflict);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var comments = await db.Comments.Where(comment => comment.Id == parentId || comment.Id == replyId).ToListAsync();
        comments.Should().OnlyContain(comment => comment.DeletedAt != null && comment.DeleteSource == CommentDeleteSource.User);
    }

    [Fact]
    public async Task AdminDeleteAndRestoreCommentTree()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        var post = await CreatePublishedPost(client, "Admin restore target", "admin-restore-target");
        var postId = post.GetProperty("id").GetGuid();
        var parent = await CreatePendingComment(client, postId, "Parent restore body");
        var parentId = parent.GetProperty("id").GetGuid();
        var approveParent = await client.PostAsync($"/api/v1/admin/comments/{parentId}/approve", null);
        approveParent.StatusCode.Should().Be(HttpStatusCode.OK);
        var reply = await CreatePendingComment(client, postId, "Reply restore body", parentId);
        var replyId = reply.GetProperty("id").GetGuid();
        var approveReply = await client.PostAsync($"/api/v1/admin/comments/{replyId}/approve", null);
        approveReply.StatusCode.Should().Be(HttpStatusCode.OK);

        var delete = await client.DeleteAsync($"/api/v1/admin/comments/{parentId}");

        delete.StatusCode.Should().Be(HttpStatusCode.OK);
        var deletePayload = await delete.Content.ReadFromJsonAsync<JsonElement>();
        deletePayload.GetProperty("deleted").GetInt32().Should().Be(2);
        var anonymous = factory.CreateClient();
        var hiddenPayload = await anonymous.GetFromJsonAsync<JsonElement>($"/api/v1/posts/{postId}/comments");
        hiddenPayload.GetProperty("items").EnumerateArray().Should().BeEmpty();
        var deletedList = await client.GetFromJsonAsync<JsonElement>("/api/v1/admin/comments?status=Deleted");
        var deletedComment = deletedList.GetProperty("items").EnumerateArray().First(item => item.GetProperty("id").GetGuid() == parentId);
        deletedComment.GetProperty("status").GetString().Should().Be("Deleted");
        deletedComment.GetProperty("isDeleted").GetBoolean().Should().BeTrue();
        deletedComment.GetProperty("deleteSource").GetString().Should().Be("Admin");

        var restore = await client.PostAsync($"/api/v1/admin/comments/{parentId}/restore", null);

        restore.StatusCode.Should().Be(HttpStatusCode.OK);
        var restorePayload = await restore.Content.ReadFromJsonAsync<JsonElement>();
        restorePayload.GetProperty("restored").GetInt32().Should().Be(2);
        var visiblePayload = await anonymous.GetFromJsonAsync<JsonElement>($"/api/v1/posts/{postId}/comments");
        var visible = visiblePayload.GetProperty("items").EnumerateArray().Single();
        visible.GetProperty("html").GetString().Should().Contain("Parent restore body");
        visible.GetProperty("replies").EnumerateArray().Single().GetProperty("html").GetString().Should().Contain("Reply restore body");

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var comments = await db.Comments.Where(comment => comment.Id == parentId || comment.Id == replyId).ToListAsync();
        comments.Should().OnlyContain(comment => comment.DeletedAt == null && comment.DeleteSource == null);
    }

    [Fact]
    public async Task AdminCommentModerationWritesSearchableAuditLogs()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        var post = await CreatePublishedPost(client, "Audit comment target", "audit-comment-target");
        var postId = post.GetProperty("id").GetGuid();
        var comment = await CreatePendingComment(client, postId, "Audit body");
        var commentId = comment.GetProperty("id").GetGuid();

        var approve = await client.PostAsync($"/api/v1/admin/comments/{commentId}/approve", null);
        var delete = await client.DeleteAsync($"/api/v1/admin/comments/{commentId}");
        var restore = await client.PostAsync($"/api/v1/admin/comments/{commentId}/restore", null);

        approve.StatusCode.Should().Be(HttpStatusCode.OK);
        delete.StatusCode.Should().Be(HttpStatusCode.OK);
        restore.StatusCode.Should().Be(HttpStatusCode.OK);

        var response = await client.GetAsync("/api/v1/admin/audit-logs?objectType=Comment&keyword=Audit%20comment%20target&page=1&pageSize=20");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
        var items = payload.GetProperty("items").EnumerateArray().ToArray();
        items.Select(item => item.GetProperty("actionType").GetString())
            .Should()
            .Contain(["CommentApproved", "CommentDeleted", "CommentRestored"]);
        items.Should().OnlyContain(item => item.GetProperty("objectType").GetString() == "Comment");
        items.Should().OnlyContain(item => item.GetProperty("actorName").GetString() == "admin");
        items.Should().OnlyContain(item => item.GetProperty("objectTitle").GetString() == "Audit comment target");
        items.Should().Contain(item => !item.GetProperty("summary").GetString()!.Contains("Audit body"));
        payload.GetProperty("hasMore").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task AdminBatchActionsAffectOnlySelectedComments()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        var post = await CreatePublishedPost(client, "Batch comment target", "batch-comment-target");
        var postId = post.GetProperty("id").GetGuid();
        var first = await CreatePendingComment(client, postId, "First batch body");
        var second = await CreatePendingComment(client, postId, "Second batch body");
        var untouched = await CreatePendingComment(client, postId, "Untouched batch body");
        var firstId = first.GetProperty("id").GetGuid();
        var secondId = second.GetProperty("id").GetGuid();
        var untouchedId = untouched.GetProperty("id").GetGuid();

        var approve = await client.PostAsJsonAsync("/api/v1/admin/comments/batch/approve", new
        {
            ids = new[] { firstId, secondId }
        });

        approve.StatusCode.Should().Be(HttpStatusCode.OK);
        var approvePayload = await approve.Content.ReadFromJsonAsync<JsonElement>();
        approvePayload.GetProperty("affected").GetInt32().Should().Be(2);

        var delete = await client.PostAsJsonAsync("/api/v1/admin/comments/batch/delete", new
        {
            ids = new[] { secondId }
        });

        delete.StatusCode.Should().Be(HttpStatusCode.OK);
        var deletePayload = await delete.Content.ReadFromJsonAsync<JsonElement>();
        deletePayload.GetProperty("affected").GetInt32().Should().Be(1);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var comments = await db.Comments
            .Where(comment => comment.Id == firstId || comment.Id == secondId || comment.Id == untouchedId)
            .ToDictionaryAsync(comment => comment.Id);
        comments[firstId].Status.Should().Be(CommentStatus.Approved);
        comments[firstId].DeletedAt.Should().BeNull();
        comments[secondId].Status.Should().Be(CommentStatus.Approved);
        comments[secondId].DeletedAt.Should().NotBeNull();
        comments[secondId].DeleteSource.Should().Be(CommentDeleteSource.Admin);
        comments[untouchedId].Status.Should().Be(CommentStatus.Pending);
        comments[untouchedId].DeletedAt.Should().BeNull();
    }

    [Fact]
    public async Task AdminCommentDetailReturnsReviewContext()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        var post = await CreatePublishedPost(client, "Comment detail target", "comment-detail-target");
        var postId = post.GetProperty("id").GetGuid();
        var parent = await CreatePendingComment(client, postId, "Parent detail body");
        var parentId = parent.GetProperty("id").GetGuid();
        var approveParent = await client.PostAsync($"/api/v1/admin/comments/{parentId}/approve", null);
        approveParent.StatusCode.Should().Be(HttpStatusCode.OK);
        var child = await CreatePendingComment(client, postId, "Original child body", parentId);
        var childId = child.GetProperty("id").GetGuid();
        var approveChild = await client.PostAsync($"/api/v1/admin/comments/{childId}/approve", null);
        approveChild.StatusCode.Should().Be(HttpStatusCode.OK);
        var update = await client.PutAsJsonAsync($"/api/v1/me/comments/{childId}", new
        {
            markdown = "Pending child body"
        });
        update.StatusCode.Should().Be(HttpStatusCode.OK);
        var sibling = await CreatePendingComment(client, postId, "Sibling recent body");
        var siblingId = sibling.GetProperty("id").GetGuid();

        var response = await client.GetAsync($"/api/v1/admin/comments/{childId}");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var detail = await response.Content.ReadFromJsonAsync<JsonElement>();
        detail.GetProperty("id").GetGuid().Should().Be(childId);
        detail.GetProperty("postTitle").GetString().Should().Be("Comment detail target");
        detail.GetProperty("html").GetString().Should().Contain("Original child body");
        detail.GetProperty("pendingHtml").GetString().Should().Contain("Pending child body");
        detail.GetProperty("author").GetProperty("nickname").GetString().Should().Be("admin");
        detail.GetProperty("author").GetProperty("status").GetString().Should().Be("Active");
        detail.GetProperty("parent").GetProperty("id").GetGuid().Should().Be(parentId);
        detail.GetProperty("parent").GetProperty("html").GetString().Should().Contain("Parent detail body");
        var recent = detail.GetProperty("authorRecentComments").EnumerateArray().ToArray();
        recent.Should().HaveCount(3);
        recent[0].GetProperty("id").GetGuid().Should().Be(siblingId);
        recent.Select(item => item.GetProperty("html").GetString()).Should().Contain(item => item!.Contains("Pending child body"));
    }

    private static async Task<JsonElement> CreatePublishedPost(HttpClient client, string title, string slug)
    {
        var categoryResponse = await client.PostAsJsonAsync("/api/v1/admin/categories", new
        {
            name = $"Comments {Guid.NewGuid():N}",
            slug = $"comments-{Guid.NewGuid():N}",
            sortOrder = 1
        });
        categoryResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var category = await categoryResponse.Content.ReadFromJsonAsync<JsonElement>();

        var response = await client.PostAsJsonAsync("/api/v1/admin/posts", new
        {
            title,
            slug,
            summary = $"{title} summary",
            markdown = $"# {title}\n\nBody content.",
            visibility = "Public",
            categoryId = category.GetProperty("id").GetGuid(),
            tagIds = Array.Empty<Guid>()
        });
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var post = await response.Content.ReadFromJsonAsync<JsonElement>();

        var publishResponse = await client.PostAsync($"/api/v1/admin/posts/{post.GetProperty("id").GetGuid()}/publish", null);
        publishResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        return await publishResponse.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<JsonElement> CreatePendingComment(HttpClient client, Guid postId, string markdown, Guid? parentId = null)
    {
        var response = await client.PostAsJsonAsync($"/api/v1/posts/{postId}/comments", new
        {
            markdown,
            parentId
        });
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task AuthenticateAdmin(WebApplicationFactory<Program> factory, HttpClient client)
    {
        using var scope = factory.Services.CreateScope();
        var seeder = scope.ServiceProvider.GetRequiredService<AdminSeeder>();
        await seeder.SeedAsync(new AdminSeedOptions("admin@example.com", "admin", "StrongPassword123!"));

        var response = await client.PostAsJsonAsync(
            "/api/v1/admin/auth/login",
            new { email = "admin@example.com", password = "StrongPassword123!" });
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            payload.GetProperty("accessToken").GetString());
    }

    private static WebApplicationFactory<Program> CreateFactory()
    {
        var databaseName = Guid.NewGuid().ToString();

        return new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureLogging(logging => logging.ClearProviders());
                builder.ConfigureTestServices(services =>
                {
                    services.AddDbContext<AppDbContext>(options =>
                        options.UseInMemoryDatabase(databaseName));
                    services.AddScoped<AdminSeeder>();
                });
            });
    }
}
