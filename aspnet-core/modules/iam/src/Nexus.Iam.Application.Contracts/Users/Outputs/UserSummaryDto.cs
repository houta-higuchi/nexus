namespace Nexus.Iam.Users;

public sealed class UserSummaryDto
{
    private readonly bool _canDelegate;
    private readonly bool _delegated;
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

    public UserSummaryDto(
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
        string[] roles,
        bool canDelegate = false,
        bool delegated = false)
    {
        _canDelegate = canDelegate;
        _delegated = delegated;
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

    public bool CanDelegate { get { return _canDelegate; } }
    public bool Delegated { get { return _delegated; } }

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
