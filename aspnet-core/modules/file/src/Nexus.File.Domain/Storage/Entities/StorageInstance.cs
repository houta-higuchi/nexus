using Nexus.File.Errors;
using Volo.Abp;
using Volo.Abp.Domain.Entities;

namespace Nexus.File.Storage;

public class StorageInstance : BasicAggregateRoot<Guid>
{
    private string? _inventoryCursor;

    public string? InventoryCursor
    {
        get { return _inventoryCursor; }
        private set { _inventoryCursor = value; }
    }

    private string? _protectedCredentials;
    private string? _boundLocation;
    private string? _name;
    private string _provider = null!;
    private string _rootSetting = null!;
    private bool _isDefault;
    private string _status = null!;

    private StorageInstance()
    {
    }

    public StorageInstance(Guid id, string rootSetting) : base(id)
    {
        _provider = "Disk";
        _rootSetting = rootSetting;
        _isDefault = true;
        _status = "Enabled";
    }

    public string Provider
    {
        get { return _provider; }
        private set { _provider = value; }
    }

    public string RootSetting
    {
        get { return _rootSetting; }
        private set { _rootSetting = value; }
    }

    public bool IsDefault
    {
        get { return _isDefault; }
        private set { _isDefault = value; }
    }

    public string Status
    {
        get { return _status; }
        private set { _status = value; }
    }

    public string? Name
    {
        get { return _name; }
        private set { _name = value; }
    }

    public string? BoundLocation
    {
        get { return _boundLocation; }
        private set { _boundLocation = value; }
    }

    public StorageInstance(Guid id, string? name, string provider, string setting, string location) : base(id)
    {
        Rename(name);
        _provider = provider;
        _rootSetting = setting;
        _boundLocation = location;
        _status = "Enabled";
    }

    public void Rename(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 100)
            throw new BusinessException(StorageErrorCodes.Invalid);
        _name = name.Trim();
    }

    public void SetDefault(bool selected)
    {
        if (selected && Status != "Enabled") throw new BusinessException(StorageErrorCodes.Conflict);
        _isDefault = selected;
    }

    public void ChangeStatus(string? status, bool busy)
    {
        if (status is not ("Enabled" or "Draining" or "ReadOnly" or "Disabled"))
            throw new BusinessException(StorageErrorCodes.Invalid);
        if (Status == status) return;
        if (status == "Draining" && Status != "Enabled" ||
            status == "ReadOnly" && (Status != "Draining" || busy))
            throw new BusinessException(StorageErrorCodes.Conflict);
        _status = status;
    }

    public void RequireReadable()
    {
        if (Status == "Disabled") throw new BusinessException(UploadErrorCodes.UploadUnavailable);
    }

    public void RequireWritable()
    {
        if (Status is not ("Enabled" or "Draining"))
            throw new BusinessException(UploadErrorCodes.UploadUnavailable);
    }

    public string? ProtectedCredentials
    {
        get { return _protectedCredentials; }
        private set { _protectedCredentials = value; }
    }

    public void BindLocation(string location)
    {
        if (_boundLocation != null && _boundLocation != location)
            throw new BusinessException(StorageErrorCodes.Conflict);
        _boundLocation = location;
    }

    public void ReplaceCredentials(string ciphertext)
    {
        if (_provider != "S3" || string.IsNullOrEmpty(ciphertext))
            throw new BusinessException(StorageErrorCodes.Invalid);
        _protectedCredentials = ciphertext;
    }
}
