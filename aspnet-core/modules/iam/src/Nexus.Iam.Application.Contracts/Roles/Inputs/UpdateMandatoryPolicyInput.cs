using System.Text.Json.Serialization;

namespace Nexus.Iam.Roles;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class UpdateMandatoryPolicyInput
{
    private readonly long? _version;
    private readonly string _executor;
    private readonly Guid _companyId;
    private readonly int? _maximumLevel;

    public UpdateMandatoryPolicyInput(long? version, string executor, Guid companyId, int? maximumLevel)
    {
        _version = version;
        _executor = executor;
        _companyId = companyId;
        _maximumLevel = maximumLevel;
    }

    public long? Version { get { return _version; } }
    public string Executor { get { return _executor; } }
    public Guid CompanyId { get { return _companyId; } }
    public int? MaximumLevel { get { return _maximumLevel; } }
}
