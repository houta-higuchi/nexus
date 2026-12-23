using Volo.Abp.Auditing;

namespace Nexus.Iam;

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

public sealed class LoginResultDto
{
    private readonly LoginOutcome _outcome;
    private readonly Guid? _userId;
    private readonly Guid? _sessionId;
    private readonly LoginChallenge? _challenge;

    public LoginResultDto(LoginOutcome outcome, Guid? userId, Guid? sessionId, LoginChallenge? challenge)
    {
        _outcome = outcome;
        _userId = userId;
        _sessionId = sessionId;
        _challenge = challenge;
    }

    public LoginOutcome Outcome
    {
        get { return _outcome; }
    }

    public Guid? UserId
    {
        get { return _userId; }
    }

    public Guid? SessionId
    {
        get { return _sessionId; }
    }

    public LoginChallenge? Challenge
    {
        get { return _challenge; }
    }
}

public sealed class AuthorizedUserDto
{
    private readonly Guid _id;
    private readonly string _userName;
    private readonly string? _name;
    private readonly string? _email;
    private readonly string? _phoneNumber;

    public AuthorizedUserDto(Guid id, string userName, string? name, string? email, string? phoneNumber)
    {
        _id = id;
        _userName = userName;
        _name = name;
        _email = email;
        _phoneNumber = phoneNumber;
    }

    public Guid Id
    {
        get { return _id; }
    }

    public string UserName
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

    public string? PhoneNumber
    {
        get { return _phoneNumber; }
    }
}
