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

public sealed class SiteSettingsTests
{
    [Fact]
    public async Task AdminCanSaveSiteSettingsAndPublicEndpointReturnsMediaBackedValues()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);
        var (logo, ogImage) = await SeedMedia(factory);

        var saveResponse = await client.PutAsJsonAsync("/api/v1/admin/site-settings", new
        {
            siteName = "Zane Notes",
            siteDescription = "High quality .NET tutorials and essays.",
            logoMediaId = logo.Id,
            defaultOgMediaId = ogImage.Id,
            footerText = "System fonts, focused reading.",
            copyrightText = "Copyright wangcaixiaoqiang.com",
            socialLinks = new[]
            {
                new { name = "GitHub", iconType = "github", url = "https://github.com/example", sortOrder = 1 }
            }
        });
        saveResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        var publicResponse = await client.GetAsync("/api/v1/site/settings");
        publicResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var payload = await publicResponse.Content.ReadFromJsonAsync<JsonElement>();

        payload.GetProperty("siteName").GetString().Should().Be("Zane Notes");
        payload.GetProperty("siteDescription").GetString().Should().Contain(".NET");
        payload.GetProperty("logo").GetProperty("objectKey").GetString().Should().Be(logo.ObjectKey);
        payload.GetProperty("logo").GetProperty("publicUrl").GetString().Should().Be($"/media/{logo.ObjectKey}?v={logo.UpdatedAt.ToUnixTimeMilliseconds()}");
        payload.GetProperty("logo").GetProperty("thumbnailUrl").GetString().Should().Be($"/media/{logo.ObjectKey}?v={logo.UpdatedAt.ToUnixTimeMilliseconds()}");
        payload.GetProperty("logo").GetProperty("updatedAt").GetDateTimeOffset().Should().Be(logo.UpdatedAt);
        payload.GetProperty("defaultOgImage").GetProperty("objectKey").GetString().Should().Be(ogImage.ObjectKey);
        payload.GetProperty("defaultOgImage").GetProperty("publicUrl").GetString().Should().Be($"/media/{ogImage.ObjectKey}?v={ogImage.UpdatedAt.ToUnixTimeMilliseconds()}");
        payload.GetProperty("socialLinks").EnumerateArray().Should().ContainSingle();

        var auditResponse = await client.GetAsync("/api/v1/admin/audit-logs?objectType=SiteSettings&keyword=Zane%20Notes&page=1&pageSize=10");
        auditResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var auditPayload = await auditResponse.Content.ReadFromJsonAsync<JsonElement>();
        var auditItem = auditPayload.GetProperty("items").EnumerateArray().Should().ContainSingle().Subject;
        auditItem.GetProperty("actionType").GetString().Should().Be("SiteSettingsUpdated");
        auditItem.GetProperty("objectTitle").GetString().Should().Be("Zane Notes");

        var deleteLogoResponse = await client.DeleteAsync($"/api/v1/admin/media/{logo.Id}");
        deleteLogoResponse.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    private static async Task<(MediaAsset Logo, MediaAsset OgImage)> SeedMedia(WebApplicationFactory<Program> factory)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = DateTimeOffset.UtcNow;
        var logo = new MediaAsset
        {
            FileName = "logo.png",
            ObjectKey = "media/site/logo.png",
            ContentType = "image/png",
            SizeBytes = 1024,
            CreatedAt = now.AddMinutes(-10),
            UpdatedAt = now.AddMinutes(-5)
        };
        var ogImage = new MediaAsset
        {
            FileName = "og.webp",
            ObjectKey = "media/site/og.webp",
            ContentType = "image/webp",
            SizeBytes = 2048,
            CreatedAt = now.AddMinutes(-8),
            UpdatedAt = now.AddMinutes(-3)
        };
        db.MediaAssets.AddRange(logo, ogImage);
        await db.SaveChangesAsync();
        return (logo, ogImage);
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
