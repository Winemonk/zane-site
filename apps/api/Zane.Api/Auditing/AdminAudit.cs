using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Zane.Domain.Auditing;

namespace Zane.Api.Auditing;

public static class AdminAudit
{
    public static AuditLog FromClaims(
        ClaimsPrincipal user,
        string actionType,
        string objectType,
        Guid? objectId,
        string objectTitle,
        string summary)
    {
        var rawUserId = user.FindFirstValue(JwtRegisteredClaimNames.Sub) ??
            user.FindFirstValue(ClaimTypes.NameIdentifier);
        var actorId = Guid.TryParse(rawUserId, out var parsedId) ? parsedId : (Guid?)null;
        var actorName = user.FindFirstValue(ClaimTypes.Name) ??
            user.FindFirstValue(JwtRegisteredClaimNames.Email) ??
            "admin";

        return Create(actorId, actorName, actionType, objectType, objectId, objectTitle, summary);
    }

    public static AuditLog Create(
        Guid? actorUserId,
        string actorName,
        string actionType,
        string objectType,
        Guid? objectId,
        string objectTitle,
        string summary)
    {
        return new AuditLog
        {
            ActorUserId = actorUserId,
            ActorName = actorName,
            ActionType = actionType,
            ObjectType = objectType,
            ObjectId = objectId,
            ObjectTitle = objectTitle,
            Summary = summary,
            CreatedAt = DateTimeOffset.UtcNow
        };
    }
}
