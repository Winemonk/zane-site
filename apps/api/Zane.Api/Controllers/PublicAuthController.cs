using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Zane.Api.Auth;
using Zane.Api.Email;
using Zane.Domain.Users;
using Zane.Infrastructure.Persistence;

namespace Zane.Api.Controllers;

[ApiController]
[Route("api/v1/auth")]
public sealed partial class PublicAuthController : ControllerBase
{
    private const string LoginPurpose = "Login";
    private readonly AppDbContext db;
    private readonly JwtTokenService jwtTokens;
    private readonly IConfiguration configuration;
    private readonly IWebHostEnvironment environment;
    private readonly VerificationEmailService verificationEmails;
    private readonly RefreshTokenService refreshTokens;

    public PublicAuthController(
        AppDbContext db,
        JwtTokenService jwtTokens,
        IConfiguration configuration,
        IWebHostEnvironment environment,
        VerificationEmailService verificationEmails,
        RefreshTokenService refreshTokens)
    {
        this.db = db;
        this.jwtTokens = jwtTokens;
        this.configuration = configuration;
        this.environment = environment;
        this.verificationEmails = verificationEmails;
        this.refreshTokens = refreshTokens;
    }

    [HttpPost("email-codes")]
    public async Task<ActionResult<EmailCodeResponse>> RequestEmailCode(
        EmailCodeRequest request,
        CancellationToken cancellationToken)
    {
        var email = NormalizeEmail(request.Email);
        var purpose = NormalizePurpose(request.Purpose);
        if (email is null || purpose != LoginPurpose)
        {
            return BadRequest(new
            {
                code = "INVALID_EMAIL_CODE_REQUEST",
                message = "Email and supported purpose are required.",
                traceId = HttpContext.TraceIdentifier
            });
        }

        var now = DateTimeOffset.UtcNow;
        var activeCodes = await db.EmailVerificationCodes
            .Where(code =>
                code.Email == email &&
                code.Purpose == purpose &&
                code.UsedAt == null &&
                code.InvalidatedAt == null)
            .ToListAsync(cancellationToken);

        foreach (var activeCode in activeCodes)
        {
            activeCode.InvalidatedAt = now;
        }

        var plainCode = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
        var verificationCode = new EmailVerificationCode
        {
            Email = email,
            Purpose = purpose,
            CodeHash = HashCode(email, purpose, plainCode),
            PlainCodeForDevelopment = environment.IsDevelopment() ? plainCode : null,
            CreatedAt = now,
            ExpiresAt = now.AddMinutes(10)
        };

        db.EmailVerificationCodes.Add(verificationCode);
        await db.SaveChangesAsync(cancellationToken);
        await verificationEmails.SendLoginCodeAsync(email, plainCode, verificationCode.ExpiresAt, cancellationToken);

        return new EmailCodeResponse(true, verificationCode.ExpiresAt, verificationCode.PlainCodeForDevelopment);
    }

    [HttpPost("email-login")]
    public async Task<ActionResult<ReaderLoginResponse>> LoginWithEmailCode(
        EmailCodeLoginRequest request,
        CancellationToken cancellationToken)
    {
        var email = NormalizeEmail(request.Email);
        var code = request.Code.Trim();
        if (email is null || code.Length != 6)
        {
            return Unauthorized(new
            {
                code = "INVALID_CODE",
                message = "Invalid or expired verification code.",
                traceId = HttpContext.TraceIdentifier
            });
        }

        var now = DateTimeOffset.UtcNow;
        var codeHash = HashCode(email, LoginPurpose, code);
        var verificationCode = await db.EmailVerificationCodes
            .Where(item =>
                item.Email == email &&
                item.Purpose == LoginPurpose &&
                item.CodeHash == codeHash &&
                item.UsedAt == null &&
                item.InvalidatedAt == null &&
                item.ExpiresAt >= now)
            .OrderByDescending(item => item.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

        if (verificationCode is null)
        {
            return Unauthorized(new
            {
                code = "INVALID_CODE",
                message = "Invalid or expired verification code.",
                traceId = HttpContext.TraceIdentifier
            });
        }

        var user = await db.Users.FirstOrDefaultAsync(
            item => item.Email == email && (item.Status == UserStatus.Active || item.Status == UserStatus.Banned),
            cancellationToken);

        if (user is { Status: UserStatus.Banned })
        {
            verificationCode.UsedAt = now;
            await db.SaveChangesAsync(cancellationToken);
            return Ok(new
            {
                accountRestricted = true,
                user = new ReaderUserResponse(user.Id, user.Email ?? email, user.Nickname, user.Role.ToString(), user.Status.ToString())
            });
        }

        if (user is null)
        {
            user = new User
            {
                Email = email,
                Nickname = await CreateUniqueNickname(email, cancellationToken),
                Role = UserRole.Reader,
                Status = UserStatus.Active,
                CreatedAt = now,
                UpdatedAt = now
            };
            db.Users.Add(user);
        }

        verificationCode.UsedAt = now;
        user.UpdatedAt = now;

        var (refreshToken, plainRefreshToken) = refreshTokens.Create(user.Id);
        db.RefreshTokens.Add(refreshToken);
        await db.SaveChangesAsync(cancellationToken);
        Response.Cookies.Append(
            RefreshTokenService.CookieName,
            plainRefreshToken,
            refreshTokens.CreateCookieOptions(refreshToken.ExpiresAt));

        var accessToken = jwtTokens.CreateAccessToken(user);
        return new ReaderLoginResponse(
            accessToken,
            new ReaderUserResponse(user.Id, user.Email ?? email, user.Nickname, user.Role.ToString(), user.Status.ToString()));
    }

    [HttpPost("refresh")]
    public async Task<ActionResult<ReaderLoginResponse>> Refresh(CancellationToken cancellationToken)
    {
        if (!Request.Cookies.TryGetValue(RefreshTokenService.CookieName, out var plainRefreshToken) ||
            string.IsNullOrWhiteSpace(plainRefreshToken))
        {
            return Unauthorized(new
            {
                code = "REFRESH_TOKEN_REQUIRED",
                message = "Refresh token is required.",
                traceId = HttpContext.TraceIdentifier
            });
        }

        var tokenHash = refreshTokens.Hash(plainRefreshToken);
        var now = DateTimeOffset.UtcNow;
        var refreshToken = await db.RefreshTokens
            .Include(item => item.User)
            .FirstOrDefaultAsync(
                item =>
                    item.TokenHash == tokenHash &&
                    item.RevokedAt == null &&
                    item.ExpiresAt >= now &&
                    item.User != null &&
                    item.User.Status == UserStatus.Active,
                cancellationToken);

        if (refreshToken?.User is null)
        {
            return Unauthorized(new
            {
                code = "INVALID_REFRESH_TOKEN",
                message = "Refresh token is invalid or expired.",
                traceId = HttpContext.TraceIdentifier
            });
        }

        var accessToken = jwtTokens.CreateAccessToken(refreshToken.User);
        return new ReaderLoginResponse(
            accessToken,
            new ReaderUserResponse(
                refreshToken.User.Id,
                refreshToken.User.Email ?? string.Empty,
                refreshToken.User.Nickname,
                refreshToken.User.Role.ToString(),
            refreshToken.User.Status.ToString()));
    }

    [HttpPost("logout")]
    public async Task<object> Logout(CancellationToken cancellationToken)
    {
        if (Request.Cookies.TryGetValue(RefreshTokenService.CookieName, out var plainRefreshToken) &&
            !string.IsNullOrWhiteSpace(plainRefreshToken))
        {
            var tokenHash = refreshTokens.Hash(plainRefreshToken);
            var refreshToken = await db.RefreshTokens.FirstOrDefaultAsync(
                item => item.TokenHash == tokenHash && item.RevokedAt == null,
                cancellationToken);
            if (refreshToken is not null)
            {
                refreshToken.RevokedAt = DateTimeOffset.UtcNow;
                await db.SaveChangesAsync(cancellationToken);
            }
        }

        Response.Cookies.Delete(
            RefreshTokenService.CookieName,
            new CookieOptions
            {
                Path = "/api/v1/auth",
                SameSite = SameSiteMode.Strict
            });

        return new { loggedOut = true };
    }

    private async Task<string> CreateUniqueNickname(string email, CancellationToken cancellationToken)
    {
        var localPart = email.Split('@')[0];
        var nickname = NicknameCharacters().Replace(localPart, "_").Trim('_');
        if (nickname.Length < 2)
        {
            nickname = "reader";
        }

        nickname = nickname[..Math.Min(nickname.Length, 20)];
        var candidate = nickname;
        var suffix = 1;
        while (await db.Users.AnyAsync(user => user.Nickname == candidate, cancellationToken))
        {
            var suffixText = suffix.ToString();
            candidate = $"{nickname[..Math.Min(nickname.Length, 20 - suffixText.Length)]}{suffixText}";
            suffix++;
        }

        return candidate;
    }

    private string HashCode(string email, string purpose, string code)
    {
        var salt = configuration["Security:VerificationCodeSalt"];
        if (string.IsNullOrWhiteSpace(salt))
        {
            salt = "zane-site-development-verification-code-salt";
        }

        var input = $"{salt}|{email}|{purpose}|{code}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(input)));
    }

    private static string? NormalizeEmail(string email)
    {
        var normalized = email.Trim().ToLowerInvariant();
        return normalized.Length <= 320 && EmailPattern().IsMatch(normalized) ? normalized : null;
    }

    private static string NormalizePurpose(string? purpose)
    {
        return string.IsNullOrWhiteSpace(purpose) ? LoginPurpose : purpose.Trim();
    }

    [GeneratedRegex("^[^@\\s]+@[^@\\s]+\\.[^@\\s]+$")]
    private static partial Regex EmailPattern();

    [GeneratedRegex("[^\\p{L}\\p{N}_]")]
    private static partial Regex NicknameCharacters();

    public sealed record EmailCodeRequest(string Email, string? Purpose);
    public sealed record EmailCodeResponse(bool Sent, DateTimeOffset ExpiresAt, string? DebugCode);
    public sealed record EmailCodeLoginRequest(string Email, string Code);
    public sealed record ReaderLoginResponse(string AccessToken, ReaderUserResponse User);
    public sealed record ReaderUserResponse(Guid Id, string Email, string Nickname, string Role, string Status);
}
