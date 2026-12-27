using Nexus.File.Errors;

namespace Nexus.File.HttpApi;

internal static class VersionGrantStatus
{
    internal static int Map(string? code) => code switch
    {
        VersionGrantErrorCodes.Invalid => 400,
        VersionGrantErrorCodes.Denied => 403,
        VersionGrantErrorCodes.Hidden => 404,
        VersionGrantErrorCodes.Cursor or VersionGrantErrorCodes.Revision or VersionGrantErrorCodes.Launch => 409,
        _ => 503
    };
}
