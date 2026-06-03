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
using Zane.Infrastructure.Persistence;
using Zane.Infrastructure.Seeding;

namespace Zane.Tests;

public sealed class AdminCleanupTests
{
    [Fact]
    public async Task PreviewAndCleanupSmokeContent_MovesMatchedItemsToRecycleBin()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        await CreatePost(client, "Smoke article", "smoke-article", "Smoke summary", "# Smoke");
        await CreatePost(client, "Real article", "real-article", "Real summary", "# Real");
        await CreateColumn(client, "Smoke column", "smoke-column");
        await CreateMoment(client, "Smoke moment");

        var previewResponse = await client.GetAsync("/api/v1/admin/cleanup/test-content?keyword=smoke");
        var preview = await previewResponse.Content.ReadFromJsonAsync<JsonElement>();

        previewResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        preview.GetProperty("total").GetInt32().Should().Be(3);
        preview.GetProperty("items").EnumerateArray().Should().Contain(item => item.GetProperty("type").GetString() == "Post");
        preview.GetProperty("items").EnumerateArray().Should().Contain(item => item.GetProperty("type").GetString() == "Column");
        preview.GetProperty("items").EnumerateArray().Should().Contain(item => item.GetProperty("type").GetString() == "Moment");

        var cleanupResponse = await client.PostAsJsonAsync("/api/v1/admin/cleanup/test-content", new { keyword = "smoke" });
        var cleanup = await cleanupResponse.Content.ReadFromJsonAsync<JsonElement>();
        var publicPosts = await client.GetFromJsonAsync<JsonElement>("/api/v1/posts");
        var recyclePosts = await client.GetFromJsonAsync<JsonElement>("/api/v1/admin/recycle-bin?type=Post");

        cleanupResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        cleanup.GetProperty("deleted").GetProperty("posts").GetInt32().Should().Be(1);
        cleanup.GetProperty("deleted").GetProperty("columns").GetInt32().Should().Be(1);
        cleanup.GetProperty("deleted").GetProperty("moments").GetInt32().Should().Be(1);
        publicPosts.GetProperty("items").EnumerateArray().Should().Contain(item => item.GetProperty("title").GetString() == "Real article");
        publicPosts.GetProperty("items").EnumerateArray().Should().NotContain(item => item.GetProperty("title").GetString() == "Smoke article");
        recyclePosts.GetProperty("items").EnumerateArray().Should().Contain(item => item.GetProperty("title").GetString() == "Smoke article");
    }

    private static async Task CreatePost(HttpClient client, string title, string slug, string summary, string markdown)
    {
        var response = await client.PostAsJsonAsync("/api/v1/admin/posts", new
        {
            title,
            slug,
            summary,
            markdown,
            visibility = "Public",
            categoryId = (Guid?)null,
            tagIds = Array.Empty<Guid>()
        });
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
        await client.PostAsync($"/api/v1/admin/posts/{payload.GetProperty("id").GetGuid()}/publish", null);
    }

    private static async Task CreateColumn(HttpClient client, string title, string slug)
    {
        await client.PostAsJsonAsync("/api/v1/admin/columns", new
        {
            title,
            slug,
            summary = "Smoke column summary",
            visibility = "Public",
            coverMediaId = (Guid?)null,
            sortOrder = 0
        });
    }

    private static async Task CreateMoment(HttpClient client, string markdown)
    {
        await client.PostAsJsonAsync("/api/v1/admin/moments", new
        {
            markdown,
            isPinned = false,
            imageMediaId = (Guid?)null
        });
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
