using Volo.Abp.Authorization.Permissions;

namespace Nexus.Iam;

public sealed class InitialPermissions : PermissionDefinitionProvider
{
    public static IReadOnlyList<string> Names { get; } = Array.AsReadOnly<string>(
        ["IAM.Access", "File.Access", "IAM.Users", "IAM.Roles", "IAM.Applications",
         "IAM.Clients", "IAM.Sessions", "IAM.Audit", "File.Workbench"]);

    public override void Define(IPermissionDefinitionContext context)
    {
        var group = context.AddGroup("Nexus");
        foreach (var name in Names) group.AddPermission(name);
    }
}
