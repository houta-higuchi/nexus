using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Nexus.Iam.Machines;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class CreateMachineInput
{
    private readonly string _name;
    private readonly string _kind;
    private readonly string _clientId;
    private readonly string _application;
    private readonly Guid[] _roleIds;
    private readonly bool _enabled;
    private readonly Guid? _organizationId;

    public CreateMachineInput(string name,
        string kind,
        string clientId,
        string application,
        Guid[] roleIds,
        bool enabled,
        Guid? organizationId = null)
    {
        _name = name;
        _kind = kind;
        _clientId = clientId;
        _application = application;
        _roleIds = roleIds;
        _enabled = enabled;
        _organizationId = organizationId;
    }

    [Required]
    public string Name { get { return _name; } }
    [Required]
    public string Kind { get { return _kind; } }
    [Required]
    public string ClientId { get { return _clientId; } }
    [Required]
    public string Application { get { return _application; } }
    [Required, MaxLength(100)]
    public Guid[] RoleIds { get { return _roleIds; } }
    public Guid? OrganizationId { get { return _organizationId; } }
    public bool Enabled { get { return _enabled; } }
}
