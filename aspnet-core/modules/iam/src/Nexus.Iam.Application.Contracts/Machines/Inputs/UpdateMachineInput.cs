using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Nexus.Iam.Machines;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class UpdateMachineInput
{
    private readonly long _version;
    private readonly Guid[] _roleIds;
    private readonly bool _enabled;

    public UpdateMachineInput(long version,
        Guid[] roleIds,
        bool enabled)
    {
        _version = version;
        _roleIds = roleIds;
        _enabled = enabled;
    }

    public long Version { get { return _version; } }
    [Required, MaxLength(100)]
    public Guid[] RoleIds { get { return _roleIds; } }
    public bool Enabled { get { return _enabled; } }
}
