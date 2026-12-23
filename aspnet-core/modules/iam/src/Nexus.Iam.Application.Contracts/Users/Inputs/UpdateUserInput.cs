namespace Nexus.Iam.Users;

public sealed class UpdateUserInput
{
    private readonly string? _userName;
    private readonly string? _name;
    private readonly string? _email;
    private readonly string? _phoneNumber;

    public UpdateUserInput(string? userName, string? name, string? email, string? phoneNumber)
    {
        _userName = userName;
        _name = name;
        _email = email;
        _phoneNumber = phoneNumber;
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

    public string? PhoneNumber
    {
        get { return _phoneNumber; }
    }
}
