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

public sealed class PublicSearchTests
{
    [Fact]
    public async Task Search_ReturnsUnifiedPublicResultsByRelevanceWithoutBodyContent()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        var category = await CreateCategory(client);
        var techTag = await CreateTag(client, ".NET", "dotnet", "TechStack");
        await CreateAndPublishPost(client, "Architecture notes", "architecture-notes", "dotnet in summary", category, [techTag]);
        await CreateAndPublishPost(client, "dotnet title guide", "dotnet-title-guide", "title match wins", category, [techTag]);
        await CreateColumn(client, "dotnet column", "dotnet-column", "Public");
        await CreateMoment(client, "Today I learned dotnet search.");

        var response = await client.GetAsync("/api/v1/search?keyword=dotnet");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
        var items = payload.GetProperty("items").EnumerateArray().ToList();

        items.Should().HaveCount(4);
        items[0].GetProperty("type").GetString().Should().Be("Post");
        items[0].GetProperty("title").GetString().Should().Be("dotnet title guide");
        items[0].GetProperty("url").GetString().Should().Be("/blog/dotnet-title-guide");
        items[0].GetProperty("techStacks")[0].GetString().Should().Be(".NET");
        items[0].TryGetProperty("html", out _).Should().BeFalse();
        items[0].TryGetProperty("markdown", out _).Should().BeFalse();
        items.Should().Contain(item => item.GetProperty("type").GetString() == "Column" && item.GetProperty("url").GetString() == "/columns/dotnet-column");
        items.Should().Contain(item => item.GetProperty("type").GetString() == "Moment" && item.GetProperty("title").GetString() == "动态");
    }

    [Fact]
    public async Task Search_CanSortByLatestPublishTime()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        var category = await CreateCategory(client);
        var older = await CreateAndPublishPost(client, "dotnet older", "dotnet-older", "older", category, []);
        await Task.Delay(20);
        var newer = await CreateAndPublishPost(client, "dotnet newer", "dotnet-newer", "newer", category, []);

        var response = await client.GetAsync("/api/v1/search?keyword=dotnet&sort=latest");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
        var items = payload.GetProperty("items").EnumerateArray().ToList();

        items[0].GetProperty("id").GetGuid().Should().Be(newer.GetProperty("id").GetGuid());
        items[1].GetProperty("id").GetGuid().Should().Be(older.GetProperty("id").GetGuid());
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

    private static async Task<JsonElement> CreateTag(HttpClient client, string name, string slugPrefix, string kind)
    {
        var response = await client.PostAsJsonAsync("/api/v1/admin/tags", new
        {
            name,
            slug = $"{slugPrefix}-{Guid.NewGuid():N}",
            kind
        });
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<JsonElement> CreateColumn(HttpClient client, string title, string slug, string visibility)
    {
        var response = await client.PostAsJsonAsync("/api/v1/admin/columns", new
        {
            title,
            slug,
            summary = $"{title} summary",
            visibility,
            coverMediaId = (Guid?)null,
            sortOrder = 1
        });
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<JsonElement> CreateAndPublishPost(
        HttpClient client,
        string title,
        string slug,
        string summary,
        JsonElement category,
        IReadOnlyCollection<JsonElement> tags)
    {
        var response = await client.PostAsJsonAsync("/api/v1/admin/posts", new
        {
            title,
            slug,
            summary,
            markdown = $"# {title}\n\n{summary}",
            visibility = "Public",
            categoryId = category.GetProperty("id").GetGuid(),
            columnId = (Guid?)null,
            tagIds = tags.Select(tag => tag.GetProperty("id").GetGuid()).ToArray()
        });
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var post = await response.Content.ReadFromJsonAsync<JsonElement>();
        var publishResponse = await client.PostAsync($"/api/v1/admin/posts/{post.GetProperty("id").GetGuid()}/publish", null);
        publishResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        return await publishResponse.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<JsonElement> CreateMoment(HttpClient client, string markdown)
    {
        var response = await client.PostAsJsonAsync("/api/v1/admin/moments", new
        {
            markdown,
            isPinned = false,
            imageMediaId = (Guid?)null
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
