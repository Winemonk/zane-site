using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using Zane.Domain.Users;

namespace Zane.Api.Auth;

public sealed class JwtTokenService
{
    private const string OperationAccessScope = "AdminOperations";
    private readonly IConfiguration _configuration;

    public JwtTokenService(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    public string CreateAccessToken(User user)
    {
        return CreateToken(user, DateTime.UtcNow.AddMinutes(15), []);
    }

    public string CreateOperationAccessToken(User admin)
    {
        return CreateToken(
            admin,
            DateTime.UtcNow.AddMinutes(10),
            [new Claim("scope", OperationAccessScope)]);
    }

    public bool ValidateOperationAccessToken(string token, Guid adminId)
    {
        var signingKey = GetSigningKey();
        var validation = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = _configuration["Jwt:Issuer"] ?? "zane-site",
            ValidateAudience = true,
            ValidAudience = _configuration["Jwt:Audience"] ?? "zane-site",
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30)
        };

        try
        {
            var principal = new JwtSecurityTokenHandler().ValidateToken(token, validation, out _);
            var sub = principal.FindFirstValue(JwtRegisteredClaimNames.Sub) ??
                principal.FindFirstValue(ClaimTypes.NameIdentifier);
            var scope = principal.FindFirstValue("scope");
            var role = principal.FindFirstValue(ClaimTypes.Role);
            return Guid.TryParse(sub, out var tokenUserId) &&
                tokenUserId == adminId &&
                scope == OperationAccessScope &&
                role == UserRole.Admin.ToString();
        }
        catch
        {
            return false;
        }
    }

    private string CreateToken(User user, DateTime expiresAt, IEnumerable<Claim> extraClaims)
    {
        var signingKey = _configuration["Jwt:SigningKey"];
        if (string.IsNullOrWhiteSpace(signingKey))
        {
            signingKey = "zane-site-development-signing-key-change-before-production";
        }

        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new Claim(JwtRegisteredClaimNames.Email, user.Email ?? string.Empty),
            new Claim(ClaimTypes.Name, user.Nickname),
            new Claim(ClaimTypes.Role, user.Role.ToString())
        }.Concat(extraClaims);

        var credentials = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)),
            SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: _configuration["Jwt:Issuer"] ?? "zane-site",
            audience: _configuration["Jwt:Audience"] ?? "zane-site",
            claims: claims,
            expires: expiresAt,
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private string GetSigningKey()
    {
        var signingKey = _configuration["Jwt:SigningKey"];
        return string.IsNullOrWhiteSpace(signingKey)
            ? "zane-site-development-signing-key-change-before-production"
            : signingKey;
    }
}
