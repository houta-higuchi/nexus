using Volo.Abp.Identity;
using Volo.Abp.SecurityLog;

namespace Nexus.Iam.Auditing;

internal sealed class AdminSecurityLogContext : IdentitySecurityLogContext
{
    internal enum EventKind
    {
        Ordinary,
        Success,
        Denial
    }

    public AdminSecurityLogContext(bool denied = false)
    {
        Identity = "Nexus";
        ExtraProperties[nameof(AdminSecurityLogContext)] = denied ? EventKind.Denial : EventKind.Success;
    }

    internal static EventKind TakeEventKind(SecurityLogInfo info)
    {
        if (info.Identity == "Nexus" &&
            info.ExtraProperties.Remove(nameof(AdminSecurityLogContext), out var marker) &&
            marker is EventKind kind)
            return kind;

        return EventKind.Ordinary;
    }
}
