namespace Nexus.File.Recognition.Authorization;

// All fields include the rule expressions, advanced conditions and sample-derived values.
public sealed class SchemeDraftGrant
{
    private readonly Guid? _scopeId;
    private readonly HashSet<Guid> _targets;
    private readonly bool _readAllFields;
    private readonly bool _writeAllFields;
    private readonly HashSet<string> _samples;

    public SchemeDraftGrant(Guid? scopeId, IEnumerable<Guid> targets, bool readAllFields, bool writeAllFields,
        IEnumerable<string> syntheticSamples)
    {
        _scopeId = scopeId;
        _targets = targets.ToHashSet();
        _readAllFields = readAllFields;
        _writeAllFields = writeAllFields;
        _samples = syntheticSamples.ToHashSet(StringComparer.Ordinal);
    }

    public Guid? ScopeId
    {
        get { return _scopeId; }
    }

    public bool AllowsRead()
    {
        return _readAllFields && ScopeId != Guid.Empty;
    }

    public bool AllowsWrite()
    {
        return AllowsRead() && _writeAllFields;
    }

    public bool AllowsTarget(Guid tagId)
    {
        return _targets.Contains(tagId);
    }

    public bool AllowsPreview(string filename)
    {
        return AllowsRead() && !string.IsNullOrWhiteSpace(filename) && _samples.Contains(filename);
    }
}
