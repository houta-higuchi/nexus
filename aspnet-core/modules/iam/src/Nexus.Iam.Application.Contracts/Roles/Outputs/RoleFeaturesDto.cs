namespace Nexus.Iam.Roles;

public sealed class RoleFeaturesDto
{
    private readonly string _revision;
    private readonly string[] _features;

    private readonly Dictionary<string, string> _available;
    private readonly FeatureApiDto[] _apis;

    public RoleFeaturesDto(string revision, string[] features, Dictionary<string, string> available, FeatureApiDto[] apis)
    {
        _revision = revision;
        _features = features;
        _available = available;
        _apis = apis;
    }

    public Dictionary<string, string> Available { get { return _available; } }
    public FeatureApiDto[] Apis { get { return _apis; } }
    public string Revision { get { return _revision; } }
    public string[] Features { get { return _features; } }
}
