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

public sealed class PublicCommentsTests
{
    [Fact]
    public async Task PublicPostComments_ReturnsApprovedTreeOldestFirstAndHidesPendingFromOthers()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        var category = await CreateCategory(client);
        var post = await CreateAndPublishPost(client, "Commented article", "commented-article", category);
        var postId = post.GetProperty("id").GetGuid();

        await SeedComments(factory, postId);

        client.DefaultRequestHeaders.Authorization = null;
        var response = await client.GetAsync($"/api/v1/posts/{postId}/comments");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
        var items = payload.GetProperty("items").EnumerateArray().ToArray();
        items.Should().HaveCount(2);
        items[0].GetProperty("html").GetString().Should().Contain("First approved");
        items[0].GetProperty("status").GetString().Should().Be("Approved");
        items[0].GetProperty("replies").EnumerateArray().Single().GetProperty("html").GetString().Should().Contain("Reply approved");
        items[1].GetProperty("html").GetString().Should().Contain("Second approved");
        items.Select(item => item.GetProperty("html").GetString()).Should().NotContain(value => value!.Contains("Pending"));
    }

    [Fact]
    public async Task AuthenticatedCommentSubmission_ReturnsPendingAndVisibleOnlyToAuthor()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        await AuthenticateAdmin(factory, client);

        var category = await CreateCategory(client);
        var post = await CreateAndPublishPost(client, "Pending comment article", "pending-comment-article", category);
        var postId = post.GetProperty("id").GetGuid();

        var createResponse = await client.PostAsJsonAsync($"/api/v1/posts/{postId}/comments", new
        {
            markdown = "New **comment**",
            parentId = (Guid?)null
        });

        createResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var created = await createResponse.Content.ReadFromJsonAsync<JsonElement>();
        created.GetProperty("status").GetString().Should().Be("Pending");
        created.GetProperty("html").GetString().Should().Contain("<strong>comment</strong>");
        created.TryGetProperty("markdown", out _).Should().BeFalse();

        var anonymous = factory.CreateClient();
        var anonymousList = await anonymous.GetFromJsonAsync<JsonElement>($"/api/v1/posts/{postId}/comments");
        anonymousList.GetProperty("items").EnumerateArray().Should().BeEmpty();

        var authorList = await client.GetFromJsonAsync<JsonElement>($"/api/v1/posts/{postId}/comments");
        var authorItems = authorList.GetProperty("items").EnumerateArray().ToArray();
        authorItems.Should().ContainSingle();
        authorItems[0].GetProperty("status").GetString().Should().Be("Pending");
    }

    private static async Task SeedComments(WebApplicationFactory<Program> factory, Guid postId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var userId = await db.Users.Select(user => user.Id).FirstAsync();
        var now = DateTimeOffset.UtcNow;
        var first = new Comment
        {
            PostId = postId,
            AuthorUserId = userId,
            AuthorDisplayName = "admin",
            Markdown = "First approved",
            Html = "<p>First approved</p>",
            Status = CommentStatus.Approved,
            CreatedAt = now
        };
        var reply = new Comment
        {
            PostId = postId,
            Parent = first,
            AuthorUserId = userId,
            AuthorDisplayName = "admin",
            Markdown = "Reply approved",
            Html = "<p>Reply approved</p>",
            Status = CommentStatus.Approved,
            CreatedAt = now.AddSeconds(1)
        };
        var second = new Comment
        {
            PostId = postId,
            AuthorUserId = userId,
            AuthorDisplayName = "admin",
            Markdown = "Second approved",
            Html = "<p>Second approved</p>",
            Status = CommentStatus.Approved,
            CreatedAt = now.AddSeconds(2)
        };
        var pending = new Comment
        {
            PostId = postId,
            AuthorUserId = userId,
            AuthorDisplayName = "admin",
            Markdown = "Pending hidden",
            Html = "<p>Pending hidden</p>",
            Status = CommentStatus.Pending,
            CreatedAt = now.AddSeconds(3)
        };

        db.AddRange(first, reply, second, pending);
        await db.SaveChangesAsync();
    }

    private static async Task<JsonElement> CreateCategory(HttpClient client)
    {
        var response = await client.PostAsJsonAsync("/api/v1/admin/categories", new
        {
            name = "Comments",
            slug = $"comments-{Guid.NewGuid():N}",
            sortOrder = 1
        });
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<JsonElement> CreateAndPublishPost(
        HttpClient client,
        string title,
        string slug,
        JsonElement category)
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
