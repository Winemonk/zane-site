using System.Security.Cryptography;
using System.Text;
using Zane.Domain.Users;

namespace Zane.Api.Auth;

public sealed class RefreshTokenService(IConfiguration configuration)
{
    public const string CookieName = "zane_refresh_token";

    public (RefreshToken RefreshToken, string PlainToken) Create(Guid userId)
    {
        var plainToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
        var now = DateTimeOffset.UtcNow;
        return (new RefreshToken
        {
            UserId = userId,
            TokenHash = Hash(plainToken),
            CreatedAt = now,
            ExpiresAt = now.AddDays(ReadExpiryDays())
        }, plainToken);
    }

    public string Hash(string plainToken)
    {
        var salt = configuration["Security:RefreshTokenSalt"];
        if (string.IsNullOrWhiteSpace(salt))
        {
            salt = "zane-site-development-refresh-token-salt";
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{salt}|{plainToken}")));
    }

    public CookieOptions CreateCookieOptions(DateTimeOffset expiresAt)
    {
        return new CookieOptions
        {
            HttpOnly = true,
            Secure = false,
            SameSite = SameSiteMode.Strict,
            Expires = expiresAt,
            Path = "/api/v1/auth"
        };
    }

    private int ReadExpiryDays()
    {
        return int.TryParse(configuration["Auth:RefreshTokenDays"], out var days) && days > 0 ? days : 30;
    }
}
