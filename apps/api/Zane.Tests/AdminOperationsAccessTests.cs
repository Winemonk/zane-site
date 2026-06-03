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
using Zane.Api.Operations;
using Zane.Api.Email;
using Zane.Domain.Notifications;
using Zane.Infrastructure.Persistence;
using Zane.Infrastructure.Seeding;

namespace Zane.Tests;

public sealed class AdminOperationsAccessTests
{
    [Fact]
    public async Task AdminSecurityAndOperationsWriteAuditLogs()
    {
        var sentMessages = new List<EmailMessage>();
        var operations = new FakeBackgroundJobOperations
        {
            FailedJobs =
            [
                new BackgroundJobListItem(
                    "job-1",
                    "Publish scheduled posts",
                    "Failed",
                    "Scheduled publisher failed",
                    "SMTP timeout",
                    DateTimeOffset.UtcNow.AddMinutes(-5),
                    DateTimeOffset.UtcNow.AddMinutes(-4))
            ]
        };
        await using var factory = CreateFactory(sentMessages, operations);
        var client = factory.CreateClient();

        using (var scope = factory.Services.CreateScope())
        {
            var seeder = scope.ServiceProvider.GetRequiredService<AdminSeeder>();
            await seeder.SeedAsync(new AdminSeedOptions("admin@example.com", "admin", "StrongPassword123!"));

            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.EmailDeliveryTasks.AddRange(
                CreateEmailTask("retry@example.com", EmailDeliveryStatus.Failed),
                CreateEmailTask("expired@example.com", EmailDeliveryStatus.Succeeded, createdAt: DateTimeOffset.UtcNow.AddDays(-91)));
            await db.SaveChangesAsync();
        }

        var failedLogin = await client.PostAsJsonAsync(
            "/api/v1/admin/auth/login",
            new { email = "admin@example.com", password = "wrong-password" });
        failedLogin.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var login = await client.PostAsJsonAsync(
            "/api/v1/admin/auth/login",
            new { email = "admin@example.com", password = "StrongPassword123!" });
        login.StatusCode.Should().Be(HttpStatusCode.OK);
        var loginPayload = await login.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            loginPayload.GetProperty("accessToken").GetString());

        var codeResponse = await client.PostAsync("/api/v1/admin/auth/operation-codes", null);
        codeResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var codePayload = await codeResponse.Content.ReadFromJsonAsync<JsonElement>();
        var tokenResponse = await client.PostAsJsonAsync(
            "/api/v1/admin/auth/operation-access",
            new { code = codePayload.GetProperty("debugCode").GetString() });
        tokenResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var tokenPayload = await tokenResponse.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Add(
            "X-Admin-Operation-Token",
            tokenPayload.GetProperty("operationAccessToken").GetString());

        var retryJob = await client.PostAsync("/api/v1/admin/operations/jobs/job-1/retry", null);
        retryJob.StatusCode.Should().Be(HttpStatusCode.OK);

        Guid retryTaskId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            retryTaskId = await db.EmailDeliveryTasks
                .Where(task => task.RecipientEmail == "retry@example.com")
                .Select(task => task.Id)
                .SingleAsync();
        }

        var retryEmail = await client.PostAsync($"/api/v1/admin/operations/email-tasks/{retryTaskId}/retry", null);
        retryEmail.StatusCode.Should().Be(HttpStatusCode.OK);

        var cleanup = await client.PostAsync("/api/v1/admin/operations/email-tasks/cleanup", null);
        cleanup.StatusCode.Should().Be(HttpStatusCode.OK);

        var auditResponse = await client.GetAsync("/api/v1/admin/audit-logs?page=1&pageSize=50");
        auditResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var auditPayload = await auditResponse.Content.ReadFromJsonAsync<JsonElement>();
        var actionTypes = auditPayload.GetProperty("items")
            .EnumerateArray()
            .Select(item => item.GetProperty("actionType").GetString())
            .ToArray();
        actionTypes.Should().Contain([
            "AdminLoginFailed",
            "AdminLoginSucceeded",
            "AdminOperationCodeRequested",
            "AdminOperationAccessGranted",
            "BackgroundJobRetried",
            "EmailDeliveryTaskRetried",
            "EmailDeliveryTasksCleaned"
        ]);
    }

    [Fact]
    public async Task AdminOperationsRequireSecondVerificationToken()
    {
        var sentMessages = new List<EmailMessage>();
        var operations = new FakeBackgroundJobOperations();
        await using var factory = CreateFactory(sentMessages, operations);
        var client = factory.CreateClient();

        var anonymousCode = await client.PostAsync("/api/v1/admin/auth/operation-codes", null);
        anonymousCode.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        await AuthenticateAdmin(factory, client);

        var missingVerification = await client.GetAsync("/api/v1/admin/operations/summary");
        missingVerification.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var codeResponse = await client.PostAsync("/api/v1/admin/auth/operation-codes", null);
        codeResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        sentMessages.Should().ContainSingle();

        var codePayload = await codeResponse.Content.ReadFromJsonAsync<JsonElement>();
        var debugCode = codePayload.GetProperty("debugCode").GetString();
        debugCode.Should().NotBeNullOrWhiteSpace();

        var tokenResponse = await client.PostAsJsonAsync(
            "/api/v1/admin/auth/operation-access",
            new { code = debugCode });
        tokenResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        var tokenPayload = await tokenResponse.Content.ReadFromJsonAsync<JsonElement>();
        var operationToken = tokenPayload.GetProperty("operationAccessToken").GetString();
        operationToken.Should().NotBeNullOrWhiteSpace();

        client.DefaultRequestHeaders.Add("X-Admin-Operation-Token", operationToken);
        var verified = await client.GetAsync("/api/v1/admin/operations/summary");
        verified.StatusCode.Should().Be(HttpStatusCode.OK);

        var summary = await verified.Content.ReadFromJsonAsync<JsonElement>();
        summary.GetProperty("verified").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task VerifiedAdminCanViewFailedJobsAndRetryOne()
    {
        var sentMessages = new List<EmailMessage>();
        var operations = new FakeBackgroundJobOperations
        {
            FailedJobs =
            [
                new BackgroundJobListItem(
                    "job-1",
                    "Publish scheduled posts",
                    "Failed",
                    "Scheduled publisher failed",
                    "SMTP timeout",
                    DateTimeOffset.Parse("2026-05-31T08:00:00Z"),
                    DateTimeOffset.Parse("2026-05-31T08:01:00Z"))
            ]
        };
        await using var factory = CreateFactory(sentMessages, operations);
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);
        await AddOperationToken(client);

        var listResponse = await client.GetAsync("/api/v1/admin/operations/jobs/failed?page=1&pageSize=10");
        listResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var listPayload = await listResponse.Content.ReadFromJsonAsync<JsonElement>();
        listPayload.GetProperty("items").EnumerateArray().Should().ContainSingle();
        listPayload.GetProperty("items")[0].GetProperty("id").GetString().Should().Be("job-1");
        listPayload.GetProperty("hasMore").GetBoolean().Should().BeFalse();

        var retryResponse = await client.PostAsync("/api/v1/admin/operations/jobs/job-1/retry", null);
        retryResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        operations.RetriedJobIds.Should().ContainSingle().Which.Should().Be("job-1");
    }

    [Fact]
    public async Task OperationsSummaryIncludesEmailDeliveryTaskCounts()
    {
        var sentMessages = new List<EmailMessage>();
        var operations = new FakeBackgroundJobOperations();
        await using var factory = CreateFactory(sentMessages, operations);
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.EmailDeliveryTasks.AddRange(
                CreateEmailTask("failed@example.com", EmailDeliveryStatus.Failed),
                CreateEmailTask("pending@example.com", EmailDeliveryStatus.Pending),
                CreateEmailTask("sending@example.com", EmailDeliveryStatus.Sending),
                CreateEmailTask("sent@example.com", EmailDeliveryStatus.Succeeded));
            await db.SaveChangesAsync();
        }

        await AddOperationToken(client);
        var response = await client.GetAsync("/api/v1/admin/operations/summary");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
        payload.GetProperty("emailFailedCount").GetInt64().Should().Be(1);
        payload.GetProperty("emailPendingCount").GetInt64().Should().Be(1);
        payload.GetProperty("emailSendingCount").GetInt64().Should().Be(1);
    }

    [Fact]
    public async Task VerifiedAdminCanFilterEmailDeliveryTasks()
    {
        var sentMessages = new List<EmailMessage>();
        var operations = new FakeBackgroundJobOperations();
        await using var factory = CreateFactory(sentMessages, operations);
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var notification = new NotificationEvent
            {
                RecipientUserId = Guid.NewGuid(),
                Type = NotificationEventType.CommentReplied,
                Title = "Reply",
                Message = "Reply message",
                TargetType = "Comment",
                TargetUrl = "/home/blog/reply",
                CreatedAt = DateTimeOffset.Parse("2026-06-02T08:00:00Z")
            };
            db.NotificationEvents.Add(notification);
            db.EmailDeliveryTasks.AddRange(
                CreateEmailTask("match@example.com", EmailDeliveryStatus.Failed, "comment_replied", notification.Id, DateTimeOffset.Parse("2026-06-02T08:10:00Z")),
                CreateEmailTask("other@example.com", EmailDeliveryStatus.Failed, "comment_approved", null, DateTimeOffset.Parse("2026-05-01T08:10:00Z")),
                CreateEmailTask("match@example.com", EmailDeliveryStatus.Succeeded, "comment_replied", notification.Id, DateTimeOffset.Parse("2026-06-02T09:10:00Z")));
            await db.SaveChangesAsync();
        }

        await AddOperationToken(client);
        var response = await client.GetAsync(
            "/api/v1/admin/operations/email-tasks?status=Failed&keyword=match@example.com&templateKey=comment_replied&notificationType=CommentReplied&createdFrom=2026-06-01T00:00:00Z&createdTo=2026-06-03T00:00:00Z&page=1&pageSize=10");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
        var item = payload.GetProperty("items").EnumerateArray().Should().ContainSingle().Subject;
        item.GetProperty("recipientEmail").GetString().Should().Be("match@example.com");
        item.GetProperty("templateKey").GetString().Should().Be("comment_replied");
        item.GetProperty("notificationType").GetString().Should().Be("CommentReplied");
        item.GetProperty("status").GetString().Should().Be("Failed");
    }

    [Fact]
    public async Task VerifiedAdminCanViewEmailDeliveryTaskDetails()
    {
        var sentMessages = new List<EmailMessage>();
        var operations = new FakeBackgroundJobOperations();
        await using var factory = CreateFactory(sentMessages, operations);
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        Guid taskId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var notification = new NotificationEvent
            {
                RecipientUserId = Guid.NewGuid(),
                Type = NotificationEventType.CommentApproved,
                Title = "Comment approved",
                Message = "Your comment was approved.",
                TargetType = "Comment",
                TargetId = Guid.NewGuid(),
                TargetUrl = "/home/blog/detail#comments",
                CreatedAt = DateTimeOffset.Parse("2026-06-02T08:00:00Z")
            };
            db.NotificationEvents.Add(notification);
            var task = CreateEmailTask(
                "detail@example.com",
                EmailDeliveryStatus.Failed,
                "comment_approved",
                notification.Id,
                DateTimeOffset.Parse("2026-06-02T08:10:00Z"));
            task.Subject = "Approved subject";
            task.LastError = "SMTP detail failure";
            task.AttemptCount = 2;
            db.EmailDeliveryTasks.Add(task);
            await db.SaveChangesAsync();
            taskId = task.Id;
        }

        await AddOperationToken(client);
        var response = await client.GetAsync($"/api/v1/admin/operations/email-tasks/{taskId}");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
        payload.GetProperty("id").GetGuid().Should().Be(taskId);
        payload.GetProperty("subject").GetString().Should().Be("Approved subject");
        payload.GetProperty("notificationMessage").GetString().Should().Be("Your comment was approved.");
        payload.GetProperty("targetUrl").GetString().Should().Be("/home/blog/detail#comments");
        payload.GetProperty("lastError").GetString().Should().Be("SMTP detail failure");
        payload.GetProperty("attemptCount").GetInt32().Should().Be(2);
    }

    [Fact]
    public async Task VerifiedAdminCanCleanupExpiredEmailDeliveryTasks()
    {
        var sentMessages = new List<EmailMessage>();
        var operations = new FakeBackgroundJobOperations();
        await using var factory = CreateFactory(sentMessages, operations);
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        var oldTask = CreateEmailTask(
            "expired@example.com",
            EmailDeliveryStatus.Succeeded,
            createdAt: DateTimeOffset.UtcNow.AddDays(-91));
        var recentTask = CreateEmailTask(
            "recent@example.com",
            EmailDeliveryStatus.Failed,
            createdAt: DateTimeOffset.UtcNow.AddDays(-10));

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.EmailDeliveryTasks.AddRange(oldTask, recentTask);
            await db.SaveChangesAsync();
        }

        await AddOperationToken(client);
        var response = await client.PostAsync("/api/v1/admin/operations/email-tasks/cleanup", null);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
        payload.GetProperty("deleted").GetInt32().Should().Be(1);
        payload.GetProperty("cutoff").GetDateTimeOffset().Should().BeBefore(DateTimeOffset.UtcNow.AddDays(-89));

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var remaining = await db.EmailDeliveryTasks.SingleAsync();
            remaining.Id.Should().Be(recentTask.Id);
        }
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

    private static WebApplicationFactory<Program> CreateFactory(
        List<EmailMessage> sentMessages,
        FakeBackgroundJobOperations operations)
    {
        var databaseName = Guid.NewGuid().ToString();

        return new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureLogging(logging => logging.ClearProviders());
                builder.UseEnvironment("Development");
                builder.ConfigureTestServices(services =>
                {
                    services.AddDbContext<AppDbContext>(options =>
                        options.UseInMemoryDatabase(databaseName));
                    services.AddScoped<AdminSeeder>();
                    services.AddSingleton<IEmailSender>(new CapturingEmailSender(sentMessages));
                    services.AddSingleton<IBackgroundJobOperations>(operations);
                });
            });
    }

    private static EmailDeliveryTask CreateEmailTask(
        string recipientEmail,
        EmailDeliveryStatus status,
        string templateKey = "comment_approved",
        Guid? notificationEventId = null,
        DateTimeOffset? createdAt = null)
    {
        var timestamp = createdAt ?? DateTimeOffset.UtcNow;
        return new EmailDeliveryTask
        {
            NotificationEventId = notificationEventId,
            RecipientEmail = recipientEmail,
            TemplateKey = templateKey,
            Subject = "Subject",
            HtmlBody = "<p>Body</p>",
            TextBody = "Body",
            Status = status,
            CreatedAt = timestamp,
            UpdatedAt = timestamp
        };
    }

    private sealed class CapturingEmailSender(List<EmailMessage> messages) : IEmailSender
    {
        public Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
        {
            messages.Add(message);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeBackgroundJobOperations : IBackgroundJobOperations
    {
        public IReadOnlyList<BackgroundJobListItem> FailedJobs { get; init; } = [];
        public List<string> RetriedJobIds { get; } = [];

        public BackgroundJobSummary GetSummary()
        {
            return new BackgroundJobSummary(
                true,
                ["scheduled-post-publisher"],
                FailedJobs.Count,
                0,
                0,
                0);
        }

        public BackgroundJobListResult GetFailedJobs(int page, int pageSize)
        {
            return new BackgroundJobListResult(FailedJobs, false);
        }

        public bool Retry(string jobId)
        {
            RetriedJobIds.Add(jobId);
            return true;
        }
    }
}
