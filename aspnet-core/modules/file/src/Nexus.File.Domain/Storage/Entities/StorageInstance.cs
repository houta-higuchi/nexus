using Volo.Abp.Domain.Entities;

namespace Nexus.File.Storage;

public class StorageInstance : BasicAggregateRoot<Guid>
{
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
}
