using Nexus.Iam.Users;
using Volo.Abp;
using static Nexus.Iam.Errors.IamErrorCodes;
using static Nexus.Iam.Errors.UserErrorCodes;

namespace Nexus.Iam.Errors;

internal static class AdministrationResultMapper
{
    internal static void ThrowIfFailed(this UserResult result, string invalid = InvalidUser,
        string duplicate = DuplicateUser, string protectedObject = LastAdministrator)
    {
        if (result == UserResult.Saved) return;
        throw new BusinessException(result switch
        {
            UserResult.Missing => Missing,
            UserResult.Duplicate => duplicate,
            UserResult.LastAdministrator => protectedObject,
            _ => invalid
        });
    }
}
