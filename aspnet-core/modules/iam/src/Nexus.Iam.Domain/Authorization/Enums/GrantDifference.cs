namespace Nexus.Iam.Authorization;

public enum GrantDifference
{
    Equivalent,
    Expanded,
    Restricted,
    UnresolvedScope,
    ConfirmedRestriction,
    Unavailable,
    Unmapped
}
