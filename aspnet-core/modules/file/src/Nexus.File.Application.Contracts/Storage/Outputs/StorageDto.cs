namespace Nexus.File.Storage;

public sealed class StorageDto
{
    private readonly Guid _id;
    private readonly string _name;
    private readonly string _location;
    private readonly string _provider;
    private readonly string _status;
    private readonly bool _isDefault;
    private readonly long _usedBytes;
    private readonly long _objectCount;

    public StorageDto(Guid id, string name, string location, string provider, string status, bool isDefault, long usedBytes, long objectCount)
    {
        _id = id;
        _name = name;
        _location = location;
        _provider = provider;
        _status = status;
        _isDefault = isDefault;
        _usedBytes = usedBytes;
        _objectCount = objectCount;
    }

    public Guid Id
    {
        get { return _id; }
    }

    public string Name
    {
        get { return _name; }
    }

    public string Location
    {
        get { return _location; }
    }

    public string Provider
    {
        get { return _provider; }
    }

    public string Status
    {
        get { return _status; }
    }

    public bool IsDefault
    {
        get { return _isDefault; }
    }

    public long UsedBytes
    {
        get { return _usedBytes; }
    }

    public long ObjectCount
    {
        get { return _objectCount; }
    }
}
