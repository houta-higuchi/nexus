namespace Nexus.Iam.Authorization;

public static class PermissionNames
{
    private static readonly IReadOnlyList<string> _names = Array.AsReadOnly<string>(
        new string[] { "IAM.Access", "File.Access", "IAM.Users", "IAM.Roles", "IAM.Applications",
            "IAM.Clients", "IAM.Sessions", "IAM.Audit", "File.Workbench" });

    public static IReadOnlyList<string> Names
    {
        get { return _names; }
    }
}
