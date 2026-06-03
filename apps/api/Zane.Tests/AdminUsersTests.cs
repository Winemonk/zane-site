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
using Zane.Infrastructure.Persistence;
using Zane.Infrastructure.Seeding;

namespace Zane.Tests;

public sealed class AdminUsersTests
{
    [Fact]
    public async Task AdminCanBanAndUnbanReaderHidingCommentsAndBlockingInteractions()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);
        var adminToken = client.DefaultRequestHeaders.Authorization!.Parameter!;

        var category = await CreateCategory(client);
        var post = await CreateAndPublishPost(client, category);
        var postId = post.GetProperty("id").GetGuid();
        var readerToken = await LoginReader(factory, client, "ban-reader@example.com");

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", readerToken);
        var commentResponse = await client.PostAsJsonAsync($"/api/v1/posts/{postId}/comments", new
        {
            markdown = "Visible before ban.",
            parentId = (Guid?)null
        });
        commentResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var commentId = (await commentResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var approveResponse = await client.PostAsync($"/api/v1/admin/comments/{commentId}/approve", null);
        approveResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        client.DefaultRequestHeaders.Authorization = null;
        var visibleBeforeBan = await client.GetFromJsonAsync<JsonElement>($"/api/v1/posts/{postId}/comments");
        visibleBeforeBan.GetProperty("items").EnumerateArray().Should().ContainSingle();

        var readerId = await FindUserId(factory, "ban-reader@example.com");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var banResponse = await client.PostAsync($"/api/v1/admin/users/{readerId}/ban", null);
        banResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var usersResponse = await client.GetAsync("/api/v1/admin/users?keyword=ban-reader");
        usersResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var usersPayload = await usersResponse.Content.ReadFromJsonAsync<JsonElement>();
        usersPayload.GetProperty("items")[0].GetProperty("status").GetString().Should().Be("Banned");

        client.DefaultRequestHeaders.Authorization = null;
        var hiddenAfterBan = await client.GetFromJsonAsync<JsonElement>($"/api/v1/posts/{postId}/comments");
        hiddenAfterBan.GetProperty("items").EnumerateArray().Should().BeEmpty();

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", readerToken);
        var forbiddenLike = await client.PostAsync($"/api/v1/posts/{postId}/like", null);
        forbiddenLike.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var unbanResponse = await client.PostAsync($"/api/v1/admin/users/{readerId}/unban", null);
        unbanResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        client.DefaultRequestHeaders.Authorization = null;
        var visibleAfterUnban = await client.GetFromJsonAsync<JsonElement>($"/api/v1/posts/{postId}/comments");
        visibleAfterUnban.GetProperty("items").EnumerateArray().Should().ContainSingle();

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var auditResponse = await client.GetAsync("/api/v1/admin/audit-logs?objectType=User&keyword=ban-reader&page=1&pageSize=20");
        auditResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var auditPayload = await auditResponse.Content.ReadFromJsonAsync<JsonElement>();
        auditPayload.GetProperty("items")
            .EnumerateArray()
            .Select(item => item.GetProperty("actionType").GetString())
            .Should()
            .Contain(["UserBanned", "UserUnbanned"]);
    }

    private static async Task<Guid> FindUserId(WebApplicationFactory<Program> factory, string email)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.Users
            .Where(user => user.Email == email)
            .Select(user => user.Id)
            .SingleAsync();
    }

    private static async Task<JsonElement> CreateCategory(HttpClient client)
    {
        var response = await client.PostAsJsonAsync("/api/v1/admin/categories", new
        {
            name = $"Users {Guid.NewGuid():N}",
            slug = $"users-{Guid.NewGuid():N}",
            sortOrder = 1
        });
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<JsonElement> CreateAndPublishPost(HttpClient client, JsonElement category)
    {
        var response = await client.PostAsJsonAsync("/api/v1/admin/posts", new
        {
            title = "User management article",
            slug = $"user-management-{Guid.NewGuid():N}",
            summary = "User management summary.",
            markdown = "# User management\n\nBody content.",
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

    private static async Task<string> LoginReader(WebApplicationFactory<Program> factory, HttpClient client, string email)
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
        return payload.GetProperty("accessToken").GetString()!;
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
                builder.UseEnvironment("Development");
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
