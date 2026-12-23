namespace Nexus.Iam.Users;

public sealed class UserChange
{
    private readonly UserResult _result;
    private readonly string? _userName;
    private readonly string? _action;

    public UserChange(UserResult result, string? userName = null, string? action = null)
    {
        _result = result;
        _userName = userName;
        _action = action;
    }

    public UserResult Result
    {
        get { return _result; }
    }

    public string? UserName
    {
        get { return _userName; }
    }

    public string? Action
    {
        get { return _action; }
    }
}
