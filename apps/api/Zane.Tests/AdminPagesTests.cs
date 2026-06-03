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

public sealed class AdminPagesTests
{
    [Fact]
    public async Task AdminCanSaveAboutPageAndPublicEndpointReturnsSafeHtmlWithoutMarkdown()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        var saveResponse = await client.PutAsJsonAsync("/api/v1/admin/pages/about", new
        {
            title = "关于我",
            markdown = "# 关于\n\n<script>alert(1)</script>\n\n我写 **.NET** 和思考随笔。"
        });
        var adminResponse = await client.GetAsync("/api/v1/admin/pages/about");
        var publicResponse = await client.GetAsync("/api/v1/pages/about");

        saveResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        adminResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        publicResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        var adminPage = await adminResponse.Content.ReadFromJsonAsync<JsonElement>();
        adminPage.GetProperty("title").GetString().Should().Be("关于我");
        adminPage.GetProperty("markdown").GetString().Should().Contain("思考随笔");
        adminPage.GetProperty("html").GetString().Should().Contain("&lt;script&gt;");

        var publicPage = await publicResponse.Content.ReadFromJsonAsync<JsonElement>();
        publicPage.GetProperty("key").GetString().Should().Be("about");
        publicPage.GetProperty("title").GetString().Should().Be("关于我");
        publicPage.GetProperty("html").GetString().Should().Contain("<strong>.NET</strong>");
        publicPage.TryGetProperty("markdown", out _).Should().BeFalse();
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
