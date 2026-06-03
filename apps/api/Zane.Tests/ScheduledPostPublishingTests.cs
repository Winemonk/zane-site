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
using Zane.Api.Content;
using Zane.Api.Email;
using Zane.Infrastructure.Persistence;
using Zane.Infrastructure.Seeding;

namespace Zane.Tests;

public sealed class ScheduledPostPublishingTests
{
    [Fact]
    public async Task DueScheduledPostPublishesAndNotifiesReadersByPreference()
    {
        var sentMessages = new List<EmailMessage>();
        await using var factory = CreateFactory(sentMessages);
        var admin = factory.CreateClient();
        await AuthenticateAdmin(factory, admin);

        var readerA = factory.CreateClient();
        await AuthenticateReader(factory, readerA, "reader-scheduled-a@example.com");
        var readerB = factory.CreateClient();
        await AuthenticateReader(factory, readerB, "reader-scheduled-b@example.com");
        var preferenceResponse = await readerB.PutAsJsonAsync("/api/v1/me/notification-preferences", new
        {
            commentApprovedEmail = true,
            commentRepliedEmail = true,
            scheduledPostPublishedEmail = false
        });
        preferenceResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        sentMessages.Clear();

        var category = await CreateCategory(admin);
        var post = await CreatePost(admin, category);
        var postId = post.GetProperty("id").GetGuid();
        var publishAt = DateTimeOffset.UtcNow.AddMinutes(10);

        var scheduleResponse = await admin.PostAsJsonAsync($"/api/v1/admin/posts/{postId}/schedule", new
        {
            publishAt
        });
        scheduleResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var scheduled = await scheduleResponse.Content.ReadFromJsonAsync<JsonElement>();
        scheduled.GetProperty("status").GetString().Should().Be("Draft");
        scheduled.GetProperty("scheduledPublishAt").GetDateTimeOffset().Should().BeCloseTo(publishAt, TimeSpan.FromSeconds(1));

        using (var scope = factory.Services.CreateScope())
        {
            var publisher = scope.ServiceProvider.GetRequiredService<ScheduledPostPublisher>();
            var result = await publisher.PublishDueAsync(publishAt.AddSeconds(1), CancellationToken.None);
            result.Published.Should().Be(1);
        }

        var publicPosts = await admin.GetFromJsonAsync<JsonElement>("/api/v1/posts");
        publicPosts.GetProperty("items").EnumerateArray()
            .Should()
            .Contain(item => item.GetProperty("slug").GetString() == "scheduled-release");

        var readerANotifications = await readerA.GetFromJsonAsync<JsonElement>("/api/v1/me/notifications");
        readerANotifications.GetProperty("items").EnumerateArray().Should().Contain(item =>
            item.GetProperty("type").GetString() == "ScheduledPostPublished" &&
            item.GetProperty("targetUrl").GetString() == "/home/blog/scheduled-release");

        var readerBNotifications = await readerB.GetFromJsonAsync<JsonElement>("/api/v1/me/notifications");
        readerBNotifications.GetProperty("items").EnumerateArray().Should().Contain(item =>
            item.GetProperty("type").GetString() == "ScheduledPostPublished");

        sentMessages.Should().ContainSingle();
        sentMessages[0].To.Should().Be("reader-scheduled-a@example.com");
        sentMessages[0].Subject.Should().Contain("定时发布成功");
        sentMessages[0].TextBody.Should().Contain("https://example.test/home/blog/scheduled-release");
        sentMessages[0].TextBody.Should().Contain("https://example.test/home/account#notifications");
    }

    private static async Task<JsonElement> CreateCategory(HttpClient client)
    {
        var response = await client.PostAsJsonAsync("/api/v1/admin/categories", new
        {
            name = "Scheduled",
            slug = $"scheduled-{Guid.NewGuid():N}",
            sortOrder = 1
        });
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<JsonElement> CreatePost(HttpClient client, JsonElement category)
    {
        var response = await client.PostAsJsonAsync("/api/v1/admin/posts", new
        {
            title = "Scheduled release",
            slug = "scheduled-release",
            summary = "Scheduled release summary",
            markdown = "# Scheduled release\n\nBody content.",
            visibility = "Public",
            categoryId = category.GetProperty("id").GetGuid(),
            tagIds = Array.Empty<Guid>()
        });
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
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
