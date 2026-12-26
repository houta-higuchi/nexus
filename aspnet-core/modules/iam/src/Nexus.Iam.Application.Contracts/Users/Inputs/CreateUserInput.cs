using Volo.Abp.Auditing;

namespace Nexus.Iam.Users;

public sealed class CreateUserInput
{
    private readonly string? _password;
    private readonly string? _userName;
    private readonly string? _name;
    private readonly string? _email;
    private readonly string? _phoneNumber;

    public CreateUserInput(string? userName, string? name, string? email, string? phoneNumber, string? password)
    {
        _userName = userName;
        _name = name;
        _email = email;
        _phoneNumber = phoneNumber;
        _password = password;
    }

    [DisableAuditing]
    public string? Password
    {
        get { return _password; }
    }

    public string? UserName
    {
        get { return _userName; }
    }

    public string? Name
    {
        get { return _name; }
    }

    public string? Email
    {
        get { return _email; }
    }

    [Volo.Abp.Auditing.DisableAuditing]
    public string? PhoneNumber
    {
        get { return _phoneNumber; }
    }
}
