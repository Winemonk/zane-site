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
using Zane.Api.Email;
using Zane.Domain.Notifications;
using Zane.Infrastructure.Persistence;
using Zane.Infrastructure.Seeding;

namespace Zane.Tests;

public sealed class ReaderNotificationsTests
{
    [Fact]
    public async Task CommentApprovalAndReplyApproval_CreateReaderNotifications()
    {
        await using var factory = CreateFactory();
        var admin = factory.CreateClient();
        await AuthenticateAdmin(factory, admin);

        var category = await CreateCategory(admin);
        var post = await CreateAndPublishPost(admin, "Notification article", "notification-article", category);
        var postId = post.GetProperty("id").GetGuid();

        var readerA = factory.CreateClient();
        await AuthenticateReader(factory, readerA, "reader-a@example.com");
        var readerB = factory.CreateClient();
        await AuthenticateReader(factory, readerB, "reader-b@example.com");

        var topComment = await readerA.PostAsJsonAsync($"/api/v1/posts/{postId}/comments", new
        {
            markdown = "Top comment",
            parentId = (Guid?)null
        });
        topComment.StatusCode.Should().Be(HttpStatusCode.OK);
        var top = await topComment.Content.ReadFromJsonAsync<JsonElement>();

        var approvedTop = await admin.PostAsync($"/api/v1/admin/comments/{top.GetProperty("id").GetGuid()}/approve", null);
        approvedTop.StatusCode.Should().Be(HttpStatusCode.OK);

        var replyComment = await readerB.PostAsJsonAsync($"/api/v1/posts/{postId}/comments", new
        {
            markdown = "Reply comment",
            parentId = top.GetProperty("id").GetGuid()
        });
        replyComment.StatusCode.Should().Be(HttpStatusCode.OK);
        var reply = await replyComment.Content.ReadFromJsonAsync<JsonElement>();

        var approvedReply = await admin.PostAsync($"/api/v1/admin/comments/{reply.GetProperty("id").GetGuid()}/approve", null);
        approvedReply.StatusCode.Should().Be(HttpStatusCode.OK);

        var readerANotifications = await readerA.GetFromJsonAsync<JsonElement>("/api/v1/me/notifications");
        var readerAItems = readerANotifications.GetProperty("items").EnumerateArray().ToArray();
        readerAItems.Should().HaveCount(2);
        readerAItems.Select(item => item.GetProperty("type").GetString()).Should().Contain(["CommentApproved", "CommentReplied"]);
        readerAItems.Should().Contain(item =>
            item.GetProperty("targetUrl").GetString() == "/home/blog/notification-article#comments");

        var readerBNotifications = await readerB.GetFromJsonAsync<JsonElement>("/api/v1/me/notifications");
        var readerBItems = readerBNotifications.GetProperty("items").EnumerateArray().ToArray();
        readerBItems.Should().ContainSingle();
        readerBItems[0].GetProperty("type").GetString().Should().Be("CommentApproved");

        var unreadCount = await readerA.GetFromJsonAsync<JsonElement>("/api/v1/me/notifications/unread-count");
        unreadCount.GetProperty("unreadCount").GetInt32().Should().Be(2);
    }

    [Fact]
    public async Task ReaderCanMarkAllNotificationsReadAndDeleteReadNotifications()
    {
        await using var factory = CreateFactory();
        var admin = factory.CreateClient();
        await AuthenticateAdmin(factory, admin);

        var category = await CreateCategory(admin);
        var post = await CreateAndPublishPost(admin, "Bulk notification article", "bulk-notification-article", category);
        var postId = post.GetProperty("id").GetGuid();

        var readerA = factory.CreateClient();
        await AuthenticateReader(factory, readerA, "reader-bulk-a@example.com");
        var readerB = factory.CreateClient();
        await AuthenticateReader(factory, readerB, "reader-bulk-b@example.com");

        var topComment = await readerA.PostAsJsonAsync($"/api/v1/posts/{postId}/comments", new
        {
            markdown = "Top comment",
            parentId = (Guid?)null
        });
        topComment.StatusCode.Should().Be(HttpStatusCode.OK);
        var top = await topComment.Content.ReadFromJsonAsync<JsonElement>();

        var approvedTop = await admin.PostAsync($"/api/v1/admin/comments/{top.GetProperty("id").GetGuid()}/approve", null);
        approvedTop.StatusCode.Should().Be(HttpStatusCode.OK);

        var replyComment = await readerB.PostAsJsonAsync($"/api/v1/posts/{postId}/comments", new
        {
            markdown = "Reply comment",
            parentId = top.GetProperty("id").GetGuid()
        });
        replyComment.StatusCode.Should().Be(HttpStatusCode.OK);
        var reply = await replyComment.Content.ReadFromJsonAsync<JsonElement>();

        var approvedReply = await admin.PostAsync($"/api/v1/admin/comments/{reply.GetProperty("id").GetGuid()}/approve", null);
        approvedReply.StatusCode.Should().Be(HttpStatusCode.OK);

        var markAllRead = await readerA.PostAsync("/api/v1/me/notifications/read-all", null);
        markAllRead.StatusCode.Should().Be(HttpStatusCode.OK);
        var markAllReadPayload = await markAllRead.Content.ReadFromJsonAsync<JsonElement>();
        markAllReadPayload.GetProperty("read").GetInt32().Should().Be(2);
        markAllReadPayload.GetProperty("unreadCount").GetInt32().Should().Be(0);

        var readerAAfterRead = await readerA.GetFromJsonAsync<JsonElement>("/api/v1/me/notifications");
        readerAAfterRead.GetProperty("items").EnumerateArray()
            .Should()
            .OnlyContain(item => item.GetProperty("isRead").GetBoolean());

        var deleteRead = await readerA.DeleteAsync("/api/v1/me/notifications/read");
        deleteRead.StatusCode.Should().Be(HttpStatusCode.OK);
        var deleteReadPayload = await deleteRead.Content.ReadFromJsonAsync<JsonElement>();
        deleteReadPayload.GetProperty("deleted").GetInt32().Should().Be(2);

        var readerAAfterDelete = await readerA.GetFromJsonAsync<JsonElement>("/api/v1/me/notifications");
        readerAAfterDelete.GetProperty("items").EnumerateArray().Should().BeEmpty();

        var readerBNotifications = await readerB.GetFromJsonAsync<JsonElement>("/api/v1/me/notifications");
        readerBNotifications.GetProperty("items").EnumerateArray().Should().ContainSingle();
    }

    [Fact]
    public async Task ReaderNotificationsSupportCursorPagination()
    {
        await using var factory = CreateFactory();
        var reader = factory.CreateClient();
        await AuthenticateReader(factory, reader, "reader-paged@example.com");

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var readerId = await db.Users
                .Where(user => user.Email == "reader-paged@example.com")
                .Select(user => user.Id)
                .SingleAsync();

            for (var index = 0; index < 55; index++)
            {
                db.NotificationEvents.Add(new NotificationEvent
                {
                    RecipientUserId = readerId,
                    Type = NotificationEventType.CommentApproved,
                    Title = $"Paged notification {index:D2}",
                    Message = "A paged reader notification.",
                    TargetType = "Post",
                    TargetUrl = $"/home/blog/paged-{index:D2}",
                    CreatedAt = DateTimeOffset.Parse("2026-06-02T00:00:00Z").AddMinutes(index)
                });
            }

            await db.SaveChangesAsync();
        }

        var firstPage = await reader.GetFromJsonAsync<JsonElement>("/api/v1/me/notifications?pageSize=20");
        firstPage.GetProperty("items").EnumerateArray().Should().HaveCount(20);
        firstPage.GetProperty("hasMore").GetBoolean().Should().BeTrue();
        var cursor = firstPage.GetProperty("nextCursor").GetString();
        cursor.Should().NotBeNullOrWhiteSpace();
        firstPage.GetProperty("items")[0].GetProperty("title").GetString().Should().Be("Paged notification 54");

        var secondPage = await reader.GetFromJsonAsync<JsonElement>($"/api/v1/me/notifications?pageSize=20&cursor={Uri.EscapeDataString(cursor!)}");
        secondPage.GetProperty("items").EnumerateArray().Should().HaveCount(20);
        secondPage.GetProperty("hasMore").GetBoolean().Should().BeTrue();
        secondPage.GetProperty("items")[0].GetProperty("title").GetString().Should().Be("Paged notification 34");
    }

    private static async Task<JsonElement> CreateCategory(HttpClient client)
    {
        var response = await client.PostAsJsonAsync("/api/v1/admin/categories", new
        {
            name = "Notifications",
            slug = $"notifications-{Guid.NewGuid():N}",
            sortOrder = 1
        });
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<JsonElement> CreateAndPublishPost(HttpClient client, string title, string slug, JsonElement category)
    {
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

    private static async Task AuthenticateReader(WebApplicationFactory<Program> factory, HttpClient client, string email)
    {
        var requestCode = await client.PostAsJsonAsync("/api/v1/auth/email-codes", new { email, purpose = "Login" });
        requestCode.StatusCode.Should().Be(HttpStatusCode.OK);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var code = await db.EmailVerificationCodes
            .Where(item => item.Email == email)
            .OrderByDescending(item => item.CreatedAt)
            .Select(item => item.PlainCodeForDevelopment)
            .FirstAsync();

        var login = await client.PostAsJsonAsync("/api/v1/auth/email-login", new { email, code });
        login.StatusCode.Should().Be(HttpStatusCode.OK);
        var payload = await login.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            payload.GetProperty("accessToken").GetString());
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
                    services.AddSingleton<IEmailSender, NoopEmailSender>();
                });
            });
    }

    private sealed class NoopEmailSender : IEmailSender
    {
        public Task SendAsync(EmailMessage message, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
