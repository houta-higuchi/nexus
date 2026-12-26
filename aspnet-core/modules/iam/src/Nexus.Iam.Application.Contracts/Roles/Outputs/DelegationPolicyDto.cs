namespace Nexus.Iam.Roles;

public sealed class DelegationPolicyDto
{
    private readonly string _application;
    private readonly Guid _id;
    private readonly string _name;

    public DelegationPolicyDto(Guid id, string application, string name)
    {
        _application = application;
        _id = id;
        _name = name;
    }

    public string Application { get { return _application; } }

    public Guid Id { get { return _id; } }
    public string Name { get { return _name; } }
}
