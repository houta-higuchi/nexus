using Volo.Abp.Auditing;

namespace Nexus.Iam.Users;

public sealed class ChangeOwnPasswordInput
{
    private readonly string? _password;
    private readonly string? _newPassword;

    public ChangeOwnPasswordInput(string? password, string? newPassword)
    {
        _password = password;
        _newPassword = newPassword;
    }

    [DisableAuditing]
    public string? Password
    {
        get { return _password; }
    }

    [DisableAuditing]
    public string? NewPassword
    {
        get { return _newPassword; }
    }
}
