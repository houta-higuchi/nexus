using System.Text.Json.Serialization;

namespace Nexus.Iam.Users;

public sealed class SetUserActiveInput
{
    private readonly bool _isActive;

    public SetUserActiveInput(bool isActive)
    {
        _isActive = isActive;
    }

    [JsonRequired]
    public bool IsActive
    {
        get { return _isActive; }
        init { _isActive = value; }
    }
}
