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
using Zane.Domain.Content;
using Zane.Infrastructure.Persistence;
using Zane.Infrastructure.Seeding;

namespace Zane.Tests;

public sealed class PublicPostDetailsTests
{
    [Fact]
    public async Task PublicPostDetail_ReturnsBodyNavigationAndRelatedPostsWithoutMarkdown()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        var category = await CreateCategory(client);
        var tag = await CreateTag(client);
        var older = await CreateAndPublishPost(client, "Older article", "older-article", category, [tag]);
        await Task.Delay(20);
        var cover = await SeedMedia(factory);
        var target = await CreateAndPublishPost(client, "Target article", "target-article", category, [tag], cover.Id);
        await Task.Delay(20);
        var newer = await CreateAndPublishPost(client, "Newer article", "newer-article", category, [tag]);

        var response = await client.GetAsync("/api/v1/posts/target-article");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();

        payload.GetProperty("title").GetString().Should().Be("Target article");
        payload.GetProperty("html").GetString().Should().Contain("<h1>Target article</h1>");
        payload.GetProperty("requiresLogin").GetBoolean().Should().BeFalse();
        payload.GetProperty("cover").GetProperty("id").GetGuid().Should().Be(cover.Id);
        payload.GetProperty("cover").GetProperty("publicUrl").GetString().Should().Be($"/media/{cover.ObjectKey}?v={cover.UpdatedAt.ToUnixTimeMilliseconds()}");
        payload.TryGetProperty("markdown", out _).Should().BeFalse();
        payload.GetProperty("previous").GetProperty("id").GetGuid().Should().Be(older.GetProperty("id").GetGuid());
        payload.GetProperty("next").GetProperty("id").GetGuid().Should().Be(newer.GetProperty("id").GetGuid());
        payload.GetProperty("related").EnumerateArray().Should().Contain(item =>
            item.GetProperty("id").GetGuid() == older.GetProperty("id").GetGuid());
        payload.GetProperty("related").EnumerateArray().Should().NotContain(item =>
            item.GetProperty("id").GetGuid() == target.GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task LoginRequiredPostDetail_ReturnsPreviewWithoutBodyForAnonymousReaders()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        var category = await CreateCategory(client);
        var post = await CreateAndPublishPost(client, "Private article", "private-article", category, [], visibility: "LoginRequired");

        client.DefaultRequestHeaders.Authorization = null;
        var response = await client.GetAsync("/api/v1/posts/private-article");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();

        payload.GetProperty("id").GetGuid().Should().Be(post.GetProperty("id").GetGuid());
        payload.GetProperty("title").GetString().Should().Be("Private article");
        payload.GetProperty("requiresLogin").GetBoolean().Should().BeTrue();
        payload.TryGetProperty("html", out _).Should().BeFalse();
        payload.TryGetProperty("markdown", out _).Should().BeFalse();
    }

    private static async Task<JsonElement> CreateCategory(HttpClient client)
    {
        var response = await client.PostAsJsonAsync("/api/v1/admin/categories", new
        {
            name = "Tutorials",
            slug = $"tutorials-{Guid.NewGuid():N}",
            sortOrder = 1
        });
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<JsonElement> CreateTag(HttpClient client)
    {
        var response = await client.PostAsJsonAsync("/api/v1/admin/tags", new
        {
            name = ".NET",
            slug = $"dotnet-{Guid.NewGuid():N}",
            kind = "TechStack"
        });
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<JsonElement> CreateAndPublishPost(
        HttpClient client,
        string title,
        string slug,
        JsonElement category,
        IReadOnlyCollection<JsonElement> tags,
        Guid? coverMediaId = null,
        string visibility = "Public")
    {
        var response = await client.PostAsJsonAsync("/api/v1/admin/posts", new
        {
            title,
            slug,
            summary = $"{title} summary",
            markdown = $"# {title}\n\nBody content.",
            visibility,
            categoryId = category.GetProperty("id").GetGuid(),
            coverMediaId,
            tagIds = tags.Select(tag => tag.GetProperty("id").GetGuid()).ToArray()
        });
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var post = await response.Content.ReadFromJsonAsync<JsonElement>();
        var publishResponse = await client.PostAsync($"/api/v1/admin/posts/{post.GetProperty("id").GetGuid()}/publish", null);
        publishResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        return await publishResponse.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<MediaAsset> SeedMedia(WebApplicationFactory<Program> factory)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = DateTimeOffset.UtcNow;
        var media = new MediaAsset
        {
            FileName = "detail-cover.webp",
            ObjectKey = $"media/{Guid.NewGuid():N}.webp",
            ThumbnailObjectKey = $"media/thumbs/{Guid.NewGuid():N}.webp",
            ContentType = "image/webp",
            SizeBytes = 2048,
            CreatedAt = now,
            UpdatedAt = now
        };

        db.MediaAssets.Add(media);
        await db.SaveChangesAsync();
        return media;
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
