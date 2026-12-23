namespace Nexus.Iam.Roles;

public sealed class CreateRoleInput
{
    private readonly string? _name;
    private readonly string[]? _permissions;

    public CreateRoleInput(string? name, string[]? permissions)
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
