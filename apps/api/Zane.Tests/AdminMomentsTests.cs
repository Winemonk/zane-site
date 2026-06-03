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

public sealed class AdminMomentsTests
{
    [Fact]
    public async Task CreateAndListMoment_ReturnsPublishedContent()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        var response = await client.PostAsJsonAsync("/api/v1/admin/moments", new
        {
            markdown = "A short **moment** with [link](https://example.com).",
            isPinned = true,
            imageMediaId = (Guid?)null
        });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var created = await response.Content.ReadFromJsonAsync<JsonElement>();
        var list = await client.GetFromJsonAsync<JsonElement>("/api/v1/admin/moments");

        created.GetProperty("markdown").GetString().Should().Contain("moment");
        created.GetProperty("html").GetString().Should().Contain("<strong>moment</strong>");
        created.GetProperty("isPinned").GetBoolean().Should().BeTrue();
        created.GetProperty("publishedAt").GetDateTimeOffset().Should().BeCloseTo(DateTimeOffset.UtcNow, TimeSpan.FromMinutes(1));
        list.GetProperty("items").EnumerateArray().Should().ContainSingle(item =>
            item.GetProperty("id").GetGuid() == created.GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task UpdateMoment_ReRendersHtmlAndPinnedState()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);
        var moment = await CreateMoment(client, "First body", true);

        var response = await client.PutAsJsonAsync($"/api/v1/admin/moments/{moment.GetProperty("id").GetGuid()}", new
        {
            markdown = "Updated *body*",
            isPinned = false,
            imageMediaId = (Guid?)null
        });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var updated = await response.Content.ReadFromJsonAsync<JsonElement>();
        updated.GetProperty("html").GetString().Should().Contain("<em>body</em>");
        updated.GetProperty("isPinned").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task DeletedMoment_AppearsInRecycleBinAndCanBeRestored()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);
        var moment = await CreateMoment(client, "Restorable moment", false);
        var momentId = moment.GetProperty("id").GetGuid();

        var deleteResponse = await client.DeleteAsync($"/api/v1/admin/moments/{momentId}");
        var trash = await client.GetFromJsonAsync<JsonElement>("/api/v1/admin/recycle-bin?type=Moment");
        var restoreResponse = await client.PostAsync($"/api/v1/admin/recycle-bin/moments/{momentId}/restore", null);
        var moments = await client.GetFromJsonAsync<JsonElement>("/api/v1/admin/moments");

        deleteResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        trash.GetProperty("items").EnumerateArray().Should().ContainSingle(item =>
            item.GetProperty("id").GetGuid() == momentId &&
            item.GetProperty("type").GetString() == "Moment");
        restoreResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        moments.GetProperty("items").EnumerateArray().Should().ContainSingle(item => item.GetProperty("id").GetGuid() == momentId);
    }

    private static async Task<JsonElement> CreateMoment(HttpClient client, string markdown, bool isPinned)
    {
        var response = await client.PostAsJsonAsync("/api/v1/admin/moments", new
        {
            markdown,
            isPinned,
            imageMediaId = (Guid?)null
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
