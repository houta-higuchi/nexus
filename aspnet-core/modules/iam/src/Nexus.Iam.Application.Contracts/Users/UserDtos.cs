using Volo.Abp.Auditing;
namespace Nexus.Iam;

public class UserProfile
{
    private readonly string? _userName;
    private readonly string? _name;
    private readonly string? _email;
    private readonly string? _phoneNumber;

    public UserProfile(string? userName, string? name, string? email, string? phoneNumber)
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

public sealed class NewUser : UserProfile
{
    private readonly string? _password;

    public NewUser(string? userName, string? name, string? email, string? phoneNumber, string? password)
        : base(userName, name, email, phoneNumber)
    {
        _password = password;
    }

    [DisableAuditing]
    public string? Password
    {
        get { return _password; }
    }
}

public sealed class PageResult<T>
{
    private readonly int _total;
    private readonly IReadOnlyList<T> _items;

    public PageResult(int total, IReadOnlyList<T> items)
    {
        _total = total;
        _items = items;
    }

    public int Total
    {
        get { return _total; }
    }

    public IReadOnlyList<T> Items
    {
        get { return _items; }
    }
}

public sealed class UserSummary
{
    private readonly Guid _id;
    private readonly string _userName;
    private readonly string? _name;
    private readonly string? _email;
    private readonly string? _phoneNumber;
    private readonly bool _isActive;
    private readonly DateTime _creationTime;
    private readonly bool _isLocked;
    private readonly DateTime? _lastModificationTime;
    private readonly DateTime? _lastLoginTime;
    private readonly string[] _roles;

    public UserSummary(
        Guid id,
        string userName,
        string? name,
        string? email,
        string? phoneNumber,
        bool isActive,
        DateTime creationTime,
        bool isLocked,
        DateTime? lastModificationTime,
        DateTime? lastLoginTime,
        string[] roles)
    {
        _id = id;
        _userName = userName;
        _name = name;
        _email = email;
        _phoneNumber = phoneNumber;
        _isActive = isActive;
        _creationTime = creationTime;
        _isLocked = isLocked;
        _lastModificationTime = lastModificationTime;
        _lastLoginTime = lastLoginTime;
        _roles = roles;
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

    public bool IsActive
    {
        get { return _isActive; }
    }

    public DateTime CreationTime
    {
        get { return _creationTime; }
    }

    public bool IsLocked
    {
        get { return _isLocked; }
    }

    public DateTime? LastModificationTime
    {
        get { return _lastModificationTime; }
    }

    public DateTime? LastLoginTime
    {
        get { return _lastLoginTime; }
    }

    public string[] Roles
    {
        get { return _roles; }
    }
}
