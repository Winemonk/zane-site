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

public sealed class HomeRecommendationsTests
{
    [Fact]
    public async Task AdminCanSaveHomeRecommendationsAndPublicEndpointReturnsOnlyReadableTargets()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        var category = await CreateCategory(client);
        var publicPost = await CreateAndPublishPost(client, "Featured post", "featured-post", category, "Public");
        var privatePost = await CreateAndPublishPost(client, "Private post", "private-post", category, "LoginRequired");
        var column = await CreateColumn(client, "Featured column", "featured-column", "Public", 1);

        var saveResponse = await client.PutAsJsonAsync("/api/v1/admin/home/recommendations", new
        {
            items = new[]
            {
                new { targetType = "Post", targetId = publicPost.GetProperty("id").GetGuid(), slot = "Primary", sortOrder = 1 },
                new { targetType = "Post", targetId = privatePost.GetProperty("id").GetGuid(), slot = "Secondary", sortOrder = 1 },
                new { targetType = "Column", targetId = column.GetProperty("id").GetGuid(), slot = "Secondary", sortOrder = 2 }
            }
        });
        var publicResponse = await client.GetAsync("/api/v1/home/recommendations");

        saveResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        publicResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        var payload = await publicResponse.Content.ReadFromJsonAsync<JsonElement>();
        var items = payload.GetProperty("items").EnumerateArray().ToList();

        items.Should().HaveCount(2);
        items[0].GetProperty("targetType").GetString().Should().Be("Post");
        items[0].GetProperty("slot").GetString().Should().Be("Primary");
        items[0].GetProperty("post").GetProperty("title").GetString().Should().Be("Featured post");
        items[0].GetProperty("post").TryGetProperty("html", out _).Should().BeFalse();
        items[1].GetProperty("targetType").GetString().Should().Be("Column");
        items[1].GetProperty("column").GetProperty("title").GetString().Should().Be("Featured column");
    }

    private static async Task<JsonElement> CreateCategory(HttpClient client)
    {
        var response = await client.PostAsJsonAsync("/api/v1/admin/categories", new
        {
            name = $"Category {Guid.NewGuid():N}",
            slug = $"category-{Guid.NewGuid():N}",
            sortOrder = 1
        });
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<JsonElement> CreateColumn(HttpClient client, string title, string slug, string visibility, int sortOrder)
    {
        var response = await client.PostAsJsonAsync("/api/v1/admin/columns", new
        {
            title,
            slug,
            summary = $"{title} summary",
            visibility,
            coverMediaId = (Guid?)null,
            sortOrder
        });
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<JsonElement> CreateAndPublishPost(HttpClient client, string title, string slug, JsonElement category, string visibility)
    {
        var response = await client.PostAsJsonAsync("/api/v1/admin/posts", new
        {
            title,
            slug,
            summary = $"{title} summary",
            markdown = $"# {title}\n\nBody content.",
            visibility,
            categoryId = category.GetProperty("id").GetGuid(),
            columnId = (Guid?)null,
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
