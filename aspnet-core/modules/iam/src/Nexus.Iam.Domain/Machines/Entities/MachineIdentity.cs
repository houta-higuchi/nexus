using Nexus.Iam.Errors;
using Nexus.Iam.Roles;
using Volo.Abp;

namespace Nexus.Iam.Machines;

public sealed class MachineIdentity
{
    private readonly Guid _id;
    private readonly string _clientId;
    private readonly string _application;
    private readonly string _name;
    private readonly string _kind;
    private readonly Guid? _organizationId;
    private bool _enabled;
    private Guid[] _roleIds = [];
    private long _version;

    public MachineIdentity(Guid id, string clientId, string application, string name, string kind, Guid? organizationId = null)
    {
        if (!RoleFeatures.SupportsMachine(kind) || name is not { Length: > 0 and <= 100 }
            || name.Trim() != name || name.Any(char.IsControl))
            throw new BusinessException(IamErrorCodes.InvalidRequest);
        _id = id;
        _clientId = clientId;
        _application = application;
        _name = name;
        _kind = kind;
        _organizationId = organizationId;
    }

    public Guid? OrganizationId { get { return _organizationId; } }
    public Guid Id { get { return _id; } }
    public string ClientId { get { return _clientId; } }
    public string Application { get { return _application; } }
    public string Name { get { return _name; } }
    public string Kind { get { return _kind; } }
    public bool Enabled { get { return _enabled; } }
    public Guid[] RoleIds { get { return _roleIds.ToArray(); } }
    public long Version { get { return _version; } }

    public bool RequiresFactory() => Kind is "factoryGateway" or "device";

    public bool AllowsReport(Guid organizationId, string sourceDevice) =>
        (Kind == "factoryGateway" || Kind == "device" && sourceDevice == ClientId) &&
        OrganizationId == organizationId && organizationId != Guid.Empty &&
        sourceDevice is { Length: > 0 and <= 100 } && sourceDevice.Trim() == sourceDevice &&
        !sourceDevice.Any(char.IsControl);

    public void Update(long version, bool enabled, Guid[] roleIds)
    {
        if (version != Version) throw new BusinessException(IamErrorCodes.ConcurrencyConflict);
        _enabled = enabled;
        _roleIds = roleIds.Distinct().Order().ToArray();
        _version = checked(version + 1);
    }
}
