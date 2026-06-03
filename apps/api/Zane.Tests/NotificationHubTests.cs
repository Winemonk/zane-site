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
using Zane.Api.Email;
using Zane.Infrastructure.Persistence;

namespace Zane.Tests;

public sealed class NotificationHubTests
{
    [Fact]
    public async Task NotificationHubNegotiate_RequiresReaderTokenAndAcceptsAccessTokenQuery()
    {
        await using var factory = CreateFactory();

        var anonymous = factory.CreateClient();
        var anonymousNegotiate = await anonymous.PostAsync(
            "/api/hubs/notifications/negotiate?negotiateVersion=1",
            null);
        anonymousNegotiate.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var reader = factory.CreateClient();
        var accessToken = await AuthenticateReader(factory, reader, "hub-reader@example.com");
        var authenticatedNegotiate = await reader.PostAsync(
            $"/api/hubs/notifications/negotiate?negotiateVersion=1&access_token={accessToken}",
            null);

        authenticatedNegotiate.StatusCode.Should().Be(HttpStatusCode.OK);
        var payload = await authenticatedNegotiate.Content.ReadFromJsonAsync<JsonElement>();
        payload.TryGetProperty("availableTransports", out var transports).Should().BeTrue();
        transports.EnumerateArray().Should().NotBeEmpty();
    }

    private static async Task<string> AuthenticateReader(
        WebApplicationFactory<Program> factory,
        HttpClient client,
        string email)
    {
        var requestCode = await client.PostAsJsonAsync("/api/v1/auth/email-codes", new { email, purpose = "Login" });
        requestCode.StatusCode.Should().Be(HttpStatusCode.OK);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var code = await db.EmailVerificationCodes
            .Where(item => item.Email == email)
            .OrderByDescending(item => item.CreatedAt)
            .Select(item => item.PlainCodeForDevelopment)
            .FirstAsync();

        var login = await client.PostAsJsonAsync("/api/v1/auth/email-login", new { email, code });
        login.StatusCode.Should().Be(HttpStatusCode.OK);
        var payload = await login.Content.ReadFromJsonAsync<JsonElement>();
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
                    services.AddSingleton<IEmailSender, NoopEmailSender>();
                });
            });
    }

    private sealed class NoopEmailSender : IEmailSender
    {
        public Task SendAsync(EmailMessage message, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
