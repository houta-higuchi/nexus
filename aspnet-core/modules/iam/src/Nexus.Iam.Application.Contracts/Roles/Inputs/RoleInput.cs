namespace Nexus.Iam.Roles;

public class RoleInput
{
    private readonly string? _name;
    private readonly string[]? _permissions;

    public RoleInput(string? name, string[]? permissions)
    {
        _name = name;
        _permissions = permissions;
    }

    public string? Name
    {
        get { return _name; }
    }

    public string[]? Permissions
    {
        get { return _permissions; }
    }
}
