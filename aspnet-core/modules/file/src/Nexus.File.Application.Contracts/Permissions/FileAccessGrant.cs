using System.Security.Claims;

namespace Nexus.File.Permissions;

public static class FileAccessGrant
{
    public const string Name = "File.Access";
    public const string Issuer = "Nexus.File.Session";

    public static Claim Verified(Guid subject) =>
        new Claim(Name, subject.ToString(), ClaimValueTypes.String, Issuer);
}
