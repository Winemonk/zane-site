using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Zane.Api.Auditing;
using Zane.Api.Auth;
using Zane.Api.Email;
using Zane.Domain.Users;
using Zane.Infrastructure.Auth;
using Zane.Infrastructure.Persistence;

namespace Zane.Api.Controllers;

[ApiController]
[Route("api/v1/admin/auth")]
public sealed class AdminAuthController : ControllerBase
{
    private const string OperationAccessPurpose = "AdminOperationAccess";
    private readonly AppDbContext _db;
    private readonly PasswordHashingService _passwordHashing;
    private readonly JwtTokenService _jwtTokens;
    private readonly VerificationEmailService _verificationEmails;
    private readonly IConfiguration _configuration;
    private readonly IWebHostEnvironment _environment;

    public AdminAuthController(
        AppDbContext db,
        PasswordHashingService passwordHashing,
        JwtTokenService jwtTokens,
        VerificationEmailService verificationEmails,
        IConfiguration configuration,
        IWebHostEnvironment environment)
    {
        _db = db;
        _passwordHashing = passwordHashing;
        _jwtTokens = jwtTokens;
        _verificationEmails = verificationEmails;
        _configuration = configuration;
        _environment = environment;
    }

    [HttpPost("login")]
    public async Task<ActionResult<AdminLoginResponse>> Login(AdminLoginRequest request, CancellationToken cancellationToken)
    {
        var admin = await _db.Users.SingleOrDefaultAsync(
            user => user.Email == request.Email
                && user.Role == UserRole.Admin
                && user.Status == UserStatus.Active,
            cancellationToken);

        if (admin?.PasswordHash is null || !_passwordHashing.Verify(request.Password, admin.PasswordHash))
        {
            _db.AuditLogs.Add(AdminAudit.Create(
                null,
                request.Email,
                "AdminLoginFailed",
                "AdminAuth",
                null,
                request.Email,
                "Admin login failed."));
            await _db.SaveChangesAsync(cancellationToken);
            return Unauthorized(new
            {
                code = "INVALID_CREDENTIALS",
                message = "邮箱或密码不正确",
                traceId = HttpContext.TraceIdentifier
            });
        }

        _db.AuditLogs.Add(AdminAudit.Create(
            admin.Id,
            admin.Nickname,
            "AdminLoginSucceeded",
            "AdminAuth",
            admin.Id,
            admin.Nickname,
            "Admin login succeeded."));
        await _db.SaveChangesAsync(cancellationToken);

        var accessToken = _jwtTokens.CreateAccessToken(admin);
        return Ok(new AdminLoginResponse(
            accessToken,
            new AdminUserResponse(admin.Id, admin.Email ?? string.Empty, admin.Nickname)));
    }

    [Authorize(Roles = "Admin")]
    [HttpPost("operation-codes")]
    public async Task<ActionResult<AdminOperationCodeResponse>> RequestOperationCode(CancellationToken cancellationToken)
    {
        var admin = await GetCurrentAdmin(cancellationToken);
        if (admin?.Email is null)
        {
            return Unauthorized();
        }

        var now = DateTimeOffset.UtcNow;
        var activeCodes = await _db.EmailVerificationCodes
            .Where(code =>
                code.Email == admin.Email &&
                code.Purpose == OperationAccessPurpose &&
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
            Email = admin.Email,
            Purpose = OperationAccessPurpose,
            CodeHash = HashVerificationCode(admin.Email, OperationAccessPurpose, plainCode),
            PlainCodeForDevelopment = _environment.IsDevelopment() ? plainCode : null,
            CreatedAt = now,
            ExpiresAt = now.AddMinutes(10)
        };

        _db.EmailVerificationCodes.Add(verificationCode);
        _db.AuditLogs.Add(AdminAudit.Create(
            admin.Id,
            admin.Nickname,
            "AdminOperationCodeRequested",
            "AdminAuth",
            admin.Id,
            admin.Nickname,
            "Admin requested operation verification code."));
        await _db.SaveChangesAsync(cancellationToken);
        await _verificationEmails.SendAdminOperationCodeAsync(
            admin.Email,
            plainCode,
            verificationCode.ExpiresAt,
            cancellationToken);

        return new AdminOperationCodeResponse(true, verificationCode.ExpiresAt, verificationCode.PlainCodeForDevelopment);
    }

    [Authorize(Roles = "Admin")]
    [HttpPost("operation-access")]
    public async Task<ActionResult<AdminOperationAccessResponse>> CreateOperationAccess(
        AdminOperationAccessRequest request,
        CancellationToken cancellationToken)
    {
        var admin = await GetCurrentAdmin(cancellationToken);
        var code = request.Code?.Trim();
        if (admin?.Email is null || code is null || code.Length != 6)
        {
            return Unauthorized(new
            {
                code = "INVALID_OPERATION_CODE",
                message = "Invalid or expired operation verification code.",
                traceId = HttpContext.TraceIdentifier
            });
        }

        var now = DateTimeOffset.UtcNow;
        var codeHash = HashVerificationCode(admin.Email, OperationAccessPurpose, code);
        var verificationCode = await _db.EmailVerificationCodes
            .Where(item =>
                item.Email == admin.Email &&
                item.Purpose == OperationAccessPurpose &&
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
                code = "INVALID_OPERATION_CODE",
                message = "Invalid or expired operation verification code.",
                traceId = HttpContext.TraceIdentifier
            });
        }

        verificationCode.UsedAt = now;
        _db.AuditLogs.Add(AdminAudit.Create(
            admin.Id,
            admin.Nickname,
            "AdminOperationAccessGranted",
            "AdminAuth",
            admin.Id,
            admin.Nickname,
            "Admin operation access verification succeeded."));
        await _db.SaveChangesAsync(cancellationToken);

        return new AdminOperationAccessResponse(
            _jwtTokens.CreateOperationAccessToken(admin),
            now.AddMinutes(10));
    }

    private async Task<User?> GetCurrentAdmin(CancellationToken cancellationToken)
    {
        var rawUserId = User.FindFirstValue(JwtRegisteredClaimNames.Sub) ??
            User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(rawUserId, out var userId))
        {
            return null;
        }

        return await _db.Users.FirstOrDefaultAsync(
            user => user.Id == userId && user.Role == UserRole.Admin && user.Status == UserStatus.Active,
            cancellationToken);
    }

    private string HashVerificationCode(string email, string purpose, string code)
    {
        var salt = _configuration["Security:VerificationCodeSalt"];
        if (string.IsNullOrWhiteSpace(salt))
        {
            salt = "zane-site-development-verification-code-salt";
        }

        var input = $"{salt}|{email}|{purpose}|{code}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(input)));
    }
}

public sealed record AdminLoginRequest(string Email, string Password);

public sealed record AdminLoginResponse(string AccessToken, AdminUserResponse User);

public sealed record AdminUserResponse(Guid Id, string Email, string Nickname);
public sealed record AdminOperationCodeResponse(bool Sent, DateTimeOffset ExpiresAt, string? DebugCode);
public sealed record AdminOperationAccessRequest(string? Code);
public sealed record AdminOperationAccessResponse(string OperationAccessToken, DateTimeOffset ExpiresAt);
