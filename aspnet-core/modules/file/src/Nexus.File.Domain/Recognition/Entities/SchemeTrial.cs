using Volo.Abp.Domain.Entities;

namespace Nexus.File.Recognition;

public sealed class SchemeTrial : Entity<Guid>
{
    private Guid _schemeId = default!;
    private SchemeSnapshot _snapshot = default!;
    private string _filename = default!;
    private long _materialRevision = default!;
    private DateTime _expiresAt = default!;
    private string _reason = default!;
    private IReadOnlyList<FilenameField> _fields = default!;
    private int _candidateCount = default!;
    private int _rejectedCount = default!;

    private SchemeTrial()
    {
    }

    public SchemeTrial(Guid id, Guid schemeId, SchemeSnapshot snapshot, string filename,
        long materialRevision, DateTime expiresAt) : base(id)
    {
        _schemeId = schemeId;
        _snapshot = snapshot;
        _filename = filename;
        _materialRevision = materialRevision;
        _expiresAt = expiresAt;
        var definitions = snapshot.Targets.ToDictionary(t => t.TagId, t => t.Definition);
        _fields = Array.AsReadOnly(snapshot.Scheme.Preview(filename, definitions, out _reason).ToArray());
        _candidateCount = _fields.Count(field => field.Value != null);
        _rejectedCount = _fields.Count(field => field.Reason is "InvalidFormat" or "ExcludedValue" or "Ambiguous");
    }

    public Guid SchemeId
    {
        get { return _schemeId; }
        private set { _schemeId = value; }
    }

    public SchemeSnapshot Snapshot
    {
        get { return _snapshot; }
        private set { _snapshot = value; }
    }

    public string Filename
    {
        get { return _filename; }
        private set { _filename = value; }
    }

    public long MaterialRevision
    {
        get { return _materialRevision; }
        private set { _materialRevision = value; }
    }

    public DateTime ExpiresAt
    {
        get { return _expiresAt; }
        private set { _expiresAt = value; }
    }

    public string Reason
    {
        get { return _reason; }
        private set { _reason = value; }
    }

    public IReadOnlyList<FilenameField> Fields
    {
        get { return _fields; }
        private set { _fields = value; }
    }

    public int CandidateCount
    {
        get { return _candidateCount; }
        private set { _candidateCount = value; }
    }

    public int RejectedCount
    {
        get { return _rejectedCount; }
        private set { _rejectedCount = value; }
    }
}
