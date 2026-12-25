using Volo.Abp.Authorization;
using Volo.Abp.Users;

namespace Nexus.File.Permissions;

internal static class FileAuthorization
{
    public static void RequireFileAccess(this ICurrentUser user)
    {
        if (!user.IsAuthenticated || user.Id is not Guid subject || subject == Guid.Empty ||
            !user.FindClaims(FileAccessGrant.Name).Any(c => c.Issuer == FileAccessGrant.Issuer && c.Value == subject.ToString()))
            throw new AbpAuthorizationException();
    }
}
