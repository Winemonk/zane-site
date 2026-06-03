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
using Zane.Domain.Users;
using Zane.Infrastructure.Persistence;
using Zane.Infrastructure.Seeding;

namespace Zane.Tests;

public sealed class PublicAuthTests
{
    [Fact]
    public async Task EmailCodeRequest_InvalidatesPreviousCodesAndStoresTenMinuteExpiry()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();

        var first = await client.PostAsJsonAsync("/api/v1/auth/email-codes", new { email = "reader@example.com", purpose = "Login" });
        var second = await client.PostAsJsonAsync("/api/v1/auth/email-codes", new { email = "reader@example.com", purpose = "Login" });

        first.StatusCode.Should().Be(HttpStatusCode.OK);
        second.StatusCode.Should().Be(HttpStatusCode.OK);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var codes = await db.EmailVerificationCodes
            .Where(code => code.Email == "reader@example.com" && code.Purpose == "Login")
            .OrderBy(code => code.CreatedAt)
            .ToListAsync();

        codes.Should().HaveCount(2);
        codes[0].InvalidatedAt.Should().NotBeNull();
        codes[1].InvalidatedAt.Should().BeNull();
        (codes[1].ExpiresAt - codes[1].CreatedAt).Should().Be(TimeSpan.FromMinutes(10));
    }

    [Fact]
    public async Task EmailCodeRequest_SendsHtmlAndPlainTextVerificationEmail()
    {
        var sentMessages = new List<EmailMessage>();
        await using var factory = CreateFactory(sentMessages);
        var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/v1/auth/email-codes", new { email = "reader@example.com", purpose = "Login" });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var code = await LatestPlainCode(factory, "reader@example.com", "Login");
        sentMessages.Should().ContainSingle();
        var message = sentMessages.Single();
        message.To.Should().Be("reader@example.com");
        message.Subject.Should().Contain("登录验证码");
        message.HtmlBody.Should().Contain(code);
        message.TextBody.Should().Contain(code);
    }

    [Fact]
    public async Task EmailCodeLogin_CreatesReaderAndTokenCanSubmitComment()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        var post = await CreatePublishedPost(client);
        client.DefaultRequestHeaders.Authorization = null;

        var requestCode = await client.PostAsJsonAsync("/api/v1/auth/email-codes", new { email = "reader@example.com", purpose = "Login" });
        requestCode.StatusCode.Should().Be(HttpStatusCode.OK);
        var code = await LatestPlainCode(factory, "reader@example.com", "Login");

        var login = await client.PostAsJsonAsync("/api/v1/auth/email-login", new
        {
            email = "reader@example.com",
            code
        });

        login.StatusCode.Should().Be(HttpStatusCode.OK);
        var loginPayload = await login.Content.ReadFromJsonAsync<JsonElement>();
        loginPayload.GetProperty("accessToken").GetString().Should().NotBeNullOrWhiteSpace();
        loginPayload.GetProperty("user").GetProperty("role").GetString().Should().Be("Reader");

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var user = await db.Users.SingleAsync(item => item.Email == "reader@example.com");
            user.Role.Should().Be(UserRole.Reader);
            user.Status.Should().Be(UserStatus.Active);
            (await db.EmailVerificationCodes.SingleAsync(item => item.Email == "reader@example.com")).UsedAt.Should().NotBeNull();
        }

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            loginPayload.GetProperty("accessToken").GetString());

        var commentResponse = await client.PostAsJsonAsync($"/api/v1/posts/{post.GetProperty("id").GetGuid()}/comments", new
        {
            markdown = "Reader comment",
            parentId = (Guid?)null
        });

        commentResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        (await commentResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString().Should().Be("Pending");
    }

    [Fact]
    public async Task BannedReaderLogin_ReturnsRestrictedAccountWithoutTokenAndConsumesCode()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Users.Add(new User
            {
                Email = "banned-reader@example.com",
                Nickname = "banned_reader",
                Role = UserRole.Reader,
                Status = UserStatus.Banned
            });
            await db.SaveChangesAsync();
        }

        var requestCode = await client.PostAsJsonAsync("/api/v1/auth/email-codes", new { email = "banned-reader@example.com", purpose = "Login" });
        requestCode.StatusCode.Should().Be(HttpStatusCode.OK);
        var code = await LatestPlainCode(factory, "banned-reader@example.com", "Login");

        var login = await client.PostAsJsonAsync("/api/v1/auth/email-login", new
        {
            email = "banned-reader@example.com",
            code
        });

        login.StatusCode.Should().Be(HttpStatusCode.OK);
        var payload = await login.Content.ReadFromJsonAsync<JsonElement>();
        payload.GetProperty("accountRestricted").GetBoolean().Should().BeTrue();
        payload.TryGetProperty("accessToken", out _).Should().BeFalse();
        payload.GetProperty("user").GetProperty("status").GetString().Should().Be("Banned");

        using var verifyScope = factory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();
        var verificationCode = await verifyDb.EmailVerificationCodes.SingleAsync(item => item.Email == "banned-reader@example.com");
        verificationCode.UsedAt.Should().NotBeNull();
        (await verifyDb.RefreshTokens.CountAsync()).Should().Be(0);
    }

    private static async Task<string> LatestPlainCode(WebApplicationFactory<Program> factory, string email, string purpose)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.EmailVerificationCodes
            .Where(code => code.Email == email && code.Purpose == purpose)
            .OrderByDescending(code => code.CreatedAt)
            .Select(code => code.PlainCodeForDevelopment)
            .FirstAsync() ?? throw new InvalidOperationException("Code not available in tests.");
    }

    private static async Task<JsonElement> CreatePublishedPost(HttpClient client)
    {
        var categoryResponse = await client.PostAsJsonAsync("/api/v1/admin/categories", new
        {
            name = $"Auth comments {Guid.NewGuid():N}",
            slug = $"auth-comments-{Guid.NewGuid():N}",
            sortOrder = 1
        });
        categoryResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var category = await categoryResponse.Content.ReadFromJsonAsync<JsonElement>();

        var response = await client.PostAsJsonAsync("/api/v1/admin/posts", new
        {
            title = "Reader auth target",
            slug = $"reader-auth-target-{Guid.NewGuid():N}",
            summary = "Reader auth target summary",
            markdown = "# Reader auth target",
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

    private static WebApplicationFactory<Program> CreateFactory(List<EmailMessage>? sentMessages = null)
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
                    if (sentMessages is not null)
                    {
                        services.AddSingleton<IEmailSender>(new CapturingEmailSender(sentMessages));
                    }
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
