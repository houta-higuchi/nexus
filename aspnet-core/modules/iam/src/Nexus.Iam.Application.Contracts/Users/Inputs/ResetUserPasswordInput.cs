using Volo.Abp.Auditing;

namespace Nexus.Iam.Users;

public sealed class ResetUserPasswordInput
{
    private readonly string? _password;

    public ResetUserPasswordInput(string? password)
    {
        _password = password;
    }

    [DisableAuditing]
    public string? Password
    {
        get { return _password; }
    }
}
