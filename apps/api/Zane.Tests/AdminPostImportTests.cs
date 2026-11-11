using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.IO.Compression;
using System.Text;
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

public sealed class AdminPostImportTests
{
    [Fact]
    public async Task AdminPostMarkdownBatchImport_CreatesDraftsAndReturnsPerFileFailures()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        await client.PostAsJsonAsync("/api/v1/admin/posts", new
        {
            title = "Existing import",
            slug = "already-exists",
            summary = "summary",
            markdown = "# Existing",
            visibility = "Public",
            categoryId = (Guid?)null,
            tagIds = Array.Empty<Guid>()
        });

        using var content = new MultipartFormDataContent();
        content.Add(MarkdownFile("# First Imported\n\nThis is the first imported article body."), "files", "first-imported.md");
        content.Add(MarkdownFile("No heading here, but it should still import."), "files", "no-heading.md");
        content.Add(MarkdownFile("# Duplicate\n\nThis one should fail."), "files", "already-exists.md");
        content.Add(new StringContent("plain text"), "files", "notes.txt");

        var response = await client.PostAsync("/api/v1/admin/posts/import/markdown/batch", content);
        response.EnsureSuccessStatusCode();
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
        payload.GetProperty("items").EnumerateArray()
            .Should()
            .ContainSingle(item =>
                item.GetProperty("fileName").GetString() == "first-imported.md" &&
                item.GetProperty("success").GetBoolean() &&
                item.GetProperty("post").GetProperty("title").GetString() == "First Imported" &&
                item.GetProperty("post").GetProperty("slug").GetString() == "first-imported" &&
                item.GetProperty("post").GetProperty("status").GetString() == "Draft");
        payload.GetProperty("items").EnumerateArray()
            .Should()
            .ContainSingle(item =>
                item.GetProperty("fileName").GetString() == "no-heading.md" &&
                item.GetProperty("success").GetBoolean() &&
                item.GetProperty("post").GetProperty("title").GetString() == "No Heading");
        payload.GetProperty("items").EnumerateArray()
            .Should()
            .ContainSingle(item =>
                item.GetProperty("fileName").GetString() == "already-exists.md" &&
                !item.GetProperty("success").GetBoolean() &&
                item.GetProperty("code").GetString() == "SLUG_EXISTS");
        payload.GetProperty("items").EnumerateArray()
            .Should()
            .ContainSingle(item =>
                item.GetProperty("fileName").GetString() == "notes.txt" &&
                !item.GetProperty("success").GetBoolean() &&
                item.GetProperty("code").GetString() == "UNSUPPORTED_FILE_TYPE");

        var list = await client.GetFromJsonAsync<JsonElement>("/api/v1/admin/posts?keyword=Imported");
        list.GetProperty("items").EnumerateArray()
            .Select(item => item.GetProperty("slug").GetString())
            .Should()
            .Contain("first-imported")
            .And.NotContain("already-exists.md");
    }

    [Fact]
    public async Task AdminPostMarkdownBatchImport_ImportsZipImagesAndRewritesRelativeMarkdownPaths()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        using var content = new MultipartFormDataContent();
        content.Add(ZipFile(new Dictionary<string, byte[]>
        {
            ["posts/zip-article.md"] = Encoding.UTF8.GetBytes("# Zip Article\n\nIntro text.\n\n![cover](images/cover.png)\n"),
            ["posts/images/cover.png"] = [0x89, 0x50, 0x4E, 0x47]
        }), "files", "bundle.zip");

        var response = await client.PostAsync("/api/v1/admin/posts/import/markdown/batch", content);
        response.EnsureSuccessStatusCode();
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
        var imported = payload.GetProperty("items").EnumerateArray().Single(item => item.GetProperty("success").GetBoolean());
        var post = imported.GetProperty("post");

        imported.GetProperty("fileName").GetString().Should().Be("bundle.zip/posts/zip-article.md");
        post.GetProperty("title").GetString().Should().Be("Zip Article");
        post.GetProperty("slug").GetString().Should().Be("zip-article");
        post.GetProperty("markdown").GetString().Should().Contain("](/media/media/");
        post.GetProperty("markdown").GetString().Should().NotContain("images/cover.png");

        var mediaList = await client.GetFromJsonAsync<JsonElement>("/api/v1/admin/media?keyword=cover.png");
        mediaList.GetProperty("items").EnumerateArray()
            .Should()
            .ContainSingle(item =>
                item.GetProperty("fileName").GetString() == "cover.png" &&
                item.GetProperty("contentType").GetString() == "image/png" &&
                item.GetProperty("isReferenced").GetBoolean());
    }

    [Fact]
    public async Task AdminPostMarkdownBatchImport_ZipMarkdownFailsWhenRelativeImageIsMissing()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        using var content = new MultipartFormDataContent();
        content.Add(ZipFile(new Dictionary<string, byte[]>
        {
            ["missing-image.md"] = Encoding.UTF8.GetBytes("# Missing Image\n\n![missing](assets/missing.png)\n")
        }), "files", "broken.zip");

        var response = await client.PostAsync("/api/v1/admin/posts/import/markdown/batch", content);
        response.EnsureSuccessStatusCode();
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();

        payload.GetProperty("items").EnumerateArray()
            .Should()
            .ContainSingle(item =>
                item.GetProperty("fileName").GetString() == "broken.zip/missing-image.md" &&
                !item.GetProperty("success").GetBoolean() &&
                item.GetProperty("code").GetString() == "IMAGE_NOT_FOUND");

        var list = await client.GetFromJsonAsync<JsonElement>("/api/v1/admin/posts?keyword=Missing");
        list.GetProperty("items").EnumerateArray().Should().BeEmpty();
    }

    private static ByteArrayContent MarkdownFile(string markdown)
    {
        var content = new ByteArrayContent(Encoding.UTF8.GetBytes(markdown));
        content.Headers.ContentType = new MediaTypeHeaderValue("text/markdown");
        return content;
    }

    private static ByteArrayContent ZipFile(IReadOnlyDictionary<string, byte[]> entries)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (path, bytes) in entries)
            {
                var entry = archive.CreateEntry(path);
                using var entryStream = entry.Open();
                entryStream.Write(bytes);
            }
        }

        var content = new ByteArrayContent(stream.ToArray());
        content.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
        return content;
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
