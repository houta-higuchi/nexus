using Nexus.Iam.Authorization;

namespace Nexus.Iam.Permissions;

public static class IamPermissions
{
    public const string IamAccess = "IAM" + ApplicationGrants.AccessSuffix;
    public const string FileAccess = "File" + ApplicationGrants.AccessSuffix;
    public const string MandatoryPolicies = ApplicationGrants.MandatoryPolicies;
    public const string Organizations = ApplicationGrants.Organizations;
    public const string Users = ApplicationGrants.Users;
    public const string Roles = ApplicationGrants.Roles;
    public const string Applications = ApplicationGrants.Applications;
    public const string Clients = ApplicationGrants.Clients;
    public const string Sessions = ApplicationGrants.Sessions;
    public const string Audit = ApplicationGrants.Audit;
    public const string FileWorkbench = ApplicationGrants.FileWorkbench;

    private static readonly IReadOnlyList<string> _names = Array.AsReadOnly<string>(
        [IamAccess, FileAccess, .. ApplicationGrants.Features]);

    public static IReadOnlyList<string> Names
    {
        get { return _names; }
    }
}
