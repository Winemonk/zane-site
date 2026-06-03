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

public sealed class PostUpdateTests
{
    [Fact]
    public async Task UpdatingPublishedPost_RegeneratesHtmlAndKeepsPublishedAt()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        var createResponse = await client.PostAsJsonAsync("/api/v1/admin/posts", new
        {
            title = "旧标题",
            slug = "old-title",
            summary = "旧摘要",
            markdown = "# 旧内容",
            categoryId = (Guid?)null,
            tagIds = Array.Empty<Guid>()
        });
        var created = await createResponse.Content.ReadFromJsonAsync<JsonElement>();
        var postId = created.GetProperty("id").GetGuid();
        var published = await client.PostAsync($"/api/v1/admin/posts/{postId}/publish", null);
        var publishedPayload = await published.Content.ReadFromJsonAsync<JsonElement>();
        var publishedAt = publishedPayload.GetProperty("publishedAt").GetDateTimeOffset();

        var updateResponse = await client.PutAsJsonAsync($"/api/v1/admin/posts/{postId}", new
        {
            title = "新标题",
            slug = "new-title",
            summary = "新摘要",
            markdown = "# 新内容\n\n<script>alert(1)</script>",
            categoryId = (Guid?)null,
            tagIds = Array.Empty<Guid>()
        });

        var updated = await updateResponse.Content.ReadFromJsonAsync<JsonElement>();

        updateResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        updated.GetProperty("title").GetString().Should().Be("新标题");
        updated.GetProperty("html").GetString().Should().Contain("&lt;script&gt;");
        updated.GetProperty("publishedAt").GetDateTimeOffset().Should().Be(publishedAt);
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
