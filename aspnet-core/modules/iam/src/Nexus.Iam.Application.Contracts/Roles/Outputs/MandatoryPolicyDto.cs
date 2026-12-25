namespace Nexus.Iam.Roles;

public sealed class MandatoryPolicyDto
{
    private readonly long _version;
    private readonly string[] _executors;
    private readonly string? _executor;
    private readonly Guid? _companyId;
    private readonly int? _maximumLevel;

    public MandatoryPolicyDto(long version, string[] executors, string? executor, Guid? companyId, int? maximumLevel)
    {
        _version = version;
        _executors = executors;
        _executor = executor;
        _companyId = companyId;
        _maximumLevel = maximumLevel;
    }

    public long Version { get { return _version; } }
    public string[] Executors { get { return _executors; } }
    public string? Executor { get { return _executor; } }
    public Guid? CompanyId { get { return _companyId; } }
    public int? MaximumLevel { get { return _maximumLevel; } }
}
