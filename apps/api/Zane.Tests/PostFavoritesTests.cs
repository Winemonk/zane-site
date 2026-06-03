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

public sealed class PostFavoritesTests
{
    [Fact]
    public async Task Reader_CanFavoriteAndUnfavoritePublishedPost()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);
        var category = await CreateCategory(client);
        var post = await CreateAndPublishPost(client, "Favorite article", "favorite-article", category);
        var postId = post.GetProperty("id").GetGuid();

        var login = await LoginReader(factory, client, "favorite-reader@example.com");
        var loginPayload = await login.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            loginPayload.GetProperty("accessToken").GetString());

        var before = await client.GetFromJsonAsync<JsonElement>("/api/v1/posts/favorite-article");
        before.GetProperty("favorited").GetBoolean().Should().BeFalse();
        before.GetProperty("favoriteCount").GetInt32().Should().Be(0);

        var favorite = await client.PostAsync($"/api/v1/posts/{postId}/favorite", null);
        favorite.StatusCode.Should().Be(HttpStatusCode.OK);
        var favoritePayload = await favorite.Content.ReadFromJsonAsync<JsonElement>();
        favoritePayload.GetProperty("favorited").GetBoolean().Should().BeTrue();
        favoritePayload.GetProperty("favoriteCount").GetInt32().Should().Be(1);

        var repeated = await client.PostAsync($"/api/v1/posts/{postId}/favorite", null);
        repeated.StatusCode.Should().Be(HttpStatusCode.OK);
        var repeatedPayload = await repeated.Content.ReadFromJsonAsync<JsonElement>();
        repeatedPayload.GetProperty("favorited").GetBoolean().Should().BeTrue();
        repeatedPayload.GetProperty("favoriteCount").GetInt32().Should().Be(1);

        var after = await client.GetFromJsonAsync<JsonElement>("/api/v1/posts/favorite-article");
        after.GetProperty("favorited").GetBoolean().Should().BeTrue();
        after.GetProperty("favoriteCount").GetInt32().Should().Be(1);

        var unfavorite = await client.DeleteAsync($"/api/v1/posts/{postId}/favorite");
        unfavorite.StatusCode.Should().Be(HttpStatusCode.OK);
        var unfavoritePayload = await unfavorite.Content.ReadFromJsonAsync<JsonElement>();
        unfavoritePayload.GetProperty("favorited").GetBoolean().Should().BeFalse();
        unfavoritePayload.GetProperty("favoriteCount").GetInt32().Should().Be(0);
    }

    [Fact]
    public async Task ReaderFavorites_ReturnsFavoritedPublishedPosts()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);
        var category = await CreateCategory(client);
        var post = await CreateAndPublishPost(client, "Saved article", "saved-article", category);
        var postId = post.GetProperty("id").GetGuid();

        var login = await LoginReader(factory, client, "favorites-list@example.com");
        var loginPayload = await login.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            loginPayload.GetProperty("accessToken").GetString());

        await client.PostAsync($"/api/v1/posts/{postId}/favorite", null);

        var favorites = await client.GetFromJsonAsync<JsonElement>("/api/v1/me/favorites");
        var items = favorites.GetProperty("items").EnumerateArray().ToArray();
        items.Should().ContainSingle();
        items[0].GetProperty("postId").GetGuid().Should().Be(postId);
        items[0].GetProperty("title").GetString().Should().Be("Saved article");
        items[0].GetProperty("slug").GetString().Should().Be("saved-article");

        await client.DeleteAsync($"/api/v1/posts/{postId}/favorite");

        var emptyFavorites = await client.GetFromJsonAsync<JsonElement>("/api/v1/me/favorites");
        emptyFavorites.GetProperty("items").EnumerateArray().Should().BeEmpty();
    }

    private static async Task<JsonElement> CreateCategory(HttpClient client)
    {
        var response = await client.PostAsJsonAsync("/api/v1/admin/categories", new
        {
            name = "Favorites",
            slug = $"favorites-{Guid.NewGuid():N}",
            sortOrder = 1
        });
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<JsonElement> CreateAndPublishPost(HttpClient client, string title, string slug, JsonElement category)
    {
        var response = await client.PostAsJsonAsync("/api/v1/admin/posts", new
        {
            title,
            slug,
            summary = $"{title} summary",
            markdown = $"# {title}\n\nBody content.",
            visibility = "Public",
            categoryId = category.GetProperty("id").GetGuid(),
            tagIds = Array.Empty<Guid>()
        });
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var post = await response.Content.ReadFromJsonAsync<JsonElement>();
        var publishResponse = await client.PostAsync($"/api/v1/admin/posts/{post.GetProperty("id").GetGuid()}/publish", null);
        publishResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        return await publishResponse.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<HttpResponseMessage> LoginReader(WebApplicationFactory<Program> factory, HttpClient client, string email)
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
        return login;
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
                    services.AddSingleton<IEmailSender, NoopEmailSender>();
                });
            });
    }

    private sealed class NoopEmailSender : IEmailSender
    {
        public Task SendAsync(EmailMessage message, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
