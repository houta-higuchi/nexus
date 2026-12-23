namespace Nexus.Iam.Authentication;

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
