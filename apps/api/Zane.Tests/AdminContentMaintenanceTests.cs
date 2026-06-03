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

public sealed class AdminContentMaintenanceTests
{
    [Fact]
    public async Task DeletingCategoryWithPosts_ReturnsConflict()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        var category = await CreateCategory(client, "教程", "tutorials");
        await client.PostAsJsonAsync("/api/v1/admin/posts", new
        {
            title = "文章",
            slug = "post-with-category",
            summary = "摘要",
            markdown = "# 内容",
            categoryId = category.GetProperty("id").GetGuid(),
            tagIds = Array.Empty<Guid>()
        });

        var response = await client.DeleteAsync($"/api/v1/admin/categories/{category.GetProperty("id").GetGuid()}");

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task DeletingTag_RemovesPostRelationAndHidesTagFromLists()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        var tag = await CreateTag(client, ".NET", "dotnet");
        await client.PostAsJsonAsync("/api/v1/admin/posts", new
        {
            title = "文章",
            slug = "post-with-tag",
            summary = "摘要",
            markdown = "# 内容",
            categoryId = (Guid?)null,
            tagIds = new[] { tag.GetProperty("id").GetGuid() }
        });

        var deleteResponse = await client.DeleteAsync($"/api/v1/admin/tags/{tag.GetProperty("id").GetGuid()}");
        var postsResponse = await client.GetAsync("/api/v1/admin/posts");
        var posts = await postsResponse.Content.ReadFromJsonAsync<JsonElement>();
        var tagsResponse = await client.GetAsync("/api/v1/admin/tags");
        var tags = await tagsResponse.Content.ReadFromJsonAsync<JsonElement>();

        deleteResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        posts.GetProperty("items")[0].GetProperty("tags").GetArrayLength().Should().Be(0);
        tags.GetProperty("items").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task DeletingReferencedMedia_ReturnsConflict()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        using var content = new MultipartFormDataContent();
        content.Add(new ByteArrayContent([0x89, 0x50, 0x4E, 0x47]), "file", "cover.png");
        var mediaResponse = await client.PostAsync("/api/v1/admin/media", content);
        var media = await mediaResponse.Content.ReadFromJsonAsync<JsonElement>();
        var objectKey = media.GetProperty("objectKey").GetString();

        await client.PostAsJsonAsync("/api/v1/admin/posts", new
        {
            title = "文章",
            slug = "post-with-media",
            summary = "摘要",
            markdown = $"# 内容\n\n![cover](/media/{objectKey})",
            categoryId = (Guid?)null,
            tagIds = Array.Empty<Guid>()
        });

        var deleteResponse = await client.DeleteAsync($"/api/v1/admin/media/{media.GetProperty("id").GetGuid()}");

        deleteResponse.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task SettingPublishedPostToDraft_RemovesItFromPublicList()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        var createResponse = await client.PostAsJsonAsync("/api/v1/admin/posts", new
        {
            title = "文章",
            slug = "draft-again",
            summary = "摘要",
            markdown = "# 内容",
            categoryId = (Guid?)null,
            tagIds = Array.Empty<Guid>()
        });
        var created = await createResponse.Content.ReadFromJsonAsync<JsonElement>();
        var postId = created.GetProperty("id").GetGuid();
        await client.PostAsync($"/api/v1/admin/posts/{postId}/publish", null);

        var draftResponse = await client.PostAsync($"/api/v1/admin/posts/{postId}/draft", null);
        var publicResponse = await client.GetAsync("/api/v1/posts");
        var publicPosts = await publicResponse.Content.ReadFromJsonAsync<JsonElement>();

        draftResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        publicPosts.GetProperty("items").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task PostLifecycleActionsWriteAuditLogs()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        var createResponse = await client.PostAsJsonAsync("/api/v1/admin/posts", new
        {
            title = "Audit lifecycle post",
            slug = "audit-lifecycle-post",
            summary = "Audit summary",
            markdown = "# Audit content",
            categoryId = (Guid?)null,
            tagIds = Array.Empty<Guid>()
        });
        createResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var post = await createResponse.Content.ReadFromJsonAsync<JsonElement>();
        var postId = post.GetProperty("id").GetGuid();

        var scheduleResponse = await client.PostAsJsonAsync($"/api/v1/admin/posts/{postId}/schedule", new
        {
            publishAt = DateTimeOffset.UtcNow.AddHours(1)
        });
        var publishResponse = await client.PostAsync($"/api/v1/admin/posts/{postId}/publish", null);
        var draftResponse = await client.PostAsync($"/api/v1/admin/posts/{postId}/draft", null);
        var deleteResponse = await client.DeleteAsync($"/api/v1/admin/posts/{postId}");
        var restoreResponse = await client.PostAsync($"/api/v1/admin/recycle-bin/posts/{postId}/restore", null);
        var secondDeleteResponse = await client.DeleteAsync($"/api/v1/admin/posts/{postId}");
        var permanentDeleteResponse = await client.DeleteAsync($"/api/v1/admin/recycle-bin/posts/{postId}");

        scheduleResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        publishResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        draftResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        deleteResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        restoreResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        secondDeleteResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        permanentDeleteResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        var auditResponse = await client.GetAsync("/api/v1/admin/audit-logs?objectType=Post&keyword=Audit%20lifecycle%20post&page=1&pageSize=20");
        auditResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var auditPayload = await auditResponse.Content.ReadFromJsonAsync<JsonElement>();
        auditPayload.GetProperty("items")
            .EnumerateArray()
            .Select(item => item.GetProperty("actionType").GetString())
            .Should()
            .Contain([
                "PostScheduled",
                "PostPublished",
                "PostDrafted",
                "PostDeleted",
                "PostRestored",
                "PostPermanentlyDeleted"
            ]);
    }

    private static async Task<JsonElement> CreateCategory(HttpClient client, string name, string slug)
    {
        var response = await client.PostAsJsonAsync("/api/v1/admin/categories", new { name, slug, sortOrder = 0 });
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<JsonElement> CreateTag(HttpClient client, string name, string slug)
    {
        var response = await client.PostAsJsonAsync("/api/v1/admin/tags", new { name, slug, kind = "TechStack" });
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
