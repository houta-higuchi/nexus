namespace Nexus.File.Errors;

public static class VersionGrantErrorCodes
{
    public const string Invalid = "Nexus.File:InvalidGrantInput";
    public const string Denied = "Nexus.File:GrantOperationDenied";
    public const string Hidden = "Nexus.File:GrantTargetUnavailable";
    public const string Cursor = "Nexus.File:GrantCursorConflict";
    public const string Revision = "Nexus.File:SourceRevisionConflict";
    public const string Launch = "Nexus.File:LaunchConflict";
    public const string Unavailable = "Nexus.File:GrantDependencyUnavailable";
}
