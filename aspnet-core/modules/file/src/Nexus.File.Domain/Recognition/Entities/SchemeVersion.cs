using Volo.Abp.Domain.Entities;

namespace Nexus.File.Recognition;

public sealed class SchemeVersion : Entity<Guid>
{
    private Guid _schemeId = default!;
    private long _revision = default!;
    private SchemeSnapshot _snapshot = default!;
    private Guid _publishedBy = default!;
    private DateTime _publishedAt = default!;

    private SchemeVersion()
    {
    }

    internal SchemeVersion(Guid id, SchemeTrial trial, Guid publishedBy, DateTime publishedAt) : base(id)
    {
        _schemeId = trial.SchemeId;
        _revision = trial.Snapshot.Revision;
        _snapshot = trial.Snapshot;
        _publishedBy = publishedBy;
        _publishedAt = publishedAt;
    }

    public Guid SchemeId
    {
        get { return _schemeId; }
        private set { _schemeId = value; }
    }

    public long Revision
    {
        get { return _revision; }
        private set { _revision = value; }
    }

    public SchemeSnapshot Snapshot
    {
        get { return _snapshot; }
        private set { _snapshot = value; }
    }

    public Guid PublishedBy
    {
        get { return _publishedBy; }
        private set { _publishedBy = value; }
    }

    public DateTime PublishedAt
    {
        get { return _publishedAt; }
        private set { _publishedAt = value; }
    }
}
