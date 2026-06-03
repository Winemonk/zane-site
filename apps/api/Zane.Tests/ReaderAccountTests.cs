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
using Zane.Domain.Content;
using Zane.Domain.Notifications;
using Zane.Domain.Users;
using Zane.Infrastructure.Persistence;
using Zane.Infrastructure.Seeding;

namespace Zane.Tests;

public sealed class ReaderAccountTests
{
    [Fact]
    public async Task EmailLogin_SetsHttpOnlyRefreshCookieAndRefreshEndpointIssuesNewAccessToken()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();

        var login = await LoginReader(factory, client, "reader-refresh@example.com");

        login.Headers.TryGetValues("Set-Cookie", out var setCookies).Should().BeTrue();
        var refreshCookie = setCookies!.Single(cookie => cookie.StartsWith("zane_refresh_token=", StringComparison.Ordinal));
        var normalizedRefreshCookie = refreshCookie.ToLowerInvariant();
        normalizedRefreshCookie.Should().Contain("httponly");
        normalizedRefreshCookie.Should().Contain("samesite=strict");

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var user = await db.Users.SingleAsync(user => user.Email == "reader-refresh@example.com");
            var token = await db.RefreshTokens.SingleAsync(item => item.UserId == user.Id);
            token.TokenHash.Should().NotBeNullOrWhiteSpace();
            token.ExpiresAt.Should().BeAfter(DateTimeOffset.UtcNow.AddDays(20));
            token.RevokedAt.Should().BeNull();
        }

        var refreshClient = factory.CreateClient();
        refreshClient.DefaultRequestHeaders.Add("Cookie", refreshCookie.Split(';')[0]);
        var refresh = await refreshClient.PostAsync("/api/v1/auth/refresh", null);
        refresh.StatusCode.Should().Be(HttpStatusCode.OK);

        var refreshPayload = await refresh.Content.ReadFromJsonAsync<JsonElement>();
        refreshPayload.GetProperty("accessToken").GetString().Should().NotBeNullOrWhiteSpace();

        refreshClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            refreshPayload.GetProperty("accessToken").GetString());
        var me = await refreshClient.GetAsync("/api/v1/me");
        me.StatusCode.Should().Be(HttpStatusCode.OK);
        var mePayload = await me.Content.ReadFromJsonAsync<JsonElement>();
        mePayload.GetProperty("profile").GetProperty("email").GetString().Should().Be("reader-refresh@example.com");
    }

    [Fact]
    public async Task Me_ReturnsAndUpdatesNotificationPreferences()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        var login = await LoginReader(factory, client, "reader-prefs@example.com");
        var loginPayload = await login.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            loginPayload.GetProperty("accessToken").GetString());

        var me = await client.GetFromJsonAsync<JsonElement>("/api/v1/me");
        me.GetProperty("notificationPreferences").GetProperty("commentApprovedEmail").GetBoolean().Should().BeTrue();
        me.GetProperty("notificationPreferences").GetProperty("commentRepliedEmail").GetBoolean().Should().BeTrue();

        var update = await client.PutAsJsonAsync("/api/v1/me/notification-preferences", new
        {
            commentApprovedEmail = false,
            commentRepliedEmail = true,
            scheduledPostPublishedEmail = false
        });
        update.StatusCode.Should().Be(HttpStatusCode.OK);

        var updated = await update.Content.ReadFromJsonAsync<JsonElement>();
        updated.GetProperty("commentApprovedEmail").GetBoolean().Should().BeFalse();
        updated.GetProperty("commentRepliedEmail").GetBoolean().Should().BeTrue();
        updated.GetProperty("scheduledPostPublishedEmail").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task ReaderCanUploadCustomAvatar()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        var login = await LoginReader(factory, client, "reader-avatar@example.com");
        var loginPayload = await login.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            loginPayload.GetProperty("accessToken").GetString());

        using var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(CreatePng()), "file", "avatar.png");

        var upload = await client.PostAsync("/api/v1/me/avatar", form);

        upload.StatusCode.Should().Be(HttpStatusCode.OK);
        var avatar = await upload.Content.ReadFromJsonAsync<JsonElement>();
        avatar.GetProperty("fileName").GetString().Should().Be("avatar.png");
        avatar.GetProperty("publicUrl").GetString().Should().StartWith("/media/");
        avatar.GetProperty("thumbnailUrl").GetString().Should().StartWith("/media/");

        var me = await client.GetFromJsonAsync<JsonElement>("/api/v1/me");
        me.GetProperty("profile").GetProperty("avatar").GetProperty("id").GetGuid()
            .Should().Be(avatar.GetProperty("id").GetGuid());
        me.GetProperty("profile").GetProperty("avatar").GetProperty("publicUrl").GetString()
            .Should().Be(avatar.GetProperty("publicUrl").GetString());
    }

    [Fact]
    public async Task ReaderCanUpdateNickname()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        var login = await LoginReader(factory, client, "reader-profile@example.com");
        var loginPayload = await login.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            loginPayload.GetProperty("accessToken").GetString());

        var update = await client.PutAsJsonAsync("/api/v1/me/profile", new
        {
            nickname = "新昵称_123"
        });

        update.StatusCode.Should().Be(HttpStatusCode.OK);
        var updated = await update.Content.ReadFromJsonAsync<JsonElement>();
        updated.GetProperty("nickname").GetString().Should().Be("新昵称_123");

        var me = await client.GetFromJsonAsync<JsonElement>("/api/v1/me");
        me.GetProperty("profile").GetProperty("nickname").GetString().Should().Be("新昵称_123");
    }

    [Fact]
    public async Task ProfileUpdateRejectsInvalidAndDuplicateNickname()
    {
        await using var factory = CreateFactory();
        var firstClient = factory.CreateClient();
        var secondClient = factory.CreateClient();
        var firstLogin = await LoginReader(factory, firstClient, "reader-profile-first@example.com");
        var secondLogin = await LoginReader(factory, secondClient, "reader-profile-second@example.com");
        var firstPayload = await firstLogin.Content.ReadFromJsonAsync<JsonElement>();
        var secondPayload = await secondLogin.Content.ReadFromJsonAsync<JsonElement>();
        firstClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            firstPayload.GetProperty("accessToken").GetString());
        secondClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            secondPayload.GetProperty("accessToken").GetString());

        var invalid = await firstClient.PutAsJsonAsync("/api/v1/me/profile", new
        {
            nickname = "x!"
        });
        invalid.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var invalidPayload = await invalid.Content.ReadFromJsonAsync<JsonElement>();
        invalidPayload.GetProperty("details").GetProperty("fields").GetProperty("nickname").GetString()
            .Should().Contain("2-20");

        var firstUpdate = await firstClient.PutAsJsonAsync("/api/v1/me/profile", new
        {
            nickname = "唯一昵称_1"
        });
        firstUpdate.StatusCode.Should().Be(HttpStatusCode.OK);

        var duplicate = await secondClient.PutAsJsonAsync("/api/v1/me/profile", new
        {
            nickname = "唯一昵称_1"
        });
        duplicate.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var duplicatePayload = await duplicate.Content.ReadFromJsonAsync<JsonElement>();
        duplicatePayload.GetProperty("code").GetString().Should().Be("NICKNAME_TAKEN");
    }

    [Fact]
    public async Task BannedReaderCannotUpdateProfile()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        var login = await LoginReader(factory, client, "reader-profile-banned@example.com");
        var loginPayload = await login.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            loginPayload.GetProperty("accessToken").GetString());

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var user = await db.Users.SingleAsync(user => user.Email == "reader-profile-banned@example.com");
            user.Status = UserStatus.Banned;
            await db.SaveChangesAsync();
        }

        var update = await client.PutAsJsonAsync("/api/v1/me/profile", new
        {
            nickname = "封禁后不可改"
        });

        update.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ReaderCanDeleteAccountAndKeepCommentsAnonymized()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();
        var login = await LoginReader(factory, client, "reader-delete@example.com");
        var refreshCookie = login.Headers.GetValues("Set-Cookie")
            .Single(cookie => cookie.StartsWith("zane_refresh_token=", StringComparison.Ordinal));
        var loginPayload = await login.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            loginPayload.GetProperty("accessToken").GetString());
        client.DefaultRequestHeaders.Add("Cookie", refreshCookie.Split(';')[0]);

        Guid postId;
        Guid userId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var user = await db.Users.SingleAsync(user => user.Email == "reader-delete@example.com");
            userId = user.Id;
            var post = new Post
            {
                Title = "Deleted account article",
                Slug = $"deleted-account-{Guid.NewGuid():N}",
                Summary = "Summary",
                Markdown = "# Body",
                Html = "<h1>Body</h1>",
                Status = PostStatus.Published,
                Visibility = ContentVisibility.Public,
                PublishedAt = DateTimeOffset.UtcNow,
                LikeCount = 1,
                FavoriteCount = 1
            };
            db.Posts.Add(post);
            db.Comments.Add(new Comment
            {
                Post = post,
                AuthorUserId = user.Id,
                AuthorDisplayName = user.Nickname,
                Markdown = "A comment that should stay.",
                Html = "<p>A comment that should stay.</p>",
                Status = CommentStatus.Approved
            });
            db.PostLikes.Add(new PostLike { UserId = user.Id, Post = post });
            db.PostFavorites.Add(new PostFavorite { UserId = user.Id, Post = post });
            db.NotificationEvents.Add(new NotificationEvent
            {
                RecipientUserId = user.Id,
                Type = NotificationEventType.CommentApproved,
                Title = "Approved",
                Message = "Your comment was approved.",
                TargetType = "Post",
                TargetUrl = "/home/blog/deleted-account"
            });
            await db.SaveChangesAsync();
            postId = post.Id;
        }

        var delete = await client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, "/api/v1/me/account")
        {
            Content = JsonContent.Create(new { confirm = "DELETE" })
        });

        delete.StatusCode.Should().Be(HttpStatusCode.OK);
        var deletePayload = await delete.Content.ReadFromJsonAsync<JsonElement>();
        deletePayload.GetProperty("deleted").GetBoolean().Should().BeTrue();
        delete.Headers.GetValues("Set-Cookie").Should().Contain(cookie => cookie.StartsWith("zane_refresh_token=;", StringComparison.Ordinal));

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var user = await db.Users.SingleAsync(user => user.Id == userId);
            user.Status.Should().Be(UserStatus.Deleted);
            user.Email.Should().BeNull();
            user.DeletedEmailHash.Should().NotBeNullOrWhiteSpace();
            user.PasswordHash.Should().BeNull();
            user.AvatarMediaId.Should().BeNull();
            user.DeletedAt.Should().NotBeNull();

            (await db.NotificationEvents.CountAsync(item => item.RecipientUserId == userId)).Should().Be(0);
            (await db.RefreshTokens.CountAsync(item => item.UserId == userId && item.RevokedAt == null)).Should().Be(0);
            (await db.PostLikes.CountAsync(item => item.UserId == userId)).Should().Be(0);
            (await db.PostFavorites.CountAsync(item => item.UserId == userId)).Should().Be(0);
            var post = await db.Posts.SingleAsync(item => item.Id == postId);
            post.LikeCount.Should().Be(0);
            post.FavoriteCount.Should().Be(0);
            var comment = await db.Comments.SingleAsync(item => item.AuthorUserId == userId);
            comment.AuthorDisplayName.Should().Be("已注销用户");
            comment.DeletedAt.Should().BeNull();
        }

        client.DefaultRequestHeaders.Remove("Cookie");
        var me = await client.GetAsync("/api/v1/me");
        me.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task EditingApprovedCommentKeepsPublicVersionUntilPendingVersionIsApproved()
    {
        await using var factory = CreateFactory();
        var reader = factory.CreateClient();
        var login = await LoginReader(factory, reader, "reader-comment-edit@example.com");
        var loginPayload = await login.Content.ReadFromJsonAsync<JsonElement>();
        reader.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            loginPayload.GetProperty("accessToken").GetString());

        Guid postId;
        Guid commentId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var user = await db.Users.SingleAsync(user => user.Email == "reader-comment-edit@example.com");
            var post = new Post
            {
                Title = "Comment edit article",
                Slug = $"comment-edit-{Guid.NewGuid():N}",
                Summary = "Summary",
                Markdown = "# Body",
                Html = "<h1>Body</h1>",
                Status = PostStatus.Published,
                Visibility = ContentVisibility.Public,
                PublishedAt = DateTimeOffset.UtcNow
            };
            var comment = new Comment
            {
                Post = post,
                AuthorUserId = user.Id,
                AuthorDisplayName = user.Nickname,
                Markdown = "Original approved comment.",
                Html = "<p>Original approved comment.</p>",
                Status = CommentStatus.Approved
            };
            db.Posts.Add(post);
            db.Comments.Add(comment);
            await db.SaveChangesAsync();
            postId = post.Id;
            commentId = comment.Id;
        }

        var update = await reader.PutAsJsonAsync($"/api/v1/me/comments/{commentId}", new
        {
            markdown = "Edited comment pending review."
        });

        update.StatusCode.Should().Be(HttpStatusCode.OK);
        var updatePayload = await update.Content.ReadFromJsonAsync<JsonElement>();
        updatePayload.GetProperty("status").GetString().Should().Be("Approved");
        updatePayload.GetProperty("pendingStatus").GetString().Should().Be("Pending");
        updatePayload.GetProperty("html").GetString().Should().Contain("Original approved");
        updatePayload.GetProperty("pendingHtml").GetString().Should().Contain("Edited comment");

        var anonymous = factory.CreateClient();
        var publicBeforeApproval = await anonymous.GetFromJsonAsync<JsonElement>($"/api/v1/posts/{postId}/comments");
        publicBeforeApproval.GetProperty("items")[0].GetProperty("html").GetString().Should().Contain("Original approved");

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var comment = await db.Comments.SingleAsync(item => item.Id == commentId);
            comment.Status.Should().Be(CommentStatus.Approved);
            comment.Markdown.Should().Be("Original approved comment.");
            comment.PendingMarkdown.Should().Be("Edited comment pending review.");
            comment.PendingStatus.Should().Be(CommentStatus.Pending);
        }

        var admin = factory.CreateClient();
        await AuthenticateAdmin(factory, admin);
        var approve = await admin.PostAsync($"/api/v1/admin/comments/{commentId}/approve", null);
        approve.StatusCode.Should().Be(HttpStatusCode.OK);

        var publicAfterApproval = await anonymous.GetFromJsonAsync<JsonElement>($"/api/v1/posts/{postId}/comments");
        publicAfterApproval.GetProperty("items")[0].GetProperty("html").GetString().Should().Contain("Edited comment");

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var comment = await db.Comments.SingleAsync(item => item.Id == commentId);
            comment.Markdown.Should().Be("Edited comment pending review.");
            comment.PendingMarkdown.Should().BeNull();
            comment.PendingStatus.Should().BeNull();
        }
    }

    [Fact]
    public async Task Logout_RevokesRefreshTokenAndPreventsRefresh()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();

        var login = await LoginReader(factory, client, "reader-logout@example.com");
        var refreshCookie = login.Headers.GetValues("Set-Cookie").Single(cookie => cookie.StartsWith("zane_refresh_token=", StringComparison.Ordinal));
        client.DefaultRequestHeaders.Add("Cookie", refreshCookie.Split(';')[0]);

        var logout = await client.PostAsync("/api/v1/auth/logout", null);
        logout.StatusCode.Should().Be(HttpStatusCode.OK);
        logout.Headers.GetValues("Set-Cookie").Should().Contain(cookie => cookie.StartsWith("zane_refresh_token=;", StringComparison.Ordinal));

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            (await db.RefreshTokens.SingleAsync()).RevokedAt.Should().NotBeNull();
        }

        var refresh = await client.PostAsync("/api/v1/auth/refresh", null);
        refresh.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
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
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            payload.GetProperty("accessToken").GetString());
    }

    private static byte[] CreatePng()
    {
        return Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAFgwJ/lE6j4wAAAABJRU5ErkJggg==");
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
