namespace Nexus.Iam.Authorization;

public static class ApplicationGrants
{
    public const string AccessSuffix = ".Access";
    public const string MandatoryPolicies = "IAM.MandatoryPolicies";
    public const string Organizations = "IAM.Organizations";
    public const string Users = "IAM.Users";
    public const string Roles = "IAM.Roles";
    public const string Applications = "IAM.Applications";
    public const string Clients = "IAM.Clients";
    public const string Sessions = "IAM.Sessions";
    public const string Audit = "IAM.Audit";
    public const string FileWorkbench = "File.Workbench";

    private static readonly IReadOnlyList<string> _features = Array.AsReadOnly<string>(
        [Users, Roles, Applications, Clients, Sessions, Audit, FileWorkbench, Organizations, MandatoryPolicies]);

    public static IReadOnlyList<string> Features
    {
        get { return _features; }
    }
}
