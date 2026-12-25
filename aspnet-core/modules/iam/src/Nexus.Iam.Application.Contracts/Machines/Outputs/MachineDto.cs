namespace Nexus.Iam.Machines;

public sealed class MachineDto
{
    private readonly Guid _id;
    private readonly string _name;
    private readonly string _kind;
    private readonly string _clientId;
    private readonly string _application;
    private readonly Guid[] _roleIds;
    private readonly bool _enabled;
    private readonly long _version;

    public MachineDto(Guid id,
        string name,
        string kind,
        string clientId,
        string application,
        Guid[] roleIds,
        bool enabled,
        long version)
    {
        _id = id;
        _name = name;
        _kind = kind;
        _clientId = clientId;
        _application = application;
        _roleIds = roleIds;
        _enabled = enabled;
        _version = version;
    }

    public Guid Id { get { return _id; } }
    public string Name { get { return _name; } }
    public string Kind { get { return _kind; } }
    public string ClientId { get { return _clientId; } }
    public string Application { get { return _application; } }
    public Guid[] RoleIds { get { return _roleIds; } }
    public bool Enabled { get { return _enabled; } }
    public long Version { get { return _version; } }
}
