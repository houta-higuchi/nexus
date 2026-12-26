using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nexus.Iam.Users;

public sealed class UserSummaryDto
{
    private readonly bool _canDelegate;
    private readonly bool _delegated;
    private readonly Guid _id;
    private readonly string? _userName;
    private readonly string? _name;
    private readonly JsonElement _email;
    private readonly JsonElement _phoneNumber;
    private readonly string[]? _writableFields;
    private readonly string[]? _maskedFields;
    private readonly string[]? _allowedActions;
    private readonly JsonElement _isActive;
    private readonly JsonElement _creationTime;
    private readonly JsonElement _isLocked;
    private readonly JsonElement _lastModificationTime;
    private readonly JsonElement _lastLoginTime;
    private readonly JsonElement _roles;

    public UserSummaryDto(
        Guid id,
        string? userName,
        string? name,
        JsonElement email,
        JsonElement phoneNumber,
        JsonElement isActive,
        JsonElement creationTime,
        JsonElement isLocked,
        JsonElement lastModificationTime,
        JsonElement lastLoginTime,
        JsonElement roles,
        bool canDelegate = false,
        bool delegated = false,
        string[]? writableFields = null,
        string[]? maskedFields = null,
        string[]? allowedActions = null)
    {
        _writableFields = writableFields;
        _maskedFields = maskedFields;
        _allowedActions = allowedActions;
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

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? UserName
    {
        get { return _userName; }
    }

    public string? Name
    {
        get { return _name; }
    }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string[]? WritableFields { get { return _writableFields; } }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string[]? MaskedFields { get { return _maskedFields; } }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string[]? AllowedActions { get { return _allowedActions; } }

    // Undefined is omitted. A visible but empty contact remains JSON null.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public JsonElement Email
    {
        get { return _email; }
    }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public JsonElement PhoneNumber
    {
        get { return _phoneNumber; }
    }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public JsonElement IsActive
    {
        get { return _isActive; }
    }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public JsonElement CreationTime
    {
        get { return _creationTime; }
    }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public JsonElement IsLocked
    {
        get { return _isLocked; }
    }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public JsonElement LastModificationTime
    {
        get { return _lastModificationTime; }
    }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public JsonElement LastLoginTime
    {
        get { return _lastLoginTime; }
    }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public JsonElement Roles
    {
        get { return _roles; }
    }
}
