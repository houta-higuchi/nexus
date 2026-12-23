using Volo.Abp.Authorization.Permissions;

namespace Nexus.Iam.Authorization;

public sealed class InitialPermissions : PermissionDefinitionProvider
{
    public InitialPermissions()
    {
    }

    public override void Define(IPermissionDefinitionContext context)
    {
        var group = context.AddGroup("Nexus");
        foreach (var name in PermissionNames.Names) group.AddPermission(name);
    }
}
