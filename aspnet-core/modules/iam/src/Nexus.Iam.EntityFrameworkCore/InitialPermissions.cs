using Volo.Abp.Authorization.Permissions;

namespace Nexus.Iam;

public sealed class InitialPermissions : PermissionDefinitionProvider
{
    public static IReadOnlyList<string> Names { get; } = Array.AsReadOnly<string>(
        ["IAM.Access", "File.Access", "IAM.Users", "IAM.Roles", "IAM.Applications",
         "IAM.Clients", "IAM.Sessions", "IAM.Audit", "File.Workbench"]);

    public static HashSet<string> ForApplication(string code, IEnumerable<string> grants)
    {
        var effective = grants.Where(name => name.StartsWith(code + ".", StringComparison.Ordinal) &&
            (name == code + ".Access" || Names.Contains(name))).ToHashSet(StringComparer.Ordinal);
        return effective.Contains(code + ".Access") ? effective : [];
    }

    public override void Define(IPermissionDefinitionContext context)
    {
        var group = context.AddGroup("Nexus");
        foreach (var name in Names) group.AddPermission(name);
    }
}
