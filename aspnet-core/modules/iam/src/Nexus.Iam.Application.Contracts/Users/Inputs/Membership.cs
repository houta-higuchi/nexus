namespace Nexus.Iam.Users;

public sealed class Membership
{
    private readonly string[]? _roles;

    public Membership(string[]? roles)
    {
        _roles = roles;
    }

    public string[]? Roles
    {
        get { return _roles; }
    }
}
