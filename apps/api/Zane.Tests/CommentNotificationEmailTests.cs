using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Zane.Api.Email;
using Zane.Infrastructure.Persistence;
using Zane.Infrastructure.Seeding;

namespace Zane.Tests;

public sealed class CommentNotificationEmailTests
{
    [Fact]
    public async Task AdminCanUpdateCommentApprovedTemplateAndApprovalEmailUsesIt()
    {
        var sentMessages = new List<EmailMessage>();
        await using var factory = CreateFactory(sentMessages);
        var admin = factory.CreateClient();
        await AuthenticateAdmin(factory, admin);

        var templateResponse = await admin.PutAsJsonAsync("/api/v1/admin/email-templates/comment_approved", new
        {
            subject = "APPROVED {{Title}}",
            htmlBody = "<p>{{Message}}</p><a href=\"{{TargetUrl}}\">open</a><a href=\"{{PreferencesUrl}}\">settings</a>",
            textBody = "{{Title}}\n{{TargetUrl}}\n{{PreferencesUrl}}"
        });
        templateResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        var category = await CreateCategory(admin);
        var post = await CreateAndPublishPost(admin, "Template notification", "template-notification", category);
        var postId = post.GetProperty("id").GetGuid();

        var reader = factory.CreateClient();
        await AuthenticateReader(factory, reader, "reader-template@example.com");
        sentMessages.Clear();

        var commentResponse = await reader.PostAsJsonAsync($"/api/v1/posts/{postId}/comments", new
        {
            markdown = "Template comment",
            parentId = (Guid?)null
        });
        commentResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var comment = await commentResponse.Content.ReadFromJsonAsync<JsonElement>();

        var approveResponse = await admin.PostAsync($"/api/v1/admin/comments/{comment.GetProperty("id").GetGuid()}/approve", null);
        approveResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        sentMessages.Should().ContainSingle();
        sentMessages[0].To.Should().Be("reader-template@example.com");
        sentMessages[0].Subject.Should().Be("APPROVED 评论审核通过");
        sentMessages[0].HtmlBody.Should().Contain("/home/blog/template-notification#comments");
        sentMessages[0].HtmlBody.Should().Contain("https://example.test/home/account#notifications");
        sentMessages[0].TextBody.Should().Be("评论审核通过\n/home/blog/template-notification#comments\nhttps://example.test/home/account#notifications");
    }

    [Fact]
    public async Task ApprovingComments_SendsEmailNotificationsAccordingToReaderPreferences()
    {
        var sentMessages = new List<EmailMessage>();
        await using var factory = CreateFactory(sentMessages);
        var admin = factory.CreateClient();
        await AuthenticateAdmin(factory, admin);

        var category = await CreateCategory(admin);
        var post = await CreateAndPublishPost(admin, "Email notifications", "email-notifications", category);
        var postId = post.GetProperty("id").GetGuid();

        var readerA = factory.CreateClient();
        await AuthenticateReader(factory, readerA, "reader-a-email@example.com");
        var readerB = factory.CreateClient();
        await AuthenticateReader(factory, readerB, "reader-b-email@example.com");
        sentMessages.Clear();

        var topComment = await readerA.PostAsJsonAsync($"/api/v1/posts/{postId}/comments", new
        {
            markdown = "Top comment",
            parentId = (Guid?)null
        });
        topComment.StatusCode.Should().Be(HttpStatusCode.OK);
        var top = await topComment.Content.ReadFromJsonAsync<JsonElement>();

        var approvedTop = await admin.PostAsync($"/api/v1/admin/comments/{top.GetProperty("id").GetGuid()}/approve", null);
        approvedTop.StatusCode.Should().Be(HttpStatusCode.OK);

        sentMessages.Should().ContainSingle();
        sentMessages[0].To.Should().Be("reader-a-email@example.com");
        sentMessages[0].Subject.Should().Contain("评论审核通过");
        sentMessages[0].TextBody.Should().Contain("/home/blog/email-notifications#comments");

        var preferenceResponse = await readerA.PutAsJsonAsync("/api/v1/me/notification-preferences", new
        {
            commentApprovedEmail = true,
            commentRepliedEmail = false,
            scheduledPostPublishedEmail = true
        });
        preferenceResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        var replyComment = await readerB.PostAsJsonAsync($"/api/v1/posts/{postId}/comments", new
        {
            markdown = "Reply comment",
            parentId = top.GetProperty("id").GetGuid()
        });
        replyComment.StatusCode.Should().Be(HttpStatusCode.OK);
        var reply = await replyComment.Content.ReadFromJsonAsync<JsonElement>();

        var approvedReply = await admin.PostAsync($"/api/v1/admin/comments/{reply.GetProperty("id").GetGuid()}/approve", null);
        approvedReply.StatusCode.Should().Be(HttpStatusCode.OK);

        sentMessages.Should().HaveCount(2);
        sentMessages[1].To.Should().Be("reader-b-email@example.com");
        sentMessages[1].Subject.Should().Contain("评论审核通过");
        sentMessages.Should().NotContain(message =>
            message.To == "reader-a-email@example.com" &&
            message.Subject.Contains("回复", StringComparison.Ordinal));
    }

    private static async Task<JsonElement> CreateCategory(HttpClient client)
    {
        var response = await client.PostAsJsonAsync("/api/v1/admin/categories", new
        {
            name = "Email Notifications",
            slug = $"email-notifications-{Guid.NewGuid():N}",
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

    private static WebApplicationFactory<Program> CreateFactory(List<EmailMessage> sentMessages)
    {
        var databaseName = Guid.NewGuid().ToString();

        return new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureAppConfiguration((_, configuration) =>
                {
                    configuration.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["Site:Name"] = "Zane Test",
                        ["Site:PublicBaseUrl"] = "https://example.test/home"
                    });
                });
                builder.ConfigureLogging(logging => logging.ClearProviders());
                builder.ConfigureTestServices(services =>
                {
                    services.AddDbContext<AppDbContext>(options =>
                        options.UseInMemoryDatabase(databaseName));
                    services.AddScoped<AdminSeeder>();
                    services.AddSingleton<IEmailSender>(new CapturingEmailSender(sentMessages));
                });
            });
    }

    private sealed class CapturingEmailSender(List<EmailMessage> messages) : IEmailSender
    {
        public Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
        {
            messages.Add(message);
            return Task.CompletedTask;
        }
    }
}
