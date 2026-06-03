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

public sealed class PublicContentSectionsTests
{
    [Fact]
    public async Task PublicColumns_ReturnsOnlyPublicColumnsOrderedForHome()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        await CreateColumn(client, "Second public", "second-public", "Public", 20);
        await CreateColumn(client, "Login column", "login-column", "LoginRequired", 5);
        var cover = await SeedMedia(factory);
        var first = await CreateColumn(client, "First public", "first-public", "Public", 1, cover.Id);

        var response = await client.GetAsync("/api/v1/columns");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
        var items = payload.GetProperty("items").EnumerateArray().ToList();

        items.Should().HaveCount(2);
        items[0].GetProperty("id").GetGuid().Should().Be(first.GetProperty("id").GetGuid());
        var coverPayload = items[0].GetProperty("cover");
        coverPayload.GetProperty("id").GetGuid().Should().Be(cover.Id);
        coverPayload.GetProperty("publicUrl").GetString().Should().StartWith($"/media/{cover.ObjectKey}?v=");
        items.Should().OnlyContain(item => item.GetProperty("visibility").GetString() == "Public");
        items[0].TryGetProperty("deletedAt", out _).Should().BeFalse();
    }

    [Fact]
    public async Task PublicMoments_ReturnsPinnedFirstWithoutMarkdown()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        await CreateMoment(client, "Normal **moment**", false);
        var image = await SeedMedia(factory);
        var pinned = await CreateMoment(client, "Pinned <script>alert(1)</script>", true, image.Id);

        var response = await client.GetAsync("/api/v1/moments");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
        var first = payload.GetProperty("items")[0];

        first.GetProperty("id").GetGuid().Should().Be(pinned.GetProperty("id").GetGuid());
        first.GetProperty("html").GetString().Should().Contain("&lt;script&gt;");
        var imagePayload = first.GetProperty("image");
        imagePayload.GetProperty("id").GetGuid().Should().Be(image.Id);
        imagePayload.GetProperty("publicUrl").GetString().Should().StartWith($"/media/{image.ObjectKey}?v=");
        first.TryGetProperty("markdown", out _).Should().BeFalse();
    }

    [Fact]
    public async Task PublicColumnDetail_ReturnsPublishedPostsAssignedToColumn()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        var category = await CreateCategory(client);
        var columnCover = await SeedMedia(factory);
        var column = await CreateColumn(client, "Deep .NET", "deep-dotnet", "Public", 1, columnCover.Id);
        var otherColumn = await CreateColumn(client, "Other", "other-column", "Public", 2);
        var older = await CreateAndPublishPost(client, "Older column article", "older-column-article", category, column);
        await Task.Delay(20);
        var cover = await SeedMedia(factory);
        var newer = await CreateAndPublishPost(client, "Newer column article", "newer-column-article", category, column, cover.Id);
        await CreateAndPublishPost(client, "Other column article", "other-column-article", category, otherColumn);

        var response = await client.GetAsync("/api/v1/columns/deep-dotnet");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
        var posts = payload.GetProperty("posts").EnumerateArray().ToList();

        payload.GetProperty("title").GetString().Should().Be("Deep .NET");
        payload.GetProperty("requiresLogin").GetBoolean().Should().BeFalse();
        payload.GetProperty("cover").GetProperty("id").GetGuid().Should().Be(columnCover.Id);
        posts.Should().HaveCount(2);
        posts[0].GetProperty("id").GetGuid().Should().Be(newer.GetProperty("id").GetGuid());
        posts[0].GetProperty("cover").GetProperty("id").GetGuid().Should().Be(cover.Id);
        posts[1].GetProperty("id").GetGuid().Should().Be(older.GetProperty("id").GetGuid());
        posts.Should().OnlyContain(item => item.GetProperty("column").GetProperty("slug").GetString() == "deep-dotnet");
    }

    [Fact]
    public async Task LoginRequiredColumnDetail_ReturnsPreviewWithoutPostsForAnonymousReaders()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        var category = await CreateCategory(client);
        var column = await CreateColumn(client, "Private Column", "private-column", "LoginRequired", 1);
        await CreateAndPublishPost(client, "Private column article", "private-column-article", category, column);

        client.DefaultRequestHeaders.Authorization = null;
        var response = await client.GetAsync("/api/v1/columns/private-column");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();

        payload.GetProperty("title").GetString().Should().Be("Private Column");
        payload.GetProperty("requiresLogin").GetBoolean().Should().BeTrue();
        payload.TryGetProperty("posts", out _).Should().BeFalse();
    }

    [Fact]
    public async Task PublicPostsList_ReturnsSummariesWithoutRenderedBody()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        var category = await CreateCategory(client);
        var column = await CreateColumn(client, "Public List", "public-list", "Public", 1);
        var cover = await SeedMedia(factory);
        await CreateAndPublishPost(client, "List summary article", "list-summary-article", category, column, cover.Id);

        var response = await client.GetAsync("/api/v1/posts");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
        var first = payload.GetProperty("items")[0];

        first.GetProperty("title").GetString().Should().Be("List summary article");
        var coverPayload = first.GetProperty("cover");
        coverPayload.GetProperty("id").GetGuid().Should().Be(cover.Id);
        coverPayload.GetProperty("publicUrl").GetString().Should().StartWith($"/media/{cover.ObjectKey}?v=");
        coverPayload.GetProperty("thumbnailUrl").GetString().Should().StartWith($"/media/{cover.ThumbnailObjectKey}?v=");
        first.TryGetProperty("html", out _).Should().BeFalse();
        first.TryGetProperty("markdown", out _).Should().BeFalse();
    }

    private static async Task<JsonElement> CreateColumn(
        HttpClient client,
        string title,
        string slug,
        string visibility,
        int sortOrder,
        Guid? coverMediaId = null)
    {
        var response = await client.PostAsJsonAsync("/api/v1/admin/columns", new
        {
            title,
            slug,
            summary = $"{title} summary",
            visibility,
            coverMediaId,
            sortOrder
        });
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<JsonElement> CreateCategory(HttpClient client)
    {
        var response = await client.PostAsJsonAsync("/api/v1/admin/categories", new
        {
            name = $"Tutorials {Guid.NewGuid():N}",
            slug = $"tutorials-{Guid.NewGuid():N}",
            sortOrder = 1
        });
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<JsonElement> CreateAndPublishPost(
        HttpClient client,
        string title,
        string slug,
        JsonElement category,
        JsonElement column,
        Guid? coverMediaId = null)
    {
        var response = await client.PostAsJsonAsync("/api/v1/admin/posts", new
        {
            title,
            slug,
            summary = $"{title} summary",
            markdown = $"# {title}\n\nBody content.",
            visibility = "Public",
            categoryId = category.GetProperty("id").GetGuid(),
            columnId = column.GetProperty("id").GetGuid(),
            coverMediaId,
            tagIds = Array.Empty<Guid>()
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
            FileName = "cover.webp",
            ObjectKey = $"media/{Guid.NewGuid():N}.webp",
            ThumbnailObjectKey = $"media/thumbs/{Guid.NewGuid():N}.webp",
            ContentType = "image/webp",
            SizeBytes = 1024,
            CreatedAt = now,
            UpdatedAt = now
        };

        db.MediaAssets.Add(media);
        await db.SaveChangesAsync();
        return media;
    }

    private static async Task<JsonElement> CreateMoment(HttpClient client, string markdown, bool isPinned, Guid? imageMediaId = null)
    {
        var response = await client.PostAsJsonAsync("/api/v1/admin/moments", new
        {
            markdown,
            isPinned,
            imageMediaId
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
