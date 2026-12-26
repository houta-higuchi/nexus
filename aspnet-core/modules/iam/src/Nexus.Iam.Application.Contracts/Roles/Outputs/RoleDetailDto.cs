namespace Nexus.Iam.Roles;

public sealed class RoleDetailDto
{
    private readonly Guid _id;
    private readonly string _name;

    public RoleDetailDto(Guid id, string name)
    {
        _id = id;
        _name = name;
    }

    public Guid Id { get { return _id; } }
    public string Name { get { return _name; } }
}
