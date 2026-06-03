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

public sealed class AdminRecycleBinTests
{
    [Fact]
    public async Task DeletedPost_IsHiddenFromListsAndAppearsInRecycleBin()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        var post = await CreatePost(client, "待删除", "delete-me");
        var postId = post.GetProperty("id").GetGuid();

        var deleteResponse = await client.DeleteAsync($"/api/v1/admin/posts/{postId}");
        var posts = await client.GetFromJsonAsync<JsonElement>("/api/v1/admin/posts");
        var trash = await client.GetFromJsonAsync<JsonElement>("/api/v1/admin/recycle-bin?type=Post");

        deleteResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        posts.GetProperty("items").EnumerateArray().Should().NotContain(item => item.GetProperty("id").GetGuid() == postId);
        trash.GetProperty("items").EnumerateArray().Should().ContainSingle(item =>
            item.GetProperty("id").GetGuid() == postId &&
            item.GetProperty("type").GetString() == "Post" &&
            item.GetProperty("title").GetString() == "待删除");
    }

    [Fact]
    public async Task RestorePost_ReturnsItToAdminList()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        var post = await CreatePost(client, "可恢复", "restore-me");
        var postId = post.GetProperty("id").GetGuid();
        await client.DeleteAsync($"/api/v1/admin/posts/{postId}");

        var restoreResponse = await client.PostAsync($"/api/v1/admin/recycle-bin/posts/{postId}/restore", null);
        var posts = await client.GetFromJsonAsync<JsonElement>("/api/v1/admin/posts");

        restoreResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        posts.GetProperty("items").EnumerateArray().Should().ContainSingle(item => item.GetProperty("id").GetGuid() == postId);
    }

    [Fact]
    public async Task DeletedCategory_AppearsInRecycleBinAndCanBeRestored()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        var category = await CreateCategory(client, "回收分类", "recycle-category");
        var categoryId = category.GetProperty("id").GetGuid();

        var deleteResponse = await client.DeleteAsync($"/api/v1/admin/categories/{categoryId}");
        var trash = await client.GetFromJsonAsync<JsonElement>("/api/v1/admin/recycle-bin?type=Category");
        var restoreResponse = await client.PostAsync($"/api/v1/admin/recycle-bin/categories/{categoryId}/restore", null);
        var categories = await client.GetFromJsonAsync<JsonElement>("/api/v1/admin/categories");

        deleteResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        trash.GetProperty("items").EnumerateArray().Should().ContainSingle(item =>
            item.GetProperty("id").GetGuid() == categoryId &&
            item.GetProperty("type").GetString() == "Category" &&
            item.GetProperty("title").GetString() == "回收分类");
        restoreResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        categories.GetProperty("items").EnumerateArray().Should().ContainSingle(item => item.GetProperty("id").GetGuid() == categoryId);
    }

    [Fact]
    public async Task DeletedTag_AppearsInRecycleBinAndCanBeRestoredWithoutRelations()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        var tag = await CreateTag(client, "回收标签", "recycle-tag");
        var tagId = tag.GetProperty("id").GetGuid();
        var post = await CreatePost(client, "带标签文章", "tagged-post", tagId);
        var postId = post.GetProperty("id").GetGuid();

        var deleteResponse = await client.DeleteAsync($"/api/v1/admin/tags/{tagId}");
        var trash = await client.GetFromJsonAsync<JsonElement>("/api/v1/admin/recycle-bin?type=Tag");
        var restoreResponse = await client.PostAsync($"/api/v1/admin/recycle-bin/tags/{tagId}/restore", null);
        var tags = await client.GetFromJsonAsync<JsonElement>("/api/v1/admin/tags");
        var posts = await client.GetFromJsonAsync<JsonElement>($"/api/v1/admin/posts?keyword=带标签文章");

        deleteResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        trash.GetProperty("items").EnumerateArray().Should().ContainSingle(item =>
            item.GetProperty("id").GetGuid() == tagId &&
            item.GetProperty("type").GetString() == "Tag" &&
            item.GetProperty("title").GetString() == "回收标签");
        restoreResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        tags.GetProperty("items").EnumerateArray().Should().ContainSingle(item => item.GetProperty("id").GetGuid() == tagId);
        posts.GetProperty("items").EnumerateArray().Single(item => item.GetProperty("id").GetGuid() == postId)
            .GetProperty("tags").EnumerateArray().Should().BeEmpty();
    }

    [Fact]
    public async Task DeletedMedia_AppearsInRecycleBinAndCanBeRestored()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        var media = await UploadMedia(client, "cover.png");
        var mediaId = media.GetProperty("id").GetGuid();

        var deleteResponse = await client.DeleteAsync($"/api/v1/admin/media/{mediaId}");
        var trash = await client.GetFromJsonAsync<JsonElement>("/api/v1/admin/recycle-bin?type=Media");
        var restoreResponse = await client.PostAsync($"/api/v1/admin/recycle-bin/media/{mediaId}/restore", null);
        var mediaList = await client.GetFromJsonAsync<JsonElement>("/api/v1/admin/media");

        deleteResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        trash.GetProperty("items").EnumerateArray().Should().ContainSingle(item =>
            item.GetProperty("id").GetGuid() == mediaId &&
            item.GetProperty("type").GetString() == "Media" &&
            item.GetProperty("title").GetString() == "cover.png");
        restoreResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        mediaList.GetProperty("items").EnumerateArray().Should().ContainSingle(item => item.GetProperty("id").GetGuid() == mediaId);
    }

    [Fact]
    public async Task DeletedMediaRecycleBinItem_ReturnsReferenceStateAndCount()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        var media = await UploadMedia(client, "referenced-in-trash.png");
        var mediaId = media.GetProperty("id").GetGuid();
        await client.DeleteAsync($"/api/v1/admin/media/{mediaId}");

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Columns.Add(new Column
            {
                Title = "Recycle media reference",
                Slug = $"recycle-media-reference-{Guid.NewGuid():N}",
                Summary = "summary",
                Visibility = ContentVisibility.Public,
                CoverMediaId = mediaId,
                SortOrder = 1,
                CreatedAt = DateTimeOffset.UtcNow,
                UpdatedAt = DateTimeOffset.UtcNow
            });
            await db.SaveChangesAsync();
        }

        var trash = await client.GetFromJsonAsync<JsonElement>("/api/v1/admin/recycle-bin?type=Media");

        trash.GetProperty("items").EnumerateArray().Should().ContainSingle(item =>
            item.GetProperty("id").GetGuid() == mediaId &&
            item.GetProperty("type").GetString() == "Media" &&
            item.GetProperty("isReferenced").GetBoolean() &&
            item.GetProperty("referenceCount").GetInt32() == 1);
    }

    [Fact]
    public async Task PermanentlyDeletingPost_RemovesItFromRecycleBinAndPreventsRestore()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        var post = await CreatePost(client, "Hard delete post", "hard-delete-post");
        var postId = post.GetProperty("id").GetGuid();
        await client.DeleteAsync($"/api/v1/admin/posts/{postId}");

        var deleteResponse = await client.DeleteAsync($"/api/v1/admin/recycle-bin/posts/{postId}");
        var trash = await client.GetFromJsonAsync<JsonElement>("/api/v1/admin/recycle-bin?type=Post");
        var restoreResponse = await client.PostAsync($"/api/v1/admin/recycle-bin/posts/{postId}/restore", null);

        deleteResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        trash.GetProperty("items").EnumerateArray().Should().NotContain(item => item.GetProperty("id").GetGuid() == postId);
        restoreResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task PermanentlyDeletingActivePost_ReturnsNotFound()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        var post = await CreatePost(client, "Active post", "active-post");
        var postId = post.GetProperty("id").GetGuid();

        var deleteResponse = await client.DeleteAsync($"/api/v1/admin/recycle-bin/posts/{postId}");

        deleteResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task PermanentlyDeletingReferencedMedia_ReturnsConflict()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        var media = await UploadMedia(client, "referenced.png");
        var mediaId = media.GetProperty("id").GetGuid();
        var objectKey = media.GetProperty("objectKey").GetString();
        await client.DeleteAsync($"/api/v1/admin/media/{mediaId}");
        await client.PostAsJsonAsync("/api/v1/admin/posts", new
        {
            title = "References deleted media",
            slug = "references-deleted-media",
            summary = "summary",
            markdown = $"# Content\n\n![image](/media/{objectKey})",
            visibility = "Public",
            categoryId = (Guid?)null,
            tagIds = Array.Empty<Guid>()
        });

        var deleteResponse = await client.DeleteAsync($"/api/v1/admin/recycle-bin/media/{mediaId}");

        deleteResponse.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task PermanentlyDeletingMedia_RemovesOriginalAndThumbnailFiles()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        var media = await UploadMedia(client, "hard-delete-media.png");
        var mediaId = media.GetProperty("id").GetGuid();
        var publicUrl = media.GetProperty("publicUrl").GetString();
        var thumbnailUrl = media.GetProperty("thumbnailUrl").GetString();
        await client.DeleteAsync($"/api/v1/admin/media/{mediaId}");

        var beforeOriginal = await client.GetAsync(publicUrl);
        var beforeThumbnail = await client.GetAsync(thumbnailUrl);
        var deleteResponse = await client.DeleteAsync($"/api/v1/admin/recycle-bin/media/{mediaId}");
        var afterOriginal = await client.GetAsync(publicUrl);
        var afterThumbnail = await client.GetAsync(thumbnailUrl);

        beforeOriginal.StatusCode.Should().Be(HttpStatusCode.OK);
        beforeThumbnail.StatusCode.Should().Be(HttpStatusCode.OK);
        deleteResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        afterOriginal.StatusCode.Should().Be(HttpStatusCode.NotFound);
        afterThumbnail.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task BatchRestoringMedia_ReturnsItemsToMediaList()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        var first = await UploadMedia(client, "batch-restore-a.png");
        var second = await UploadMedia(client, "batch-restore-b.png");
        var firstId = first.GetProperty("id").GetGuid();
        var secondId = second.GetProperty("id").GetGuid();
        await client.DeleteAsync($"/api/v1/admin/media/{firstId}");
        await client.DeleteAsync($"/api/v1/admin/media/{secondId}");

        var restoreResponse = await client.PostAsJsonAsync(
            "/api/v1/admin/recycle-bin/media/batch/restore",
            new { ids = new[] { firstId, secondId } });
        restoreResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var payload = await restoreResponse.Content.ReadFromJsonAsync<JsonElement>();
        var mediaList = await client.GetFromJsonAsync<JsonElement>("/api/v1/admin/media");

        payload.GetProperty("affected").GetInt32().Should().Be(2);
        mediaList.GetProperty("items").EnumerateArray()
            .Select(item => item.GetProperty("id").GetGuid())
            .Should()
            .Contain(new[] { firstId, secondId });
    }

    [Fact]
    public async Task BatchPermanentlyDeletingMedia_RemovesFilesAndRecords()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        var first = await UploadMedia(client, "batch-hard-delete-a.png");
        var second = await UploadMedia(client, "batch-hard-delete-b.png");
        var firstId = first.GetProperty("id").GetGuid();
        var secondId = second.GetProperty("id").GetGuid();
        var firstPublicUrl = first.GetProperty("publicUrl").GetString();
        var firstThumbnailUrl = first.GetProperty("thumbnailUrl").GetString();
        await client.DeleteAsync($"/api/v1/admin/media/{firstId}");
        await client.DeleteAsync($"/api/v1/admin/media/{secondId}");

        var deleteResponse = await client.PostAsJsonAsync(
            "/api/v1/admin/recycle-bin/media/batch/delete",
            new { ids = new[] { firstId, secondId } });
        deleteResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var payload = await deleteResponse.Content.ReadFromJsonAsync<JsonElement>();
        var trash = await client.GetFromJsonAsync<JsonElement>("/api/v1/admin/recycle-bin?type=Media");
        var firstOriginal = await client.GetAsync(firstPublicUrl);
        var firstThumbnail = await client.GetAsync(firstThumbnailUrl);

        payload.GetProperty("affected").GetInt32().Should().Be(2);
        trash.GetProperty("items").EnumerateArray()
            .Should()
            .NotContain(item => item.GetProperty("id").GetGuid() == firstId || item.GetProperty("id").GetGuid() == secondId);
        firstOriginal.StatusCode.Should().Be(HttpStatusCode.NotFound);
        firstThumbnail.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    private static async Task<JsonElement> CreatePost(HttpClient client, string title, string slug)
    {
        return await CreatePost(client, title, slug, null);
    }

    private static async Task<JsonElement> CreatePost(HttpClient client, string title, string slug, Guid? tagId)
    {
        var response = await client.PostAsJsonAsync("/api/v1/admin/posts", new
        {
            title,
            slug,
            summary = "摘要",
            markdown = "# 内容",
            visibility = "Public",
            categoryId = (Guid?)null,
            tagIds = tagId is null ? Array.Empty<Guid>() : new[] { tagId.Value }
        });
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<JsonElement> CreateCategory(HttpClient client, string name, string slug)
    {
        var response = await client.PostAsJsonAsync("/api/v1/admin/categories", new { name, slug, sortOrder = 0 });
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<JsonElement> CreateTag(HttpClient client, string name, string slug)
    {
        var response = await client.PostAsJsonAsync("/api/v1/admin/tags", new { name, slug, kind = "Normal" });
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<JsonElement> UploadMedia(HttpClient client, string fileName)
    {
        using var content = new MultipartFormDataContent();
        content.Add(new ByteArrayContent([0x89, 0x50, 0x4E, 0x47]), "file", fileName);
        var response = await client.PostAsync("/api/v1/admin/media", content);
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
