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

public sealed class ContentManagementTests
{
    [Fact]
    public async Task PublishedPost_DetailReturnsSafeHtmlWithoutMarkdown()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        var categoryResponse = await client.PostAsJsonAsync("/api/v1/admin/categories", new
        {
            name = "技术教程",
            slug = "tech-tutorials",
            sortOrder = 10
        });
        var category = await categoryResponse.Content.ReadFromJsonAsync<JsonElement>();

        var tagResponse = await client.PostAsJsonAsync("/api/v1/admin/tags", new
        {
            name = ".NET",
            slug = "dotnet",
            kind = "TechStack"
        });
        var tag = await tagResponse.Content.ReadFromJsonAsync<JsonElement>();

        var postResponse = await client.PostAsJsonAsync("/api/v1/admin/posts", new
        {
            title = ".NET 10 入门",
            slug = "dotnet-10-start",
            summary = "一篇入门教程",
            markdown = "# 标题\n\n<script>alert(1)</script>\n\n```csharp\nConsole.WriteLine(\"hi\");\n```",
            categoryId = category.GetProperty("id").GetGuid(),
            tagIds = new[] { tag.GetProperty("id").GetGuid() }
        });
        var post = await postResponse.Content.ReadFromJsonAsync<JsonElement>();

        var publishResponse = await client.PostAsync($"/api/v1/admin/posts/{post.GetProperty("id").GetGuid()}/publish", null);

        var publicResponse = await client.GetAsync("/api/v1/posts");
        var publicPayload = await publicResponse.Content.ReadFromJsonAsync<JsonElement>();
        var item = publicPayload.GetProperty("items")[0];

        publishResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        publicResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        item.GetProperty("title").GetString().Should().Be(".NET 10 入门");
        item.TryGetProperty("markdown", out _).Should().BeFalse();
        item.TryGetProperty("html", out _).Should().BeFalse();
        item.GetProperty("tags")[0].GetProperty("kind").GetString().Should().Be("TechStack");

        var detailResponse = await client.GetAsync("/api/v1/posts/dotnet-10-start");
        var detail = await detailResponse.Content.ReadFromJsonAsync<JsonElement>();

        detailResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        detail.GetProperty("html").GetString().Should().Contain("&lt;script&gt;");
        detail.GetProperty("html").GetString().Should().Contain("language-csharp");
        detail.TryGetProperty("markdown", out _).Should().BeFalse();
    }

    [Fact]
    public async Task CreatingCategoryWithDuplicateSlug_ReturnsConflict()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        await client.PostAsJsonAsync("/api/v1/admin/categories", new
        {
            name = "技术教程",
            slug = "tech",
            sortOrder = 1
        });

        var duplicateResponse = await client.PostAsJsonAsync("/api/v1/admin/categories", new
        {
            name = "另一分类",
            slug = "tech",
            sortOrder = 2
        });

        duplicateResponse.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task MediaUpload_AcceptsSupportedImagesAndRejectsTooLargeFiles()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        using var validContent = new MultipartFormDataContent();
        validContent.Add(new ByteArrayContent([0x89, 0x50, 0x4E, 0x47]), "file", "cover.png");

        var validResponse = await client.PostAsync("/api/v1/admin/media", validContent);
        var validPayload = await validResponse.Content.ReadFromJsonAsync<JsonElement>();

        using var tooLargeContent = new MultipartFormDataContent();
        tooLargeContent.Add(new ByteArrayContent(new byte[10 * 1024 * 1024 + 1]), "file", "big.png");

        var tooLargeResponse = await client.PostAsync("/api/v1/admin/media", tooLargeContent);

        validResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        validPayload.GetProperty("contentType").GetString().Should().Be("image/png");
        tooLargeResponse.StatusCode.Should().Be(HttpStatusCode.BadRequest);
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
}
