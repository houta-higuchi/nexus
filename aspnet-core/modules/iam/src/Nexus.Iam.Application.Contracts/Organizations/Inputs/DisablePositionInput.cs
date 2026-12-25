using System.ComponentModel.DataAnnotations;

namespace Nexus.Iam.Organizations;

public sealed class DisablePositionInput
{
    private readonly int _version;

    public DisablePositionInput(int version)
    {
        _version = version;
    }

    [Range(1, int.MaxValue)]
    public int Version { get { return _version; } }
}
