using Nexus.Iam.Errors;
using Volo.Abp;

namespace Nexus.Iam.Roles;

public sealed class MandatoryPolicy
{
    private readonly Guid _id;
    private readonly string _application;
    private readonly string _module;
    private readonly string _resource;
    private string _executor = "";
    private Guid _companyId;
    private int _maximumLevel;
    private long _version;

    public MandatoryPolicy(Guid id, string application, string module, string resource)
    {
        _id = id;
        _application = application;
        _module = module;
        _resource = resource;
    }

    public Guid Id { get { return _id; } }
    public string Application { get { return _application; } }
    public string Module { get { return _module; } }
    public string Resource { get { return _resource; } }
    public string Executor { get { return _executor; } }
    public Guid CompanyId { get { return _companyId; } }
    public int MaximumLevel { get { return _maximumLevel; } }
    public long Version { get { return _version; } }

    public void Replace(long version, string executor, Guid companyId, int maximumLevel)
    {
        if (version != Version) throw new BusinessException(IamErrorCodes.ConcurrencyConflict);
        if (string.IsNullOrWhiteSpace(executor) || companyId == Guid.Empty || maximumLevel < 0)
            throw new BusinessException(IamErrorCodes.InvalidRequest);
        _executor = executor;
        _companyId = companyId;
        _maximumLevel = maximumLevel;
        _version = checked(Version + 1);
    }
}
