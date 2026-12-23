namespace Nexus.Iam.Users;

public sealed class UpdateProfileInput
{
    private readonly string? _name;
    private readonly string? _email;
    private readonly string? _phoneNumber;

    public UpdateProfileInput(string? name, string? email, string? phoneNumber)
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
