using Volo.Abp.Authorization.Permissions;

namespace Nexus.Iam.Permissions;

public sealed class IamPermissionDefinitionProvider : PermissionDefinitionProvider
{
    public IamPermissionDefinitionProvider()
    {
    }

    public override void Define(IPermissionDefinitionContext context)
    {
        var group = context.AddGroup("Nexus");
        foreach (var name in IamPermissions.Names) group.AddPermission(name);
        group.AddPermission(IamPermissions.Organizations);
    }
}
