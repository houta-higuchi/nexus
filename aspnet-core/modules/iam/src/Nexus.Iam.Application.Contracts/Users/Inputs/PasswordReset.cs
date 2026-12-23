using Volo.Abp.Auditing;

namespace Nexus.Iam.Users;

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
