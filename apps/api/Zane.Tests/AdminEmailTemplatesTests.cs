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
using Zane.Api.Email;
using Zane.Infrastructure.Persistence;
using Zane.Infrastructure.Seeding;

namespace Zane.Tests;

public sealed class AdminEmailTemplatesTests
{
    [Fact]
    public async Task AdminCanUpdateLoginCodeTemplateAndPublicAuthUsesIt()
    {
        var sentMessages = new List<EmailMessage>();
        await using var factory = CreateFactory(sentMessages);
        var admin = factory.CreateClient();
        await AuthenticateAdmin(factory, admin);

        var getResponse = await admin.GetAsync("/api/v1/admin/email-templates/reader_login_code");
        getResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var template = await getResponse.Content.ReadFromJsonAsync<JsonElement>();
        template.GetProperty("key").GetString().Should().Be("reader_login_code");
        template.GetProperty("htmlBody").GetString().Should().Contain("{{Code}}");
        template.GetProperty("textBody").GetString().Should().Contain("{{Code}}");

        var updateResponse = await admin.PutAsJsonAsync("/api/v1/admin/email-templates/reader_login_code", new
        {
            subject = "登录 {{Code}}",
            htmlBody = "<p>HTML {{Code}} {{SiteName}}</p>",
            textBody = "TEXT {{Code}} {{SiteName}}"
        });
        updateResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        var reader = factory.CreateClient();
        var codeResponse = await reader.PostAsJsonAsync("/api/v1/auth/email-codes", new { email = "reader@example.com", purpose = "Login" });
        codeResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        var code = await LatestPlainCode(factory, "reader@example.com", "Login");
        sentMessages.Should().ContainSingle();
        sentMessages[0].Subject.Should().Be($"登录 {code}");
        sentMessages[0].HtmlBody.Should().Be($"<p>HTML {code} Zane Site</p>");
        sentMessages[0].TextBody.Should().Be($"TEXT {code} Zane Site");
    }

    private static async Task<string> LatestPlainCode(WebApplicationFactory<Program> factory, string email, string purpose)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.EmailVerificationCodes
            .Where(code => code.Email == email && code.Purpose == purpose)
            .OrderByDescending(code => code.CreatedAt)
            .Select(code => code.PlainCodeForDevelopment)
            .FirstAsync() ?? throw new InvalidOperationException("Code not available in tests.");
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

    private static WebApplicationFactory<Program> CreateFactory(List<EmailMessage> sentMessages)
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
                    services.AddSingleton<IEmailSender>(new CapturingEmailSender(sentMessages));
                });
            });
    }

    private sealed class CapturingEmailSender(List<EmailMessage> messages) : IEmailSender
    {
        public Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
        {
            messages.Add(message);
            return Task.CompletedTask;
        }
    }
}
