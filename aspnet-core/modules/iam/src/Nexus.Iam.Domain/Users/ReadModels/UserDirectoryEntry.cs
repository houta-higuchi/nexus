namespace Nexus.Iam.Users;

public sealed class UserDirectoryEntry
{
    private readonly Guid _primaryId;
    public Guid PrimaryId { get { return _primaryId; } }
    private readonly Guid _id;
    private readonly string _userName;
    private readonly string? _name;
    private readonly string _email;
    private readonly string? _phoneNumber;
    private readonly bool _isActive;
    private readonly DateTime _creationTime;
    private readonly DateTime? _lastModificationTime;
    private readonly Volo.Abp.Data.ExtraPropertyDictionary _extraProperties;
    private readonly DateTimeOffset? _lockoutEnd;
    private readonly bool _lockoutEnabled;
    private readonly string[] _roles;

    public UserDirectoryEntry(
        Guid primaryId,
        Guid id,
        string userName,
        string? name,
        string email,
        string? phoneNumber,
        bool isActive,
        DateTime creationTime,
        DateTime? lastModificationTime,
        Volo.Abp.Data.ExtraPropertyDictionary extraProperties,
        DateTimeOffset? lockoutEnd,
        bool lockoutEnabled,
        string[] roles)
    {
        _primaryId = primaryId;
        _id = id;
        _userName = userName;
        _name = name;
        _email = email;
        _phoneNumber = phoneNumber;
        _isActive = isActive;
        _creationTime = creationTime;
        _lastModificationTime = lastModificationTime;
        _extraProperties = extraProperties;
        _lockoutEnd = lockoutEnd;
        _lockoutEnabled = lockoutEnabled;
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

    public string Email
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

    public DateTime? LastModificationTime
    {
        get { return _lastModificationTime; }
    }

    public Volo.Abp.Data.ExtraPropertyDictionary ExtraProperties
    {
        get { return _extraProperties; }
    }

    public DateTimeOffset? LockoutEnd
    {
        get { return _lockoutEnd; }
    }

    public bool LockoutEnabled
    {
        get { return _lockoutEnabled; }
    }

    public string[] Roles
    {
        get { return _roles; }
    }
}
