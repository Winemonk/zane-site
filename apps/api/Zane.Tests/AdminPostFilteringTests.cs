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

public sealed class AdminPostFilteringTests
{
    [Fact]
    public async Task AdminPostList_FiltersByKeywordStatusVisibilityAndCategory()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        var category = await CreateCategory(client, "教程", "tutorials");
        await CreatePost(client, "公开教程", "public-tutorial", "Public", category.GetProperty("id").GetGuid());
        var loginRequired = await CreatePost(client, "登录教程", "login-tutorial", "LoginRequired", category.GetProperty("id").GetGuid());
        await client.PostAsync($"/api/v1/admin/posts/{loginRequired.GetProperty("id").GetGuid()}/publish", null);

        var response = await client.GetAsync($"/api/v1/admin/posts?keyword=登录&status=Published&visibility=LoginRequired&categoryId={category.GetProperty("id").GetGuid()}");
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        payload.GetProperty("items").GetArrayLength().Should().Be(1);
        payload.GetProperty("items")[0].GetProperty("title").GetString().Should().Be("登录教程");
    }

    [Fact]
    public async Task BatchPublish_PublishesDraftPosts()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        var first = await CreatePost(client, "批量一", "batch-one", "Public", null);
        var second = await CreatePost(client, "批量二", "batch-two", "Public", null);

        var response = await client.PostAsJsonAsync("/api/v1/admin/posts/batch/publish", new
        {
            ids = new[] { first.GetProperty("id").GetGuid(), second.GetProperty("id").GetGuid() }
        });
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        payload.GetProperty("affected").GetInt32().Should().Be(2);

        var list = await client.GetFromJsonAsync<JsonElement>("/api/v1/admin/posts?status=Published");
        list.GetProperty("items").GetArrayLength().Should().Be(2);
    }

    [Fact]
    public async Task BatchDelete_SoftDeletesPostsAndMovesThemToRecycleBin()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        var first = await CreatePost(client, "Batch delete one", "batch-delete-one", "Public", null);
        var second = await CreatePost(client, "Batch delete two", "batch-delete-two", "Public", null);
        var firstId = first.GetProperty("id").GetGuid();
        var secondId = second.GetProperty("id").GetGuid();

        var response = await client.PostAsJsonAsync("/api/v1/admin/posts/batch/delete", new
        {
            ids = new[] { firstId, secondId }
        });
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        payload.GetProperty("affected").GetInt32().Should().Be(2);

        var list = await client.GetFromJsonAsync<JsonElement>("/api/v1/admin/posts");
        list.GetProperty("items").EnumerateArray()
            .Should()
            .NotContain(item => item.GetProperty("id").GetGuid() == firstId || item.GetProperty("id").GetGuid() == secondId);

        var recycleBin = await client.GetFromJsonAsync<JsonElement>("/api/v1/admin/recycle-bin?type=Post");
        recycleBin.GetProperty("items").EnumerateArray()
            .Where(item => item.GetProperty("type").GetString() == "Post")
            .Select(item => item.GetProperty("id").GetGuid())
            .Should()
            .Contain(new[] { firstId, secondId });
    }

    [Fact]
    public async Task LoginRequiredPublishedPost_IsHiddenFromPublicList()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        var post = await CreatePost(client, "登录可见", "login-only", "LoginRequired", null);
        await client.PostAsync($"/api/v1/admin/posts/{post.GetProperty("id").GetGuid()}/publish", null);

        var publicPayload = await client.GetFromJsonAsync<JsonElement>("/api/v1/posts");

        publicPayload.GetProperty("items").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task AdminPostCreate_SavesCoverMediaIdAndReturnsItInList()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);
        var media = await SeedMedia(factory);

        var created = await client.PostAsJsonAsync("/api/v1/admin/posts", new
        {
            title = "Post with cover",
            slug = "post-with-cover",
            summary = "Summary",
            markdown = "# Content",
            visibility = "Public",
            categoryId = (Guid?)null,
            columnId = (Guid?)null,
            coverMediaId = media.Id,
            tagIds = Array.Empty<Guid>()
        });
        var createdPayload = await created.Content.ReadFromJsonAsync<JsonElement>();
        var list = await client.GetFromJsonAsync<JsonElement>("/api/v1/admin/posts?keyword=cover");

        created.StatusCode.Should().Be(HttpStatusCode.OK);
        createdPayload.GetProperty("coverMediaId").GetGuid().Should().Be(media.Id);
        list.GetProperty("items").EnumerateArray()
            .Should()
            .ContainSingle(item =>
                item.GetProperty("slug").GetString() == "post-with-cover" &&
                item.GetProperty("coverMediaId").GetGuid() == media.Id);
    }

    private static async Task<JsonElement> CreateCategory(HttpClient client, string name, string slug)
    {
        var response = await client.PostAsJsonAsync("/api/v1/admin/categories", new { name, slug, sortOrder = 0 });
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<JsonElement> CreatePost(HttpClient client, string title, string slug, string visibility, Guid? categoryId)
    {
        var response = await client.PostAsJsonAsync("/api/v1/admin/posts", new
        {
            title,
            slug,
            summary = "摘要",
            markdown = "# 内容",
            visibility,
            categoryId,
            tagIds = Array.Empty<Guid>()
        });
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<MediaAsset> SeedMedia(WebApplicationFactory<Program> factory)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = DateTimeOffset.UtcNow;
        var media = new MediaAsset
        {
            FileName = "cover.png",
            ObjectKey = $"media/test/{Guid.NewGuid():N}.png",
            ThumbnailObjectKey = $"media/thumbs/test/{Guid.NewGuid():N}.webp",
            ContentType = "image/png",
            SizeBytes = 1024,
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
