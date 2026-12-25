using System.ComponentModel.DataAnnotations;

namespace Nexus.Iam.Organizations;

public sealed class DisableOrganizationInput
{
    private readonly int _version;

    public DisableOrganizationInput(int version)
    {
        _version = version;
    }

    [Range(1, int.MaxValue)]
    public int Version { get { return _version; } init { _version = value; } }
}
