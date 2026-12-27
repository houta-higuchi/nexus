using Nexus.File.Errors;
using Volo.Abp;
using Volo.Abp.Domain.Entities;

namespace Nexus.File.Recognition;

public sealed class SchemeDraft : Entity<Guid>
{
    private long _revision;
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
