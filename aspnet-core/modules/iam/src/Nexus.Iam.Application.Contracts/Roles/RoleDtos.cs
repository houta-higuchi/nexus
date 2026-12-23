namespace Nexus.Iam;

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

public sealed class RoleSummary
{
    private readonly Guid _id;
    private readonly string _name;
    private readonly string[] _permissions;

    public RoleSummary(Guid id, string name, string[] permissions)
    {
        _id = id;
        _name = name;
        _permissions = permissions;
    }

    public Guid Id
    {
        get { return _id; }
    }

    public string Name
    {
        get { return _name; }
    }

    public string[] Permissions
    {
        get { return _permissions; }
    }
}
