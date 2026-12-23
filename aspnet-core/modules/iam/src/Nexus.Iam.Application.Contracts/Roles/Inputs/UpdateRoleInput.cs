namespace Nexus.Iam.Roles;

public sealed class UpdateRoleInput
{
    private readonly string? _name;
    private readonly string[]? _permissions;

    public UpdateRoleInput(string? name, string[]? permissions)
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
