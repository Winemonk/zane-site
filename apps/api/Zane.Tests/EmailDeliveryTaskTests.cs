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
using Zane.Domain.Notifications;
using Zane.Infrastructure.Persistence;
using Zane.Infrastructure.Seeding;

namespace Zane.Tests;

public sealed class EmailDeliveryTaskTests
{
    [Fact]
    public async Task CleanupDeletesEmailDeliveryTasksOlderThanRetention()
    {
        await using var factory = CreateFactory([]);
        var cutoff = DateTimeOffset.Parse("2026-06-02T00:00:00Z");

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.EmailDeliveryTasks.AddRange(
                new EmailDeliveryTask
                {
                    RecipientEmail = "old@example.com",
                    TemplateKey = "comment_approved",
                    Subject = "Old",
                    HtmlBody = "<p>old</p>",
                    TextBody = "old",
                    Status = EmailDeliveryStatus.Succeeded,
                    CreatedAt = cutoff.AddDays(-91),
                    UpdatedAt = cutoff.AddDays(-91),
                    SentAt = cutoff.AddDays(-91)
                },
                new EmailDeliveryTask
                {
                    RecipientEmail = "recent@example.com",
                    TemplateKey = "comment_approved",
                    Subject = "Recent",
                    HtmlBody = "<p>recent</p>",
                    TextBody = "recent",
                    Status = EmailDeliveryStatus.Failed,
                    CreatedAt = cutoff.AddDays(-10),
                    UpdatedAt = cutoff.AddDays(-10)
                });
            await db.SaveChangesAsync();
        }

        using (var scope = factory.Services.CreateScope())
        {
            var cleanup = scope.ServiceProvider.GetRequiredService<EmailDeliveryCleanupService>();
            var result = await cleanup.CleanupAsync(cutoff, CancellationToken.None);
            result.Deleted.Should().Be(1);
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var remaining = await db.EmailDeliveryTasks.SingleAsync();
            remaining.RecipientEmail.Should().Be("recent@example.com");
        }
    }

    [Fact]
    public async Task CommentApprovalCreatesPendingEmailTaskAndSendingMarksSucceeded()
    {
        var sentMessages = new List<EmailMessage>();
        await using var factory = CreateFactory(sentMessages);
        var admin = factory.CreateClient();
        await AuthenticateAdmin(factory, admin);

        var category = await CreateCategory(admin);
        var post = await CreateAndPublishPost(admin, "Delivery task", "delivery-task", category);
        var postId = post.GetProperty("id").GetGuid();

        var reader = factory.CreateClient();
        await AuthenticateReader(factory, reader, "delivery-reader@example.com");
        sentMessages.Clear();

        var commentResponse = await reader.PostAsJsonAsync($"/api/v1/posts/{postId}/comments", new
        {
            markdown = "Track email delivery",
            parentId = (Guid?)null
        });
        commentResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var comment = await commentResponse.Content.ReadFromJsonAsync<JsonElement>();

        var approveResponse = await admin.PostAsync($"/api/v1/admin/comments/{comment.GetProperty("id").GetGuid()}/approve", null);
        approveResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        sentMessages.Should().BeEmpty();

        Guid taskId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var task = await db.EmailDeliveryTasks.SingleAsync();
            task.Status.Should().Be(EmailDeliveryStatus.Pending);
            task.RecipientEmail.Should().Be("delivery-reader@example.com");
            task.NotificationEventId.Should().NotBeNull();
            task.TemplateKey.Should().Be("comment_approved");
            task.AttemptCount.Should().Be(0);
            taskId = task.Id;
        }

        using (var scope = factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<EmailDeliveryService>();
            await service.SendAsync(taskId, CancellationToken.None);
        }

        sentMessages.Should().ContainSingle();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var task = await db.EmailDeliveryTasks.SingleAsync();
            task.Status.Should().Be(EmailDeliveryStatus.Succeeded);
            task.AttemptCount.Should().Be(1);
            task.SentAt.Should().NotBeNull();
            task.LastError.Should().BeNull();
        }
    }

    [Fact]
    public async Task FailedEmailTaskIsVisibleInOperationsAndCanBeRetried()
    {
        var sender = new SwitchableEmailSender();
        var scheduler = new CapturingEmailDeliveryScheduler();
        await using var factory = CreateFactory(sender, scheduler);
        var admin = factory.CreateClient();
        await AuthenticateAdmin(factory, admin);

        var category = await CreateCategory(admin);
        var post = await CreateAndPublishPost(admin, "Failed delivery", "failed-delivery", category);
        var postId = post.GetProperty("id").GetGuid();

        var reader = factory.CreateClient();
        await AuthenticateReader(factory, reader, "failed-reader@example.com");
        sender.Messages.Clear();
        sender.ShouldFail = true;
        var commentResponse = await reader.PostAsJsonAsync($"/api/v1/posts/{postId}/comments", new
        {
            markdown = "This mail will fail",
            parentId = (Guid?)null
        });
        var comment = await commentResponse.Content.ReadFromJsonAsync<JsonElement>();
        var approveResponse = await admin.PostAsync($"/api/v1/admin/comments/{comment.GetProperty("id").GetGuid()}/approve", null);
        approveResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        scheduler.EnqueuedTaskIds.Should().ContainSingle();
        using (var scope = factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<EmailDeliveryService>();
            await service.SendAsync(scheduler.EnqueuedTaskIds[0], CancellationToken.None);
        }

        sender.ShouldFail = false;
        await AddOperationToken(admin);
        sender.Messages.Clear();
        var failedList = await admin.GetAsync("/api/v1/admin/operations/email-tasks?status=Failed&page=1&pageSize=10");
        failedList.StatusCode.Should().Be(HttpStatusCode.OK);
        var payload = await failedList.Content.ReadFromJsonAsync<JsonElement>();
        var item = payload.GetProperty("items").EnumerateArray().Should().ContainSingle().Subject;
        item.GetProperty("status").GetString().Should().Be("Failed");
        item.GetProperty("recipientEmail").GetString().Should().Be("failed-reader@example.com");
        item.GetProperty("lastError").GetString().Should().Contain("SMTP unavailable");

        sender.ShouldFail = false;
        var retryResponse = await admin.PostAsync($"/api/v1/admin/operations/email-tasks/{item.GetProperty("id").GetGuid()}/retry", null);
        retryResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        scheduler.EnqueuedTaskIds.Should().HaveCount(2);

        using (var scope = factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<EmailDeliveryService>();
            await service.SendAsync(scheduler.EnqueuedTaskIds[1], CancellationToken.None);
        }

        sender.Messages.Should().ContainSingle();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var task = await db.EmailDeliveryTasks.SingleAsync();
            task.Status.Should().Be(EmailDeliveryStatus.Succeeded);
            task.AttemptCount.Should().Be(2);
        }
    }

    private static async Task<JsonElement> CreateCategory(HttpClient client)
    {
        var response = await client.PostAsJsonAsync("/api/v1/admin/categories", new
        {
            name = "Email Delivery",
            slug = $"email-delivery-{Guid.NewGuid():N}",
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

    private static async Task AddOperationToken(HttpClient client)
    {
        var codeResponse = await client.PostAsync("/api/v1/admin/auth/operation-codes", null);
        var codePayload = await codeResponse.Content.ReadFromJsonAsync<JsonElement>();
        var tokenResponse = await client.PostAsJsonAsync(
            "/api/v1/admin/auth/operation-access",
            new { code = codePayload.GetProperty("debugCode").GetString() });
        var tokenPayload = await tokenResponse.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Add(
            "X-Admin-Operation-Token",
            tokenPayload.GetProperty("operationAccessToken").GetString());
    }

    private static WebApplicationFactory<Program> CreateFactory(List<EmailMessage> sentMessages)
    {
        return CreateFactory(new CapturingEmailSender(sentMessages), new CapturingEmailDeliveryScheduler());
    }

    private static WebApplicationFactory<Program> CreateFactory(
        IEmailSender sender,
        CapturingEmailDeliveryScheduler scheduler)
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
                    services.AddSingleton(sender);
                    services.AddSingleton<IEmailDeliveryScheduler>(scheduler);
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

    private sealed class SwitchableEmailSender : IEmailSender
    {
        public bool ShouldFail { get; set; }
        public List<EmailMessage> Messages { get; } = [];

        public Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
        {
            if (ShouldFail)
            {
                throw new InvalidOperationException("SMTP unavailable");
            }

            Messages.Add(message);
            return Task.CompletedTask;
        }
    }

    private sealed class CapturingEmailDeliveryScheduler : IEmailDeliveryScheduler
    {
        public List<Guid> EnqueuedTaskIds { get; } = [];

        public void Enqueue(Guid taskId)
        {
            EnqueuedTaskIds.Add(taskId);
        }
    }
}
