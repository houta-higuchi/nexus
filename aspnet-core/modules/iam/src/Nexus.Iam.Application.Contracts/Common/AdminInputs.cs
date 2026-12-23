using Volo.Abp.Auditing;
using System.Text.Json.Serialization;

namespace Nexus.Iam;

public sealed class PasswordReset
{
    private readonly string? _password;

    public PasswordReset(string? password)
    {
        _password = password;
    }

    [DisableAuditing]
    public string? Password
    {
        get { return _password; }
    }
}

public sealed class Membership
{
    private readonly string[]? _roles;

    public Membership(string[]? roles)
    {
        _roles = roles;
    }

    public string[]? Roles
    {
        get { return _roles; }
    }
}

public sealed class Activation
{
    private readonly bool _isActive;

    public Activation(bool isActive)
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

public sealed class ClientSecretDto
{
    private readonly string _secret;

    public ClientSecretDto(string secret)
    {
        _secret = secret;
    }

    [DisableAuditing]
    public string Secret
    {
        get { return _secret; }
    }
}
