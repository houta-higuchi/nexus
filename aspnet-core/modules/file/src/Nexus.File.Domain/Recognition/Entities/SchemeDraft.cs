using Nexus.File.Errors;
using Volo.Abp;
using Volo.Abp.Domain.Entities;

namespace Nexus.File.Recognition;

public sealed class SchemeDraft : Entity<Guid>
{
    private long _revision;
    private long _selectionRevision;
    private long? _currentRevision;
    private Guid? _scopeId;
    private FilenameScheme _scheme = null!;

    private SchemeDraft()
    {
    }

    public SchemeDraft(Guid id, Guid? scopeId, long expectedRevision, FilenameScheme scheme) : base(id)
    {
        if (id == Guid.Empty || scopeId == Guid.Empty) throw new BusinessException(SchemeDraftErrorCodes.Invalid);
        _scopeId = scopeId;
        Edit(expectedRevision, scheme);
    }

    public void Edit(long expectedRevision, FilenameScheme scheme)
    {
        if (_revision != expectedRevision) throw new BusinessException(SchemeDraftErrorCodes.Conflict);
        _scheme = scheme ?? throw new BusinessException(SchemeDraftErrorCodes.Invalid);
        _revision++;
    }

    public SchemeVersion Publish(Guid id, SchemeTrial trial, long expectedSelection, Guid actor, DateTime now)
    {
        if (trial.SchemeId != Id || trial.Snapshot.Revision != Revision || trial.ExpiresAt <= now)
            throw new BusinessException(SchemeVersionErrorCodes.Conflict);
        if (trial.CandidateCount == 0 || trial.Fields.Any(field => field.Reason != "Matched"))
            throw new BusinessException(SchemeVersionErrorCodes.TrialRequired);
        var version = new SchemeVersion(id, trial, actor, now);
        Select(expectedSelection, version);
        return version;
    }

    public void Select(long expectedSelection, SchemeVersion? version)
    {
        if (_selectionRevision != expectedSelection || version != null && version.SchemeId != Id ||
            _currentRevision == version?.Revision)
            throw new BusinessException(SchemeVersionErrorCodes.Conflict);
        _currentRevision = version?.Revision;
        _selectionRevision++;
    }

    public long SelectionRevision
    {
        get { return _selectionRevision; }
        private set { _selectionRevision = value; }
    }

    public long? CurrentRevision
    {
        get { return _currentRevision; }
        private set { _currentRevision = value; }
    }

    public Guid? ScopeId
    {
        get { return _scopeId; }
        private set { _scopeId = value; }
    }

    public long Revision
    {
        get { return _revision; }
        private set { _revision = value; }
    }

    public FilenameScheme Scheme
    {
        get { return _scheme; }
        private set { _scheme = value; }
    }
}
