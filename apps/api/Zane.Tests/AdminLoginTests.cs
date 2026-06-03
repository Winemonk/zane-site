using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Zane.Infrastructure.Auth;
using Zane.Infrastructure.Persistence;
using Zane.Infrastructure.Seeding;

namespace Zane.Tests;

public sealed class AdminLoginTests
{
    [Fact]
    public async Task Login_WithValidAdminPassword_ReturnsAccessToken()
    {
        var databaseName = Guid.NewGuid().ToString();
        await using var factory = new WebApplicationFactory<Program>()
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

        using var scope = factory.Services.CreateScope();
        var seeder = scope.ServiceProvider.GetRequiredService<AdminSeeder>();
        await seeder.SeedAsync(new AdminSeedOptions("admin@example.com", "admin", "StrongPassword123!"));

        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync(
            "/api/v1/admin/auth/login",
            new { email = "admin@example.com", password = "StrongPassword123!" });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
        payload.GetProperty("accessToken").GetString().Should().NotBeNullOrWhiteSpace();
        payload.GetProperty("user").GetProperty("email").GetString().Should().Be("admin@example.com");
    }
}
