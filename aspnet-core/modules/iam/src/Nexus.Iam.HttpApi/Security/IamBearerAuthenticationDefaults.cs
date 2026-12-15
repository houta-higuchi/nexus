namespace Nexus.Iam.Security;

/// <summary>
/// Shared constants for the IAM Bearer authentication scheme used by the
/// userinfo endpoint and protected management APIs.
/// </summary>
public static class IamBearerAuthenticationDefaults
{
    public const string SchemeName = "IamBearer";

    public const string AuthenticatedUserItemKey = "Nexus.Iam.AuthenticatedUser";
}
