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

public sealed class AdminColumnsTests
{
    [Fact]
    public async Task CreateAndListColumn_ReturnsEditableMetadata()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        var response = await client.PostAsJsonAsync("/api/v1/admin/columns", new
        {
            title = ".NET 深入",
            slug = "dotnet-deep",
            summary = "系统整理 .NET 主题文章",
            visibility = "LoginRequired",
            coverMediaId = (Guid?)null,
            sortOrder = 10
        });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var created = await response.Content.ReadFromJsonAsync<JsonElement>();
        var list = await client.GetFromJsonAsync<JsonElement>("/api/v1/admin/columns");

        created.GetProperty("title").GetString().Should().Be(".NET 深入");
        created.GetProperty("visibility").GetString().Should().Be("LoginRequired");
        list.GetProperty("items").EnumerateArray().Should().ContainSingle(item =>
            item.GetProperty("id").GetGuid() == created.GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task CreateColumnWithDuplicateSlug_ReturnsConflict()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        await CreateColumn(client, "专栏 A", "same-slug");
        var response = await client.PostAsJsonAsync("/api/v1/admin/columns", new
        {
            title = "专栏 B",
            slug = "same-slug",
            summary = "summary",
            visibility = "Public",
            coverMediaId = (Guid?)null,
            sortOrder = 0
        });

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task DeletedColumn_AppearsInRecycleBinAndCanBeRestored()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        var column = await CreateColumn(client, "可恢复专栏", "restorable-column");
        var columnId = column.GetProperty("id").GetGuid();

        var deleteResponse = await client.DeleteAsync($"/api/v1/admin/columns/{columnId}");
        var trash = await client.GetFromJsonAsync<JsonElement>("/api/v1/admin/recycle-bin?type=Column");
        var restoreResponse = await client.PostAsync($"/api/v1/admin/recycle-bin/columns/{columnId}/restore", null);
        var columns = await client.GetFromJsonAsync<JsonElement>("/api/v1/admin/columns");

        deleteResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        trash.GetProperty("items").EnumerateArray().Should().ContainSingle(item =>
            item.GetProperty("id").GetGuid() == columnId &&
            item.GetProperty("type").GetString() == "Column" &&
            item.GetProperty("title").GetString() == "可恢复专栏");
        restoreResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        columns.GetProperty("items").EnumerateArray().Should().ContainSingle(item => item.GetProperty("id").GetGuid() == columnId);
    }

    private static async Task<JsonElement> CreateColumn(HttpClient client, string title, string slug)
    {
        var response = await client.PostAsJsonAsync("/api/v1/admin/columns", new
        {
            title,
            slug,
            summary = "summary",
            visibility = "Public",
            coverMediaId = (Guid?)null,
            sortOrder = 0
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
