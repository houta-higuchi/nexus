namespace Nexus.Iam.Users;

public sealed class AssignUserRolesInput
{
    private readonly string[]? _roles;

    public AssignUserRolesInput(string[]? roles)
    {
        _roles = roles;
    }

    public string[]? Roles
    {
        get { return _roles; }
    }
}
