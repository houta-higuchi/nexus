using Volo.Abp;
using Volo.Abp.Application.Services;
using Volo.Abp.Auditing;

namespace Nexus.Iam;

public sealed class ProfileEdit
{
    private readonly string? _name;
    private readonly string? _email;
    private readonly string? _phoneNumber;

    public ProfileEdit(string? name, string? email, string? phoneNumber)
    {
        _name = name;
        _email = email;
        _phoneNumber = phoneNumber;
    }

    public string? Name
    {
        get { return _name; }
    }

    public string? Email
    {
        get { return _email; }
    }

    public string? PhoneNumber
    {
        get { return _phoneNumber; }
    }
}

public sealed class PasswordChange
{
    private readonly string? _password;
    private readonly string? _newPassword;

    public PasswordChange(string? password, string? newPassword)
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

[RemoteService(false)]
public interface IProfileAppService : IApplicationService
{
    Task<UserResult> SaveOwnAsync(Guid owner, ProfileEdit input, CancellationToken ct);
    Task<bool> ChangeOwnPasswordAsync(Guid owner, Guid sid, PasswordChange input, CancellationToken ct);
}
