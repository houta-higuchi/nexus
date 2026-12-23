using System.Security.Claims;
using Nexus.Iam.Sessions;

namespace Nexus.AuthServer.Authentication;

internal static class SessionClaims
{
    public static SessionIdentityInput? Read(ClaimsPrincipal? principal)
    {
        if (!Guid.TryParse(principal?.FindFirst("sid")?.Value, out var sessionId) ||
            !Guid.TryParse(principal?.FindFirst("sub")?.Value, out var userId)) return null;
        return new SessionIdentityInput(userId, sessionId, principal?.FindFirst("name")?.Value);
    }
}
