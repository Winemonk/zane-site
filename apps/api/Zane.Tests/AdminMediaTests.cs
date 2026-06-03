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
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Zane.Domain.Content;
using Zane.Infrastructure.Persistence;
using Zane.Infrastructure.Seeding;

namespace Zane.Tests;

public sealed class AdminMediaTests
{
    [Fact]
    public async Task AdminMediaBatchUpload_ReturnsPerFileSuccessAndFailureResults()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        using var content = new MultipartFormDataContent();
        content.Add(new ByteArrayContent([0x89, 0x50, 0x4E, 0x47]), "files", "first.png");
        content.Add(new ByteArrayContent([0x52, 0x49, 0x46, 0x46]), "files", "second.webp");
        content.Add(new ByteArrayContent([0x74, 0x78, 0x74]), "files", "notes.txt");

        var response = await client.PostAsync("/api/v1/admin/media/batch", content);
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();

        response.EnsureSuccessStatusCode();
        payload.GetProperty("items").EnumerateArray()
            .Should()
            .ContainSingle(item =>
                item.GetProperty("fileName").GetString() == "first.png" &&
                item.GetProperty("success").GetBoolean() &&
                item.GetProperty("media").GetProperty("id").GetGuid() != Guid.Empty);
        payload.GetProperty("items").EnumerateArray()
            .Should()
            .ContainSingle(item =>
                item.GetProperty("fileName").GetString() == "second.webp" &&
                item.GetProperty("success").GetBoolean() &&
                item.GetProperty("media").GetProperty("id").GetGuid() != Guid.Empty);
        payload.GetProperty("items").EnumerateArray()
            .Should()
            .ContainSingle(item =>
                item.GetProperty("fileName").GetString() == "notes.txt" &&
                !item.GetProperty("success").GetBoolean() &&
                item.GetProperty("code").GetString() == "UNSUPPORTED_MEDIA_TYPE");

        var mediaList = await client.GetFromJsonAsync<JsonElement>("/api/v1/admin/media");
        mediaList.GetProperty("items").EnumerateArray()
            .Select(item => item.GetProperty("fileName").GetString())
            .Should()
            .Contain(new[] { "first.png", "second.webp" })
            .And.NotContain("notes.txt");
    }

    [Fact]
    public async Task AdminMediaUpload_ReturnsPublicAndThumbnailUrls()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        var media = await UploadMedia(client, "preview.png");
        var objectKey = media.GetProperty("objectKey").GetString();

        media.GetProperty("publicUrl").GetString().Should().StartWith($"/media/{objectKey}?v=");
        media.GetProperty("thumbnailUrl").GetString().Should().StartWith("/media/media/thumbs/");
        media.GetProperty("thumbnailUrl").GetString().Should().Contain("?v=");
        media.GetProperty("updatedAt").GetDateTimeOffset().Should().BeOnOrAfter(media.GetProperty("createdAt").GetDateTimeOffset());
    }

    [Fact]
    public async Task AdminMediaUpload_GeneratesReadableThumbnailFile()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        var media = await UploadMedia(client, "large.png", CreatePng(640, 360));
        var publicUrl = media.GetProperty("publicUrl").GetString();
        var thumbnailUrl = media.GetProperty("thumbnailUrl").GetString();

        thumbnailUrl.Should().NotBe(publicUrl);
        thumbnailUrl.Should().StartWith("/media/media/thumbs/");

        var thumbnailResponse = await client.GetAsync(thumbnailUrl);
        thumbnailResponse.EnsureSuccessStatusCode();
        var thumbnailBytes = await thumbnailResponse.Content.ReadAsByteArrayAsync();
        using var thumbnail = Image.Load(thumbnailBytes);

        thumbnail.Width.Should().BeLessThanOrEqualTo(320);
        thumbnail.Height.Should().BeLessThanOrEqualTo(320);
    }

    [Fact]
    public async Task AdminMediaReplace_KeepsIdentityAndObjectKeyWhileUpdatingStoredBytes()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        var original = await UploadMedia(client, "replace-original.png", CreatePng(80, 40, new Rgba32(40, 120, 220)));
        var mediaId = original.GetProperty("id").GetGuid();
        var objectKey = original.GetProperty("objectKey").GetString();
        var publicUrl = original.GetProperty("publicUrl").GetString();
        var originalUpdatedAt = original.GetProperty("updatedAt").GetDateTimeOffset();
        var originalBytes = await client.GetByteArrayAsync(publicUrl);

        await Task.Delay(10);
        using var content = new MultipartFormDataContent();
        content.Add(new ByteArrayContent(CreatePng(120, 60, new Rgba32(220, 80, 40))), "file", "replace-new.png");
        var response = await client.PutAsync($"/api/v1/admin/media/{mediaId}/file", content);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var replaced = await response.Content.ReadFromJsonAsync<JsonElement>();

        replaced.GetProperty("id").GetGuid().Should().Be(mediaId);
        replaced.GetProperty("objectKey").GetString().Should().Be(objectKey);
        replaced.GetProperty("fileName").GetString().Should().Be("replace-new.png");
        replaced.GetProperty("contentType").GetString().Should().Be("image/png");
        replaced.GetProperty("publicUrl").GetString().Should().StartWith($"/media/{objectKey}?v=");
        replaced.GetProperty("publicUrl").GetString().Should().NotBe(publicUrl);
        replaced.GetProperty("updatedAt").GetDateTimeOffset().Should().BeAfter(originalUpdatedAt);

        var replacedBytes = await client.GetByteArrayAsync(replaced.GetProperty("publicUrl").GetString());
        replacedBytes.Should().NotEqual(originalBytes);
        using var image = Image.Load(replacedBytes);
        image.Width.Should().Be(120);
        image.Height.Should().Be(60);
    }

    [Fact]
    public async Task AdminMediaList_FiltersByKeywordContentTypeAndReferenceState()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        var referenced = await UploadMedia(client, "article-cover.png");
        await UploadMedia(client, "loose-photo.webp");
        var referencedId = referenced.GetProperty("id").GetGuid();
        var objectKey = referenced.GetProperty("objectKey").GetString();
        await CreatePostReferencingMedia(client, objectKey!);

        var keywordPayload = await client.GetFromJsonAsync<JsonElement>("/api/v1/admin/media?keyword=cover");
        var webpPayload = await client.GetFromJsonAsync<JsonElement>("/api/v1/admin/media?contentType=image/webp");
        var referencedPayload = await client.GetFromJsonAsync<JsonElement>("/api/v1/admin/media?referenceState=Referenced");
        var unreferencedPayload = await client.GetFromJsonAsync<JsonElement>("/api/v1/admin/media?referenceState=Unreferenced");

        keywordPayload.GetProperty("items").EnumerateArray()
            .Should()
            .ContainSingle(item => item.GetProperty("id").GetGuid() == referencedId);
        webpPayload.GetProperty("items").EnumerateArray()
            .Should()
            .ContainSingle(item => item.GetProperty("contentType").GetString() == "image/webp");
        referencedPayload.GetProperty("items").EnumerateArray()
            .Should()
            .ContainSingle(item =>
                item.GetProperty("id").GetGuid() == referencedId &&
                item.GetProperty("isReferenced").GetBoolean() &&
                item.GetProperty("referenceCount").GetInt32() > 0);
        unreferencedPayload.GetProperty("items").EnumerateArray()
            .Should()
            .OnlyContain(item => !item.GetProperty("isReferenced").GetBoolean());
    }

    [Fact]
    public async Task RecycleBinMediaPermanentDelete_ReturnsConflictWhenReferencedOutsidePosts()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        var media = await UploadMedia(client, "recycle-referenced-column.png");
        var mediaId = media.GetProperty("id").GetGuid();
        var deleteResponse = await client.DeleteAsync($"/api/v1/admin/media/{mediaId}");
        deleteResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Columns.Add(new Column
            {
                Title = "Deleted media reference",
                Slug = $"deleted-media-reference-{Guid.NewGuid():N}",
                Summary = "summary",
                Visibility = ContentVisibility.Public,
                CoverMediaId = mediaId,
                SortOrder = 1,
                CreatedAt = DateTimeOffset.UtcNow,
                UpdatedAt = DateTimeOffset.UtcNow
            });
            await db.SaveChangesAsync();
        }

        var permanentDeleteResponse = await client.DeleteAsync($"/api/v1/admin/recycle-bin/media/{mediaId}");

        permanentDeleteResponse.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var payload = await permanentDeleteResponse.Content.ReadFromJsonAsync<JsonElement>();
        payload.GetProperty("code").GetString().Should().Be("MEDIA_IN_USE");
    }

    [Fact]
    public async Task AdminMediaBatchDelete_MovesUnreferencedItemsToRecycleBin()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        var first = await UploadMedia(client, "batch-soft-delete-a.png");
        var second = await UploadMedia(client, "batch-soft-delete-b.png");
        var firstId = first.GetProperty("id").GetGuid();
        var secondId = second.GetProperty("id").GetGuid();

        var deleteResponse = await client.PostAsJsonAsync(
            "/api/v1/admin/media/batch/delete",
            new { ids = new[] { firstId, secondId } });
        deleteResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var payload = await deleteResponse.Content.ReadFromJsonAsync<JsonElement>();
        var mediaList = await client.GetFromJsonAsync<JsonElement>("/api/v1/admin/media");
        var trash = await client.GetFromJsonAsync<JsonElement>("/api/v1/admin/recycle-bin?type=Media");

        payload.GetProperty("affected").GetInt32().Should().Be(2);
        mediaList.GetProperty("items").EnumerateArray()
            .Should()
            .NotContain(item => item.GetProperty("id").GetGuid() == firstId || item.GetProperty("id").GetGuid() == secondId);
        trash.GetProperty("items").EnumerateArray()
            .Select(item => item.GetProperty("id").GetGuid())
            .Should()
            .Contain(new[] { firstId, secondId });
    }

    [Fact]
    public async Task AdminMediaBatchDelete_ReturnsConflictWhenAnyItemIsReferenced()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        var referenced = await UploadMedia(client, "batch-soft-delete-referenced.png");
        var loose = await UploadMedia(client, "batch-soft-delete-loose.png");
        var referencedId = referenced.GetProperty("id").GetGuid();
        var looseId = loose.GetProperty("id").GetGuid();
        var objectKey = referenced.GetProperty("objectKey").GetString();
        await CreatePostReferencingMedia(client, objectKey!);

        var deleteResponse = await client.PostAsJsonAsync(
            "/api/v1/admin/media/batch/delete",
            new { ids = new[] { referencedId, looseId } });
        var mediaList = await client.GetFromJsonAsync<JsonElement>("/api/v1/admin/media");

        deleteResponse.StatusCode.Should().Be(HttpStatusCode.Conflict);
        mediaList.GetProperty("items").EnumerateArray()
            .Select(item => item.GetProperty("id").GetGuid())
            .Should()
            .Contain(new[] { referencedId, looseId });
    }

    [Fact]
    public async Task AdminMediaReferences_ReturnsReferenceSources()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        var media = await UploadMedia(client, "reference-sources.png");
        var mediaId = media.GetProperty("id").GetGuid();
        var objectKey = media.GetProperty("objectKey").GetString();
        await CreatePostReferencingMedia(client, objectKey!);
        await CreateColumnReferencingMedia(client, mediaId);
        await CreateMomentReferencingMedia(client, mediaId);
        await UpdateSiteSettingsReferencingMedia(client, mediaId);

        var response = await client.GetAsync($"/api/v1/admin/media/{mediaId}/references");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();

        var items = payload.GetProperty("items").EnumerateArray().ToArray();
        items.Should()
            .Contain(item =>
                item.GetProperty("type").GetString() == "Post" &&
                item.GetProperty("title").GetString() == "Media reference" &&
                item.GetProperty("location").GetString() == "Markdown" &&
                item.GetProperty("summary").GetString()!.Contains("Before image context", StringComparison.Ordinal))
            .And.Contain(item => item.GetProperty("type").GetString() == "Column" && item.GetProperty("title").GetString() == "Media column")
            .And.Contain(item => item.GetProperty("type").GetString() == "Moment" && item.GetProperty("title").GetString() == "Moment")
            .And.Contain(item => item.GetProperty("type").GetString() == "SiteSettings" && item.GetProperty("title").GetString() == "Logo");
    }

    private static async Task<JsonElement> UploadMedia(HttpClient client, string fileName)
    {
        return await UploadMedia(client, fileName, [0x89, 0x50, 0x4E, 0x47]);
    }

    private static async Task<JsonElement> UploadMedia(HttpClient client, string fileName, byte[] bytes)
    {
        using var content = new MultipartFormDataContent();
        content.Add(new ByteArrayContent(bytes), "file", fileName);
        var response = await client.PostAsync("/api/v1/admin/media", content);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static byte[] CreatePng(int width, int height)
    {
        return CreatePng(width, height, new Rgba32(40, 120, 220));
    }

    private static byte[] CreatePng(int width, int height, Rgba32 color)
    {
        using var image = new Image<Rgba32>(width, height, color);
        using var stream = new MemoryStream();
        image.SaveAsPng(stream);
        return stream.ToArray();
    }

    private static async Task CreatePostReferencingMedia(HttpClient client, string objectKey)
    {
        await client.PostAsJsonAsync("/api/v1/admin/posts", new
        {
            title = "Media reference",
            slug = $"media-reference-{Guid.NewGuid():N}",
            summary = "summary",
            markdown = $"# Content\n\nBefore image context explains where this picture is used.\n\n![image](/media/{objectKey})\n\nAfter image context.",
            visibility = "Public",
            categoryId = (Guid?)null,
            tagIds = Array.Empty<Guid>()
        });
    }

    private static async Task CreateColumnReferencingMedia(HttpClient client, Guid mediaId)
    {
        await client.PostAsJsonAsync("/api/v1/admin/columns", new
        {
            title = "Media column",
            slug = $"media-column-{Guid.NewGuid():N}",
            summary = "summary",
            visibility = "Public",
            coverMediaId = mediaId,
            sortOrder = 1
        });
    }

    private static async Task CreateMomentReferencingMedia(HttpClient client, Guid mediaId)
    {
        await client.PostAsJsonAsync("/api/v1/admin/moments", new
        {
            markdown = "Moment with image",
            isPinned = false,
            imageMediaId = mediaId
        });
    }

    private static async Task UpdateSiteSettingsReferencingMedia(HttpClient client, Guid mediaId)
    {
        await client.PutAsJsonAsync("/api/v1/admin/site-settings", new
        {
            siteName = "Zane Site",
            siteDescription = "A personal site",
            logoMediaId = mediaId,
            defaultOgMediaId = (Guid?)null,
            footerText = "",
            copyrightText = "",
            socialLinks = Array.Empty<object>()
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
