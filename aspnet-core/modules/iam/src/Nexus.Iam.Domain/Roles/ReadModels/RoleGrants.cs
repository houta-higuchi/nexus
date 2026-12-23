namespace Nexus.Iam.Roles;

public sealed class RoleGrants
{
    private readonly Guid _id;
    private readonly string _name;
    private readonly string[] _permissions;

    public RoleGrants(Guid id, string name, string[] permissions)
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
