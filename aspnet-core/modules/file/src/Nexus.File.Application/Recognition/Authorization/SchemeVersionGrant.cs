using Nexus.File.Errors;
using Volo.Abp;

namespace Nexus.File.Recognition.Authorization;

public sealed class SchemeVersionGrant
{
    private readonly Dictionary<long, Dictionary<Guid, long>> _ordinary;
    private readonly SchemeDraftGrant _access;
    private readonly long _materialRevision;
    private readonly bool _readDefinitionHistory;
    private readonly DateTime _expiresAt;

    public SchemeVersionGrant(
        SchemeDraftGrant access,
        long materialRevision,
        DateTime expiresAt,
        bool readDefinitionHistory,
        IReadOnlyDictionary<long, IReadOnlyDictionary<Guid, long>> ordinary)
    {
        _ordinary = ordinary.ToDictionary(entry => entry.Key, entry => entry.Value.ToDictionary());
        _access = access;
        _materialRevision = materialRevision;
        _expiresAt = expiresAt;
        _readDefinitionHistory = readDefinitionHistory;
    }

    // Only explicit ordinary-risk classifications are usable, bound to the entire definition set.
    public void RequireOrdinary(SchemeSnapshot snapshot)
    {
        if (!_ordinary.TryGetValue(snapshot.Revision, out var definitions) ||
            definitions.Count != snapshot.Targets.Count ||
            snapshot.Targets.Any(t => !definitions.TryGetValue(t.TagId, out var revision) || t.Revision != revision))
            throw new BusinessException(SchemeVersionErrorCodes.QualityUnavailable);
    }

    public bool ReadDefinitionHistory
    {
        get { return _readDefinitionHistory; }
    }

    public SchemeDraftGrant Access
    {
        get { return _access; }
    }

    public long MaterialRevision
    {
        get { return _materialRevision; }
    }

    public DateTime ExpiresAt
    {
        get { return _expiresAt; }
    }
}
