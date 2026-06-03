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

public sealed class AdminAuthorizationTests
{
    [Fact]
    public async Task AdminContentEndpoints_RequireAuthenticatedAdmin()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();

        var anonymous = await client.PostAsJsonAsync("/api/v1/admin/categories", new
        {
            name = "未授权",
            slug = "unauthorized",
            sortOrder = 0
        });

        anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        await SeedAdmin(factory);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await Login(client));

        var authorized = await client.PostAsJsonAsync("/api/v1/admin/categories", new
        {
            name = "已授权",
            slug = "authorized",
            sortOrder = 0
        });

        authorized.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    private static async Task SeedAdmin(WebApplicationFactory<Program> factory)
    {
        using var scope = factory.Services.CreateScope();
        var seeder = scope.ServiceProvider.GetRequiredService<AdminSeeder>();
        await seeder.SeedAsync(new AdminSeedOptions("admin@example.com", "admin", "StrongPassword123!"));
    }

    private static async Task<string> Login(HttpClient client)
    {
        var response = await client.PostAsJsonAsync(
            "/api/v1/admin/auth/login",
            new { email = "admin@example.com", password = "StrongPassword123!" });
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
        return payload.GetProperty("accessToken").GetString()!;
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
