using Volo.Abp.Identity;

namespace Nexus.Iam.Auditing;

internal sealed class AdminSecurityLogContext : IdentitySecurityLogContext
{
    public AdminSecurityLogContext(bool denied = false)
    {
        Identity = "Nexus";
        ExtraProperties[nameof(AdminSecurityLogContext)] = denied;
    }
}
