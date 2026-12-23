using Volo.Abp.Auditing;

namespace Nexus.Iam.Authentication;

public sealed class LoginInput
{
    private readonly string _userName;
    private readonly string _password;
    private readonly string? _applicationCode;
    private readonly string? _newPassword;
    private readonly string _device;

    public LoginInput(
        string userName,
        string password,
        string? applicationCode,
        string? newPassword,
        string device)
    {
        _userName = userName;
        _password = password;
        _applicationCode = applicationCode;
        _newPassword = newPassword;
        _device = device;
    }

    public string UserName
    {
        get { return _userName; }
    }

    [DisableAuditing]
    public string Password
    {
        get { return _password; }
    }

    public string? ApplicationCode
    {
        get { return _applicationCode; }
    }

    [DisableAuditing]
    public string? NewPassword
    {
        get { return _newPassword; }
    }

    public string Device
    {
        get { return _device; }
    }
}
